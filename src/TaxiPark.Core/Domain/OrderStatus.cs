namespace TaxiPark.Core.Domain;

public enum OrderStatus
{
    AwaitingPayment = 0,
    Searching = 1,
    Accepted = 2,
    DriverEnRoute = 3,
    Arrived = 4,
    InProgress = 5,
    Completed = 6,
    Cancelled = 7
}
