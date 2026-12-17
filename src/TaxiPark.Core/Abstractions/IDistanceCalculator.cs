using TaxiPark.Core.Domain;

namespace TaxiPark.Core.Abstractions;

/// <summary>
/// Distance calculations used by the taxi-park module. All results are in meters.
/// </summary>
public interface IDistanceCalculator
{
    double Calculate(GeoPoint from, GeoPoint to, DistanceMethod method);

    IReadOnlyDictionary<DistanceMethod, double> CalculateAll(GeoPoint from, GeoPoint to);

    /// <summary>
    /// Distance along a sequence of GPS fixes. The first and last points are
    /// included; consecutive segments are measured with the Haversine formula.
    /// </summary>
    double CalculateTrack(IReadOnlyList<GeoPoint> points);
}
