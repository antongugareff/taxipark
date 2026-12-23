namespace TaxiPark.Core.Domain;

public static class LedgerAccountCodes
{
    public const string BankClearing = "bank_clearing";
    public const string Escrow = "escrow";
    public const string ChargeClearing = "charge_clearing";
    public const string OrganizationRevenue = "org_revenue";
    public const string PayoutClearing = "payout_clearing";
    public const string PspFee = "psp_fee";

    public static string Driver(Guid driverId) => $"driver:{driverId:N}";
}
