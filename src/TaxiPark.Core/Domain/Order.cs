namespace TaxiPark.Core.Domain;

public sealed class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? CustomerUserId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public Guid CreatedByUserId { get; set; }

    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public string? PickupAddress { get; set; }

    public double DropoffLatitude { get; set; }
    public double DropoffLongitude { get; set; }
    public string? DropoffAddress { get; set; }

    public Guid TariffId { get; set; }
    public decimal TariffBaseFee { get; set; }
    public decimal TariffPerKmRate { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.New;

    public int EstimatedDistanceMeters { get; set; }
    public decimal EstimatedPrice { get; set; }
    public int? FinalDistanceMeters { get; set; }
    public decimal? FinalPrice { get; set; }

    public Guid? AssignedDriverId { get; set; }
    public DateTimeOffset? AssignedAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public Tariff Tariff { get; set; } = null!;
    public Driver? AssignedDriver { get; set; }
    public Trip? Trip { get; set; }
    public ICollection<OrderStatusHistory> StatusHistory { get; set; } = new List<OrderStatusHistory>();
}
