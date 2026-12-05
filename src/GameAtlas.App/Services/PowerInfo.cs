using Windows.Devices.Power;
using Windows.System.Power;

namespace GameAtlas.App.Services;

/// <summary>Battery and battery-saver state, read on demand (nothing polls).</summary>
public static class PowerInfo
{
    public static bool BatterySaver
    {
        get
        {
            try { return PowerManager.EnergySaverStatus == EnergySaverStatus.On; }
            catch (Exception) { return false; }
        }
    }

    public sealed record BatteryStatusInfo(int Percent, bool Charging, bool OnBattery, TimeSpan? TimeLeft);

    private static BatteryStatusInfo? _demo;

    public static event Action? DemoChanged;

    /// <summary>--demo (CI screenshots): a pretend battery, since the runner has none.</summary>
    public static void UseDemoBattery()
    {
        _demo = new BatteryStatusInfo(76, false, true, TimeSpan.FromMinutes(131));
        DemoChanged?.Invoke();
    }

    /// <summary>Percentage, charging state and estimated time left; null on a desktop without a battery.</summary>
    public static BatteryStatusInfo? Status()
    {
        if (_demo is not null) return _demo;
        try
        {
            var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            if (report.FullChargeCapacityInMilliwattHours is not > 0 || report.RemainingCapacityInMilliwattHours is null) return null;
            var pct = Math.Clamp((int)Math.Round(100.0 * report.RemainingCapacityInMilliwattHours.Value / report.FullChargeCapacityInMilliwattHours.Value), 0, 100);
            var charging = report.Status == BatteryStatus.Charging;
            return new BatteryStatusInfo(pct, charging, report.Status == BatteryStatus.Discharging,
                GameAtlas.Core.Ui.BatteryText.Estimate(report.RemainingCapacityInMilliwattHours, report.ChargeRateInMilliwatts));
        }
        catch (Exception) { return null; }
    }

    /// <summary>(on battery, percent) — (false, null) on a desktop without a battery.</summary>
    public static (bool OnBattery, int? Percent) Battery()
    {
        if (_demo is not null) return (_demo.OnBattery, _demo.Percent);
        try
        {
            var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            if (report.FullChargeCapacityInMilliwattHours is not > 0 || report.RemainingCapacityInMilliwattHours is null) return (false, null);
            var pct = (int)Math.Round(100.0 * report.RemainingCapacityInMilliwattHours.Value / report.FullChargeCapacityInMilliwattHours.Value);
            return (report.Status == BatteryStatus.Discharging, Math.Clamp(pct, 0, 100));
        }
        catch (Exception)
        {
            return (false, null);
        }
    }
}
