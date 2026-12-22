using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace TaxiPark.Web.Services;

public sealed class GeocodingService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly CityService _city;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;

    public GeocodingService(
        IHttpClientFactory httpClientFactory,
        CityService city,
        IMemoryCache cache,
        IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _city = city;
        _cache = cache;
        _configuration = configuration;
    }

    public async Task<IReadOnlyList<GeocodeSuggestion>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 3)
        {
            return Array.Empty<GeocodeSuggestion>();
        }

        var normalized = query.Trim();
        var cacheKey = $"geocode:{normalized.ToLowerInvariant()}";
        if (_cache.TryGetValue(cacheKey, out List<GeocodeSuggestion>? cached) && cached is not null)
        {
            return cached;
        }

        var url = $"search?format=jsonv2&addressdetails=1&limit=6&countrycodes=ru" +
            $"&viewbox={Viewbox}&bounded=1&accept-language=ru&q={Uri.EscapeDataString(normalized)}";
        var client = _httpClientFactory.CreateClient("Nominatim");
        using var response = await client.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Array.Empty<GeocodeSuggestion>();
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var suggestions = new List<GeocodeSuggestion>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (!TryReadCoordinates(item, out var latitude, out var longitude))
            {
                continue;
            }

            if (!await _city.IsInsideAsync(latitude, longitude))
            {
                continue;
            }

            var displayName = item.TryGetProperty("display_name", out var name)
                ? name.GetString() ?? string.Empty
                : string.Empty;
            if (string.IsNullOrWhiteSpace(displayName))
            {
                continue;
            }

            suggestions.Add(new GeocodeSuggestion(displayName, latitude, longitude));
        }

        _cache.Set(cacheKey, suggestions, TimeSpan.FromMinutes(5));
        return suggestions;
    }

    public async Task<string?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        var cacheKey = $"reverse:{latitude:F6}:{longitude:F6}";
        if (_cache.TryGetValue(cacheKey, out string? cached))
        {
            return cached;
        }

        var client = _httpClientFactory.CreateClient("Nominatim");
        var url = $"reverse?format=jsonv2&zoom=18&addressdetails=1&accept-language=ru" +
            $"&lat={latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
            $"&lon={longitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        using var response = await client.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!document.RootElement.TryGetProperty("display_name", out var name))
        {
            return null;
        }

        var address = name.GetString();
        if (!string.IsNullOrWhiteSpace(address))
        {
            _cache.Set(cacheKey, address, TimeSpan.FromMinutes(30));
        }

        return address;
    }

    private static bool TryReadCoordinates(JsonElement item, out double latitude, out double longitude)
    {
        latitude = 0;
        longitude = 0;
        if (!item.TryGetProperty("lat", out var latElement) || !item.TryGetProperty("lon", out var lonElement))
        {
            return false;
        }

        return double.TryParse(latElement.GetString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out latitude) &&
            double.TryParse(lonElement.GetString(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out longitude);
    }

    private string Viewbox => _configuration["Geocoding:Viewbox"] ?? "47.20,52.14,47.58,51.96";
}

public sealed record GeocodeSuggestion(string DisplayName, double Latitude, double Longitude);
