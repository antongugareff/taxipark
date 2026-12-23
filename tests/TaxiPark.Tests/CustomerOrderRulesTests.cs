using TaxiPark.Core.Domain;
using TaxiPark.Web.Services;

namespace TaxiPark.Tests;

public sealed class CustomerOrderRulesTests
{
    [Fact]
    public void Offer_timeout_defaults_to_sixty_seconds()
    {
        Assert.Equal("60", SettingsDefaults.Values[SettingsKeys.OfferSeconds].Value);
    }

    [Fact]
    public void Search_cancellation_by_customer_is_repeatable()
    {
        var customerId = Guid.NewGuid();
        var order = CancelledOrder(customerId, customerId, "Отменено клиентом во время поиска");

        Assert.True(CustomerOrderPresentationService.IsRepeatable(order));
    }

    [Fact]
    public void Driver_cancellation_is_not_repeatable()
    {
        var order = CancelledOrder(Guid.NewGuid(), Guid.NewGuid(), "Отменено водителем после прибытия");

        Assert.False(CustomerOrderPresentationService.IsRepeatable(order));
    }

    [Fact]
    public void System_cancellation_without_customer_is_not_repeatable()
    {
        var order = CancelledOrder(Guid.NewGuid(), null, "Заказ отменён: водитель не найден");

        Assert.False(CustomerOrderPresentationService.IsRepeatable(order));
    }

    [Fact]
    public void Customer_cancellation_after_driver_accepted_is_not_repeatable()
    {
        var customerId = Guid.NewGuid();
        var order = CancelledOrder(customerId, customerId, "Отменено клиентом во время ожидания водителя");

        Assert.False(CustomerOrderPresentationService.IsRepeatable(order));
    }

    [Fact]
    public void Active_order_is_not_repeatable()
    {
        var order = CancelledOrder(Guid.NewGuid(), Guid.NewGuid(), "Отменено клиентом во время поиска");
        order.Status = OrderStatus.Searching;

        Assert.False(CustomerOrderPresentationService.IsRepeatable(order));
    }

    private static Order CancelledOrder(Guid customerId, Guid? cancelledBy, string reason) => new()
    {
        CustomerUserId = customerId,
        CancelledByUserId = cancelledBy,
        CancellationReason = reason,
        Status = OrderStatus.Cancelled
    };
}
