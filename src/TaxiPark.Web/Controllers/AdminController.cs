using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Abstractions;
using TaxiPark.Core.Domain;
using TaxiPark.Core.Security;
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

    public AdminController(
        DriverService drivers,
        TrackingService tracking,
        SimulationService simulation,
        IDistanceCalculator distanceCalculator)
    {
        _drivers = drivers;
        _tracking = tracking;
        _simulation = simulation;
        _distanceCalculator = distanceCalculator;
    }

    public IActionResult Index() => View();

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
