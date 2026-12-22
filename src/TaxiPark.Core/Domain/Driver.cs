namespace TaxiPark.Core.Domain;

public sealed class Driver
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? CarId { get; set; }
    public string? LicenseNumber { get; set; }
    public bool IsOnline { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public Car? Car { get; set; }
    public ICollection<Car> Cars { get; set; } = new List<Car>();
    public ICollection<Trip> Trips { get; set; } = new List<Trip>();
    public ICollection<Order> AssignedOrders { get; set; } = new List<Order>();
    public ICollection<DriverPosition> Positions { get; set; } = new List<DriverPosition>();
}
