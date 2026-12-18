namespace TaxiPark.Core.Domain;

public static class OrderStatusRules
{
    public static readonly OrderStatus[] Active =
    [
        OrderStatus.Assigned,
        OrderStatus.DriverEnRoute,
        OrderStatus.Arrived,
        OrderStatus.InProgress
    ];

    public static bool IsActive(OrderStatus status) => Active.Contains(status);
}
