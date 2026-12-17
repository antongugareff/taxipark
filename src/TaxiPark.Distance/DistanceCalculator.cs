using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;

namespace TaxiPark.Distance;

/// <summary>
/// Implementation of the distance-calculation module.
/// Haversine is the reference spherical distance; the other methods are
/// intentionally different approximations used for comparison in the project.
/// </summary>
public sealed class DistanceCalculator : IDistanceCalculator
{
    public const double EarthRadiusMeters = 6_371_000d;

    public double Calculate(GeoPoint from, GeoPoint to, DistanceMethod method)
        => method switch
        {
            DistanceMethod.Haversine => Haversine(from, to),
            DistanceMethod.Equirectangular => Equirectangular(from, to),
            DistanceMethod.Manhattan => Manhattan(from, to),
            DistanceMethod.Euclidean => Euclidean(from, to),
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown distance method.")
        };

    public IReadOnlyDictionary<DistanceMethod, double> CalculateAll(GeoPoint from, GeoPoint to)
        => new Dictionary<DistanceMethod, double>
        {
            [DistanceMethod.Haversine] = Haversine(from, to),
            [DistanceMethod.Equirectangular] = Equirectangular(from, to),
            [DistanceMethod.Manhattan] = Manhattan(from, to),
            [DistanceMethod.Euclidean] = Euclidean(from, to)
        };

    public double CalculateTrack(IReadOnlyList<GeoPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count < 2)
        {
            return 0d;
        }

        var total = 0d;
        for (var i = 1; i < points.Count; i++)
        {
            total += Haversine(points[i - 1], points[i]);
        }

        return total;
    }

    /// <summary>Great-circle distance on a sphere.</summary>
    public static double Haversine(GeoPoint from, GeoPoint to)
    {
        var lat1 = ToRadians(from.Latitude);
        var lat2 = ToRadians(to.Latitude);
        var deltaLat = lat2 - lat1;
        var deltaLon = ToRadians(to.Longitude - from.Longitude);

        var sinLat = Math.Sin(deltaLat / 2d);
        var sinLon = Math.Sin(deltaLon / 2d);

        var a = sinLat * sinLat + Math.Cos(lat1) * Math.Cos(lat2) * sinLon * sinLon;
        var c = 2d * Math.Asin(Math.Min(1d, Math.Sqrt(a)));

        return EarthRadiusMeters * c;
    }

    /// <summary>Equirectangular approximation around the mean latitude.</summary>
    public static double Equirectangular(GeoPoint from, GeoPoint to)
    {
        var lat1 = ToRadians(from.Latitude);
        var lat2 = ToRadians(to.Latitude);
        var deltaLat = lat2 - lat1;
        var deltaLon = ToRadians(to.Longitude - from.Longitude);

        var x = deltaLon * Math.Cos((lat1 + lat2) / 2d);
        var y = deltaLat;

        return EarthRadiusMeters * Math.Sqrt(x * x + y * y);
    }

    /// <summary>Manhattan distance in a locally projected plane.</summary>
    public static double Manhattan(GeoPoint from, GeoPoint to)
    {
        var meanLat = ToRadians((from.Latitude + to.Latitude) / 2d);
        var x = ToRadians(to.Longitude - from.Longitude) * Math.Cos(meanLat) * EarthRadiusMeters;
        var y = ToRadians(to.Latitude - from.Latitude) * EarthRadiusMeters;

        return Math.Abs(x) + Math.Abs(y);
    }

    /// <summary>
    /// Euclidean chord between two points on the sphere (a straight line through
    /// the sphere, not along the surface). Useful as a contrasting approximation.
    /// </summary>
    public static double Euclidean(GeoPoint from, GeoPoint to)
    {
        var p1 = ToCartesian(from);
        var p2 = ToCartesian(to);

        var dx = p1.X - p2.X;
        var dy = p1.Y - p2.Y;
        var dz = p1.Z - p2.Z;

        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static (double X, double Y, double Z) ToCartesian(GeoPoint point)
    {
        var lat = ToRadians(point.Latitude);
        var lon = ToRadians(point.Longitude);
        var cosLat = Math.Cos(lat);

        return (
            EarthRadiusMeters * cosLat * Math.Cos(lon),
            EarthRadiusMeters * cosLat * Math.Sin(lon),
            EarthRadiusMeters * Math.Sin(lat));
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180d;
}
