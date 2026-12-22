namespace TaxiPark.Web.Models;

public sealed class CustomerHistoryViewModel
{
    public List<CustomerOrderCardViewModel> Orders { get; set; } = new();
}
