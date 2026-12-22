namespace TaxiPark.Core.Domain;

public static class FinancialRules
{
    public static decimal RoundMoney(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Waiting fee: 5% base once paid waiting begins, plus 1% for each full paid minute.
    /// Free waiting is not charged; the fee is never more than maxPercent of the order total.
    /// </summary>
    public static decimal CalculateWaitFee(
        decimal totalPrice,
        DateTimeOffset waitStartedAtUtc,
        DateTimeOffset atUtc,
        int freeMinutes,
        int initialPercent,
        int stepPercent,
        int maxPercent)
    {
        if (totalPrice <= 0m)
        {
            return 0m;
        }

        var paidStart = waitStartedAtUtc.AddMinutes(freeMinutes);
        var paidSeconds = (atUtc - paidStart).TotalSeconds;
        if (paidSeconds <= 0d)
        {
            return 0m;
        }

        var fullMinutes = (int)Math.Floor(paidSeconds / 60d);
        var percent = Math.Min(maxPercent, initialPercent + stepPercent * fullMinutes);
        return RoundMoney(totalPrice * percent / 100m);
    }

    public static int GetWaitFeeMinutes(
        DateTimeOffset waitStartedAtUtc,
        DateTimeOffset atUtc,
        int freeMinutes)
    {
        var paidStart = waitStartedAtUtc.AddMinutes(freeMinutes);
        var paidSeconds = (atUtc - paidStart).TotalSeconds;
        return paidSeconds <= 0d ? 0 : (int)Math.Floor(paidSeconds / 60d);
    }

    /// <summary>
    /// Percent of the ride paid when the customer cancels after the trip has started.
    /// It is rounded up to the next 20% step and capped at 100%.
    /// </summary>
    public static decimal CalculateRideSharePercent(int actualDistanceMeters, int plannedDistanceMeters)
    {
        if (plannedDistanceMeters <= 0 || actualDistanceMeters <= 0)
        {
            return 0m;
        }

        var ratio = Math.Min(1m, (decimal)actualDistanceMeters / plannedDistanceMeters);
        var steps = Math.Ceiling(ratio / 0.20m);
        return Math.Min(1m, steps * 0.20m);
    }

    public static decimal CalculateServiceCharge(decimal totalPrice, int actualDistanceMeters, int plannedDistanceMeters)
        => RoundMoney(totalPrice * CalculateRideSharePercent(actualDistanceMeters, plannedDistanceMeters));

    /// <summary>
    /// Paid cancellation before arrival. It is charged only when the driver has covered
    /// more than the configured share of the route from the acceptance point to the pickup.
    /// </summary>
    public static decimal CalculateLateCancelFee(
        decimal totalPrice,
        int traveledMeters,
        int acceptanceToPickupMeters,
        decimal thresholdPercent,
        decimal feePercent)
    {
        if (acceptanceToPickupMeters <= 0 || traveledMeters <= 0)
        {
            return 0m;
        }

        var ratio = (decimal)traveledMeters / acceptanceToPickupMeters;
        if (ratio <= thresholdPercent / 100m)
        {
            return 0m;
        }

        return RoundMoney(totalPrice * feePercent / 100m);
    }

    public static decimal CalculateBoostMax(decimal basePrice, int step, decimal maxPercent = 100m)
    {
        if (basePrice <= 0m || step <= 0 || maxPercent <= 0m)
        {
            return 0m;
        }

        var limit = basePrice * maxPercent / 100m;
        return Math.Floor(limit / step) * step;
    }
    public static int CalculateEtaMinutes(int distanceMeters, int averageSpeedKmh)
    {
        if (distanceMeters <= 0 || averageSpeedKmh <= 0)
        {
            return 0;
        }

        var minutes = distanceMeters / (averageSpeedKmh * 1000d / 60d);
        return Math.Max(1, (int)Math.Ceiling(minutes));
    }
}
