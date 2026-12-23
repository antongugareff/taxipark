namespace TaxiPark.Core.Domain;

public sealed class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid CustomerUserId { get; set; }
    public PaymentPurpose Purpose { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public decimal Amount { get; set; }
    public decimal AuthorizedAmount { get; set; }
    public decimal CapturedAmount { get; set; }
    public decimal RefundedAmount { get; set; }
    public string Provider { get; set; } = "SimulatedBank";
    public string? ProviderPaymentId { get; set; }
    public string? CardToken { get; set; }
    public string? CardMask { get; set; }
    public string? PayUrl { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? AuthorizedAtUtc { get; set; }
    public DateTimeOffset? CapturedAtUtc { get; set; }
    public DateTimeOffset? VoidedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }

    public Order Order { get; set; } = null!;
}
