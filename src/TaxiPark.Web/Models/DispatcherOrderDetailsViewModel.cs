using TaxiPark.Core.Domain;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Models;

public sealed class DispatcherOrderDetailsViewModel
{
    public Order Order { get; set; } = null!;
    public IReadOnlyList<NearestDriverInfo> Drivers { get; set; } = Array.Empty<NearestDriverInfo>();
}
