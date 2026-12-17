using TaxiPark.Core.Domain;
using TaxiPark.Distance;

namespace TaxiPark.Tests;

public class DistanceCalculatorTests
{
    private readonly DistanceCalculator _calculator = new();

    private const double OneDegreeMeters = Math.PI / 180d * DistanceCalculator.EarthRadiusMeters;

    [Fact]
    public void SamePoint_ReturnsZeroForEveryMethod()
    {
        var point = new GeoPoint(52.0456, 47.3794);

        foreach (var method in Enum.GetValues<DistanceMethod>())
        {
            Assert.Equal(0d, _calculator.Calculate(point, point, method));
        }
    }

    [Fact]
    public void OneDegreeNorth_AllMethodsReturnExpectedValues()
    {
        var from = new GeoPoint(0d, 0d);
        var to = new GeoPoint(1d, 0d);

        AssertClose(OneDegreeMeters, _calculator.Calculate(from, to, DistanceMethod.Haversine));
        AssertClose(OneDegreeMeters, _calculator.Calculate(from, to, DistanceMethod.Equirectangular));
        AssertClose(OneDegreeMeters, _calculator.Calculate(from, to, DistanceMethod.Manhattan));

        var chord = 2d * DistanceCalculator.EarthRadiusMeters * Math.Sin(OneDegreeMeters / (2d * DistanceCalculator.EarthRadiusMeters));
        AssertClose(chord, _calculator.Calculate(from, to, DistanceMethod.Euclidean));
    }

    [Fact]
    public void OneDegreeEastAtEquator_IsTheSameGreatCircleDistance()
    {
        var from = new GeoPoint(0d, 0d);
        var to = new GeoPoint(0d, 1d);

        AssertClose(OneDegreeMeters, _calculator.Calculate(from, to, DistanceMethod.Haversine));
        AssertClose(OneDegreeMeters, _calculator.Calculate(from, to, DistanceMethod.Equirectangular));
        AssertClose(OneDegreeMeters, _calculator.Calculate(from, to, DistanceMethod.Manhattan));
    }

    [Fact]
    public void Diagonal_ManhattanIsLongerThanHaversine()
    {
        var from = new GeoPoint(0d, 0d);
        var to = new GeoPoint(1d, 1d);

        var haversine = _calculator.Calculate(from, to, DistanceMethod.Haversine);
        var manhattan = _calculator.Calculate(from, to, DistanceMethod.Manhattan);

        Assert.True(manhattan > haversine);
    }

    [Fact]
    public void AllMethods_AreSymmetric()
    {
        var from = new GeoPoint(52.0456, 47.3794);
        var to = new GeoPoint(51.5336, 46.0343);

        foreach (var method in Enum.GetValues<DistanceMethod>())
        {
            AssertClose(
                _calculator.Calculate(from, to, method),
                _calculator.Calculate(to, from, method));
        }
    }

    [Fact]
    public void Track_SumOfConsecutiveSegments()
    {
        var points = new[]
        {
            new GeoPoint(0d, 0d),
            new GeoPoint(0d, 1d),
            new GeoPoint(0d, 2d)
        };

        AssertClose(2d * OneDegreeMeters, _calculator.CalculateTrack(points));
    }

    [Fact]
    public void Track_WithLessThanTwoPoints_IsZero()
    {
        Assert.Equal(0d, _calculator.CalculateTrack(Array.Empty<GeoPoint>()));
        Assert.Equal(0d, _calculator.CalculateTrack(new[] { new GeoPoint(0d, 0d) }));
    }

    [Fact]
    public void CalculateAll_ReturnsAllFourMethods()
    {
        var result = _calculator.CalculateAll(new GeoPoint(0d, 0d), new GeoPoint(1d, 1d));

        Assert.Equal(4, result.Count);
        Assert.Contains(DistanceMethod.Haversine, result.Keys);
        Assert.Contains(DistanceMethod.Equirectangular, result.Keys);
        Assert.Contains(DistanceMethod.Manhattan, result.Keys);
        Assert.Contains(DistanceMethod.Euclidean, result.Keys);
    }

    [Theory]
    [InlineData(-91d, 0d)]
    [InlineData(91d, 0d)]
    [InlineData(0d, -181d)]
    [InlineData(0d, 181d)]
    [InlineData(double.NaN, 0d)]
    [InlineData(0d, double.PositiveInfinity)]
    public void GeoPoint_RejectsInvalidCoordinates(double latitude, double longitude)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GeoPoint(latitude, longitude));
    }

    [Fact]
    public void VolskToSaratov_HaversineIsInReasonableRange()
    {
        // Volsk, Saratov Oblast -> Saratov city centre.
        var volsk = new GeoPoint(52.0456, 47.3794);
        var saratov = new GeoPoint(51.5336, 46.0343);

        var distance = _calculator.Calculate(volsk, saratov, DistanceMethod.Haversine);

        // Straight-line distance between the chosen coordinates is about 108 km.
        Assert.InRange(distance, 100_000d, 120_000d);
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.InRange(actual, expected - 0.01d, expected + 0.01d);
    }
}
