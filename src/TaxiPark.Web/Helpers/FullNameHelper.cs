using System.Globalization;
using System.Text.RegularExpressions;

namespace TaxiPark.Web.Helpers;

public static class FullNameHelper
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var collapsed = Regex.Replace(value.Trim(), @"\s+", " ");
        var words = collapsed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = NormalizeWord(words[i]);
        }

        return string.Join(' ', words);
    }

    private static string NormalizeWord(string word)
    {
        var parts = word.Split('-');
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 0)
            {
                continue;
            }

            var lower = part.ToLower(Russian);
            parts[i] = char.ToUpper(lower[0], Russian) + lower[1..];
        }

        return string.Join('-', parts);
    }
}
