namespace TaxiPark.Core.Domain;

public sealed class Car
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string PlateNumber { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string? Color { get; set; }
    public int? Year { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid? DriverId { get; set; }

    public Driver? Driver { get; set; }
    public ICollection<Trip> Trips { get; set; } = new List<Trip>();
}
