using System.ComponentModel.DataAnnotations;

namespace TaxiPark.Web.Models;

public sealed class SimulationStartViewModel
{
    [Required]
    public Guid DriverId { get; set; }

    [Range(-90d, 90d)]
    public double StartLatitude { get; set; } = 52.0456;

    [Range(-180d, 180d)]
    public double StartLongitude { get; set; } = 47.3794;

    [Range(-90d, 90d)]
    public double EndLatitude { get; set; } = 52.0500;

    [Range(-180d, 180d)]
    public double EndLongitude { get; set; } = 47.4000;

    [Range(1d, 150d, ErrorMessage = "Скорость должна быть от 1 до 150 км/ч")]
    public double SpeedKmh { get; set; } = 40d;

    [Range(1, 30, ErrorMessage = "Интервал должен быть от 1 до 30 секунд")]
    public int IntervalSeconds { get; set; } = 1;
}
