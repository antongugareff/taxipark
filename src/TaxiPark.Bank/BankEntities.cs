using System.Security.Cryptography;
using System.Text;

namespace TaxiPark.Bank;

public sealed class BankUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public BankAccount? Account { get; set; }
}

public sealed class BankAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BankUserId { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Currency { get; set; } = "RUB";
    public decimal Balance { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public BankUser BankUser { get; set; } = null!;
    public ICollection<BankCard> Cards { get; set; } = new List<BankCard>();
    public ICollection<BankTransaction> Transactions { get; set; } = new List<BankTransaction>();
}

public sealed class BankCard
{
    public string Token { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
    public string CardNumberHash { get; set; } = string.Empty;
    public string Mask { get; set; } = string.Empty;
    public string Last4 { get; set; } = string.Empty;
    public string HolderName { get; set; } = string.Empty;
    public string Expiry { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public BankAccount Account { get; set; } = null!;
}

public sealed class BankPayment
{
    public string Id { get; set; } = string.Empty;
    public Guid OrderId { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Pending";
    public decimal CapturedAmount { get; set; }
    public string? ReturnUrl { get; set; }
    public string? WebhookUrl { get; set; }
    public string? CardToken { get; set; }
    public string? CardMask { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? AuthorizedAtUtc { get; set; }
    public DateTimeOffset? CapturedAtUtc { get; set; }
    public DateTimeOffset? VoidedAtUtc { get; set; }
    public DateTimeOffset? PaidAtUtc { get; set; }
}

public sealed class BankTransaction
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public Guid AccountId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Direction { get; set; } = "Debit";
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string? Description { get; set; }
    public string? Reference { get; set; }
    public string? CardToken { get; set; }
    public Guid? CounterpartyAccountId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public BankAccount Account { get; set; } = null!;
}

public sealed class BankPayout
{
    public string Id { get; set; } = string.Empty;
    public Guid DriverId { get; set; }
    public string? DriverEmail { get; set; }
    public Guid? BankAccountId { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class BankOperationException : Exception
{
    public BankOperationException(string message)
        : base(message)
    {
    }
}

public static class BankCardHelper
{
    public static string NormalizeCardNumber(string number)
        => new(number.Where(char.IsDigit).ToArray());

    public static string HashCardNumber(string number)
    {
        var normalized = NormalizeCardNumber(number);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes);
    }
}

public static class BankDisplay
{
    public static string OperationType(string type) => type switch
    {
        "Initial" => "Начальный остаток",
        "Deposit" => "Пополнение",
        "Withdrawal" => "Списание",
        "Payment" => "Оплата TaxiPark",
        "Charge" => "Списание по карте",
        "Refund" => "Возврат",
        "Payout" => "Выплата водителю",
        "TransferOut" => "Перевод другому клиенту",
        "TransferIn" => "Перевод от клиента",
        _ => type
    };
}
