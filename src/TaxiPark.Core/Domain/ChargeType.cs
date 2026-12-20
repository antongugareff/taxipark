namespace TaxiPark.Core.Domain;

public enum ChargeType
{
    CustomerWaitFee = 0,
    CustomerLateCancelFee = 1,
    CustomerServiceCharge = 2,
    DriverLateCancelFine = 3,
    DriverNoShowFine = 4,
    DriverAbortFine = 5
}
