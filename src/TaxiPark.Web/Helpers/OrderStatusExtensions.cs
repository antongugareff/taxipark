using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Helpers;

public static class OrderStatusExtensions
{
    public static string ToRussian(this OrderStatus status) => status switch
    {
        OrderStatus.AwaitingPayment => "Ожидает оплаты",
        OrderStatus.Searching => "Поиск водителя",
        OrderStatus.Accepted => "Принят водителем",
        OrderStatus.DriverEnRoute => "В пути к клиенту",
        OrderStatus.Arrived => "Водитель прибыл",
        OrderStatus.InProgress => "В поездке",
        OrderStatus.Completed => "Завершён",
        OrderStatus.Cancelled => "Отменён",
        _ => status.ToString()
    };

    public static string ToBadgeClass(this OrderStatus status) => status switch
    {
        OrderStatus.AwaitingPayment => "bg-secondary",
        OrderStatus.Searching => "bg-info text-dark",
        OrderStatus.Accepted => "bg-primary",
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

public static class ChargeExtensions
{
    public static string ToRussian(this ChargeType type) => type switch
    {
        ChargeType.CustomerWaitFee => "Платное ожидание",
        ChargeType.CustomerLateCancelFee => "Платная отмена",
        ChargeType.CustomerServiceCharge => "Стоимость фактически выполненных услуг",
        ChargeType.DriverLateCancelFine => "Штраф за отмену заказа",
        ChargeType.DriverNoShowFine => "Штраф за неявку",
        ChargeType.DriverAbortFine => "Штраф за срыв поездки",
        _ => type.ToString()
    };

    public static string ToRussian(this ChargeStatus status) => status switch
    {
        ChargeStatus.Frozen => "Заморожено",
        ChargeStatus.Disputed => "Оспаривается",
        ChargeStatus.Finalized => "Зафиксировано",
        ChargeStatus.Refunded => "Возвращено",
        _ => status.ToString()
    };

    public static string ToBadgeClass(this ChargeStatus status) => status switch
    {
        ChargeStatus.Frozen => "bg-warning text-dark",
        ChargeStatus.Disputed => "bg-info text-dark",
        ChargeStatus.Finalized => "bg-secondary",
        ChargeStatus.Refunded => "bg-success",
        _ => "bg-secondary"
    };

    public static string ToRussian(this TicketStatus status) => status switch
    {
        TicketStatus.Open => "Открыт",
        TicketStatus.InReview => "В работе",
        TicketStatus.WaitingInfo => "Нужна информация",
        TicketStatus.Resolved => "Решён",
        TicketStatus.Closed => "Закрыт",
        _ => status.ToString()
    };

    public static string ToRussian(this TicketType type) => type switch
    {
        TicketType.FineAppeal => "Оспаривание штрафа",
        TicketType.WaitFeeAppeal => "Оспаривание ожидания",
        TicketType.LateCancelAppeal => "Оспаривание платной отмены",
        TicketType.ServiceAppeal => "Оспаривание стоимости услуг",
        TicketType.PaymentIssue => "Проблема с оплатой",
        TicketType.PayoutIssue => "Проблема с выплатой",
        TicketType.Other => "Другое",
        _ => type.ToString()
    };

    public static string ToRussian(this PayoutStatus status) => status switch
    {
        PayoutStatus.Pending => "В обработке",
        PayoutStatus.Paid => "Выплачено",
        PayoutStatus.Failed => "Ошибка",
        _ => status.ToString()
    };

    public static string ToRussian(this ReceiptKind kind) => kind switch
    {
        ReceiptKind.Sale => "Чек оплаты",
        ReceiptKind.Refund => "Чек возврата",
        _ => kind.ToString()
    };

    public static string ToRussian(this PayoutMethod method) => method switch
    {
        PayoutMethod.Sbp => "СБП",
        PayoutMethod.Card => "Карта",
        _ => method.ToString()
    };
}
