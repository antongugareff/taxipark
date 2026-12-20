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

    public bool HasCard(string token)
    {
        using var db = _factory.CreateDbContext();
        return db.Cards.Any(item => item.Token == token);
    }

    public void AddPayment(BankPayment payment)
    {
        using var db = _factory.CreateDbContext();
        db.Payments.Add(payment);
        db.SaveChanges();
    }

    public BankPayment? PayPayment(string paymentId, string cardNumber)
    {
        using var db = _factory.CreateDbContext();
        var payment = db.Payments.FirstOrDefault(item => item.Id == paymentId);
        if (payment is null)
        {
            return null;
        }

        var card = new BankCard
        {
            Token = Guid.NewGuid().ToString("N"),
            Mask = "**** **** **** " + cardNumber[^4..],
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Cards.Add(card);
        payment.Status = "Paid";
        payment.CardToken = card.Token;
        payment.CardMask = card.Mask;
        payment.PaidAtUtc = DateTimeOffset.UtcNow;
        db.SaveChanges();
        return payment;
    }

    public BankTransaction AddCharge(string token, decimal amount, string reference)
    {
        using var db = _factory.CreateDbContext();
        var transaction = new BankTransaction
        {
            Id = Guid.NewGuid().ToString("N"),
            Type = "Charge",
            Amount = amount,
            Reference = reference,
            CardToken = token,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Transactions.Add(transaction);
        db.SaveChanges();
        return transaction;
    }

    public BankTransaction AddRefund(string token, decimal amount, string reference)
    {
        using var db = _factory.CreateDbContext();
        var transaction = new BankTransaction
        {
            Id = Guid.NewGuid().ToString("N"),
            Type = "Refund",
            Amount = amount,
            Reference = reference,
            CardToken = token,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Transactions.Add(transaction);
        db.SaveChanges();
        return transaction;
    }

    public BankPayout AddPayout(Guid driverId, decimal amount, string method, string destination)
    {
        using var db = _factory.CreateDbContext();
        var payout = new BankPayout
        {
            Id = Guid.NewGuid().ToString("N"),
            DriverId = driverId,
            Amount = amount,
            Method = method,
            Destination = destination,
            Status = "Paid",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Payouts.Add(payout);
        db.SaveChanges();
        return payout;
    }
}

public sealed class BankPayment
{
    public string Id { get; set; } = string.Empty;
    public Guid OrderId { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Pending";
    public string? ReturnUrl { get; set; }
    public string? WebhookUrl { get; set; }
    public string? CardToken { get; set; }
    public string? CardMask { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? PaidAtUtc { get; set; }
}

public sealed class BankCard
{
    public string Token { get; set; } = string.Empty;
    public string Mask { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class BankTransaction
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public string? CardToken { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class BankPayout
{
    public string Id { get; set; } = string.Empty;
    public Guid DriverId { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}
