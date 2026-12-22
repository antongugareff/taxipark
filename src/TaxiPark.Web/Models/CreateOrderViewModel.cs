using System.ComponentModel.DataAnnotations;
using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class CreateOrderViewModel
{
    [Range(-90d, 90d, ErrorMessage = "Широта должна быть от -90 до 90")]
    public double PickupLatitude { get; set; }

    [Range(-180d, 180d, ErrorMessage = "Долгота должна быть от -180 до 180")]
    public double PickupLongitude { get; set; }

    [Required(ErrorMessage = "Введите адрес подачи")]
    [StringLength(500)]
    public string PickupAddress { get; set; } = string.Empty;

    [Range(-90d, 90d, ErrorMessage = "Широта должна быть от -90 до 90")]
    public double DropoffLatitude { get; set; }

    [Range(-180d, 180d, ErrorMessage = "Долгота должна быть от -180 до 180")]
    public double DropoffLongitude { get; set; }

    [Required(ErrorMessage = "Введите адрес назначения")]
    [StringLength(500)]
    public string DropoffAddress { get; set; } = string.Empty;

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
    public bool HasOnlineDrivers { get; set; }
    public IReadOnlyList<Tariff> Tariffs { get; set; } = Array.Empty<Tariff>();
}
