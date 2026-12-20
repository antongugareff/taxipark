using System.Text.Json;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

/// <summary>
/// Point-in-polygon check for the Volsk service area. The boundary is stored as
/// GeoJSON in system settings and can be replaced from the admin panel.
/// </summary>
public sealed class CityService
{
    private readonly AppDbContext _db;
    private IReadOnlyList<CityPolygon>? _polygons;
    private string? _loadedJson;

    public CityService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<bool> IsInsideAsync(double latitude, double longitude)
    {
        var json = (await _db.SystemSettings.FindAsync(SettingsKeys.CityBoundaryGeoJson))?.Value;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        if (_polygons is null || _loadedJson != json)
        {
            _polygons = Parse(json);
            _loadedJson = json;
        }

        return _polygons.Any(polygon => Contains(polygon, latitude, longitude));
    }

    private static IReadOnlyList<CityPolygon> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var type = root.GetProperty("type").GetString();
        var polygons = new List<CityPolygon>();

        if (type == "Polygon")
        {
            AddPolygon(polygons, root.GetProperty("coordinates"));
        }
        else if (type == "MultiPolygon")
        {
            foreach (var polygon in root.GetProperty("coordinates").EnumerateArray())
            {
                AddPolygon(polygons, polygon);
            }
        }

        return polygons;
    }

    private static void AddPolygon(List<CityPolygon> polygons, JsonElement polygonElement)
    {
        var rings = new List<IReadOnlyList<(double Longitude, double Latitude)>>();
        foreach (var ringElement in polygonElement.EnumerateArray())
        {
            var ring = new List<(double Longitude, double Latitude)>();
            foreach (var point in ringElement.EnumerateArray())
            {
                if (point.GetArrayLength() >= 2)
                {
                    ring.Add((point[0].GetDouble(), point[1].GetDouble()));
                }
            }

            if (ring.Count >= 4)
            {
                rings.Add(ring);
            }
        }

        if (rings.Count > 0)
        {
            polygons.Add(new CityPolygon(rings[0], rings.Skip(1).ToList()));
        }
    }

    private static bool Contains(CityPolygon polygon, double latitude, double longitude)
    {
        if (!PointInRing(polygon.Exterior, longitude, latitude))
        {
            return false;
        }

        return polygon.Holes.All(hole => !PointInRing(hole, longitude, latitude));
    }

    private static bool PointInRing(IReadOnlyList<(double Longitude, double Latitude)> ring, double x, double y)
    {
        var inside = false;
        for (var i = 0; i < ring.Count; i++)
        {
            var current = ring[i];
            var previous = ring[(i + ring.Count - 1) % ring.Count];
            var intersects = ((current.Latitude > y) != (previous.Latitude > y)) &&
                (x < (previous.Longitude - current.Longitude) * (y - current.Latitude) /
                    (previous.Latitude - current.Latitude) + current.Longitude);

            if (intersects)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private sealed record CityPolygon(
        IReadOnlyList<(double Longitude, double Latitude)> Exterior,
        IReadOnlyList<IReadOnlyList<(double Longitude, double Latitude)>> Holes);
}
