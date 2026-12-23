using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Bank;

var builder = WebApplication.CreateBuilder(args);
var databasePath = builder.Configuration["Bank:DataFile"];
if (string.IsNullOrWhiteSpace(databasePath))
{
    databasePath = Path.Combine(builder.Environment.ContentRootPath, "bank-state.db");
}

builder.Services.AddDbContextFactory<BankDbContext>(options => options.UseSqlite($"Data Source={databasePath}"));
builder.Services.AddSingleton<BankStore>();
builder.Services.AddHttpClient();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login";
        options.AccessDeniedPath = "/Login";
        options.Cookie.Name = "TaxiParkMoney.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddRazorPages();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<BankDbContext>>();
    using var db = factory.CreateDbContext();
    if (!db.Database.EnsureCreated())
    {
        var connection = db.Database.GetDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'BankUsers'";
        var hasUsersTable = Convert.ToInt32(command.ExecuteScalar()) > 0;
        connection.Close();
        if (!hasUsersTable)
        {
            db.Database.EnsureDeleted();
            db.Database.EnsureCreated();
        }
    }

    BankSchemaUpgrader.Ensure(db);

    var password = Environment.GetEnvironmentVariable("Seed__DemoPassword") ?? "TaxiPark2026!";
    BankSeeder.Seed(db, password);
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

app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/api/payments", (CreatePaymentRequest request, BankStore store, HttpRequest httpRequest, IConfiguration configuration) =>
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
    return Results.Ok(new BankPaymentResponse(payment.Id, payment.OrderId, payment.Amount, payment.Status, url, null, null, 0m));
});

app.MapGet("/api/payments/{id}", (string id, BankStore store) =>
{
    var payment = store.FindPayment(id);
    return payment is null
        ? Results.NotFound()
        : Results.Ok(new BankPaymentResponse(payment.Id, payment.OrderId, payment.Amount, payment.Status, null, payment.CardToken, payment.CardMask, payment.CapturedAmount));
});

app.MapPost("/api/charges", (BankChargeRequest request, BankStore store) =>
{
    if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.CardToken))
    {
        return Results.BadRequest(new { error = "Invalid card token or amount" });
    }

    try
    {
        var transaction = store.AddCharge(request.CardToken, request.Amount, request.Reference);
        return Results.Ok(new BankOperationResponse(transaction.Id, "Paid"));
    }
    catch (BankOperationException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPost("/api/refunds", (BankChargeRequest request, BankStore store) =>
{
    if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.CardToken))
    {
        return Results.BadRequest(new { error = "Invalid card token or amount" });
    }

    try
    {
        var transaction = store.AddRefund(request.CardToken, request.Amount, request.Reference);
        return Results.Ok(new BankOperationResponse(transaction.Id, "Refunded"));
    }
    catch (BankOperationException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPost("/api/payouts", (BankPayoutRequest request, BankStore store) =>
{
    if (request.Amount <= 0)
    {
        return Results.BadRequest(new { error = "Amount must be positive" });
    }

    try
    {
        var payout = store.AddPayout(request.DriverId, request.DriverEmail, request.Amount, request.Method, request.Destination, request.Reference);
        return Results.Ok(new BankOperationResponse(payout.Id, "Paid"));
    }
    catch (BankOperationException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPost("/api/payments/{id}/capture", (string id, BankCaptureRequest request, BankStore store) =>
{
    try
    {
        var payment = store.CapturePayment(id, request.Amount);
        return payment is null
            ? Results.NotFound()
            : Results.Ok(new BankPaymentResponse(payment.Id, payment.OrderId, payment.Amount, payment.Status, null, payment.CardToken, payment.CardMask, payment.CapturedAmount));
    }
    catch (BankOperationException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPost("/api/payments/{id}/void", (string id, BankStore store) =>
{
    try
    {
        var payment = store.VoidPayment(id);
        return payment is null
            ? Results.NotFound()
            : Results.Ok(new BankPaymentResponse(payment.Id, payment.OrderId, payment.Amount, payment.Status, null, payment.CardToken, payment.CardMask, payment.CapturedAmount));
    }
    catch (BankOperationException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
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

    if (payment.Status == "Requires3DS")
    {
        return Results.Redirect($"/pay/{payment.Id}/3ds");
    }

    if (payment.Status is "Authorized" or "Captured" or "PartiallyCaptured" or "Paid")
    {
        var statusText = payment.Status == "Authorized"
            ? "Средства на карте удержаны. Списание произойдёт после завершения поездки."
            : "Оплата по заказу проведена.";
        var paidHtml = $"""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Оплата TaxiPark</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><div class="card mx-auto shadow-sm" style="max-width:520px"><div class="card-body p-4">
<h1 class="h4">Статус платежа</h1><p class="text-muted">{statusText}</p>
<div class="small text-muted mb-3">Заказ {payment.OrderId:N}, сумма {payment.Amount.ToString("0.00", CultureInfo.InvariantCulture)} ₽</div>
{(payment.ReturnUrl is null ? "" : $"<a class=\"btn btn-primary\" href=\"{payment.ReturnUrl}\">Вернуться в TaxiPark</a>")}
</div></div></div></body></html>
""";
        return Results.Content(paidHtml, "text/html; charset=utf-8");
    }

    if (payment.Status == "Voided")
    {
        var voidedHtml = $"""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Платёж отменён</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><div class="card mx-auto shadow-sm" style="max-width:520px"><div class="card-body p-4">
<h1 class="h4">Платёж отменён</h1><p class="text-muted">Средства не списаны.</p>
</div></div></div></body></html>
""";
        return Results.Content(voidedHtml, "text/html; charset=utf-8");
    }

    var html = $"""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Оплата TaxiPark</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><div class="card mx-auto shadow-sm" style="max-width:520px"><div class="card-body p-4">
<h1 class="h4">Оплата заказа</h1><p class="text-muted">Учебный банк TaxiPark. Данные карты не покидают тестовый стенд.</p>
<div class="display-6 my-3">{payment.Amount.ToString("0.00", CultureInfo.InvariantCulture)} ₽</div>
<form method="post" action="/pay/{payment.Id}">
<label class="form-label">Тестовая карта</label>
<input class="form-control mb-3" name="cardNumber" value="4111 1111 1111 1111" inputmode="numeric" autocomplete="cc-number" />
<button class="btn btn-primary w-100" type="submit">Продолжить</button>
</form>
<div class="small text-muted mt-3">Демо-карта: 4111 1111 1111 1111. Далее потребуется подтверждение 3DS. Списание произойдёт только после завершения поездки.</div>
</div></div></div></body></html>
""";
    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapPost("/pay/{id}", async (string id, HttpRequest request, BankStore store) =>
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
        return PaymentError(id, "Введите тестовый номер карты.");
    }

    try
    {
        store.Start3ds(payment.Id, cardNumber);
    }
    catch (BankOperationException exception)
    {
        return PaymentError(id, exception.Message);
    }

    return Results.Redirect($"/pay/{payment.Id}/3ds");
});

app.MapGet("/pay/{id}/3ds", (string id, BankStore store) =>
{
    var payment = store.FindPayment(id);
    if (payment is null)
    {
        return Results.NotFound();
    }

    if (payment.Status != "Requires3DS")
    {
        return Results.Redirect($"/pay/{payment.Id}");
    }

    var html = $"""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Подтверждение 3DS</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><div class="card mx-auto shadow-sm" style="max-width:520px"><div class="card-body p-4">
<h1 class="h4">Подтверждение операции</h1><p class="text-muted">Это имитация 3DS-подтверждения банка.</p>
<div class="display-6 my-3">{payment.Amount.ToString("0.00", CultureInfo.InvariantCulture)} ₽</div>
<div class="small text-muted mb-3">Карта {payment.CardMask ?? "—"}</div>
<form method="post" action="/pay/{payment.Id}/3ds">
<button class="btn btn-primary w-100" type="submit">Подтвердить 3DS</button>
</form>
<div class="small text-muted mt-3">После подтверждения сумма будет только удержана на карте. Реальное списание произойдёт после завершения поездки.</div>
</div></div></div></body></html>
""";
    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapPost("/pay/{id}/3ds", async (string id, BankStore store, IHttpClientFactory clientFactory, IConfiguration configuration) =>
{
    BankPayment? payment;
    try
    {
        payment = store.AuthorizePayment(id);
    }
    catch (BankOperationException exception)
    {
        return PaymentError(id, exception.Message);
    }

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
                Content = JsonContent.Create(new
                {
                    eventId = Guid.NewGuid().ToString("N"),
                    paymentId = payment.Id,
                    status = "Authorized",
                    amount = payment.Amount
                })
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
        ? Results.Content("Средства удержаны. Вернитесь в приложение.", "text/html; charset=utf-8")
        : Results.Redirect(payment.ReturnUrl);
});

app.MapRazorPages();

app.Run();

static IResult PaymentError(string paymentId, string message)
{
    var html = $"""
<!doctype html><html lang="ru"><head><meta charset="utf-8"><title>Ошибка оплаты</title>
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.3/dist/css/bootstrap.min.css"></head>
<body class="bg-light"><div class="container py-5"><div class="alert alert-danger mx-auto" style="max-width:520px">{System.Net.WebUtility.HtmlEncode(message)}</div>
<div class="mx-auto" style="max-width:520px"><a class="btn btn-outline-secondary" href="/pay/{paymentId}">Вернуться к оплате</a></div></div></body></html>
""";
    return Results.Content(html, "text/html; charset=utf-8", statusCode: 400);
}

public sealed record CreatePaymentRequest(Guid OrderId, decimal Amount, string ReturnUrl, string? WebhookUrl);
public sealed record BankCaptureRequest(decimal Amount);
public sealed record BankChargeRequest(string CardToken, decimal Amount, string Reference);
public sealed record BankPayoutRequest(Guid DriverId, string? DriverEmail, decimal Amount, string Method, string Destination, string Reference);
public sealed record BankPaymentResponse(string Id, Guid OrderId, decimal Amount, string Status, string? PayUrl, string? CardToken, string? CardMask, decimal CapturedAmount);
public sealed record BankOperationResponse(string Id, string Status);
