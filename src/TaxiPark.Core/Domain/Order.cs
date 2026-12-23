namespace TaxiPark.Core.Domain;

public sealed class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? CustomerUserId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;

    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public string PickupAddress { get; set; } = string.Empty;

    public double DropoffLatitude { get; set; }
    public double DropoffLongitude { get; set; }
    public string DropoffAddress { get; set; } = string.Empty;

    public Guid TariffId { get; set; }
    public decimal TariffBaseFee { get; set; }
    public decimal TariffPerKmRate { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.AwaitingPayment;

    public int EstimatedDistanceMeters { get; set; }
    public string? RouteGeometryJson { get; set; }
    public string? RouteSource { get; set; }
    public decimal BasePrice { get; set; }
    public decimal BoostAmount { get; set; }
    public decimal TotalPrice { get; set; }
    public int? FinalDistanceMeters { get; set; }
    public decimal? FinalPrice { get; set; }

    public string? Comment { get; set; }

    public Guid? AssignedDriverId { get; set; }
    public Guid? AssignedCarId { get; set; }
    public DateTimeOffset? AcceptedAtUtc { get; set; }
    public double? AcceptedLatitude { get; set; }
    public double? AcceptedLongitude { get; set; }

    public DateTimeOffset? DriverEnRouteAtUtc { get; set; }
    public DateTimeOffset? ArrivedAtUtc { get; set; }

    public DateTimeOffset? WaitStartedAtUtc { get; set; }
    public DateTimeOffset? WaitFreeUntilUtc { get; set; }
    public DateTimeOffset? WaitPaidUntilUtc { get; set; }
    public int WaitFreeMinutes { get; set; }
    public int WaitPaidMinutes { get; set; }
    public decimal WaitInitialPercent { get; set; }
    public decimal WaitStepPercent { get; set; }
    public decimal WaitMaxPercent { get; set; }
    public decimal? WaitFeeAmount { get; set; }
    public int? WaitFeeMinutes { get; set; }

    public DateTimeOffset? PaymentDeadlineAtUtc { get; set; }
    public DateTimeOffset? SearchStartedAtUtc { get; set; }
    public DateTimeOffset? SearchDeadlineAtUtc { get; set; }
    public DateTimeOffset? WaitForDriverUntilUtc { get; set; }
    public DateTimeOffset? LastOfferResolvedAtUtc { get; set; }
    public int OfferRound { get; set; }

    public int AutoCancelMinutes { get; set; }
    public int BoostStep { get; set; }
    public decimal BoostMaxPercent { get; set; }
    public decimal CancelDistanceThresholdPercent { get; set; }
    public decimal CancelFeePercent { get; set; }
    public decimal DriverSharePercent { get; set; } = 90m;
    public decimal AcquiringFeePercent { get; set; }

    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public int EstimatedDurationMinutes { get; set; }
    public int? CustomerRating { get; set; }
    public DateTimeOffset? RatedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public Tariff Tariff { get; set; } = null!;
    public Driver? AssignedDriver { get; set; }
    public Car? AssignedCar { get; set; }
    public Trip? Trip { get; set; }
    public ICollection<OrderStatusHistory> StatusHistory { get; set; } = new List<OrderStatusHistory>();
    public ICollection<DriverOffer> Offers { get; set; } = new List<DriverOffer>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<Charge> Charges { get; set; } = new List<Charge>();
    public ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
    public ICollection<Receipt> Receipts { get; set; } = new List<Receipt>();
}
