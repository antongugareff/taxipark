using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class DriverFinanceService
{
    private readonly AppDbContext _db;
    private readonly LedgerService _ledger;

    public DriverFinanceService(AppDbContext db, LedgerService ledger)
    {
        _db = db;
        _ledger = ledger;
    }

    public async Task<decimal> GetBalanceAsync(Guid driverUserId)
    {
        var driverId = await _db.Drivers
            .Where(driver => driver.UserId == driverUserId)
            .Select(driver => (Guid?)driver.Id)
            .FirstOrDefaultAsync();
        return driverId is null ? 0m : await _ledger.GetDriverBalanceAsync(driverId.Value);
    }

    public async Task<List<DriverFinanceOperation>> GetOperationsAsync(Guid driverUserId, int take = 100)
    {
        var driver = await _db.Drivers.FirstOrDefaultAsync(item => item.UserId == driverUserId);
        if (driver is null)
        {
            return new List<DriverFinanceOperation>();
        }

        var accountCode = LedgerAccountCodes.Driver(driver.Id);
        var accountId = await _db.LedgerAccounts
            .Where(account => account.Code == accountCode)
            .Select(account => (Guid?)account.Id)
            .FirstOrDefaultAsync();
        if (accountId is null)
        {
            return new List<DriverFinanceOperation>();
        }

        return await _db.LedgerEntries
            .Where(entry => entry.AccountId == accountId)
            .OrderByDescending(entry => entry.Transaction.CreatedAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Take(take)
            .Select(entry => new DriverFinanceOperation(
                entry.Id,
                entry.Transaction.CreatedAtUtc,
                entry.Transaction.Description,
                entry.Credit - entry.Debit,
                entry.Transaction.ReferenceType,
                entry.Transaction.ReferenceId,
                entry.OrderId))
            .ToListAsync();
    }
}

public sealed record DriverFinanceOperation(
    long Id,
    DateTimeOffset CreatedAtUtc,
    string Description,
    decimal Amount,
    string ReferenceType,
    Guid? ReferenceId,
    Guid? OrderId);
