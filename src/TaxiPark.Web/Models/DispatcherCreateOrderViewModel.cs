using System.ComponentModel.DataAnnotations;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class DispatcherCreateOrderViewModel
{
    [Required(ErrorMessage = "Введите имя клиента")]
    [StringLength(200)]
    [Display(Name = "Имя клиента")]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Введите телефон клиента")]
    [StringLength(30)]
    [Display(Name = "Телефон клиента")]
    public string CustomerPhone { get; set; } = string.Empty;

    [Range(-90d, 90d, ErrorMessage = "Широта должна быть от -90 до 90")]
    [Display(Name = "Широта посадки")]
    public double PickupLatitude { get; set; } = 52.0456;

    [Range(-180d, 180d, ErrorMessage = "Долгота должна быть от -180 до 180")]
    [Display(Name = "Долгота посадки")]
    public double PickupLongitude { get; set; } = 47.3794;

    [StringLength(500)]
    [Display(Name = "Адрес посадки")]
    public string? PickupAddress { get; set; } = "Центр Вольска";

    [Range(-90d, 90d, ErrorMessage = "Широта должна быть от -90 до 90")]
    [Display(Name = "Широта высадки")]
    public double DropoffLatitude { get; set; } = 52.0500;

    [Range(-180d, 180d, ErrorMessage = "Долгота должна быть от -180 до 180")]
    [Display(Name = "Долгота высадки")]
    public double DropoffLongitude { get; set; } = 47.4000;

    [StringLength(500)]
    [Display(Name = "Адрес высадки")]
    public string? DropoffAddress { get; set; } = "Северный район";

    [Display(Name = "Тариф")]
    public Guid TariffId { get; set; }

    public IReadOnlyList<Tariff> Tariffs { get; set; } = Array.Empty<Tariff>();
}
