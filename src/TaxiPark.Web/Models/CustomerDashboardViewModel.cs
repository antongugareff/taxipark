using TaxiPark.Web.Services;

namespace TaxiPark.Web.Models;

public sealed class CustomerDashboardViewModel
{
    public CustomerOrderCardViewModel? ActiveOrder { get; set; }
    public CustomerOrderCardViewModel? LastOrder { get; set; }
    public DriverOnMapInfo? ActiveDriverPosition { get; set; }
    public string? CardMask { get; set; }
    public bool HasOnlineDrivers { get; set; }
}
