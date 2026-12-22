using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using TaxiPark.Web.Helpers;

namespace TaxiPark.Web.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class CyrillicFullNameAttribute : ValidationAttribute, IClientModelValidator
{
    private static readonly Regex Pattern = new(
        @"^[А-Яа-яЁё]+(?:[ -][А-Яа-яЁё]+)*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private const string ClientPattern = @"^[А-Яа-яЁё -]+$";

    public override bool IsValid(object? value)
    {
        if (value is not string fullName || string.IsNullOrWhiteSpace(fullName))
        {
            return true;
        }

        var normalized = FullNameHelper.Normalize(fullName);
        return normalized.Length <= 100 && Pattern.IsMatch(normalized);
    }

    public void AddValidation(ClientModelValidationContext context)
    {
        context.Attributes["data-val"] = "true";
        context.Attributes["data-val-regex"] = ErrorMessage ?? "Некорректное ФИО";
        context.Attributes["data-val-regex-pattern"] = ClientPattern;
    }
}
