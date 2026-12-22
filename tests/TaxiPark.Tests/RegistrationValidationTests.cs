using System.ComponentModel.DataAnnotations;
using TaxiPark.Web.Helpers;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Tests;

public sealed class RegistrationValidationTests
{
    [Theory]
    [InlineData("иВАН пЕТРОВ", "Иван Петров")]
    [InlineData("  иВАН   пЕТРОВ-сИДОРОВ ", "Иван Петров-Сидоров")]
    [InlineData("анна-мария", "Анна-Мария")]
    public void FullName_is_normalized_to_title_case(string source, string expected)
    {
        Assert.Equal(expected, FullNameHelper.Normalize(source));
    }

    [Theory]
    [InlineData("Иван Петров")]
    [InlineData("Иван-Петров")]
    [InlineData("Иван Петров-Сидоров")]
    public void Cyrillic_full_name_is_valid(string fullName)
    {
        Assert.True(IsValid(Model(fullName: fullName)));
    }

    [Theory]
    [InlineData("Иван123")]
    [InlineData("Иван_Петров")]
    [InlineData("Ivan Petrov")]
    [InlineData("-")]
    public void Invalid_full_name_is_rejected(string fullName)
    {
        Assert.False(IsValid(Model(fullName: fullName)));
    }

    [Fact]
    public void Full_name_with_extra_spaces_is_normalized_and_valid()
    {
        var model = Model(fullName: "  иВАН   пЕТРОВ-сИДОРОВ ");
        Assert.True(IsValid(model));
        Assert.Equal("Иван Петров-Сидоров", model.FullName);
    }

    [Fact]
    public void Full_name_is_limited_to_100_characters()
    {
        Assert.False(IsValid(Model(fullName: new string('А', 101))));
        Assert.True(IsValid(Model(fullName: new string('А', 100))));
    }

    [Theory]
    [InlineData("+7 (999) 123 45-67")]
    [InlineData("+7 (900) 000 00-01")]
    public void Phone_mask_is_valid(string phone)
    {
        Assert.True(IsValid(Model(phone: phone)));
    }

    [Theory]
    [InlineData("8 (999) 123-45-67")]
    [InlineData("+7 (899) 123-45-67")]
    [InlineData("+7 (999) 123 45 67")]
    [InlineData("+79991234567")]
    public void Invalid_phone_is_rejected(string phone)
    {
        Assert.False(IsValid(Model(phone: phone)));
    }

    [Theory]
    [InlineData("client@example.com")]
    [InlineData("user+tag@sub.example.ru")]
    [InlineData("first.last@example.co.uk")]
    public void Latin_email_is_valid(string email)
    {
        Assert.True(IsValid(Model(email: email)));
    }

    [Theory]
    [InlineData("a@b")]
    [InlineData("user name@example.com")]
    [InlineData("user@.com")]
    [InlineData("a..b@example.com")]
    [InlineData("a@b.com,")]
    [InlineData("клиент@example.com")]
    [InlineData("user@example..com")]
    [InlineData("user@example.c")]
    public void Invalid_email_is_rejected(string email)
    {
        Assert.False(IsValid(Model(email: email)));
    }

    [Fact]
    public void Identity_errors_are_russian()
    {
        var describer = new RussianIdentityErrorDescriber();
        Assert.Contains("электронной почты", describer.DuplicateEmail("client@example.com").Description);
        Assert.Contains("Пароль", describer.PasswordTooShort(8).Description);
    }

    private static RegisterViewModel Model(string? fullName = null, string? phone = null, string? email = null)
    {
        var model = new RegisterViewModel
        {
            FullName = "Иван Петров",
            Phone = "+7 (999) 123 45-67",
            Email = "client@example.com",
            Password = "Passw0rd!",
            ConfirmPassword = "Passw0rd!"
        };

        if (fullName is not null)
        {
            model.FullName = fullName;
        }
        if (phone is not null)
        {
            model.Phone = phone;
        }
        if (email is not null)
        {
            model.Email = email;
        }

        return model;
    }

    private static bool IsValid(RegisterViewModel model)
    {
        var results = new List<ValidationResult>();
        return Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
    }
}
