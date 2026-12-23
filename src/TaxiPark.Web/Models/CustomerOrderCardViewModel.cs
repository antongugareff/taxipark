using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class CustomerOrderCardViewModel
{
    public Order Order { get; set; } = null!;
    public string? DriverName { get; set; }
    public string? DriverPhone { get; set; }
    public string? DriverCarModel { get; set; }
    public string? DriverPlate { get; set; }
    public decimal? DriverRating { get; set; }
    public string StatusText { get; set; } = string.Empty;
    public bool HasPendingOffer { get; set; }
    public bool CanPay { get; set; }
    public bool CanCancel { get; set; }
    public bool CanBoost { get; set; }
    public DateTimeOffset? WaitForDriverUntilUtc { get; set; }
    public DateTimeOffset? SearchDeadlineAtUtc { get; set; }
    public bool CanRate { get; set; }
    public bool IsRated { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsCancelled { get; set; }
    public bool CanRepeat { get; set; }
}
