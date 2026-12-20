using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class ChargeService
{
    private readonly AppDbContext _db;
    private readonly LedgerService _ledger;
    private readonly PaymentService _payments;

    public ChargeService(AppDbContext db, LedgerService ledger, PaymentService payments)
    {
        _db = db;
        _ledger = ledger;
        _payments = payments;
    }

    public async Task<Charge?> CreateCustomerChargeFromEscrowAsync(
        Order order,
        ChargeType type,
        decimal amount,
        Guid? driverId,
        decimal driverSharePercent,
        DateTimeOffset? freezeUntil,
        string description)
    {
        amount = FinancialRules.RoundMoney(amount);
        if (amount <= 0m)
        {
            return null;
        }

        var customerUserId = order.CustomerUserId
            ?? throw new InvalidOperationException("У заказа не указан клиент.");

        var charge = new Charge
        {
            OrderId = order.Id,
            PayerUserId = customerUserId,
            DriverId = driverId,
            Type = type,
            Payer = ChargePayer.Customer,
            FundingSource = ChargeFundingSource.Escrow,
            Amount = amount,
            DriverSharePercent = driverSharePercent,
            Status = freezeUntil is null ? ChargeStatus.Finalized : ChargeStatus.Frozen,
            FreezeUntilUtc = freezeUntil,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            ResolvedAtUtc = freezeUntil is null ? DateTimeOffset.UtcNow : null,
            Description = description
        };
        _db.Charges.Add(charge);

        await _ledger.PostAsync(
            "charge",
            charge.Id,
            description,
            $"charge:{charge.Id:N}:hold",
            new LedgerLeg(LedgerAccountCodes.Escrow, amount, 0m, "Escrow клиентских средств", null, order.Id),
            new LedgerLeg(LedgerAccountCodes.ChargeClearing, 0m, amount, "Замороженные удержания", null, order.Id));

        await _db.SaveChangesAsync();
        return charge;
    }

    public async Task<Charge?> CreateCustomerChargeFromCardAsync(
        Order order,
        ChargeType type,
        decimal amount,
        Guid? driverId,
        decimal driverSharePercent,
        DateTimeOffset? freezeUntil,
        string description)
    {
        amount = FinancialRules.RoundMoney(amount);
        if (amount <= 0m)
        {
            return null;
        }

        var customerUserId = order.CustomerUserId
            ?? throw new InvalidOperationException("У заказа не указан клиент.");

        await _payments.ChargeCardAsync(
            customerUserId,
            order,
            amount,
            PaymentPurpose.WaitFee,
            description,
            new LedgerLeg(LedgerAccountCodes.ChargeClearing, 0m, amount, "Замороженные удержания", null, order.Id));

        var charge = new Charge
        {
            OrderId = order.Id,
            PayerUserId = customerUserId,
            DriverId = driverId,
            Type = type,
            Payer = ChargePayer.Customer,
            FundingSource = ChargeFundingSource.Card,
            Amount = amount,
            DriverSharePercent = driverSharePercent,
            Status = freezeUntil is null ? ChargeStatus.Finalized : ChargeStatus.Frozen,
            FreezeUntilUtc = freezeUntil,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            ResolvedAtUtc = freezeUntil is null ? DateTimeOffset.UtcNow : null,
            Description = description
        };
        _db.Charges.Add(charge);
        await _db.SaveChangesAsync();
        return charge;
    }

    public async Task<Charge> CreateServiceChargeAsync(
        Order order,
        decimal amount,
        Guid driverId,
        decimal driverSharePercent,
        string description)
    {
        amount = FinancialRules.RoundMoney(amount);
        var customerUserId = order.CustomerUserId
            ?? throw new InvalidOperationException("У заказа не указан клиент.");

        var charge = new Charge
        {
            OrderId = order.Id,
            PayerUserId = customerUserId,
            DriverId = driverId,
            Type = ChargeType.CustomerServiceCharge,
            Payer = ChargePayer.Customer,
            FundingSource = ChargeFundingSource.Escrow,
            Amount = amount,
            DriverSharePercent = driverSharePercent,
            Status = ChargeStatus.Finalized,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            ResolvedAtUtc = DateTimeOffset.UtcNow,
            Description = description
        };
        _db.Charges.Add(charge);

        if (amount > 0m)
        {
            var driverShare = FinancialRules.RoundMoney(amount * driverSharePercent / 100m);
            var organizationShare = amount - driverShare;
            var legs = new List<LedgerLeg>
            {
                new(LedgerAccountCodes.Escrow, amount, 0m, "Escrow клиентских средств", null, order.Id)
            };
            if (driverShare > 0m)
            {
                legs.Add(new LedgerLeg(
                    LedgerAccountCodes.Driver(driverId),
                    0m,
                    driverShare,
                    "Рабочий баланс водителя",
                    driverId,
                    order.Id));
            }

            if (organizationShare > 0m)
            {
                legs.Add(new LedgerLeg(LedgerAccountCodes.OrganizationRevenue, 0m, organizationShare, "Выручка организации", null, order.Id));
            }

            await _ledger.PostAsync(
                "charge",
                charge.Id,
                description,
                $"charge:{charge.Id:N}:service",
                legs.ToArray());
        }

        await _db.SaveChangesAsync();
        return charge;
    }

    public async Task<Charge> CreateDriverFineAsync(
        Order order,
        Driver driver,
        ChargeType type,
        decimal amount,
        DateTimeOffset freezeUntil,
        string description)
    {
        amount = FinancialRules.RoundMoney(amount);
        var charge = new Charge
        {
            OrderId = order.Id,
            PayerUserId = driver.UserId,
            DriverId = driver.Id,
            Type = type,
            Payer = ChargePayer.Driver,
            FundingSource = ChargeFundingSource.DriverBalance,
            Amount = amount,
            DriverSharePercent = 0m,
            Status = ChargeStatus.Frozen,
            FreezeUntilUtc = freezeUntil,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            Description = description
        };
        _db.Charges.Add(charge);

        if (amount > 0m)
        {
            await _ledger.PostAsync(
                "fine",
                charge.Id,
                description,
                $"charge:{charge.Id:N}:driver-fine",
                new LedgerLeg(
                    LedgerAccountCodes.Driver(driver.Id),
                    amount,
                    0m,
                    "Рабочий баланс водителя",
                    driver.Id,
                    order.Id),
                new LedgerLeg(LedgerAccountCodes.ChargeClearing, 0m, amount, "Замороженные удержания", null, order.Id));
        }

        await _db.SaveChangesAsync();
        return charge;
    }

    public async Task FinalizeChargeAsync(Charge charge)
    {
        if (charge.Status is ChargeStatus.Finalized or ChargeStatus.Refunded)
        {
            return;
        }

        var driverShare = FinancialRules.RoundMoney(charge.Amount * charge.DriverSharePercent / 100m);
        var organizationShare = charge.Amount - driverShare;
        var legs = new List<LedgerLeg>
        {
            new(LedgerAccountCodes.ChargeClearing, charge.Amount, 0m, "Замороженные удержания", null, charge.OrderId)
        };

        if (charge.DriverId is not null && driverShare > 0m)
        {
            legs.Add(new LedgerLeg(
                LedgerAccountCodes.Driver(charge.DriverId.Value),
                0m,
                driverShare,
                "Рабочий баланс водителя",
                charge.DriverId,
                charge.OrderId));
        }

        if (organizationShare > 0m)
        {
            legs.Add(new LedgerLeg(LedgerAccountCodes.OrganizationRevenue, 0m, organizationShare, "Выручка организации", null, charge.OrderId));
        }

        await _ledger.PostAsync(
            "charge",
            charge.Id,
            charge.Description ?? "Фиксация удержания",
            $"charge:{charge.Id:N}:finalize",
            legs.ToArray());

        charge.Status = ChargeStatus.Finalized;
        charge.ResolvedAtUtc = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task RefundChargeAsync(Charge charge, string reason)
    {
        if (charge.Status == ChargeStatus.Refunded)
        {
            return;
        }

        var order = await _db.Orders.FirstOrDefaultAsync(item => item.Id == charge.OrderId)
            ?? throw new InvalidOperationException("Заказ не найден.");

        if (charge.Payer == ChargePayer.Customer)
        {
            var debitLegs = new List<LedgerLeg>();
            if (charge.Status is ChargeStatus.Frozen or ChargeStatus.Disputed)
            {
                debitLegs.Add(new LedgerLeg(LedgerAccountCodes.ChargeClearing, charge.Amount, 0m, "Замороженные удержания", null, order.Id));
            }
            else
            {
                var driverShare = FinancialRules.RoundMoney(charge.Amount * charge.DriverSharePercent / 100m);
                var organizationShare = charge.Amount - driverShare;
                if (charge.DriverId is not null && driverShare > 0m)
                {
                    debitLegs.Add(new LedgerLeg(
                        LedgerAccountCodes.Driver(charge.DriverId.Value),
                        driverShare,
                        0m,
                        "Рабочий баланс водителя",
                        charge.DriverId,
                        order.Id));
                }

                if (organizationShare > 0m)
                {
                    debitLegs.Add(new LedgerLeg(LedgerAccountCodes.OrganizationRevenue, organizationShare, 0m, "Выручка организации", null, order.Id));
                }
            }

            await _payments.RefundToCardAsync(order, charge.Amount, reason, debitLegs.ToArray());
            if (charge.FundingSource == ChargeFundingSource.Escrow)
            {
                await _payments.AllocateRefundAsync(order.Id, charge.Amount);
            }
            else if (charge.FundingSource == ChargeFundingSource.Card)
            {
                await _payments.AllocatePaymentRefundAsync(order.Id, PaymentPurpose.WaitFee, charge.Amount);
            }
        }
        else if (charge.Status is ChargeStatus.Frozen or ChargeStatus.Disputed)
        {
            await _ledger.PostAsync(
                "charge",
                charge.Id,
                reason,
                $"charge:{charge.Id:N}:refund-driver",
                new LedgerLeg(LedgerAccountCodes.ChargeClearing, charge.Amount, 0m, "Замороженные удержания", null, order.Id),
                new LedgerLeg(
                    LedgerAccountCodes.Driver(charge.DriverId ?? Guid.Empty),
                    0m,
                    charge.Amount,
                    "Рабочий баланс водителя",
                    charge.DriverId,
                    order.Id));
        }
        else
        {
            await _ledger.PostAsync(
                "charge",
                charge.Id,
                reason,
                $"charge:{charge.Id:N}:refund-driver-finalized",
                new LedgerLeg(LedgerAccountCodes.OrganizationRevenue, charge.Amount, 0m, "Выручка организации", null, order.Id),
                new LedgerLeg(
                    LedgerAccountCodes.Driver(charge.DriverId ?? Guid.Empty),
                    0m,
                    charge.Amount,
                    "Рабочий баланс водителя",
                    charge.DriverId,
                    order.Id));
        }

        charge.Status = ChargeStatus.Refunded;
        charge.ResolvedAtUtc = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task<int> FinalizeDueChargesAsync(DateTimeOffset now)
    {
        var due = await _db.Charges
            .Where(charge => charge.Status == ChargeStatus.Frozen &&
                charge.FreezeUntilUtc != null &&
                charge.FreezeUntilUtc <= now)
            .ToListAsync();

        foreach (var charge in due)
        {
            await FinalizeChargeAsync(charge);
        }

        return due.Count;
    }
}
