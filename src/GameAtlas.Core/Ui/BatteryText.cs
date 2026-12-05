namespace GameAtlas.Core.Ui;

/// <summary>Battery wording for the top bar and the Device drawer (#20, #24).</summary>
public static class BatteryText
{
    /// <summary>At or below this percentage the battery icon turns amber.</summary>
    public const int LowPercent = 20;

    public static bool IsLow(int percent, bool charging) => !charging && percent <= LowPercent;

    /// <summary>"About 2 h 10 min left", rounded to 5 minutes; null when unknown or charging.</summary>
    public static string? TimeLeft(TimeSpan? remaining, bool charging)
    {
        if (charging || remaining is not { } r || r <= TimeSpan.Zero || r > TimeSpan.FromHours(48)) return null;
        var minutes = (int)Math.Max(5, Math.Round(r.TotalMinutes / 5) * 5);
        var h = minutes / 60;
        var m = minutes % 60;
        return h == 0 ? $"About {m} min left" : m == 0 ? $"About {h} h left" : $"About {h} h {m} min left";
    }

    /// <summary>Estimated time left from the battery's remaining energy and current discharge rate.</summary>
    public static TimeSpan? Estimate(int? remainingMilliwattHours, int? chargeRateMilliwatts)
    {
        if (remainingMilliwattHours is not int left || chargeRateMilliwatts is not int rate || rate >= 0) return null;
        return TimeSpan.FromHours(left / (double)-rate);
    }
}
