using System.Globalization;
using EFCore.NamingConventions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Abstractions;
using TaxiPark.Distance;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Hubs;
using TaxiPark.Web.Services;

// Coordinates and money are exchanged with JavaScript and the database in
// invariant format (dot decimals). The UI is still Russian.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Connection string 'DefaultConnection' is not configured. " +
        "Set ConnectionStrings__DefaultConnection in the environment or appsettings.Development.json.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options
        .UseNpgsql(connectionString)
        .UseSnakeCaseNamingConvention());

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<RussianIdentityErrorDescriber>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});

builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<CityService>();
builder.Services.AddScoped<LedgerService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<ChargeService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<DriverService>();
builder.Services.AddScoped<DispatchService>();
builder.Services.AddScoped<TicketService>();
builder.Services.AddScoped<PayoutService>();
builder.Services.AddScoped<DriverFinanceService>();
builder.Services.AddScoped<TrackingService>();
builder.Services.AddScoped<OrderPreviewService>();
builder.Services.AddScoped<GeocodingService>();
builder.Services.AddScoped<DriverRatingService>();
builder.Services.AddScoped<CustomerOrderPresentationService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IDistanceCalculator, DistanceCalculator>();
builder.Services.AddSingleton<SimulationService>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<DispatchBackgroundService>();

builder.Services.AddHttpClient<IBankGateway, HttpBankGateway>((services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var baseUrl = configuration["Bank:BaseUrl"] ?? "http://localhost:5099";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    var apiKey = configuration["Bank:ApiKey"] ?? "taxipark-bank-key";
    client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
});

builder.Services.AddHttpClient<IRoadRoutingService, OsrmRoadRoutingService>((services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var baseUrl = configuration["Routing:BaseUrl"] ?? "https://router.project-osrm.org/";
    client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
    client.Timeout = TimeSpan.FromSeconds(configuration.GetValue<int?>("Routing:TimeoutSeconds") ?? 5);
    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", configuration["Routing:UserAgent"] ?? "TaxiParkCourseProject/1.0");
});

builder.Services.AddHttpClient("Nominatim", client =>
{
    var baseUrl = builder.Configuration["Geocoding:BaseUrl"] ?? "https://nominatim.openstreetmap.org/";
    client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", builder.Configuration["Geocoding:UserAgent"] ?? "TaxiParkCourseProject/1.0 (educational project)");
});

builder.Services.AddControllersWithViews();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbInitializer.InitializeAsync(scope.ServiceProvider);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapHub<TrackingHub>("/hubs/tracking");

app.Run();
