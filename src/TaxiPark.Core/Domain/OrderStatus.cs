namespace TaxiPark.Core.Domain;

public enum OrderStatus
{
    New = 0,
    Assigned = 1,
    DriverEnRoute = 2,
    Arrived = 3,
    InProgress = 4,
    Completed = 5,
    Cancelled = 6
}
