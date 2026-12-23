namespace TaxiPark.Core.Domain;

public static class SettingsDefaults
{
    public static readonly IReadOnlyDictionary<string, (string Value, string Description)> Values =
        new Dictionary<string, (string Value, string Description)>
        {
            [SettingsKeys.WaitFreeMinutes] = ("2", "Бесплатное ожидание, минут"),
            [SettingsKeys.WaitPaidMinutes] = ("15", "Максимальное платное ожидание, минут"),
            [SettingsKeys.WaitInitialPercent] = ("5", "Начальная ставка платного ожидания, % от суммы заказа"),
            [SettingsKeys.WaitStepPercent] = ("1", "Добавка за каждую полную минуту платного ожидания, %"),
            [SettingsKeys.WaitMaxPercent] = ("20", "Максимальная стоимость ожидания, % от суммы заказа"),
            [SettingsKeys.CancelDistanceThresholdPercent] = ("20", "Порог пройденного пути для платной отмены, %"),
            [SettingsKeys.CancelFeePercent] = ("20", "Стоимость платной отмены, % от суммы заказа"),
            [SettingsKeys.BoostStep] = ("50", "Шаг надбавки, ₽"),
            [SettingsKeys.BoostMaxPercent] = ("100", "Максимальная надбавка, % от базовой стоимости"),
            [SettingsKeys.OfferSeconds] = ("60", "Время на ответ на оффер, секунд"),
            [SettingsKeys.NoDriverWaitMinutes] = ("5", "Ожидание нового водителя после отказа, минут"),
            [SettingsKeys.AutoCancelMinutes] = ("15", "Автоотмена поиска водителя, минут"),
            [SettingsKeys.FreezeHours] = ("12", "Заморозка удержаний, часов"),
            [SettingsKeys.TicketHours] = ("12", "Окно оспаривания через тикет, часов"),
            [SettingsKeys.DriverFineLateCancel] = ("200", "Штраф водителю за отмену после принятия, ₽"),
            [SettingsKeys.DriverFineNoShow] = ("300", "Штраф водителю за неявку, ₽"),
            [SettingsKeys.DriverFineAbort] = ("500", "Штраф водителю за срыв поездки после старта, ₽"),
            [SettingsKeys.OfferPositionMaxAgeSeconds] = ("60", "Максимальный возраст позиции для оффера, секунд"),
            [SettingsKeys.PayoutMin] = ("100", "Минимальная сумма вывода, ₽"),
            [SettingsKeys.PayoutMax] = ("300000", "Максимальная сумма вывода за раз, ₽"),
            [SettingsKeys.PayoutIntervalMinutes] = ("60", "Минимальный интервал между заявками на вывод, минут"),
            [SettingsKeys.PaymentTimeoutMinutes] = ("15", "Время на оплату заказа, минут"),
            [SettingsKeys.AverageSpeedKmh] = ("60", "Средняя скорость для расчётного времени, км/ч"),
            [SettingsKeys.DriverContactPhone] = ("+7(800) 555 35-35", "Телефон для желающих работать водителем"),
            [SettingsKeys.DriverContactEmail] = ("mentor@taxipark.local", "Электронная почта для желающих работать водителем"),
            [SettingsKeys.DriverSharePercent] = ("90", "Доля водителя от стоимости заказа, %"),
            [SettingsKeys.AcquiringFeePercent] = ("2.5", "Комиссия эквайринга от стоимости заказа, %")
        };
}
