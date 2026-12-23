using Microsoft.EntityFrameworkCore;

namespace TaxiPark.Bank;

public sealed class BankStore
{
    private readonly IDbContextFactory<BankDbContext> _factory;

    public BankStore(IDbContextFactory<BankDbContext> factory)
    {
        _factory = factory;
    }

    public BankPayment? FindPayment(string id)
    {
        using var db = _factory.CreateDbContext();
        return db.Payments.AsNoTracking().FirstOrDefault(item => item.Id == id);
    }

    public BankPayout? FindPayout(string id)
    {
        using var db = _factory.CreateDbContext();
        return db.Payouts.AsNoTracking().FirstOrDefault(item => item.Id == id);
    }

    public BankUser? GetUserByEmail(string email)
    {
        using var db = _factory.CreateDbContext();
        return db.BankUsers
            .AsNoTracking()
            .Include(user => user.Account)
            .FirstOrDefault(user => user.Email == email);
    }

    public BankUser? GetUserById(Guid id)
    {
        using var db = _factory.CreateDbContext();
        return db.BankUsers
            .AsNoTracking()
            .Include(user => user.Account)
            .ThenInclude(account => account!.Cards)
            .FirstOrDefault(user => user.Id == id);
    }

    public BankAccount? GetAccountForUser(Guid userId)
    {
        using var db = _factory.CreateDbContext();
        return db.BankAccounts
            .AsNoTracking()
            .Include(account => account.BankUser)
            .Include(account => account.Cards)
            .FirstOrDefault(account => account.BankUserId == userId);
    }

    public BankAccount? GetAccountById(Guid accountId)
    {
        using var db = _factory.CreateDbContext();
        return db.BankAccounts
            .AsNoTracking()
            .Include(account => account.BankUser)
            .FirstOrDefault(account => account.Id == accountId);
    }

    public List<BankAccount> GetOtherAccounts(Guid accountId)
    {
        using var db = _factory.CreateDbContext();
        return db.BankAccounts
            .AsNoTracking()
            .Include(account => account.BankUser)
            .Where(account => account.Id != accountId)
            .OrderBy(account => account.BankUser.FullName)
            .ToList();
    }

    public List<BankTransaction> GetOperations(Guid accountId, int? take = null)
    {
        using var db = _factory.CreateDbContext();
        var operations = db.Transactions
            .AsNoTracking()
            .Where(operation => operation.AccountId == accountId)
            .ToList()
            .OrderByDescending(operation => operation.CreatedAtUtc)
            .ToList();
        return take is null ? operations : operations.Take(take.Value).ToList();
    }

    public void AddPayment(BankPayment payment)
    {
        using var db = _factory.CreateDbContext();
        db.Payments.Add(payment);
        db.SaveChanges();
    }

    public BankPayment? Start3ds(string paymentId, string cardNumber)
    {
        using var db = _factory.CreateDbContext();
        var payment = db.Payments.FirstOrDefault(item => item.Id == paymentId);
        if (payment is null)
        {
            return null;
        }

        if (payment.Status is "Requires3DS" or "Authorized" or "Captured" or "PartiallyCaptured")
        {
            return payment;
        }

        if (payment.Status is "Voided" or "Paid")
        {
            return payment;
        }

        var hash = BankCardHelper.HashCardNumber(cardNumber);
        var card = db.Cards
            .AsNoTracking()
            .FirstOrDefault(item => item.CardNumberHash == hash && item.IsActive);
        if (card is null)
        {
            throw new BankOperationException("Карта не найдена. Используйте тестовую карту 4111 1111 1111 1111.");
        }

        payment.CardToken = card.Token;
        payment.CardMask = card.Mask;
        payment.Status = "Requires3DS";
        db.SaveChanges();
        return payment;
    }

    public BankPayment? AuthorizePayment(string paymentId)
    {
        using var db = _factory.CreateDbContext();
        var payment = db.Payments.FirstOrDefault(item => item.Id == paymentId);
        if (payment is null || payment.Status == "Authorized")
        {
            return payment;
        }

        if (payment.Status != "Requires3DS")
        {
            throw new BankOperationException("Платёж нельзя авторизовать в текущем состоянии.");
        }

        if (string.IsNullOrWhiteSpace(payment.CardToken))
        {
            throw new BankOperationException("Не выбрана карта для оплаты.");
        }

        var card = db.Cards
            .Include(item => item.Account)
            .FirstOrDefault(item => item.Token == payment.CardToken && item.IsActive)
            ?? throw new BankOperationException("Карта не найдена или отключена.");

        var reserved = db.Payments
            .Where(item => item.Id != payment.Id && item.CardToken == payment.CardToken &&
                (item.Status == "Authorized" || item.Status == "PartiallyCaptured"))
            .Select(item => item.Amount - item.CapturedAmount)
            .Sum();
        if (card.Account!.Balance < payment.Amount + reserved)
        {
            throw new BankOperationException("Недостаточно средств для авторизации платежа.");
        }

        payment.Status = "Authorized";
        payment.AuthorizedAtUtc = DateTimeOffset.UtcNow;
        payment.PaidAtUtc = payment.AuthorizedAtUtc;
        db.SaveChanges();
        return payment;
    }

    public BankPayment? CapturePayment(string paymentId, decimal amount)
    {
        using var db = _factory.CreateDbContext();
        var payment = db.Payments.FirstOrDefault(item => item.Id == paymentId);
        if (payment is null)
        {
            return null;
        }

        if (payment.Status is not ("Authorized" or "PartiallyCaptured"))
        {
            throw new BankOperationException("Платёж не авторизован или уже завершён.");
        }

        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        var remaining = payment.Amount - payment.CapturedAmount;
        if (amount <= 0m || amount > remaining)
        {
            throw new BankOperationException("Сумма захвата должна быть больше нуля и не превышать остаток платежа.");
        }

        if (string.IsNullOrWhiteSpace(payment.CardToken))
        {
            throw new BankOperationException("У платежа нет карты.");
        }

        var card = db.Cards
            .Include(item => item.Account)
            .FirstOrDefault(item => item.Token == payment.CardToken && item.IsActive)
            ?? throw new BankOperationException("Карта не найдена.");

        var operation = Apply(
            card.Account!,
            "Payment",
            "Debit",
            amount,
            "Оплата заказа TaxiPark",
            $"payment:{payment.Id}:capture:{payment.CapturedAmount:0.00}",
            card.Token);
        db.Transactions.Add(operation);

        payment.CapturedAmount = Math.Round(payment.CapturedAmount + amount, 2, MidpointRounding.AwayFromZero);
        payment.Status = payment.CapturedAmount >= payment.Amount ? "Captured" : "PartiallyCaptured";
        payment.CapturedAtUtc ??= DateTimeOffset.UtcNow;
        db.SaveChanges();
        return payment;
    }

    public BankPayment? VoidPayment(string paymentId)
    {
        using var db = _factory.CreateDbContext();
        var payment = db.Payments.FirstOrDefault(item => item.Id == paymentId);
        if (payment is null || payment.Status is "Voided" or "Captured")
        {
            return payment;
        }

        if (payment.Status == "Paid")
        {
            return payment;
        }

        payment.Status = payment.CapturedAmount > 0m ? "Captured" : "Voided";
        payment.VoidedAtUtc = DateTimeOffset.UtcNow;
        db.SaveChanges();
        return payment;
    }

    public BankTransaction AddCharge(string token, decimal amount, string reference)
    {
        using var db = _factory.CreateDbContext();
        var card = db.Cards
            .Include(item => item.Account)
            .FirstOrDefault(item => item.Token == token && item.IsActive)
            ?? throw new BankOperationException("Карта не найдена.");

        var operation = Apply(
            card.Account,
            "Charge",
            "Debit",
            amount,
            "Списание по карте",
            reference,
            card.Token);
        db.Transactions.Add(operation);
        db.SaveChanges();
        return operation;
    }

    public BankTransaction AddRefund(string token, decimal amount, string reference)
    {
        using var db = _factory.CreateDbContext();
        var card = db.Cards
            .Include(item => item.Account)
            .FirstOrDefault(item => item.Token == token && item.IsActive)
            ?? throw new BankOperationException("Карта не найдена.");

        var operation = Apply(
            card.Account,
            "Refund",
            "Credit",
            amount,
            "Возврат",
            reference,
            card.Token);
        db.Transactions.Add(operation);
        db.SaveChanges();
        return operation;
    }

    public BankPayout AddPayout(Guid driverId, string? driverEmail, decimal amount, string method, string destination, string? reference = null)
    {
        using var db = _factory.CreateDbContext();
        var user = string.IsNullOrWhiteSpace(driverEmail)
            ? null
            : db.BankUsers
                .AsNoTracking()
                .Include(item => item.Account)
                .FirstOrDefault(item => item.Email == driverEmail);
        if (user?.Account is null)
        {
            throw new BankOperationException("У водителя не найден банковский счёт.");
        }

        using var transaction = db.Database.BeginTransaction();
        var account = db.BankAccounts.First(item => item.Id == user.Account.Id);
        var operation = Apply(
            account,
            "Payout",
            "Credit",
            amount,
            $"Выплата TaxiPark: {method}",
            string.IsNullOrWhiteSpace(reference) ? $"payout:{Guid.NewGuid():N}" : reference);

        var payout = new BankPayout
        {
            Id = Guid.NewGuid().ToString("N"),
            DriverId = driverId,
            DriverEmail = driverEmail,
            BankAccountId = account.Id,
            Amount = amount,
            Method = method,
            Destination = destination,
            Status = "Paid",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        db.Transactions.Add(operation);
        db.Payouts.Add(payout);
        db.SaveChanges();
        transaction.Commit();
        return payout;
    }

    public BankTransaction Deposit(Guid accountId, decimal amount, string? description)
    {
        using var db = _factory.CreateDbContext();
        var account = db.BankAccounts.FirstOrDefault(item => item.Id == accountId)
            ?? throw new BankOperationException("Счёт не найден.");
        var operation = Apply(
            account,
            "Deposit",
            "Credit",
            amount,
            string.IsNullOrWhiteSpace(description) ? "Тестовое пополнение" : description,
            $"deposit:{Guid.NewGuid():N}");
        db.Transactions.Add(operation);
        db.SaveChanges();
        return operation;
    }

    public BankTransaction Withdraw(Guid accountId, decimal amount, string? description)
    {
        using var db = _factory.CreateDbContext();
        var account = db.BankAccounts.FirstOrDefault(item => item.Id == accountId)
            ?? throw new BankOperationException("Счёт не найден.");
        var operation = Apply(
            account,
            "Withdrawal",
            "Debit",
            amount,
            string.IsNullOrWhiteSpace(description) ? "Тестовое списание" : description,
            $"withdraw:{Guid.NewGuid():N}");
        db.Transactions.Add(operation);
        db.SaveChanges();
        return operation;
    }

    public void Transfer(Guid sourceAccountId, Guid targetAccountId, decimal amount, string? description)
    {
        if (sourceAccountId == targetAccountId)
        {
            throw new BankOperationException("Нельзя перевести средства на тот же счёт.");
        }

        using var db = _factory.CreateDbContext();
        var source = db.BankAccounts.FirstOrDefault(item => item.Id == sourceAccountId)
            ?? throw new BankOperationException("Счёт списания не найден.");
        var target = db.BankAccounts.FirstOrDefault(item => item.Id == targetAccountId)
            ?? throw new BankOperationException("Счёт зачисления не найден.");

        using var transaction = db.Database.BeginTransaction();
        var reference = $"transfer:{Guid.NewGuid():N}";
        var text = string.IsNullOrWhiteSpace(description) ? "Перевод между клиентами банка" : description;

        var sourceOperation = Apply(source, "TransferOut", "Debit", amount, text, reference);
        sourceOperation.CounterpartyAccountId = target.Id;
        var targetOperation = Apply(target, "TransferIn", "Credit", amount, text, reference);
        targetOperation.CounterpartyAccountId = source.Id;

        db.Transactions.AddRange(sourceOperation, targetOperation);
        db.SaveChanges();
        transaction.Commit();
    }

    public BankTransaction? FindOperationByReference(string reference, string type)
    {
        using var db = _factory.CreateDbContext();
        return db.Transactions.AsNoTracking().FirstOrDefault(item => item.Reference == reference && item.Type == type);
    }

    private static BankTransaction Apply(
        BankAccount account,
        string type,
        string direction,
        decimal amount,
        string? description,
        string? reference,
        string? cardToken = null)
    {
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0m)
        {
            throw new BankOperationException("Сумма операции должна быть больше нуля.");
        }

        if (direction == "Debit" && account.Balance < amount)
        {
            throw new BankOperationException("Недостаточно средств на счёте.");
        }

        account.Balance += direction == "Credit" ? amount : -amount;
        return new BankTransaction
        {
            AccountId = account.Id,
            Account = account,
            Type = type,
            Direction = direction,
            Amount = amount,
            BalanceAfter = account.Balance,
            Description = description,
            Reference = reference,
            CardToken = cardToken,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }
}
