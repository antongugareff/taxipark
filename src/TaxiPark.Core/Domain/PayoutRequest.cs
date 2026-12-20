namespace TaxiPark.Core.Domain;

public sealed class PayoutRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public decimal Amount { get; set; }
    public PayoutMethod Method { get; set; }
    public string Destination { get; set; } = string.Empty;
    public PayoutStatus Status { get; set; } = PayoutStatus.Pending;
    public string? ProviderPayoutId { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAtUtc { get; set; }

    public Driver Driver { get; set; } = null!;
}
