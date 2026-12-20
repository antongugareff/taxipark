using System.ComponentModel.DataAnnotations;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class CreateOrderViewModel
{
    [Range(-90d, 90d, ErrorMessage = "Широта должна быть от -90 до 90")]
    [Display(Name = "Широта посадки")]
    public double PickupLatitude { get; set; } = 52.0456;

    [Range(-180d, 180d, ErrorMessage = "Долгота должна быть от -180 до 180")]
    [Display(Name = "Долгота посадки")]
    public double PickupLongitude { get; set; } = 47.3794;

    [Required(ErrorMessage = "Введите адрес посадки")]
    [StringLength(500)]
    [Display(Name = "Адрес посадки")]
    public string PickupAddress { get; set; } = "Центр Вольска";

    [Range(-90d, 90d, ErrorMessage = "Широта должна быть от -90 до 90")]
    [Display(Name = "Широта высадки")]
    public double DropoffLatitude { get; set; } = 52.0500;

    [Range(-180d, 180d, ErrorMessage = "Долгота должна быть от -180 до 180")]
    [Display(Name = "Долгота высадки")]
    public double DropoffLongitude { get; set; } = 47.4000;

    [Required(ErrorMessage = "Введите адрес высадки")]
    [StringLength(500)]
    [Display(Name = "Адрес высадки")]
    public string DropoffAddress { get; set; } = "Северный район";

    [StringLength(200, ErrorMessage = "Комментарий не должен быть длиннее 200 символов")]
    [Display(Name = "Комментарий водителю")]
    public string? Comment { get; set; }

    [Range(0, 100000, ErrorMessage = "Надбавка указана неверно")]
    [Display(Name = "Надбавка за срочность, ₽")]
    public decimal BoostAmount { get; set; }

    [Display(Name = "Тариф")]
    public Guid TariffId { get; set; }

    public bool WaitForDrivers { get; set; }
    public bool NoDriversWarning { get; set; }
    public IReadOnlyList<Tariff> Tariffs { get; set; } = Array.Empty<Tariff>();
}
