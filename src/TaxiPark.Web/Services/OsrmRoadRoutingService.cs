using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Services;

/// <summary>
/// Road routes from an OSRM-compatible HTTP API. If OSRM is unavailable or
/// returns no route, the service degrades to Haversine and marks the result as
/// a fallback so callers can show a warning instead of silently pretending
/// that the route follows roads.
/// </summary>
public sealed class OsrmRoadRoutingService : IRoadRoutingService
{
    private static readonly TimeSpan RouteCacheDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FallbackCacheDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TableCacheDuration = TimeSpan.FromSeconds(5);

    private readonly HttpClient _httpClient;
    private readonly IDistanceCalculator _distanceCalculator;
    private readonly IMemoryCache _cache;
    private readonly ILogger<OsrmRoadRoutingService> _logger;

    public OsrmRoadRoutingService(
        HttpClient httpClient,
        IDistanceCalculator distanceCalculator,
        IMemoryCache cache,
        ILogger<OsrmRoadRoutingService> logger)
    {
        _httpClient = httpClient;
        _distanceCalculator = distanceCalculator;
        _cache = cache;
        _logger = logger;
    }

    public async Task<RoadRouteResult> GetRouteAsync(
        GeoPoint from,
        GeoPoint to,
        CancellationToken cancellationToken = default)
    {
        var key = $"osrm:route:{PointKey(from)}|{PointKey(to)}";
        if (_cache.TryGetValue<RoadRouteResult>(key, out var cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var coordinates = $"{Format(from.Longitude)},{Format(from.Latitude)};{Format(to.Longitude)},{Format(to.Latitude)}";
            using var response = await _httpClient.GetAsync(
                $"route/v1/driving/{coordinates}?overview=full&geometries=geojson&steps=false",
                cancellationToken);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;

            if (root.TryGetProperty("code", out var code) &&
                !string.Equals(code.GetString(), "Ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"OSRM returned code {code.GetString()}.");
            }

            if (!root.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0)
            {
                throw new InvalidOperationException("OSRM returned no routes.");
            }

            var route = routes[0];
            var distance = route.GetProperty("distance").GetDouble();
            var duration = route.GetProperty("duration").GetDouble();
            var points = ParseGeometry(route);
            var result = new RoadRouteResult(distance, duration, points, IsFallback: false);
            _cache.Set(key, result, RouteCacheDuration);
            return result;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            _logger.LogWarning(exception, "OSRM route failed; using Haversine fallback for {From} -> {To}", from, to);
            return CacheFallbackRoute(key, from, to);
        }
    }

    public async Task<IReadOnlyList<RoadRouteTableEntry>> GetTableAsync(
        GeoPoint origin,
        IReadOnlyList<GeoPoint> destinations,
        CancellationToken cancellationToken = default)
    {
        if (destinations.Count == 0)
        {
            return Array.Empty<RoadRouteTableEntry>();
        }

        var key = $"osrm:table:{PointKey(origin)}|{string.Join('|', destinations.Select(PointKey))}";
        if (_cache.TryGetValue<IReadOnlyList<RoadRouteTableEntry>>(key, out var cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var allPoints = new List<GeoPoint> { origin };
            allPoints.AddRange(destinations);
            var coordinates = string.Join(';', allPoints.Select(point => $"{Format(point.Longitude)},{Format(point.Latitude)}"));
            using var response = await _httpClient.GetAsync(
                $"table/v1/driving/{coordinates}?annotations=distance,duration",
                cancellationToken);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;
            if (root.TryGetProperty("code", out var code) &&
                !string.Equals(code.GetString(), "Ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"OSRM table returned code {code.GetString()}.");
            }

            var distances = root.GetProperty("distances")[0];
            var durations = root.TryGetProperty("durations", out var durationMatrix) ? durationMatrix[0] : default;
            var result = new List<RoadRouteTableEntry>(destinations.Count);
            for (var index = 0; index < destinations.Count; index++)
            {
                var value = distances[index + 1];
                if (value.ValueKind == JsonValueKind.Null)
                {
                    result.Add(FallbackTableEntry(origin, destinations[index]));
                    continue;
                }

                double? duration = null;
                if (durations.ValueKind != JsonValueKind.Undefined &&
                    durations[index + 1].ValueKind != JsonValueKind.Null)
                {
                    duration = durations[index + 1].GetDouble();
                }

                result.Add(new RoadRouteTableEntry(value.GetDouble(), duration, IsFallback: false));
            }

            _cache.Set(key, (IReadOnlyList<RoadRouteTableEntry>)result, TableCacheDuration);
            return result;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            _logger.LogWarning(exception, "OSRM table failed; using Haversine fallback for {Count} destinations", destinations.Count);
            var result = destinations.Select(destination => FallbackTableEntry(origin, destination)).ToList();
            _cache.Set(key, (IReadOnlyList<RoadRouteTableEntry>)result, FallbackCacheDuration);
            return result;
        }
    }

    private RoadRouteResult CacheFallbackRoute(string key, GeoPoint from, GeoPoint to)
    {
        var distance = _distanceCalculator.Calculate(from, to, DistanceMethod.Haversine);
        var result = new RoadRouteResult(
            distance,
            DurationSeconds: null,
            Points: new[] { from, to },
            IsFallback: true);
        _cache.Set(key, result, FallbackCacheDuration);
        return result;
    }

    private RoadRouteTableEntry FallbackTableEntry(GeoPoint origin, GeoPoint destination)
        => new(_distanceCalculator.Calculate(origin, destination, DistanceMethod.Haversine), null, IsFallback: true);

    private static IReadOnlyList<GeoPoint> ParseGeometry(JsonElement route)
    {
        if (!route.TryGetProperty("geometry", out var geometry) ||
            !geometry.TryGetProperty("coordinates", out var coordinates))
        {
            return Array.Empty<GeoPoint>();
        }

        var points = new List<GeoPoint>();
        foreach (var coordinate in coordinates.EnumerateArray())
        {
            if (coordinate.GetArrayLength() < 2)
            {
                continue;
            }

            var longitude = coordinate[0].GetDouble();
            var latitude = coordinate[1].GetDouble();
            points.Add(new GeoPoint(latitude, longitude));
        }

        return points;
    }

    private static string PointKey(GeoPoint point)
        => string.Create(CultureInfo.InvariantCulture, $"{point.Latitude:0.00000},{point.Longitude:0.00000}");

    private static string Format(double value)
        => value.ToString("0.######", CultureInfo.InvariantCulture);
}
