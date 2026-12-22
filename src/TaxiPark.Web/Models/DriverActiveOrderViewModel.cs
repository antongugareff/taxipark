using TaxiPark.Core.Domain;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Models;

public sealed class DriverActiveOrderViewModel
{
    public required Order Order { get; init; }
    public required Driver Driver { get; init; }
    public DriverOnMapInfo? Position { get; init; }
    public bool RouteIsFallback { get; init; }
    public IReadOnlyList<GeoPoint> PickupDropoffRoute { get; init; } = Array.Empty<GeoPoint>();
}
