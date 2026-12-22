using System.Text.RegularExpressions;

namespace TaxiPark.Core.Domain;

public static class RussianPlate
{
    public static readonly IReadOnlyList<char> AllowedLetters =
        ['А', 'В', 'Е', 'К', 'М', 'Н', 'О', 'Р', 'С', 'Т', 'У', 'Х'];

    private static readonly Dictionary<char, char> LatinToCyrillic = new()
    {
        ['A'] = 'А', ['B'] = 'В', ['E'] = 'Е', ['K'] = 'К', ['M'] = 'М',
        ['H'] = 'Н', ['O'] = 'О', ['P'] = 'Р', ['C'] = 'С', ['T'] = 'Т',
        ['Y'] = 'У', ['X'] = 'Х'
    };

    private static readonly Regex Shape = new(
        @"^([АВЕКМНОРСТУХ])(\d{3})([АВЕКМНОРСТУХ]{2})\s*(\d{2,3})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var input = value.Trim().ToUpperInvariant();
        var chars = new List<char>(input.Length);
        var letterCount = 0;
        foreach (var raw in input)
        {
            if (raw is ' ' or '-')
            {
                continue;
            }

            var ch = raw;
            if (LatinToCyrillic.TryGetValue(ch, out var cyrillic))
            {
                ch = cyrillic;
            }

            // Only replace Latin lookalikes in letter positions. Digits and the
            // Cyrillic letters from the allowed set pass through unchanged.
            if (char.IsLetter(ch))
            {
                if (!AllowedLetters.Contains(ch) || letterCount >= 5)
                {
                    return null;
                }

                letterCount++;
            }
            else if (!char.IsDigit(ch))
            {
                return null;
            }

            chars.Add(ch);
        }

        var compact = new string(chars.ToArray());
        var match = Shape.Match(compact);
        if (!match.Success)
        {
            return null;
        }

        return $"{match.Groups[1].Value}{match.Groups[2].Value}{match.Groups[3].Value} {match.Groups[4].Value}";
    }

    public static bool IsValid(string? value) => Normalize(value) is not null;
}
