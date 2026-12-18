namespace TaxiPark.Core.Domain;

public sealed class Trip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid DriverId { get; set; }
    public Guid CarId { get; set; }

    public DateTimeOffset StartedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; set; }

    public double StartLatitude { get; set; }
    public double StartLongitude { get; set; }
    public double? EndLatitude { get; set; }
    public double? EndLongitude { get; set; }

    public int? DistanceMeters { get; set; }

    public Order Order { get; set; } = null!;
    public Driver Driver { get; set; } = null!;
    public Car Car { get; set; } = null!;
    public ICollection<DriverPosition> Positions { get; set; } = new List<DriverPosition>();
}
