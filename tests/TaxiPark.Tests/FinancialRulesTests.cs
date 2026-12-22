using TaxiPark.Core.Domain;

namespace TaxiPark.Tests;

public sealed class FinancialRulesTests
{
    [Fact]
    public void WaitFee_IsFreeDuringFreeWindow()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(0m, FinancialRules.CalculateWaitFee(500m, start, start.AddMinutes(2), 2, 5, 1, 20));
    }

    [Fact]
    public void WaitFee_StartsAtBasePercent_AndGrowsByFullMinute()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(25m, FinancialRules.CalculateWaitFee(500m, start, start.AddMinutes(2).AddSeconds(1), 2, 5, 1, 20));
        Assert.Equal(30m, FinancialRules.CalculateWaitFee(500m, start, start.AddMinutes(3), 2, 5, 1, 20));
        Assert.Equal(100m, FinancialRules.CalculateWaitFee(500m, start, start.AddMinutes(17), 2, 5, 1, 20));
        Assert.Equal(100m, FinancialRules.CalculateWaitFee(500m, start, start.AddMinutes(40), 2, 5, 1, 20));
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(1, 10, 0.2)]
    [InlineData(4, 10, 0.4)]
    [InlineData(95, 100, 1.0)]
    [InlineData(10, 10, 1.0)]
    [InlineData(12, 10, 1.0)]
    public void RideShare_RoundsUpToNext20Percent(int actual, int planned, double expected)
    {
        Assert.Equal((decimal)expected, FinancialRules.CalculateRideSharePercent(actual, planned));
    }

    [Fact]
    public void LateCancel_DoesNotChargeAtThreshold_ButChargesOverIt()
    {
        Assert.Equal(0m, FinancialRules.CalculateLateCancelFee(500m, 200, 1000, 20m, 20m));
        Assert.Equal(100m, FinancialRules.CalculateLateCancelFee(500m, 201, 1000, 20m, 20m));
        Assert.Equal(0m, FinancialRules.CalculateLateCancelFee(500m, 500, 0, 20m, 20m));
    }

    [Fact]
    public void Eta_RoundsUpAndUsesAverageSpeed()
    {
        Assert.Equal(0, FinancialRules.CalculateEtaMinutes(0, 60));
        Assert.Equal(1, FinancialRules.CalculateEtaMinutes(500, 60));
        Assert.Equal(2, FinancialRules.CalculateEtaMinutes(1001, 60));
    }

    [Fact]
    public void BoostMax_IsMultipleOfStep_AndPercentOfBase()
    {
        Assert.Equal(100m, FinancialRules.CalculateBoostMax(123.50m, 50, 100m));
        Assert.Equal(300m, FinancialRules.CalculateBoostMax(300m, 50, 100m));
        Assert.Equal(50m, FinancialRules.CalculateBoostMax(300m, 50, 30m));
    }
}
