namespace TaxiPark.Web.Models;

public sealed record MapMarker(
    Guid DriverId,
    string FullName,
    string CarModel,
    string PlateNumber,
    double? Latitude,
    double? Longitude);
