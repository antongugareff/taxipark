namespace TaxiPark.Core.Domain;

public static class LadaModels
{
    public static readonly IReadOnlyList<string> All =
    [
        "Lada Granta",
        "Lada Vesta",
        "Lada Vesta SW",
        "Lada Vesta SW Cross",
        "Lada Largus",
        "Lada Largus Cross",
        "Lada XRAY",
        "Lada XRAY Cross",
        "Lada Niva Legend",
        "Lada Niva Travel"
    ];

    public static bool IsKnown(string? model)
        => !string.IsNullOrWhiteSpace(model) && All.Contains(model.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string? Normalize(string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return null;
        }

        return All.FirstOrDefault(item => string.Equals(item, model.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
