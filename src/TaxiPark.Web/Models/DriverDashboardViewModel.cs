using TaxiPark.Core.Domain;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Models;

public sealed class DriverDashboardViewModel
{
    public Driver? Driver { get; set; }
    public Order? ActiveOrder { get; set; }
    public DriverOffer? PendingOffer { get; set; }
    public decimal Balance { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
    public string ActiveTab { get; set; } = "line";
    public bool ShowActiveOrder { get; set; }
    public IReadOnlyList<Car> Cars { get; set; } = Array.Empty<Car>();
    public IReadOnlyList<DriverFinanceOperation> FinanceOperations { get; set; } = Array.Empty<DriverFinanceOperation>();
    public IReadOnlyList<PayoutRequest> Payouts { get; set; } = Array.Empty<PayoutRequest>();
    public IReadOnlyList<Charge> Charges { get; set; } = Array.Empty<Charge>();
    public IReadOnlyList<Ticket> Tickets { get; set; } = Array.Empty<Ticket>();
}
