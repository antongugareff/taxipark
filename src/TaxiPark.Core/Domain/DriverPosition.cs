namespace TaxiPark.Core.Domain;

public sealed class DriverPosition
{
    public long Id { get; set; }
    public Guid DriverId { get; set; }
    public Guid? TripId { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public float? AccuracyMeters { get; set; }
    public float? SpeedKmh { get; set; }
    public float? HeadingDegrees { get; set; }

    public DateTimeOffset RecordedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DriverPositionSource Source { get; set; } = DriverPositionSource.Browser;
    public DateTimeOffset ReceivedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public Driver Driver { get; set; } = null!;
    public Trip? Trip { get; set; }
}
