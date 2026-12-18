namespace TaxiPark.Core.Security;

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Dispatcher = "Dispatcher";
    public const string Driver = "Driver";
    public const string Customer = "Customer";

    public static readonly string[] All =
    [
        Admin,
        Dispatcher,
        Driver,
        Customer
    ];
}
