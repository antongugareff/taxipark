using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class CustomerDashboardViewModel
{
    public Order? ActiveOrder { get; set; }
    public List<Order> Orders { get; set; } = new();
    public string? CardMask { get; set; }
    public bool HasOnlineDrivers { get; set; }
}
