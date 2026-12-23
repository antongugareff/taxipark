using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class PaymentService
{
    private readonly AppDbContext _db;
    private readonly IBankGateway _bank;
    private readonly LedgerService _ledger;

    public PaymentService(AppDbContext db, IBankGateway bank, LedgerService ledger)
    {
        _db = db;
        _bank = bank;
        _ledger = ledger;
    }

    public async Task<CheckoutInfo> CreateCheckoutAsync(
        Order order,
        PaymentPurpose purpose,
        decimal amount,
        string returnUrl,
        string? webhookUrl)
    {
        if (amount <= 0m)
        {
            throw new InvalidOperationException("Сумма платежа должна быть больше нуля.");
        }

        var payment = new Payment
        {
            OrderId = order.Id,
            CustomerUserId = order.CustomerUserId
                ?? throw new InvalidOperationException("У заказа не указан клиент."),
            Purpose = purpose,
            Status = PaymentStatus.Pending,
            Amount = amount,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        try
        {
            var bankPayment = await _bank.CreatePaymentAsync(order.Id, amount, returnUrl, webhookUrl);
            payment.ProviderPaymentId = bankPayment.Id;
            payment.PayUrl = bankPayment.PayUrl
                ?? throw new InvalidOperationException("Банк не вернул ссылку на оплату.");
            await _db.SaveChangesAsync();
            return new CheckoutInfo(payment.Id, payment.PayUrl);
        }
        catch (Exception exception)
        {
            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = exception.Message.Length > 500 ? exception.Message[..500] : exception.Message;
            await _db.SaveChangesAsync();
            throw;
        }
    }

    public async Task<Payment?> CompletePaymentAsync(Guid paymentId)
    {
        var payment = await _db.Payments
            .Include(item => item.Order)
            .ThenInclude(order => order.Tariff)
            .FirstOrDefaultAsync(item => item.Id == paymentId)
            ?? throw new InvalidOperationException("Платёж не найден.");

        if (payment.Status is PaymentStatus.Authorized or PaymentStatus.Captured or PaymentStatus.PartiallyCaptured
            or PaymentStatus.Voided or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
        {
            return payment;
        }

        if (payment.ProviderPaymentId is null)
        {
            return null;
        }

        var bankPayment = await _bank.GetPaymentAsync(payment.ProviderPaymentId);
        if (!string.Equals(bankPayment.Status, "Authorized", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var order = payment.Order;
        var now = DateTimeOffset.UtcNow;

        var maxBoost = FinancialRules.CalculateBoostMax(order.BasePrice, order.BoostStep, order.BoostMaxPercent);
        var cannotApply = payment.Purpose == PaymentPurpose.Order && order.Status != OrderStatus.AwaitingPayment;
        cannotApply = cannotApply || (payment.Purpose == PaymentPurpose.Boost &&
            (order.Status != OrderStatus.Searching || order.BoostAmount + payment.Amount > maxBoost));
        if (cannotApply)
        {
            await _bank.VoidPaymentAsync(payment.ProviderPaymentId);
            payment.Status = PaymentStatus.Voided;
            payment.AuthorizedAmount = payment.Amount;
            payment.AuthorizedAtUtc = now;
            payment.VoidedAtUtc = now;
            payment.CardToken = bankPayment.CardToken;
            payment.CardMask = bankPayment.CardMask;
            payment.FailureReason = "Платёж не может быть применён к заказу и освобождён.";
            await _db.SaveChangesAsync();
            return payment;
        }

        var customer = await _db.Users.FirstOrDefaultAsync(user => user.Id == payment.CustomerUserId);
        if (customer is not null)
        {
            customer.BankCardToken = bankPayment.CardToken;
            customer.BankCardMask = bankPayment.CardMask;
        }

        payment.CardToken = bankPayment.CardToken ?? customer?.BankCardToken;
        payment.CardMask = bankPayment.CardMask ?? customer?.BankCardMask;
        payment.AuthorizedAmount = payment.Amount;
        payment.AuthorizedAtUtc = now;
        payment.Status = PaymentStatus.Authorized;

        switch (payment.Purpose)
        {
            case PaymentPurpose.Order:
                if (order.Status == OrderStatus.AwaitingPayment)
                {
                    order.Status = OrderStatus.Searching;
                    order.SearchStartedAtUtc = now;
                    order.SearchDeadlineAtUtc = now.AddMinutes(order.AutoCancelMinutes);
                    order.WaitForDriverUntilUtc = null;
                    order.LastOfferResolvedAtUtc = null;
                    order.StatusHistory.Add(new OrderStatusHistory
                    {
                        OrderId = order.Id,
                        Status = OrderStatus.Searching,
                        ChangedAtUtc = now,
                        ChangedByUserId = payment.CustomerUserId,
                        Comment = "Средства авторизованы, начат поиск водителя"
                    });
                }

                break;

            case PaymentPurpose.Boost:
                order.BoostAmount += payment.Amount;
                order.TotalPrice += payment.Amount;
                order.OfferRound++;
                order.WaitForDriverUntilUtc = null;
                order.LastOfferResolvedAtUtc = null;
                break;

            default:
                payment.Status = PaymentStatus.Captured;
                payment.CapturedAmount = payment.Amount;
                payment.CapturedAtUtc = now;
                break;
        }

        await _db.SaveChangesAsync();
        return payment;
    }

    public async Task<decimal> CaptureOrderPaymentsAsync(Guid orderId)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                (payment.Purpose == PaymentPurpose.Order || payment.Purpose == PaymentPurpose.Boost) &&
                payment.Status == PaymentStatus.Authorized)
            .ToListAsync();
        payments = payments.OrderByDescending(payment => payment.CreatedAtUtc).ToList();

        var capturedTotal = 0m;
        foreach (var payment in payments)
        {
            var amount = FinancialRules.RoundMoney(payment.Amount - payment.CapturedAmount);
            if (amount <= 0m || payment.ProviderPaymentId is null)
            {
                continue;
            }

            await _bank.CapturePaymentAsync(payment.ProviderPaymentId, amount);
            await PostCaptureAsync(payment, amount, $"Списание по заказу {payment.OrderId:N}");

            payment.CapturedAmount = FinancialRules.RoundMoney(payment.CapturedAmount + amount);
            payment.Status = payment.CapturedAmount >= payment.Amount
                ? PaymentStatus.Captured
                : PaymentStatus.PartiallyCaptured;
            payment.CapturedAtUtc ??= DateTimeOffset.UtcNow;
            capturedTotal += amount;
        }

        await _db.SaveChangesAsync();
        return capturedTotal;
    }

    public async Task<decimal> CaptureOrderPaymentsAsync(Guid orderId, decimal amount, string description)
    {
        amount = FinancialRules.RoundMoney(amount);
        if (amount <= 0m)
        {
            await VoidOrderPaymentsAsync(orderId, description);
            return 0m;
        }

        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                (payment.Purpose == PaymentPurpose.Order || payment.Purpose == PaymentPurpose.Boost) &&
                payment.Status == PaymentStatus.Authorized)
            .ToListAsync();
        payments = payments.OrderByDescending(payment => payment.CreatedAtUtc).ToList();

        var remaining = amount;
        var capturedTotal = 0m;
        foreach (var payment in payments)
        {
            if (remaining <= 0m)
            {
                break;
            }

            if (payment.ProviderPaymentId is null)
            {
                continue;
            }

            var available = FinancialRules.RoundMoney(payment.Amount - payment.CapturedAmount);
            var part = Math.Min(available, remaining);
            if (part <= 0m)
            {
                continue;
            }

            await _bank.CapturePaymentAsync(payment.ProviderPaymentId, part);
            await PostCaptureAsync(payment, part, description);

            payment.CapturedAmount = FinancialRules.RoundMoney(payment.CapturedAmount + part);
            payment.Status = payment.CapturedAmount >= payment.Amount
                ? PaymentStatus.Captured
                : PaymentStatus.PartiallyCaptured;
            payment.CapturedAtUtc ??= DateTimeOffset.UtcNow;
            capturedTotal += part;
            remaining = FinancialRules.RoundMoney(remaining - part);
        }

        if (remaining > 0m)
        {
            throw new InvalidOperationException("Недостаточно авторизованной суммы для списания.");
        }

        foreach (var payment in payments.Where(payment =>
            (payment.Status is PaymentStatus.Authorized or PaymentStatus.PartiallyCaptured) &&
            payment.CapturedAmount < payment.Amount))
        {
            if (payment.ProviderPaymentId is not null)
            {
                await _bank.VoidPaymentAsync(payment.ProviderPaymentId);
            }

            payment.VoidedAtUtc = DateTimeOffset.UtcNow;
            payment.Status = payment.CapturedAmount > 0m
                ? PaymentStatus.PartiallyCaptured
                : PaymentStatus.Voided;
        }

        await _db.SaveChangesAsync();
        return capturedTotal;
    }

    public async Task VoidOrderPaymentsAsync(Guid orderId, string reason)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                (payment.Purpose == PaymentPurpose.Order || payment.Purpose == PaymentPurpose.Boost) &&
                (payment.Status == PaymentStatus.Pending ||
                 payment.Status == PaymentStatus.Authorized ||
                 payment.Status == PaymentStatus.PartiallyCaptured))
            .ToListAsync();

        foreach (var payment in payments)
        {
            if (payment.ProviderPaymentId is not null)
            {
                await _bank.VoidPaymentAsync(payment.ProviderPaymentId);
            }

            payment.VoidedAtUtc = DateTimeOffset.UtcNow;
            payment.Status = payment.CapturedAmount > 0m
                ? PaymentStatus.PartiallyCaptured
                : PaymentStatus.Voided;
            payment.FailureReason = reason.Length > 500 ? reason[..500] : reason;
        }

        await _db.SaveChangesAsync();
    }

    public async Task<Payment> ChargeCardAsync(
        Guid customerUserId,
        Order order,
        decimal amount,
        PaymentPurpose purpose,
        string description,
        params LedgerLeg[] creditLegs)
    {
        if (amount <= 0m)
        {
            throw new InvalidOperationException("Сумма списания должна быть больше нуля.");
        }

        var credit = creditLegs.Sum(leg => leg.Credit);
        if (credit != amount || creditLegs.Any(leg => leg.Debit != 0m))
        {
            throw new InvalidOperationException("Некорректные проводки для списания с карты.");
        }

        var customer = await _db.Users.FirstOrDefaultAsync(user => user.Id == customerUserId)
            ?? throw new InvalidOperationException("Клиент не найден.");

        if (string.IsNullOrWhiteSpace(customer.BankCardToken))
        {
            throw new InvalidOperationException("У клиента нет сохранённой карты.");
        }

        var payment = new Payment
        {
            OrderId = order.Id,
            CustomerUserId = customerUserId,
            Purpose = purpose,
            Status = PaymentStatus.Pending,
            Amount = amount,
            CardToken = customer.BankCardToken,
            CardMask = customer.BankCardMask,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();

        try
        {
            var charge = await _bank.ChargeCardAsync(customer.BankCardToken, amount, $"payment:{payment.Id:N}");
            payment.ProviderPaymentId = charge.Id;
            payment.Status = PaymentStatus.Captured;
            payment.AuthorizedAmount = amount;
            payment.CapturedAmount = amount;
            payment.AuthorizedAtUtc = DateTimeOffset.UtcNow;
            payment.CapturedAtUtc = DateTimeOffset.UtcNow;
            payment.CompletedAtUtc = DateTimeOffset.UtcNow;

            var legs = new List<LedgerLeg>
            {
                new(LedgerAccountCodes.BankClearing, amount, 0m, "Банковский клиринг", null, order.Id)
            };
            legs.AddRange(creditLegs);

            await _ledger.PostAsync(
                "charge",
                payment.Id,
                description,
                $"charge:{payment.Id:N}",
                legs.ToArray());
            await AddReceiptAsync(order.Id, payment.Id, null, customerUserId, ReceiptKind.Sale, amount, description);

            await _db.SaveChangesAsync();
            return payment;
        }
        catch (Exception exception)
        {
            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = exception.Message.Length > 500 ? exception.Message[..500] : exception.Message;
            await _db.SaveChangesAsync();
            throw;
        }
    }

    public async Task<Refund> RefundToCardAsync(
        Order order,
        decimal amount,
        string reason,
        params LedgerLeg[] debitLegs)
    {
        if (amount <= 0m)
        {
            throw new InvalidOperationException("Сумма возврата должна быть больше нуля.");
        }

        var debit = debitLegs.Sum(leg => leg.Debit);
        if (debit != amount || debitLegs.Any(leg => leg.Credit != 0m))
        {
            throw new InvalidOperationException("Некорректные проводки для возврата на карту.");
        }

        var customerUserId = order.CustomerUserId
            ?? throw new InvalidOperationException("У заказа не указан клиент.");
        var customer = await _db.Users.FirstOrDefaultAsync(user => user.Id == customerUserId)
            ?? throw new InvalidOperationException("Клиент не найден.");

        if (string.IsNullOrWhiteSpace(customer.BankCardToken))
        {
            throw new InvalidOperationException("У клиента нет сохранённой карты для возврата.");
        }

        var refund = new Refund
        {
            OrderId = order.Id,
            CustomerUserId = customerUserId,
            Amount = amount,
            Reason = reason,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        _db.Refunds.Add(refund);
        await _db.SaveChangesAsync();

        var bankRefund = await _bank.RefundCardAsync(customer.BankCardToken, amount, $"refund:{refund.Id:N}");
        refund.BankRefundId = bankRefund.Id;

        var legs = new List<LedgerLeg>(debitLegs)
        {
            new(LedgerAccountCodes.BankClearing, 0m, amount, "Банковский клиринг", null, order.Id)
        };

        await _ledger.PostAsync(
            "refund",
            refund.Id,
            $"Возврат по заказу {order.Id:N}: {reason}",
            $"refund:{refund.Id:N}",
            legs.ToArray());
        await AddReceiptAsync(order.Id, null, refund.Id, customerUserId, ReceiptKind.Refund, amount, reason);

        await _db.SaveChangesAsync();
        return refund;
    }

    public async Task AllocatePaymentRefundAsync(Guid orderId, PaymentPurpose purpose, decimal amount)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                payment.Purpose == purpose &&
                (payment.Status == PaymentStatus.Captured ||
                 payment.Status == PaymentStatus.PartiallyCaptured ||
                 payment.Status == PaymentStatus.PartiallyRefunded))
            .ToListAsync();
        payments = payments.OrderByDescending(payment => payment.CreatedAtUtc).ToList();

        await AllocateRefundInternalAsync(payments, amount);
    }

    public async Task AllocateRefundAsync(Guid orderId, decimal amount)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                (payment.Purpose == PaymentPurpose.Order || payment.Purpose == PaymentPurpose.Boost) &&
                (payment.Status == PaymentStatus.Captured ||
                 payment.Status == PaymentStatus.PartiallyCaptured ||
                 payment.Status == PaymentStatus.PartiallyRefunded))
            .ToListAsync();
        payments = payments.OrderByDescending(payment => payment.CreatedAtUtc).ToList();

        await AllocateRefundInternalAsync(payments, amount);
    }

    private async Task AllocateRefundInternalAsync(List<Payment> payments, decimal amount)
    {
        var remaining = amount;
        foreach (var payment in payments)
        {
            if (remaining <= 0m)
            {
                break;
            }

            var available = FinancialRules.RoundMoney(payment.CapturedAmount - payment.RefundedAmount);
            if (available <= 0m)
            {
                continue;
            }

            var part = Math.Min(available, remaining);
            payment.RefundedAmount = FinancialRules.RoundMoney(payment.RefundedAmount + part);
            remaining = FinancialRules.RoundMoney(remaining - part);
            payment.Status = payment.RefundedAmount >= payment.CapturedAmount
                ? PaymentStatus.Refunded
                : PaymentStatus.PartiallyRefunded;
        }

        await _db.SaveChangesAsync();
    }

    public async Task<Payment?> CompletePaymentByProviderIdAsync(string providerPaymentId)
    {
        var payment = await _db.Payments
            .FirstOrDefaultAsync(item => item.ProviderPaymentId == providerPaymentId);
        return payment is null ? null : await CompletePaymentAsync(payment.Id);
    }

    public Task<Payment?> GetByIdAsync(Guid paymentId)
        => _db.Payments
            .Include(payment => payment.Order)
            .FirstOrDefaultAsync(payment => payment.Id == paymentId);

    public Task<Payment?> GetLatestPaymentAsync(Guid orderId, PaymentPurpose? purpose = null)
    {
        var query = _db.Payments
            .Include(payment => payment.Order)
            .Where(payment => payment.OrderId == orderId);
        if (purpose is not null)
        {
            query = query.Where(payment => payment.Purpose == purpose);
        }

        return query.OrderByDescending(payment => payment.CreatedAtUtc).FirstOrDefaultAsync();
    }

    public Task<Payment?> GetPendingOrderPaymentAsync(Guid orderId)
        => _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                payment.Purpose == PaymentPurpose.Order &&
                payment.Status == PaymentStatus.Pending &&
                payment.PayUrl != null)
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .FirstOrDefaultAsync();

    public async Task<bool> HasSavedCardAsync(Guid customerUserId)
        => await _db.Users.AnyAsync(user => user.Id == customerUserId && user.BankCardToken != null);

    public async Task<string?> GetCardMaskAsync(Guid customerUserId)
        => await _db.Users.Where(user => user.Id == customerUserId).Select(user => user.BankCardMask).FirstOrDefaultAsync();

    private async Task PostCaptureAsync(Payment payment, decimal amount, string description)
    {
        await _ledger.PostAsync(
            "payment-capture",
            payment.Id,
            description,
            $"payment:{payment.Id:N}:capture",
            new LedgerLeg(LedgerAccountCodes.BankClearing, amount, 0m, "Банковский клиринг", null, payment.OrderId),
            new LedgerLeg(LedgerAccountCodes.Escrow, 0m, amount, "Escrow клиентских средств", null, payment.OrderId));
        await AddReceiptAsync(
            payment.OrderId,
            payment.Id,
            null,
            payment.CustomerUserId,
            ReceiptKind.Sale,
            amount,
            description);
    }

    private async Task AddReceiptAsync(
        Guid orderId,
        Guid? paymentId,
        Guid? refundId,
        Guid? customerUserId,
        ReceiptKind kind,
        decimal amount,
        string description)
    {
        if (await _db.Receipts.AnyAsync(item =>
            (paymentId != null && item.PaymentId == paymentId && item.Kind == kind) ||
            (refundId != null && item.RefundId == refundId)))
        {
            return;
        }

        _db.Receipts.Add(new Receipt
        {
            OrderId = orderId,
            PaymentId = paymentId,
            RefundId = refundId,
            CustomerUserId = customerUserId,
            Kind = kind,
            Number = $"R-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}",
            Amount = amount,
            Description = description.Length > 500 ? description[..500] : description,
            FiscalId = $"FN-{Guid.NewGuid():N}"
        });
    }
}

public sealed record CheckoutInfo(Guid PaymentId, string PayUrl);
