namespace GameAtlas.Core.Analytics;

/// <summary>One achievement of a game, as the store reports it (#76, #77). <paramref name="Icon"/>: its picture's address (#453).</summary>
public sealed record Achievement(string Id, string Name, bool Unlocked, DateTimeOffset? UnlockedAt, double? GlobalPercent = null, string? Icon = null);

/// <summary>A game's achievements, fetched from the store and saved, so Analytics works offline.</summary>
public sealed record GameAchievements(string GameId, IReadOnlyList<Achievement> List, DateTimeOffset FetchedAt)
{
    public int Unlocked => List.Count(a => a.Unlocked);
    public int Total => List.Count;
}

/// <summary>
/// One play session, recorded by Game Atlas (#79, #80): from the launch until Game Atlas is in front again.
/// Battery is the percentage at each end, when the device has one; OnBattery is whether it was unplugged throughout.
/// Profile is Windows' power mode at the start (Best performance, Balanced, Best power efficiency).
/// </summary>
public sealed record PlaySession(string GameId, DateTimeOffset Start, DateTimeOffset End, bool OnBattery, int? BatteryStart, int? BatteryEnd, string? Profile = null)
{
    public TimeSpan Length => End > Start ? End - Start : TimeSpan.Zero;

    /// <summary>Percentage points per hour, when it was played on battery for at least 10 minutes.</summary>
    public double? DrainPerHour => OnBattery && BatteryStart is { } a && BatteryEnd is { } b && a >= b && Length >= TimeSpan.FromMinutes(10)
        ? (a - b) / Length.TotalHours
        : null;
}

/// <summary>Where a game stands (#77). Completed is kept for 100 % of achievements.</summary>
public enum PlayStatus { NotStarted, Playing, Beaten, Completed, Abandoned, NotTracked }

public static class PlayStatusText
{
    public static string Display(this PlayStatus s) => s switch
    {
        PlayStatus.NotStarted => "Not started",
        PlayStatus.Playing => "Playing",
        PlayStatus.Beaten => "Beaten",
        PlayStatus.Completed => "Completed",
        PlayStatus.Abandoned => "Abandoned",
        _ => "Not tracked",
    };
}

/// <summary>
/// A game's progress (#77). Completion is the share of achievements (never above 1). ToFirstEnding is 0..1 and
/// comes from chapter achievements, or from play time against a main-story estimate (then <see cref="Estimated"/>).
/// </summary>
public sealed record GameProgress(
    string GameId,
    string Title,
    PlayStatus Status,
    int Minutes,
    double? Completion,
    int AchievementsUnlocked,
    int AchievementsTotal,
    int EndingsFound,
    int EndingsTotal,
    int? Chapter,
    int? Chapters,
    double? ToFirstEnding,
    bool Estimated,
    bool MultiplayerOnly);

/// <summary>Battery health from Windows' own battery report (#79). Capacities in mWh.</summary>
public sealed record BatteryHealth(
    long DesignCapacity,
    long FullChargeCapacity,
    int? CycleCount,
    IReadOnlyList<(DateOnly Month, double Health)> ByMonth,
    IReadOnlyList<BatteryUsage> Usage)
{
    /// <summary>Full-charge capacity against design capacity, at most 1.</summary>
    public double Health => DesignCapacity > 0 ? Math.Min(1, (double)FullChargeCapacity / DesignCapacity) : 0;
}

/// <summary>A stretch of the battery report's recent usage: on battery or plugged in, and the charge at its start.</summary>
public sealed record BatteryUsage(DateTimeOffset Start, DateTimeOffset End, bool PluggedIn, double ChargeFraction)
{
    public TimeSpan Length => End > Start ? End - Start : TimeSpan.Zero;
}
