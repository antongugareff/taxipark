using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TaxiPark.Core.Domain;
using TaxiPark.Web.Models;
using TaxiPark.Web.Services;

namespace TaxiPark.Web.Controllers;

public class HomeController : Controller
{
    private readonly SettingsService _settings;

    public HomeController(SettingsService settings)
    {
        _settings = settings;
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.DriverContactPhone = await _settings.GetStringAsync(SettingsKeys.DriverContactPhone);
        ViewBag.DriverContactEmail = await _settings.GetStringAsync(SettingsKeys.DriverContactEmail);
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
