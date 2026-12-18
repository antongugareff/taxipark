using System.ComponentModel.DataAnnotations;

namespace TaxiPark.Web.Models;

public sealed class PositionRequest
{
    [Range(-90d, 90d)]
    public double Latitude { get; set; }

    [Range(-180d, 180d)]
    public double Longitude { get; set; }

    public float? AccuracyMeters { get; set; }
    public float? SpeedKmh { get; set; }
    public float? HeadingDegrees { get; set; }
    public DateTimeOffset? RecordedAtUtc { get; set; }
}
