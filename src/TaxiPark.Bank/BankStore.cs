using System.Text.Json;

namespace TaxiPark.Bank;

public sealed class BankStore
{
    private readonly object _lock = new();
    private readonly string _path;
    private BankState _state;

    public BankStore(IConfiguration configuration, IWebHostEnvironment environment)
    {
        _path = configuration["Bank:DataFile"] ?? Path.Combine(environment.ContentRootPath, "bank-state.json");
        _state = Load();
    }

    public BankPayment? FindPayment(string id)
    {
        lock (_lock)
        {
            return _state.Payments.FirstOrDefault(item => item.Id == id);
        }
    }

    public BankPayout? FindPayout(string id)
    {
        lock (_lock)
        {
            return _state.Payouts.FirstOrDefault(item => item.Id == id);
        }
    }

    public bool HasCard(string token)
    {
        lock (_lock)
        {
            return _state.Cards.Any(item => item.Token == token);
        }
    }

    public void AddPayment(BankPayment payment)
    {
        lock (_lock)
        {
            _state.Payments.Add(payment);
            SaveUnsafe();
        }
    }

    public BankCard EnsureCard(string cardNumber)
    {
        lock (_lock)
        {
            var mask = "**** **** **** " + cardNumber[^4..];
            var card = new BankCard
            {
                Token = Guid.NewGuid().ToString("N"),
                Mask = mask,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            _state.Cards.Add(card);
            SaveUnsafe();
            return card;
        }
    }

    public BankTransaction AddCharge(string token, decimal amount, string reference)
    {
        lock (_lock)
        {
            var transaction = new BankTransaction
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = "Charge",
                Amount = amount,
                Reference = reference,
                CardToken = token,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            _state.Transactions.Add(transaction);
            SaveUnsafe();
            return transaction;
        }
    }

    public BankTransaction AddRefund(string token, decimal amount, string reference)
    {
        lock (_lock)
        {
            var transaction = new BankTransaction
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = "Refund",
                Amount = amount,
                Reference = reference,
                CardToken = token,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            _state.Transactions.Add(transaction);
            SaveUnsafe();
            return transaction;
        }
    }

    public BankPayout AddPayout(Guid driverId, decimal amount, string method, string destination)
    {
        lock (_lock)
        {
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
            _state.Payouts.Add(payout);
            SaveUnsafe();
            return payout;
        }
    }

    public void Save()
    {
        lock (_lock)
        {
            SaveUnsafe();
        }
    }

    private BankState Load()
    {
        if (!File.Exists(_path))
        {
            return new BankState();
        }

        try
        {
            return JsonSerializer.Deserialize<BankState>(File.ReadAllText(_path)) ?? new BankState();
        }
        catch
        {
            return new BankState();
        }
    }

    private void SaveUnsafe()
    {
        var json = JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true });
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, _path, overwrite: true);
    }
}

public sealed class BankState
{
    public List<BankPayment> Payments { get; set; } = new();
    public List<BankCard> Cards { get; set; } = new();
    public List<BankTransaction> Transactions { get; set; } = new();
    public List<BankPayout> Payouts { get; set; } = new();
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
