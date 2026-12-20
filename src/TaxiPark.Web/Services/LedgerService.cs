using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class LedgerService
{
    private readonly AppDbContext _db;

    public LedgerService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<LedgerAccount> GetAccountAsync(string code, string? name = null, Guid? driverId = null)
    {
        var account = await _db.LedgerAccounts.FirstOrDefaultAsync(item => item.Code == code);
        if (account is not null)
        {
            return account;
        }

        account = new LedgerAccount
        {
            Code = code,
            Name = name ?? code,
            DriverId = driverId
        };

        _db.LedgerAccounts.Add(account);
        return account;
    }

    public Task<LedgerAccount> GetDriverAccountAsync(Guid driverId)
        => GetAccountAsync(LedgerAccountCodes.Driver(driverId), "Рабочий баланс водителя", driverId);

    public async Task<decimal> GetDriverBalanceAsync(Guid driverId)
    {
        var code = LedgerAccountCodes.Driver(driverId);
        var accountId = await _db.LedgerAccounts
            .Where(account => account.Code == code)
            .Select(account => (Guid?)account.Id)
            .FirstOrDefaultAsync();

        if (accountId is null)
        {
            return 0m;
        }

        var entries = await _db.LedgerEntries
            .Where(entry => entry.AccountId == accountId)
            .Select(entry => new { entry.Debit, entry.Credit })
            .ToListAsync();

        return entries.Sum(entry => entry.Credit - entry.Debit);
    }

    public async Task<LedgerTransaction?> PostAsync(
        string referenceType,
        Guid? referenceId,
        string description,
        string? idempotencyKey,
        params LedgerLeg[] legs)
    {
        if (legs.Length == 0)
        {
            throw new InvalidOperationException("Ledger transaction has no legs.");
        }

        var debit = legs.Sum(leg => leg.Debit);
        var credit = legs.Sum(leg => leg.Credit);
        if (debit != credit)
        {
            throw new InvalidOperationException($"Ledger transaction is unbalanced: debit {debit}, credit {credit}.");
        }

        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existing = await _db.LedgerTransactions
                .Include(transaction => transaction.Entries)
                .FirstOrDefaultAsync(transaction => transaction.IdempotencyKey == idempotencyKey);
            if (existing is not null)
            {
                return existing;
            }
        }

        var transaction = new LedgerTransaction
        {
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            Description = description,
            IdempotencyKey = idempotencyKey
        };

        foreach (var leg in legs)
        {
            var account = await GetAccountAsync(leg.AccountCode, leg.AccountName, leg.DriverId);
            transaction.Entries.Add(new LedgerEntry
            {
                Account = account,
                AccountId = account.Id,
                Debit = leg.Debit,
                Credit = leg.Credit,
                OrderId = leg.OrderId
            });
        }

        _db.LedgerTransactions.Add(transaction);
        return transaction;
    }
}

public sealed record LedgerLeg(
    string AccountCode,
    decimal Debit,
    decimal Credit,
    string? AccountName = null,
    Guid? DriverId = null,
    Guid? OrderId = null);
