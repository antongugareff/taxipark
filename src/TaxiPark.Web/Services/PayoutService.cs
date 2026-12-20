using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class PayoutService
{
    private readonly AppDbContext _db;
    private readonly LedgerService _ledger;
    private readonly IBankGateway _bank;
    private readonly SettingsService _settings;

    public PayoutService(AppDbContext db, LedgerService ledger, IBankGateway bank, SettingsService settings)
    {
        _db = db;
        _ledger = ledger;
        _bank = bank;
        _settings = settings;
    }

    public async Task<decimal> GetDriverBalanceAsync(Guid driverUserId)
    {
        var driverId = await _db.Drivers
            .Where(driver => driver.UserId == driverUserId)
            .Select(driver => (Guid?)driver.Id)
            .FirstOrDefaultAsync();
        return driverId is null ? 0m : await _ledger.GetDriverBalanceAsync(driverId.Value);
    }

    public Task<List<PayoutRequest>> GetForDriverAsync(Guid driverUserId)
        => _db.PayoutRequests
            .Where(payout => payout.Driver.UserId == driverUserId)
            .OrderByDescending(payout => payout.CreatedAtUtc)
            .ToListAsync();

    public Task<List<PayoutRequest>> GetAllAsync()
        => _db.PayoutRequests
            .Include(payout => payout.Driver)
            .OrderByDescending(payout => payout.CreatedAtUtc)
            .Take(100)
            .ToListAsync();

    public async Task<PayoutRequest> RequestAsync(
        Guid driverUserId,
        decimal amount,
        PayoutMethod method,
        string destination)
    {
        destination = destination.Trim();
        if (string.IsNullOrWhiteSpace(destination))
        {
            throw new InvalidOperationException("Укажите реквизиты для выплаты.");
        }

        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId)
            ?? throw new InvalidOperationException("Профиль водителя не найден.");

        amount = FinancialRules.RoundMoney(amount);
        var minimum = await _settings.GetDecimalAsync(SettingsKeys.PayoutMin);
        var maximum = await _settings.GetDecimalAsync(SettingsKeys.PayoutMax);
        var intervalMinutes = await _settings.GetIntAsync(SettingsKeys.PayoutIntervalMinutes);

        if (amount < minimum)
        {
            throw new InvalidOperationException($"Минимальная сумма вывода — {minimum:0.00} ₽.");
        }

        if (amount > maximum)
        {
            throw new InvalidOperationException($"Максимальная сумма вывода за раз — {maximum:0.00} ₽.");
        }

        var lastRequest = await _db.PayoutRequests
            .Where(payout => payout.DriverId == driver.Id)
            .OrderByDescending(payout => payout.CreatedAtUtc)
            .FirstOrDefaultAsync();
        if (lastRequest is not null &&
            DateTimeOffset.UtcNow < lastRequest.CreatedAtUtc.AddMinutes(intervalMinutes))
        {
            throw new InvalidOperationException(
                $"Следующую заявку можно создать не раньше {lastRequest.CreatedAtUtc.AddMinutes(intervalMinutes).ToOffset(TimeSpan.FromHours(4)):HH:mm} (МСК).");
        }

        var now = DateTimeOffset.UtcNow;
        var driverEmail = await _db.Users
            .Where(user => user.Id == driver.UserId)
            .Select(user => user.Email)
            .FirstOrDefaultAsync();
        var balance = await _ledger.GetDriverBalanceAsync(driver.Id);
        if (balance < amount)
        {
            throw new InvalidOperationException("Недостаточно средств на рабочем балансе.");
        }

        var payout = new PayoutRequest
        {
            DriverId = driver.Id,
            Amount = amount,
            Method = method,
            Destination = destination,
            Status = PayoutStatus.Pending,
            CreatedAtUtc = now
        };
        _db.PayoutRequests.Add(payout);

        await _ledger.PostAsync(
            "payout",
            payout.Id,
            $"Заявка на вывод {amount:0.00} ₽",
            $"payout:{payout.Id:N}:reserve",
            new LedgerLeg(
                LedgerAccountCodes.Driver(driver.Id),
                amount,
                0m,
                "Рабочий баланс водителя",
                driver.Id),
            new LedgerLeg(LedgerAccountCodes.PayoutClearing, 0m, amount, "Выплаты в обработке"));
        await _db.SaveChangesAsync();

        try
        {
            var result = await _bank.PayoutAsync(
                driver.Id,
                driverEmail,
                amount,
                method.ToString(),
                destination,
                $"payout:{payout.Id:N}");

            payout.Status = PayoutStatus.Paid;
            payout.ProviderPayoutId = result.Id;
            payout.ProcessedAtUtc = DateTimeOffset.UtcNow;

            await _ledger.PostAsync(
                "payout",
                payout.Id,
                $"Выплата водителю {amount:0.00} ₽",
                $"payout:{payout.Id:N}:paid",
                new LedgerLeg(LedgerAccountCodes.PayoutClearing, amount, 0m, "Выплаты в обработке"),
                new LedgerLeg(LedgerAccountCodes.BankClearing, 0m, amount, "Банковский клиринг"));
            await _db.SaveChangesAsync();
            return payout;
        }
        catch (Exception exception)
        {
            payout.Status = PayoutStatus.Failed;
            payout.FailureReason = exception.Message.Length > 500 ? exception.Message[..500] : exception.Message;
            payout.ProcessedAtUtc = DateTimeOffset.UtcNow;

            await _ledger.PostAsync(
                "payout",
                payout.Id,
                "Возврат резерва после неудачной выплаты",
                $"payout:{payout.Id:N}:failed",
                new LedgerLeg(LedgerAccountCodes.PayoutClearing, amount, 0m, "Выплаты в обработке"),
                new LedgerLeg(
                    LedgerAccountCodes.Driver(driver.Id),
                    0m,
                    amount,
                    "Рабочий баланс водителя",
                    driver.Id));
            await _db.SaveChangesAsync();
            return payout;
        }
    }
}
