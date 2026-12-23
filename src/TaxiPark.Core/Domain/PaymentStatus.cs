namespace TaxiPark.Core.Domain;

public enum PaymentStatus
{
    Pending = 0,
    Authorized = 1,
    Captured = 2,
    PartiallyCaptured = 3,
    Voided = 4,
    PartiallyRefunded = 5,
    Refunded = 6,
    Failed = 7
}
