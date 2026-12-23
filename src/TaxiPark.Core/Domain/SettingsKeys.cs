namespace TaxiPark.Core.Domain;

public static class SettingsKeys
{
    public const string CityBoundaryGeoJson = "CityBoundaryGeoJson";
    public const string WaitFreeMinutes = "WaitFreeMinutes";
    public const string WaitPaidMinutes = "WaitPaidMinutes";
    public const string WaitInitialPercent = "WaitInitialPercent";
    public const string WaitStepPercent = "WaitStepPercent";
    public const string WaitMaxPercent = "WaitMaxPercent";
    public const string CancelDistanceThresholdPercent = "CancelDistanceThresholdPercent";
    public const string CancelFeePercent = "CancelFeePercent";
    public const string BoostStep = "BoostStep";
    public const string BoostMaxPercent = "BoostMaxPercent";
    public const string OfferSeconds = "OfferSeconds";
    public const string NoDriverWaitMinutes = "NoDriverWaitMinutes";
    public const string AutoCancelMinutes = "AutoCancelMinutes";
    public const string FreezeHours = "FreezeHours";
    public const string TicketHours = "TicketHours";
    public const string DriverFineLateCancel = "DriverFineLateCancel";
    public const string DriverFineNoShow = "DriverFineNoShow";
    public const string DriverFineAbort = "DriverFineAbort";
    public const string OfferPositionMaxAgeSeconds = "OfferPositionMaxAgeSeconds";
    public const string PayoutMin = "PayoutMin";
    public const string PayoutMax = "PayoutMax";
    public const string PayoutIntervalMinutes = "PayoutIntervalMinutes";
    public const string PaymentTimeoutMinutes = "PaymentTimeoutMinutes";
    public const string AverageSpeedKmh = "AverageSpeedKmh";
    public const string DriverContactPhone = "DriverContactPhone";
    public const string DriverContactEmail = "DriverContactEmail";
    public const string DriverSharePercent = "DriverSharePercent";
    public const string AcquiringFeePercent = "AcquiringFeePercent";
}
