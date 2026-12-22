using System.Text.Json;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Helpers;

public sealed record RouteGeometryPoint(
    [property: System.Text.Json.Serialization.JsonPropertyName("latitude")] double Latitude,
    [property: System.Text.Json.Serialization.JsonPropertyName("longitude")] double Longitude);

public static class RouteGeometry
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string? Serialize(IReadOnlyList<GeoPoint>? points)
    {
        if (points is null || points.Count == 0)
        {
            return null;
        }

        return JsonSerializer.Serialize(points.Select(point => new RouteGeometryPoint(point.Latitude, point.Longitude)), Options);
    }

    public static IReadOnlyList<GeoPoint> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<GeoPoint>();
        }

        try
        {
            var points = JsonSerializer.Deserialize<List<RouteGeometryPoint>>(json, Options);
            return points is null
                ? Array.Empty<GeoPoint>()
                : points.Select(point => new GeoPoint(point.Latitude, point.Longitude)).ToList();
        }
        catch (JsonException)
        {
            return Array.Empty<GeoPoint>();
        }
    }
}
