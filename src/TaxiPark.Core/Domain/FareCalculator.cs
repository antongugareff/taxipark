namespace TaxiPark.Core.Domain;

/// <summary>
/// Fare rule used by the project: a base fee plus a rate per kilometer.
/// Money is always rounded to kopecks away from zero.
/// </summary>
public static class FareCalculator
{
    public static decimal Calculate(decimal baseFee, decimal perKmRate, double distanceMeters)
    {
        if (baseFee < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(baseFee), baseFee, "Base fee cannot be negative.");
        }

        if (perKmRate < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(perKmRate), perKmRate, "Rate per kilometer cannot be negative.");
        }

        if (!double.IsFinite(distanceMeters) || distanceMeters < 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(distanceMeters), distanceMeters, "Distance cannot be negative.");
        }

        var distanceKm = (decimal)(distanceMeters / 1000d);
        var total = baseFee + perKmRate * distanceKm;

        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }
}
