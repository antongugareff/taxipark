namespace TaxiPark.Core.Domain;

public sealed class ProviderEvent
{
    public string Id { get; set; } = string.Empty;
    public string Provider { get; set; } = "SimulatedBank";
    public string EventType { get; set; } = string.Empty;
    public string? PaymentProviderId { get; set; }
    public string? PayloadJson { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public string? Error { get; set; }
}
