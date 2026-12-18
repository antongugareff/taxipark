using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class DriverDashboardViewModel
{
    public Driver? Driver { get; set; }
    public Order? Order { get; set; }
}
