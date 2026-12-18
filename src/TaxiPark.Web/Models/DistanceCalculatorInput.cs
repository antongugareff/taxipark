using System.ComponentModel.DataAnnotations;

namespace TaxiPark.Web.Models;

public sealed class DistanceCalculatorInput
{
    [Range(-90d, 90d)]
    public double FromLatitude { get; set; } = 52.0456;

    [Range(-180d, 180d)]
    public double FromLongitude { get; set; } = 47.3794;

    [Range(-90d, 90d)]
    public double ToLatitude { get; set; } = 52.0500;

    [Range(-180d, 180d)]
    public double ToLongitude { get; set; } = 47.4000;
}
