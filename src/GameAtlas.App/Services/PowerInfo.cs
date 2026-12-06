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

    /// <summary>(on battery, percent) — (false, null) on a desktop without a battery.</summary>
    public static (bool OnBattery, int? Percent) Battery()
    {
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

    /// <summary>"about 3 h 20 min left" while on battery, when Windows estimates it.</summary>
    public static string? TimeLeft()
    {
        try
        {
            if (PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent) return null;
            var t = PowerManager.RemainingDischargeTime;
            if (t <= TimeSpan.Zero || t > TimeSpan.FromDays(2)) return null;
            return t.TotalHours >= 1 ? $"about {(int)t.TotalHours} h {t.Minutes} min left" : $"about {Math.Max(1, t.Minutes)} min left";
        }
        catch (Exception) { return null; }
    }
}
