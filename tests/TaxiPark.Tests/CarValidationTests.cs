using TaxiPark.Core.Domain;

namespace TaxiPark.Tests;

public sealed class CarValidationTests
{
    [Theory]
    [InlineData("А123ВС 77", "А123ВС 77")]
    [InlineData("а123вс77", "А123ВС 77")]
    [InlineData("A123BC 777", "А123ВС 777")]
    [InlineData(" A123BC-64 ", "А123ВС 64")]
    public void Plate_is_normalized_to_the_russian_format(string source, string expected)
    {
        Assert.Equal(expected, RussianPlate.Normalize(source));
    }

    [Theory]
    [InlineData("123ABC 77")]
    [InlineData("А12ВС 77")]
    [InlineData("А123ВС 7")]
    [InlineData("А123ВС 7777")]
    [InlineData("А123ВС")]
    [InlineData("")]
    public void Invalid_plate_is_rejected(string source)
    {
        Assert.Null(RussianPlate.Normalize(source));
    }

    [Fact]
    public void Model_catalog_is_strict()
    {
        Assert.Equal(10, LadaModels.All.Count);
        Assert.True(LadaModels.IsKnown("Lada Vesta"));
        Assert.False(LadaModels.IsKnown("Kia Rio"));
        Assert.Null(LadaModels.Normalize("Kia Rio"));
    }
}
