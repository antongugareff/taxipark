using TaxiPark.Web.Helpers;

namespace TaxiPark.Tests;

public sealed class AddressFormattingTests
{
    [Theory]
    [InlineData("3, Саратовская улица, Вольск, городское поселение Вольск, Вольский район, Саратовская область, Приволжский федеральный округ, 412900, Россия", "Вольск, Саратовская улица, 3")]
    [InlineData("Вольск, улица Ленина, 101", "Вольск, улица Ленина, 101")]
    [InlineData("Вольск, улица Ленина", "Вольск, улица Ленина")]
    [InlineData("Центр Вольска", "Центр Вольска")]
    public void Address_is_shortened_to_city_street_house(string source, string expected)
    {
        Assert.Equal(expected, source.ToShortAddress());
    }

    [Fact]
    public void Postal_code_is_not_treated_as_house_number()
    {
        const string source = "Саратовская улица, Вольск, Саратовская область, 412900, Россия";
        Assert.Equal("Вольск, Саратовская улица", source.ToShortAddress());
    }
}
