using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaxiPark.Core.Domain;
using TaxiPark.Infrastructure.Persistence;

namespace TaxiPark.Web.Services;

public sealed class SettingsService
{
    private readonly AppDbContext _db;

    public SettingsService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<string> GetStringAsync(string key)
    {
        var setting = await _db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(item => item.Key == key);
        if (setting is not null)
        {
            return setting.Value;
        }

        return SettingsDefaults.Values.TryGetValue(key, out var fallback) ? fallback.Value : string.Empty;
    }

    public async Task<int> GetIntAsync(string key)
        => int.Parse(await GetStringAsync(key), CultureInfo.InvariantCulture);

    public async Task<decimal> GetDecimalAsync(string key)
        => decimal.Parse(await GetStringAsync(key), CultureInfo.InvariantCulture);

    public async Task<string> GetCityBoundaryAsync()
        => await GetStringAsync(SettingsKeys.CityBoundaryGeoJson);

    public async Task<List<SystemSetting>> GetAllAsync()
        => await _db.SystemSettings.OrderBy(setting => setting.Key).ToListAsync();

    public Task<List<SettingChange>> GetRecentChangesAsync(int take = 50)
        => _db.SettingChanges
            .OrderByDescending(change => change.ChangedAtUtc)
            .Take(take)
            .ToListAsync();

    public async Task SetValueAsync(string key, string value, Guid? userId, string? changedByName = null)
    {
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(item => item.Key == key);
        var oldValue = setting?.Value;
        if (setting is null)
        {
            setting = new SystemSetting
            {
                Key = key,
                Value = value,
                Description = SettingsDefaults.Values.TryGetValue(key, out var fallback) ? fallback.Description : null
            };
            _db.SystemSettings.Add(setting);
        }

        if (string.Equals(oldValue, value, StringComparison.Ordinal))
        {
            return;
        }

        setting.Value = value;
        setting.UpdatedAtUtc = DateTimeOffset.UtcNow;
        setting.UpdatedByUserId = userId;
        _db.SettingChanges.Add(new SettingChange
        {
            Key = key,
            OldValue = oldValue,
            NewValue = value,
            ChangedByUserId = userId,
            ChangedByName = changedByName,
            ChangedAtUtc = setting.UpdatedAtUtc
        });
    }

    public async Task<OrderPolicySnapshot> GetOrderPolicyAsync()
        => new(
            WaitFreeMinutes: await GetIntAsync(SettingsKeys.WaitFreeMinutes),
            WaitPaidMinutes: await GetIntAsync(SettingsKeys.WaitPaidMinutes),
            WaitInitialPercent: await GetDecimalAsync(SettingsKeys.WaitInitialPercent),
            WaitStepPercent: await GetDecimalAsync(SettingsKeys.WaitStepPercent),
            WaitMaxPercent: await GetDecimalAsync(SettingsKeys.WaitMaxPercent),
            AutoCancelMinutes: await GetIntAsync(SettingsKeys.AutoCancelMinutes),
            BoostStep: await GetIntAsync(SettingsKeys.BoostStep),
            BoostMaxPercent: await GetDecimalAsync(SettingsKeys.BoostMaxPercent),
            CancelDistanceThresholdPercent: await GetDecimalAsync(SettingsKeys.CancelDistanceThresholdPercent),
            CancelFeePercent: await GetDecimalAsync(SettingsKeys.CancelFeePercent),
            AverageSpeedKmh: await GetIntAsync(SettingsKeys.AverageSpeedKmh),
            DriverSharePercent: await GetDecimalAsync(SettingsKeys.DriverSharePercent),
            AcquiringFeePercent: await GetDecimalAsync(SettingsKeys.AcquiringFeePercent));

    public async Task<FinePolicySnapshot> GetFinePolicyAsync()
        => new(
            LateCancel: await GetDecimalAsync(SettingsKeys.DriverFineLateCancel),
            NoShow: await GetDecimalAsync(SettingsKeys.DriverFineNoShow),
            Abort: await GetDecimalAsync(SettingsKeys.DriverFineAbort),
            FreezeHours: await GetIntAsync(SettingsKeys.FreezeHours),
            TicketHours: await GetIntAsync(SettingsKeys.TicketHours));
}

public sealed record OrderPolicySnapshot(
    int WaitFreeMinutes,
    int WaitPaidMinutes,
    decimal WaitInitialPercent,
    decimal WaitStepPercent,
    decimal WaitMaxPercent,
    int AutoCancelMinutes,
    int BoostStep,
    decimal BoostMaxPercent,
    decimal CancelDistanceThresholdPercent,
    decimal CancelFeePercent,
    int AverageSpeedKmh,
    decimal DriverSharePercent,
    decimal AcquiringFeePercent);

public sealed record FinePolicySnapshot(
    decimal LateCancel,
    decimal NoShow,
    decimal Abort,
    int FreezeHours,
    int TicketHours);
