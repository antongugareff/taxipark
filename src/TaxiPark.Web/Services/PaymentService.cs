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

        if (payment.Status is PaymentStatus.Held or PaymentStatus.Settled or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded)
        {
            return payment;
        }

        if (payment.ProviderPaymentId is null)
        {
            return null;
        }

        var bankPayment = await _bank.GetPaymentAsync(payment.ProviderPaymentId);
        if (!string.Equals(bankPayment.Status, "Paid", StringComparison.OrdinalIgnoreCase))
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
            if (!string.IsNullOrWhiteSpace(bankPayment.CardToken))
            {
                await _bank.RefundCardAsync(
                    bankPayment.CardToken,
                    payment.Amount,
                    $"unapplied-payment:{payment.Id:N}");
            }

            payment.Status = PaymentStatus.Refunded;
            payment.RefundedAmount = payment.Amount;
            payment.CardToken = bankPayment.CardToken;
            payment.CardMask = bankPayment.CardMask;
            payment.CompletedAtUtc = now;
            payment.FailureReason = "Платёж не может быть применён к заказу и возвращён.";
            _db.Refunds.Add(new Refund
            {
                OrderId = order.Id,
                CustomerUserId = payment.CustomerUserId,
                Amount = payment.Amount,
                Reason = "Платёж не может быть применён",
                CreatedAtUtc = now
            });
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
        payment.CompletedAtUtc = now;

        switch (payment.Purpose)
        {
            case PaymentPurpose.Order:
                payment.Status = PaymentStatus.Held;
                await _ledger.PostAsync(
                    "payment",
                    payment.Id,
                    $"Оплата заказа {order.Id:N}",
                    $"payment:{payment.Id:N}:hold",
                    new LedgerLeg(LedgerAccountCodes.BankClearing, payment.Amount, 0m, "Банковский клиринг", null, order.Id),
                    new LedgerLeg(LedgerAccountCodes.Escrow, 0m, payment.Amount, "Escrow клиентских средств", null, order.Id));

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
                        Comment = "Заказ оплачен, начат поиск водителя"
                    });
                }

                break;

            case PaymentPurpose.Boost:
                payment.Status = PaymentStatus.Held;
                await _ledger.PostAsync(
                    "payment",
                    payment.Id,
                    $"Надбавка к заказу {order.Id:N}",
                    $"payment:{payment.Id:N}:boost",
                    new LedgerLeg(LedgerAccountCodes.BankClearing, payment.Amount, 0m, "Банковский клиринг", null, order.Id),
                    new LedgerLeg(LedgerAccountCodes.Escrow, 0m, payment.Amount, "Escrow клиентских средств", null, order.Id));

                order.BoostAmount += payment.Amount;
                order.TotalPrice += payment.Amount;
                order.OfferRound++;
                order.WaitForDriverUntilUtc = null;
                order.LastOfferResolvedAtUtc = null;
                break;

            default:
                payment.Status = PaymentStatus.Settled;
                break;
        }

        await _db.SaveChangesAsync();
        return payment;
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
            payment.Status = PaymentStatus.Settled;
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

        await _db.SaveChangesAsync();
        return refund;
    }

    public async Task SettlePaymentsAsync(Guid orderId)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                (payment.Purpose == PaymentPurpose.Order || payment.Purpose == PaymentPurpose.Boost) &&
                payment.Status == PaymentStatus.Held)
            .ToListAsync();

        foreach (var payment in payments)
        {
            payment.Status = PaymentStatus.Settled;
            payment.CompletedAtUtc ??= DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync();
    }

    public async Task AllocatePaymentRefundAsync(Guid orderId, PaymentPurpose purpose, decimal amount)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                payment.Purpose == purpose &&
                (payment.Status == PaymentStatus.Settled ||
                 payment.Status == PaymentStatus.PartiallyRefunded))
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ToListAsync();

        var remaining = amount;
        foreach (var payment in payments)
        {
            if (remaining <= 0m)
            {
                break;
            }

            var available = payment.Amount - payment.RefundedAmount;
            if (available <= 0m)
            {
                continue;
            }

            var part = Math.Min(available, remaining);
            payment.RefundedAmount += part;
            remaining -= part;
            payment.Status = payment.RefundedAmount >= payment.Amount
                ? PaymentStatus.Refunded
                : PaymentStatus.PartiallyRefunded;
        }

        await _db.SaveChangesAsync();
    }

    public async Task AllocateRefundAsync(Guid orderId, decimal amount)
    {
        var payments = await _db.Payments
            .Where(payment => payment.OrderId == orderId &&
                (payment.Purpose == PaymentPurpose.Order || payment.Purpose == PaymentPurpose.Boost) &&
                (payment.Status == PaymentStatus.Held ||
                 payment.Status == PaymentStatus.Settled ||
                 payment.Status == PaymentStatus.PartiallyRefunded))
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ToListAsync();

        var remaining = amount;
        foreach (var payment in payments)
        {
            if (remaining <= 0m)
            {
                break;
            }

            var available = payment.Amount - payment.RefundedAmount;
            if (available <= 0m)
            {
                continue;
            }

            var part = Math.Min(available, remaining);
            payment.RefundedAmount += part;
            remaining -= part;
            payment.Status = payment.RefundedAmount >= payment.Amount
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
}

public sealed record CheckoutInfo(Guid PaymentId, string PayUrl);
