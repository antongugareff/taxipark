using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Helpers;

public static class OrderStatusExtensions
{
    public static string ToRussian(this OrderStatus status) => status switch
    {
        OrderStatus.New => "Новый",
        OrderStatus.Assigned => "Назначен",
        OrderStatus.DriverEnRoute => "В пути к клиенту",
        OrderStatus.Arrived => "Водитель прибыл",
        OrderStatus.InProgress => "В поездке",
        OrderStatus.Completed => "Завершён",
        OrderStatus.Cancelled => "Отменён",
        _ => status.ToString()
    };

    public static string ToBadgeClass(this OrderStatus status) => status switch
    {
        OrderStatus.New => "bg-secondary",
        OrderStatus.Assigned => "bg-primary",
        OrderStatus.DriverEnRoute => "bg-info text-dark",
        OrderStatus.Arrived => "bg-warning text-dark",
        OrderStatus.InProgress => "bg-primary",
        OrderStatus.Completed => "bg-success",
        OrderStatus.Cancelled => "bg-danger",
        _ => "bg-secondary"
    };

    public static string FormatDistance(this double? meters)
        => meters is null ? "—" : $"{meters.Value / 1000d:0.00} км";

    public static string FormatDistance(this double meters)
        => $"{meters / 1000d:0.00} км";

    public static string FormatMeters(this int? meters)
        => meters is null ? "—" : $"{meters.Value / 1000d:0.00} км";

    public static string FormatMeters(this int meters)
        => $"{meters / 1000d:0.00} км";

    public static string ToVolskTime(this DateTimeOffset utc)
        => utc.ToOffset(TimeSpan.FromHours(4)).ToString("dd.MM.yyyy HH:mm");

    public static string ToRussian(this DistanceMethod method) => method switch
    {
        DistanceMethod.Haversine => "Хаверсин",
        DistanceMethod.Equirectangular => "Равнопромежуточная проекция",
        DistanceMethod.Manhattan => "Манхэттенское",
        DistanceMethod.Euclidean => "Евклидово (хорда)",
        _ => method.ToString()
    };
}
