using TaxiPark.Core.Domain;

namespace TaxiPark.Core.Abstractions;

/// <summary>
/// Road routing for the taxi service. The implementation may use an external
/// OSRM-compatible engine and falls back to straight-line geometry when it is
/// unavailable. A fallback result is explicitly marked by <see cref="IsFallback"/>.
/// </summary>
public interface IRoadRoutingService
{
    Task<RoadRouteResult> GetRouteAsync(GeoPoint from, GeoPoint to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoadRouteTableEntry>> GetTableAsync(
        GeoPoint origin,
        IReadOnlyList<GeoPoint> destinations,
        CancellationToken cancellationToken = default);
}

public sealed record RoadRouteResult(
    double DistanceMeters,
    double? DurationSeconds,
    IReadOnlyList<GeoPoint> Points,
    bool IsFallback);

public sealed record RoadRouteTableEntry(
    double DistanceMeters,
    double? DurationSeconds,
    bool IsFallback);
