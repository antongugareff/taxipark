using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
using TaxiPark.Infrastructure.Identity;
using TaxiPark.Infrastructure.Persistence;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

[Authorize(Roles = RoleNames.Admin)]
public sealed class AdminController : Controller
{
    private readonly DriverService _drivers;
    private readonly TrackingService _tracking;
    private readonly SimulationService _simulation;
    private readonly IDistanceCalculator _distanceCalculator;
    private readonly OrderService _orders;
    private readonly SettingsService _settings;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AppDbContext _db;

    public AdminController(
        DriverService drivers,
        TrackingService tracking,
        SimulationService simulation,
        IDistanceCalculator distanceCalculator,
        OrderService orders,
        SettingsService settings,
        UserManager<ApplicationUser> users,
        AppDbContext db)
    {
        _drivers = drivers;
        _tracking = tracking;
        _simulation = simulation;
        _distanceCalculator = distanceCalculator;
        _orders = orders;
        _settings = settings;
        _users = users;
        _db = db;
    }

    public IActionResult Index() => View();

    public async Task<IActionResult> Orders() => View(await _orders.GetRecentOrdersAsync(100));

    public async Task<IActionResult> Tariffs()
        => View(await _db.Tariffs.OrderBy(tariff => tariff.BaseFee).ToListAsync());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTariff(Guid id, decimal baseFee, decimal perKmRate, bool isActive)
    {
        var tariff = await _db.Tariffs.FirstOrDefaultAsync(item => item.Id == id);
        if (tariff is null)
        {
            return NotFound();
        }

        if (baseFee < 0 || perKmRate < 0)
        {
            TempData["Error"] = "Ставки не могут быть отрицательными.";
            return RedirectToAction(nameof(Tariffs));
        }

        tariff.BaseFee = baseFee;
        tariff.PerKmRate = perKmRate;
        tariff.IsActive = isActive;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Тариф сохранён.";
        return RedirectToAction(nameof(Tariffs));
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
        => View(new AdminSettingsViewModel
        {
            Settings = await _settings.GetAllAsync(),
            Changes = await _settings.GetRecentChangesAsync()
        });

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSettings(Dictionary<string, string> values)
    {
        var user = await _users.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        var current = await _settings.GetAllAsync();
        var numericKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            SettingsKeys.WaitFreeMinutes,
            SettingsKeys.WaitPaidMinutes,
            SettingsKeys.WaitInitialPercent,
            SettingsKeys.WaitStepPercent,
            SettingsKeys.WaitMaxPercent,
            SettingsKeys.CancelDistanceThresholdPercent,
            SettingsKeys.CancelFeePercent,
            SettingsKeys.BoostStep,
            SettingsKeys.BoostMaxPercent,
            SettingsKeys.OfferSeconds,
            SettingsKeys.NoDriverWaitMinutes,
            SettingsKeys.AutoCancelMinutes,
            SettingsKeys.FreezeHours,
            SettingsKeys.TicketHours,
            SettingsKeys.DriverFineLateCancel,
            SettingsKeys.DriverFineNoShow,
            SettingsKeys.DriverFineAbort,
            SettingsKeys.OfferPositionMaxAgeSeconds,
            SettingsKeys.PayoutMin,
            SettingsKeys.PayoutMax,
            SettingsKeys.PayoutIntervalMinutes,
            SettingsKeys.PaymentTimeoutMinutes,
            SettingsKeys.AverageSpeedKmh
        };

        foreach (var key in numericKeys)
        {
            if (values.TryGetValue(key, out var raw) && !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            {
                TempData["Error"] = $"Значение {key} должно быть числом.";
                return RedirectToAction(nameof(Settings));
            }
        }

        foreach (var setting in current)
        {
            if (values.TryGetValue(setting.Key, out var value) &&
                !string.Equals(setting.Value, value, StringComparison.Ordinal))
            {
                await _settings.SetValueAsync(setting.Key, value, user.Id, user.FullName);
            }
        }

        await _orders.SaveAsync();
        TempData["Success"] = "Настройки сохранены. Новые значения применяются к новым событиям.";
        return RedirectToAction(nameof(Settings));
    }

    [HttpGet]
    public async Task<IActionResult> TestPanel()
    {
        var model = new TestPanelViewModel();
        await PopulateTestPanelAsync(model);
        model.DistanceResults = _distanceCalculator.CalculateAll(
            new GeoPoint(model.Calculator.FromLatitude, model.Calculator.FromLongitude),
            new GeoPoint(model.Calculator.ToLatitude, model.Calculator.ToLongitude));

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Calculate(DistanceCalculatorInput input)
    {
        var model = new TestPanelViewModel
        {
            Calculator = input
        };
        await PopulateTestPanelAsync(model);

        if (ModelState.IsValid)
        {
            try
            {
                model.DistanceResults = _distanceCalculator.CalculateAll(
                    new GeoPoint(input.FromLatitude, input.FromLongitude),
                    new GeoPoint(input.ToLatitude, input.ToLongitude));
            }
            catch (ArgumentOutOfRangeException exception)
            {
                ModelState.AddModelError(string.Empty, exception.Message);
            }
        }

        return View("TestPanel", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartSimulation(SimulationStartViewModel input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Проверьте параметры симуляции.";
            return RedirectToAction(nameof(TestPanel));
        }

        try
        {
            await _simulation.StartAsync(new SimulationRequest(
                input.DriverId,
                input.StartLatitude,
                input.StartLongitude,
                input.EndLatitude,
                input.EndLongitude,
                input.SpeedKmh,
                input.IntervalSeconds));

            TempData["Success"] = "Симуляция запущена.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(TestPanel));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult StopSimulation(Guid driverId)
    {
        TempData[_simulation.Stop(driverId) ? "Success" : "Error"] =
            _simulation.IsRunning(driverId) ? "Симуляция остановлена." : "Симуляция для водителя не запущена.";

        return RedirectToAction(nameof(TestPanel));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetOnline(Guid userId, bool isOnline)
    {
        try
        {
            await _drivers.SetOnlineAsync(userId, isOnline);
            TempData["Success"] = isOnline ? "Водитель выведен на линию." : "Водитель снят с линии.";
        }
        catch (InvalidOperationException exception)
        {
            TempData["Error"] = exception.Message;
        }

        return RedirectToAction(nameof(TestPanel));
    }

    private async Task PopulateTestPanelAsync(TestPanelViewModel model)
    {
        model.Drivers = await _drivers.GetDriverOptionsAsync();
        model.OnlinePositions = await _tracking.GetLatestPositionsAsync();
        model.ActiveSimulationDriverIds = _simulation.ActiveDriverIds.ToArray();
        model.Simulation ??= new SimulationStartViewModel();

        if (model.Simulation.DriverId == Guid.Empty)
        {
            var preferredDriver = model.Drivers.FirstOrDefault(driver => driver.IsOnline) ?? model.Drivers.FirstOrDefault();
            if (preferredDriver is not null)
            {
                model.Simulation.DriverId = preferredDriver.DriverId;
            }
        }
    }
}
