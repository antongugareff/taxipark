namespace TaxiPark.Core.Domain;

public sealed class Receipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid? PaymentId { get; set; }
    public Guid? RefundId { get; set; }
    public Guid? CustomerUserId { get; set; }
    public ReceiptKind Kind { get; set; } = ReceiptKind.Sale;
    public string Number { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? FiscalId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public Order Order { get; set; } = null!;
}
