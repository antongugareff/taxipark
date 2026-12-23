using System.Net.Http.Json;
using System.Text.Json;

namespace TaxiPark.Web.Services;

public interface IBankGateway
{
    Task<BankPaymentInfo> CreatePaymentAsync(Guid orderId, decimal amount, string returnUrl, string? webhookUrl, CancellationToken cancellationToken = default);
    Task<BankPaymentInfo> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<BankPaymentInfo> CapturePaymentAsync(string paymentId, decimal amount, CancellationToken cancellationToken = default);
    Task<BankPaymentInfo> VoidPaymentAsync(string paymentId, CancellationToken cancellationToken = default);
    Task<BankChargeInfo> ChargeCardAsync(string cardToken, decimal amount, string reference, CancellationToken cancellationToken = default);
    Task<BankRefundInfo> RefundCardAsync(string cardToken, decimal amount, string reference, CancellationToken cancellationToken = default);
    Task<BankPayoutInfo> PayoutAsync(Guid driverId, string? driverEmail, decimal amount, string method, string destination, string reference, CancellationToken cancellationToken = default);
}

public sealed class BankOptions
{
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
}

public sealed class HttpBankGateway : IBankGateway
{
    private readonly HttpClient _httpClient;

    public HttpBankGateway(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<BankPaymentInfo> CreatePaymentAsync(
        Guid orderId,
        decimal amount,
        string returnUrl,
        string? webhookUrl,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync("api/payments", new
        {
            orderId,
            amount,
            returnUrl,
            webhookUrl
        }, cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankPaymentInfo>(JsonOptions, cancellationToken))!;
    }

    public async Task<BankPaymentInfo> GetPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync($"api/payments/{Uri.EscapeDataString(paymentId)}", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankPaymentInfo>(JsonOptions, cancellationToken))!;
    }

    public async Task<BankPaymentInfo> CapturePaymentAsync(
        string paymentId,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"api/payments/{Uri.EscapeDataString(paymentId)}/capture",
            new { amount },
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankPaymentInfo>(JsonOptions, cancellationToken))!;
    }

    public async Task<BankPaymentInfo> VoidPaymentAsync(
        string paymentId,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsync(
            $"api/payments/{Uri.EscapeDataString(paymentId)}/void",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankPaymentInfo>(JsonOptions, cancellationToken))!;
    }

    public async Task<BankChargeInfo> ChargeCardAsync(
        string cardToken,
        decimal amount,
        string reference,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync("api/charges", new
        {
            cardToken,
            amount,
            reference
        }, cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankChargeInfo>(JsonOptions, cancellationToken))!;
    }

    public async Task<BankRefundInfo> RefundCardAsync(
        string cardToken,
        decimal amount,
        string reference,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync("api/refunds", new
        {
            cardToken,
            amount,
            reference
        }, cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankRefundInfo>(JsonOptions, cancellationToken))!;
    }

    public async Task<BankPayoutInfo> PayoutAsync(
        Guid driverId,
        string? driverEmail,
        decimal amount,
        string method,
        string destination,
        string reference,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync("api/payouts", new
        {
            driverId,
            driverEmail,
            amount,
            method,
            destination,
            reference
        }, cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<BankPayoutInfo>(JsonOptions, cancellationToken))!;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new InvalidOperationException($"Банк-имитатор вернул ошибку {(int)response.StatusCode}: {body}");
    }
}

public sealed record BankPaymentInfo(
    string Id,
    Guid OrderId,
    decimal Amount,
    string Status,
    string? PayUrl,
    string? CardToken,
    string? CardMask,
    decimal CapturedAmount);

public sealed record BankChargeInfo(string Id, string Status);

public sealed record BankRefundInfo(string Id, string Status);

public sealed record BankPayoutInfo(string Id, string Status);
