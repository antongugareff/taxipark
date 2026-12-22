using System.ComponentModel.DataAnnotations;
using TaxiPark.Web.Helpers;
using TaxiPark.Web.Validation;

namespace TaxiPark.Web.Models;

public sealed class RegisterViewModel
{
    public const string EmailPattern =
        @"^(?=.{6,254}$)(?=.{1,64}@)[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+(?:\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+)*@[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*\.[A-Za-z]{2,}$";

    private string _fullName = string.Empty;

    [Required(ErrorMessage = "Введите ФИО")]
    [StringLength(100, ErrorMessage = "ФИО не должно быть длиннее 100 символов")]
    [CyrillicFullName(ErrorMessage = "ФИО может содержать только кириллицу, пробел и дефис")]
    [Display(Name = "ФИО")]
    public string FullName
    {
        get => _fullName;
        set => _fullName = FullNameHelper.Normalize(value);
    }

    [Required(ErrorMessage = "Введите телефон")]
    [RegularExpression(@"^\+7 \(9\d{2}\) \d{3} \d{2}-\d{2}$",
        ErrorMessage = "Телефон должен быть в формате +7 (9XX) XXX XX-XX")]
    [Display(Name = "Телефон")]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Введите электронную почту")]
    [StringLength(254, ErrorMessage = "Электронная почта не должна быть длиннее 254 символов")]
    [RegularExpression(EmailPattern,
        ErrorMessage = "Введите корректный адрес электронной почты (только латиница)")]
    [Display(Name = "Электронная почта")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Введите пароль")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Пароль должен быть от 8 до 100 символов")]
    [DataType(DataType.Password)]
    [Display(Name = "Пароль")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Повторите пароль")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Пароли не совпадают")]
    [Display(Name = "Повторите пароль")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
