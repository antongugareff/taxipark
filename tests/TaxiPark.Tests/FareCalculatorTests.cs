using TaxiPark.Core.Domain;

namespace TaxiPark.Tests;

public class FareCalculatorTests
{
    [Fact]
    public void BaseFee_IsChargedAtZeroDistance()
    {
        var price = FareCalculator.Calculate(baseFee: 100m, perKmRate: 20m, distanceMeters: 0d);

        Assert.Equal(100m, price);
    }

    [Fact]
    public void FiveKilometers_AddsPerKilometerRate()
    {
        var price = FareCalculator.Calculate(baseFee: 100m, perKmRate: 20m, distanceMeters: 5_000d);

        Assert.Equal(200m, price);
    }

    [Fact]
    public void Price_IsRoundedToKopecksAwayFromZero()
    {
        var price = FareCalculator.Calculate(baseFee: 100m, perKmRate: 20m, distanceMeters: 1_234d);

        Assert.Equal(124.68m, price);
    }

    [Theory]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void NegativeOrNonFiniteDistance_IsRejected(double distanceMeters)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FareCalculator.Calculate(100m, 20m, distanceMeters));
    }

    [Fact]
    public void NegativeBaseFeeOrRate_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FareCalculator.Calculate(-1m, 20m, 1_000d));
        Assert.Throws<ArgumentOutOfRangeException>(() => FareCalculator.Calculate(100m, -1m, 1_000d));
    }
}
