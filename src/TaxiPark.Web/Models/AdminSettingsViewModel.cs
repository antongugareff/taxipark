using TaxiPark.Core.Domain;

namespace TaxiPark.Web.Models;

public sealed class AdminSettingsViewModel
{
    public List<SystemSetting> Settings { get; set; } = new();
    public List<SettingChange> Changes { get; set; } = new();
    public string? Error { get; set; }
    public string? Success { get; set; }
}
