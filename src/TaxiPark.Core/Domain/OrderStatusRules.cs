namespace TaxiPark.Core.Domain;

public static class OrderStatusRules
{
    public static readonly OrderStatus[] Active =
    [
        OrderStatus.Accepted,
        OrderStatus.DriverEnRoute,
        OrderStatus.Arrived,
        OrderStatus.InProgress
    ];

    public static readonly OrderStatus[] CustomerActive =
    [
        OrderStatus.AwaitingPayment,
        OrderStatus.Searching,
        OrderStatus.Accepted,
        OrderStatus.DriverEnRoute,
        OrderStatus.Arrived,
        OrderStatus.InProgress
    ];

    public static readonly OrderStatus[] Searching =
    [
        OrderStatus.Searching
    ];

    public static bool IsActive(OrderStatus status) => Active.Contains(status);

    public static bool IsCustomerActive(OrderStatus status) => CustomerActive.Contains(status);
}
