namespace TaxiPark.Core.Domain;

public enum PaymentStatus
{
    Pending = 0,
    Held = 1,
    Settled = 2,
    PartiallyRefunded = 3,
    Refunded = 4,
    Failed = 5
}
