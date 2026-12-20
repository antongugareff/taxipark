using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Bank;

var builder = WebApplication.CreateBuilder(args);
var databasePath = builder.Configuration["Bank:DataFile"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "bank-state.db");
builder.Services.AddDbContextFactory<BankDbContext>(options => options.UseSqlite($"Data Source={databasePath}"));
builder.Services.AddSingleton<BankStore>();
builder.Services.AddHttpClient();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BankDbContext>>();
    using var db = factory.CreateDbContext();
    db.Database.EnsureCreated();
}

var apiKey = app.Configuration["Bank:ApiKey"] ?? "taxipark-bank-key";
var webhookSecret = app.Configuration["Bank:WebhookSecret"] ?? "taxipark-bank-webhook";

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") &&
        !string.Equals(context.Request.Headers["X-Api-Key"], apiKey, StringComparison.Ordinal))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync("Invalid API key");
        return;
    }

    await next();
});

app.MapGet("/", () => Results.Content("""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Банк-имитатор</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><h1 class="h3">Банк-имитатор TaxiPark</h1>
<p class="text-muted">Учебный платёжный шлюз. Реальные деньги не используются.</p>
<p>API: <code>/api/payments</code>, <code>/api/charges</code>, <code>/api/refunds</code>, <code>/api/payouts</code>.</p>
</div></body></html>
""", "text/html; charset=utf-8"));

app.MapPost("/api/payments", async (CreatePaymentRequest request, BankStore store, HttpRequest httpRequest, IConfiguration configuration) =>
{
    if (request.Amount <= 0)
    {
        return Results.BadRequest(new { error = "Amount must be positive" });
    }

    var publicBase = configuration["Bank:PublicBaseUrl"];
    if (string.IsNullOrWhiteSpace(publicBase))
    {
        publicBase = $"{httpRequest.Scheme}://{httpRequest.Host}";
    }

    var payment = new BankPayment
    {
        Id = Guid.NewGuid().ToString("N"),
        OrderId = request.OrderId,
        Amount = request.Amount,
        Status = "Pending",
        ReturnUrl = request.ReturnUrl,
        WebhookUrl = request.WebhookUrl,
        CreatedAtUtc = DateTimeOffset.UtcNow
    };
    store.AddPayment(payment);
    var url = $"{publicBase.TrimEnd('/')}/pay/{payment.Id}";
    return Results.Ok(new BankPaymentResponse(payment.Id, payment.OrderId, payment.Amount, payment.Status, url, null, null));
});

app.MapGet("/api/payments/{id}", (string id, BankStore store) =>
{
    var payment = store.FindPayment(id);
    return payment is null
        ? Results.NotFound()
        : Results.Ok(new BankPaymentResponse(payment.Id, payment.OrderId, payment.Amount, payment.Status, null, payment.CardToken, payment.CardMask));
});

app.MapPost("/api/charges", (BankChargeRequest request, BankStore store) =>
{
    if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.CardToken) || !store.HasCard(request.CardToken))
    {
        return Results.BadRequest(new { error = "Invalid card token or amount" });
    }

    var transaction = store.AddCharge(request.CardToken, request.Amount, request.Reference);
    return Results.Ok(new BankOperationResponse(transaction.Id, "Paid"));
});

app.MapPost("/api/refunds", (BankChargeRequest request, BankStore store) =>
{
    if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.CardToken) || !store.HasCard(request.CardToken))
    {
        return Results.BadRequest(new { error = "Invalid card token or amount" });
    }

    var transaction = store.AddRefund(request.CardToken, request.Amount, request.Reference);
    return Results.Ok(new BankOperationResponse(transaction.Id, "Refunded"));
});

app.MapPost("/api/payouts", (BankPayoutRequest request, BankStore store) =>
{
    if (request.Amount <= 0)
    {
        return Results.BadRequest(new { error = "Amount must be positive" });
    }

    var payout = store.AddPayout(request.DriverId, request.Amount, request.Method, request.Destination);
    return Results.Ok(new BankOperationResponse(payout.Id, "Paid"));
});

app.MapGet("/api/payouts/{id}", (string id, BankStore store) =>
{
    var payout = store.FindPayout(id);
    return payout is null
        ? Results.NotFound()
        : Results.Ok(new BankOperationResponse(payout.Id, payout.Status));
});

app.MapGet("/pay/{id}", (string id, BankStore store) =>
{
    var payment = store.FindPayment(id);
    if (payment is null)
    {
        return Results.NotFound();
    }

    var html = $"""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Оплата TaxiPark</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><div class="card mx-auto shadow-sm" style="max-width:520px"><div class="card-body p-4">
<h1 class="h4">Оплата заказа</h1><p class="text-muted">Банк-имитатор. Данные карты не покидают тестовый стенд.</p>
<div class="display-6 my-3">{payment.Amount:0.00} ₽</div>
<form method="post" action="/pay/{payment.Id}">
<label class="form-label">Тестовая карта</label>
<input class="form-control mb-3" name="cardNumber" value="4111 1111 1111 1111" inputmode="numeric" autocomplete="cc-number" />
<button class="btn btn-primary w-100" type="submit">Оплатить</button>
</form></div></div></div></body></html>
""";
    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapPost("/pay/{id}", async (string id, HttpRequest request, BankStore store, IHttpClientFactory clientFactory, IConfiguration configuration) =>
{
    var payment = store.FindPayment(id);
    if (payment is null)
    {
        return Results.NotFound();
    }

    var form = await request.ReadFormAsync();
    var cardNumber = (form["cardNumber"].ToString() ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);
    if (cardNumber.Length < 12 || cardNumber.Length > 19 || !cardNumber.All(char.IsDigit))
    {
        return Results.BadRequest("Введите тестовый номер карты.");
    }

    payment = store.PayPayment(payment.Id, cardNumber);
    if (payment is null)
    {
        return Results.NotFound();
    }

    if (!string.IsNullOrWhiteSpace(payment.WebhookUrl))
    {
        try
        {
            var client = clientFactory.CreateClient();
            using var message = new HttpRequestMessage(HttpMethod.Post, payment.WebhookUrl)
            {
                Content = JsonContent.Create(new { paymentId = payment.Id, status = "Paid" })
            };
            message.Headers.Add("X-Bank-Webhook-Secret", configuration["Bank:WebhookSecret"] ?? "taxipark-bank-webhook");
            await client.SendAsync(message);
        }
        catch
        {
            // The return redirect is still enough to reconcile the payment.
        }
    }

    return string.IsNullOrWhiteSpace(payment.ReturnUrl)
        ? Results.Content("Оплата прошла. Вернитесь в приложение.", "text/html; charset=utf-8")
        : Results.Redirect(payment.ReturnUrl);
});

app.Run();

public sealed record CreatePaymentRequest(Guid OrderId, decimal Amount, string ReturnUrl, string? WebhookUrl);
public sealed record BankChargeRequest(string CardToken, decimal Amount, string Reference);
public sealed record BankPayoutRequest(Guid DriverId, decimal Amount, string Method, string Destination, string Reference);
public sealed record BankPaymentResponse(string Id, Guid OrderId, decimal Amount, string Status, string? PayUrl, string? CardToken, string? CardMask);
public sealed record BankOperationResponse(string Id, string Status);
