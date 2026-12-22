using System.Text.RegularExpressions;

namespace TaxiPark.Web.Helpers;

public static class AddressExtensions
{
    private static readonly Regex StreetPattern = new(
        @"улица|проспект|переулок|бульвар|шоссе|набережная|площадь|проезд|аллея|микрорайон",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HousePattern = new(
        @"^\d{1,4}[А-Яа-яA-Za-z]?(?:[/\-]\d+[А-Яа-яA-Za-z]?)?$",
        RegexOptions.CultureInvariant);

    public static string ToShortAddress(this string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return string.Empty;
        }

        var source = address.Trim();
        var parts = source
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var city = parts.FirstOrDefault(part => string.Equals(part, "Вольск", StringComparison.OrdinalIgnoreCase));
        var street = parts.FirstOrDefault(part => StreetPattern.IsMatch(part));
        var house = parts.FirstOrDefault(part => HousePattern.IsMatch(part));

        if (city is not null && street is not null)
        {
            return house is null
                ? $"{city}, {street}"
                : $"{city}, {street}, {house}";
        }

        // Already short (or a legacy free-form address such as «Центр Вольска»).
        return source;
    }
}
