namespace TaxiPark.Core.Domain;

public sealed class DriverOffer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid DriverId { get; set; }
    public int OfferRound { get; set; }
    public decimal OfferedPrice { get; set; }
    public double? DistanceToPickupMeters { get; set; }
    public OfferStatus Status { get; set; } = OfferStatus.Pending;
    public DateTimeOffset OfferedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RespondedAtUtc { get; set; }

    public Order Order { get; set; } = null!;
    public Driver Driver { get; set; } = null!;
}
