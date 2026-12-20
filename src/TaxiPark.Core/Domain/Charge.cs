namespace TaxiPark.Core.Domain;

public sealed class Charge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid PayerUserId { get; set; }
    public Guid? DriverId { get; set; }
    public ChargeType Type { get; set; }
    public ChargePayer Payer { get; set; }
    public ChargeFundingSource FundingSource { get; set; }
    public decimal Amount { get; set; }
    public decimal DriverSharePercent { get; set; }
    public ChargeStatus Status { get; set; } = ChargeStatus.Frozen;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FreezeUntilUtc { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public string? Description { get; set; }

    public Order Order { get; set; } = null!;
    public Driver? Driver { get; set; }
    public Ticket? Ticket { get; set; }
}
