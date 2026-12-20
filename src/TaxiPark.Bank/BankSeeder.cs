using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace TaxiPark.Bank;

public static class BankSeeder
{
    public static void Seed(BankDbContext db, string password)
    {
        SeedUser(
            db,
            password,
            email: "customer@taxipark.local",
            fullName: "Ольга Кузнецова",
            accountNumber: "40817810000000000001",
            cardNumber: "4111111111111111",
            holderName: "OLGA KUZNETSOVA",
            initialBalance: 10_000m);

        SeedUser(
            db,
            password,
            email: "driver1@taxipark.local",
            fullName: "Иван Петров",
            accountNumber: "40817810000000000002",
            cardNumber: "4222222222222222",
            holderName: "IVAN PETROV",
            initialBalance: 0m);

        db.SaveChanges();
    }

    private static void SeedUser(
        BankDbContext db,
        string password,
        string email,
        string fullName,
        string accountNumber,
        string cardNumber,
        string holderName,
        decimal initialBalance)
    {
        var user = db.BankUsers
            .Include(item => item.Account)
            .ThenInclude(account => account!.Cards)
            .FirstOrDefault(item => item.Email == email);

        if (user is null)
        {
            var hasher = new PasswordHasher<BankUser>();
            user = new BankUser
            {
                Email = email,
                FullName = fullName,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.BankUsers.Add(user);
        }

        if (user.Account is null)
        {
            var account = new BankAccount
            {
                BankUserId = user.Id,
                Number = accountNumber,
                Balance = initialBalance,
                Currency = "RUB",
                CreatedAtUtc = DateTimeOffset.UtcNow,
                BankUser = user
            };
            db.BankAccounts.Add(account);

            if (initialBalance > 0m)
            {
                db.Transactions.Add(new BankTransaction
                {
                    Account = account,
                    AccountId = account.Id,
                    Type = "Initial",
                    Direction = "Credit",
                    Amount = initialBalance,
                    BalanceAfter = initialBalance,
                    Description = "Начальный остаток демо-счёта",
                    Reference = "seed:initial",
                    CreatedAtUtc = DateTimeOffset.UtcNow
                });
            }
        }

        var accountForCard = db.BankAccounts.Local.FirstOrDefault(item => item.BankUserId == user.Id)
            ?? db.BankAccounts.Include(item => item.Cards).FirstOrDefault(item => item.BankUserId == user.Id);
        if (accountForCard is null)
        {
            return;
        }

        var hash = BankCardHelper.HashCardNumber(cardNumber);
        var cardExists = db.Cards.Local.Any(item => item.CardNumberHash == hash)
            || db.Cards.Any(item => item.CardNumberHash == hash);
        if (cardExists)
        {
            return;
        }

        db.Cards.Add(new BankCard
        {
            Token = Guid.NewGuid().ToString("N"),
            AccountId = accountForCard.Id,
            Account = accountForCard,
            CardNumberHash = hash,
            Mask = "**** **** **** " + cardNumber[^4..],
            Last4 = cardNumber[^4..],
            HolderName = holderName,
            Expiry = "12/29",
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}
