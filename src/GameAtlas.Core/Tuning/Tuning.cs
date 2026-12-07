using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAtlas.Core.Tuning;

/// <summary>Average frame rate and 1 % low from frame times (#98).</summary>
public readonly record struct FrameStats(double AverageFps, double OnePercentLow, int Frames, double Seconds)
{
    /// <summary>
    /// From frame-to-frame times in milliseconds: average fps is frames ÷ time; the 1 % low is the frame rate of the
    /// slowest 1 % of frames (the average of their times), as PresentMon and most overlays report it.
    /// </summary>
    public static FrameStats From(IReadOnlyList<double> frameMs)
    {
        var valid = frameMs.Where(t => t is > 0 and < 1000).ToArray();
        if (valid.Length == 0) return default;
        var total = valid.Sum();
        var slowest = valid.OrderByDescending(t => t).Take(Math.Max(1, valid.Length / 100)).Average();
        return new FrameStats(1000.0 * valid.Length / total, 1000.0 / slowest, valid.Length, total / 1000);
    }
}

/// <summary>
/// One play session's frame-rate summary (#98), saved once per session: the profile's power limit (the TDP Game Atlas's
/// profile set, not measured power), Windows' power mode, battery or plugged in, and the driver/BIOS it ran on.
/// </summary>
public sealed record FrameLog(
    string GameId,
    DateTimeOffset Start,
    bool OnBattery,
    int? TdpWatts,
    string? PowerMode,
    double AverageFps,
    double OnePercentLow,
    double Seconds,
    string? Platform = null,
    bool AutoTest = false);

/// <summary>What the player is tuning for (#97).</summary>
public enum TuningGoal { LongestBattery, Balanced, BestPerformance }

/// <summary>Frame rate at one power limit, from all play at that limit.</summary>
public sealed record TdpPoint(int Watts, double AverageFps, double OnePercentLow, double Hours, double? DrainPerHour);

/// <summary>How sure a result is, from how much play it's based on.</summary>
public enum Confidence { Low, Medium, High }

/// <summary>A per-game recommendation (#97).</summary>
public sealed record TuningResult(
    IReadOnlyList<TdpPoint> Points,
    TdpPoint? Recommended,
    int FrameCap,
    double Hours,
    Confidence Confidence,
    string? Limit,
    bool Stale);

/// <summary>
/// Game Tuning (#97): frame rate by power limit from the player's own sessions, and the power limit for a goal.
/// Balanced is the lowest limit within about 10 % of the peak frame rate whose 1 % lows hold 30 fps; Longest battery
/// the lowest limit whose 1 % lows hold 30 fps; Best performance the lowest limit within 2 % of the peak.
/// Battery and plugged-in play are kept apart. Limits are clamped to what the device supports.
/// </summary>
public static class TuningAdvisor
{
    public static IReadOnlyList<TdpPoint> Points(IEnumerable<FrameLog> logs, string gameId, bool onBattery, string? platform = null) =>
        logs.Where(l => l.GameId == gameId && l.OnBattery == onBattery && l.TdpWatts is > 0 && l.Seconds >= 60)
            .GroupBy(l => l.TdpWatts!.Value)
            .Select(g =>
            {
                var secs = g.Sum(l => l.Seconds);
                return new TdpPoint(g.Key,
                    g.Sum(l => l.AverageFps * l.Seconds) / secs,
                    g.Sum(l => l.OnePercentLow * l.Seconds) / secs,
                    secs / 3600, null);
            })
            .OrderBy(p => p.Watts)
            .ToList();

    /// <summary>
    /// The frame cap to suggest (#97): a cap that divides the screen's refresh rate (or 40/45 on 90 Hz and up, which VRR
    /// keeps smooth), the highest one at or just above the average frame rate, so the game sits on it.
    /// </summary>
    public static int Cap(double averageFps, int refreshHz)
    {
        var caps = new[] { refreshHz, refreshHz / 2, refreshHz / 3, refreshHz / 4 }.Where(c => c >= 30).ToList();
        if (refreshHz >= 90) caps.AddRange([40, 45]);
        var ordered = caps.Distinct().OrderByDescending(c => c).ToList();
        foreach (var c in ordered) if (c <= averageFps * 1.06) return c;
        return ordered.Count > 0 ? ordered[^1] : 30;
    }

    public static TuningResult Recommend(IReadOnlyList<TdpPoint> points, TuningGoal goal, int refreshHz, (int Min, int Max) range, bool stale = false)
    {
        var usable = points.Where(p => p.Watts >= range.Min && p.Watts <= range.Max).ToList();
        var hours = points.Sum(p => p.Hours);
        var confidence = hours >= 4 && usable.Count >= 3 ? Confidence.High : hours >= 1 && usable.Count >= 2 ? Confidence.Medium : Confidence.Low;
        if (usable.Count == 0) return new TuningResult(points, null, Cap(0, refreshHz), hours, confidence, null, stale);
        var peak = usable.Max(p => p.AverageFps);
        TdpPoint pick;
        switch (goal)
        {
            case TuningGoal.BestPerformance:
                pick = usable.First(p => p.AverageFps >= peak * 0.98);
                break;
            case TuningGoal.LongestBattery:
            {
                var floor = Math.Min(30, usable.Max(p => p.OnePercentLow));
                pick = usable.FirstOrDefault(p => p.OnePercentLow >= floor * 0.95) ?? usable[0];
                break;
            }
            default:
            {
                // Within about 10 % of the peak, with 1 % lows that hold 30 fps.
                var near = usable.Where(p => p.AverageFps >= peak * 0.88).ToList();
                pick = near.FirstOrDefault(p => p.OnePercentLow >= 30) ?? near[0];
                break;
            }
        }
        var cap = Cap(pick.AverageFps, refreshHz);
        // Where gains stop: the first limit after which more power adds under 3 %.
        string? limit = null;
        for (var i = 1; i < usable.Count; i++)
            if (usable.Skip(i).All(p => p.AverageFps < usable[i].AverageFps * 1.03) && i < usable.Count - 1)
            {
                limit = $"Gains stop past {usable[i].Watts} W; more power barely helps this game there.";
                break;
            }
        return new TuningResult(points, pick, cap, hours, confidence, limit, stale);
    }

    /// <summary>Play time on a full charge at a drain in % per hour.</summary>
    public static TimeSpan? BatteryLife(double? drainPerHour) =>
        drainPerHour is { } d && d > 0 ? TimeSpan.FromHours(100 / d) : null;

    public static string Duration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{t.Minutes}m";

    /// <summary>
    /// Battery drain at a power limit when it hasn't been measured: power scales roughly with the limit plus a fixed
    /// base for the screen and the rest of the device.
    /// </summary>
    public static double EstimateDrain(int watts, double batteryWh, double baseWatts = 4) =>
        batteryWh > 0 ? (watts + baseWatts) / batteryWh * 100 : 0;
}

/// <summary>A game's saved Tuning profile (#97): what the player chose, per battery / plugged in.</summary>
public sealed record TuningProfile(int TdpWatts, int FrameCap, string Upscaling, string RenderResolution, TuningGoal Goal, DateTimeOffset SetAt);

/// <summary>Frame logs (#98), saved in the data folder once per session. Never uploaded.</summary>
public sealed class FrameLogStore(string file)
{
    private List<FrameLog>? _logs;
    public IReadOnlyList<FrameLog> All => _logs ??= Load();

    private List<FrameLog> Load()
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllText(file), TuningJson.Default.ListFrameLog) ?? [] : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public void Add(FrameLog log)
    {
        var list = (_logs ??= Load());
        list.Add(log);
        if (list.Count > 2000) list.RemoveRange(0, list.Count - 2000);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(list, TuningJson.Default.ListFrameLog));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(List<FrameLog>))]
internal sealed partial class TuningJson : JsonSerializerContext;

/// <summary>
/// What each handheld supports (#97): its power-limit range, and where its maker's app sets the limit. Windows has no
/// standard way to set a TDP without a kernel driver, which Game Atlas doesn't install, so the limit is set there.
/// </summary>
public static class TuningDevice
{
    public static (int Min, int Max) Range(string? handheld) => handheld switch
    {
        "ROG Ally" => (7, 30),
        "ROG Ally X" => (7, 30),
        "ROG Xbox Ally" or "ROG Xbox Ally X" => (7, 35),
        "Legion Go" => (5, 30),
        "MSI Claw" => (8, 35),
        _ => (5, 30),
    };

    /// <summary>Where to set the power limit and frame cap on this handheld.</summary>
    public static IReadOnlyList<string> Steps(string? handheld, int watts, int cap) => handheld switch
    {
        "ROG Ally" or "ROG Ally X" or "ROG Xbox Ally" or "ROG Xbox Ally X" =>
        [
            $"Press the Command Center button, then Operating mode › Manual, and set the power limit to {watts} W.",
            $"Armoury Crate SE › Settings › Frame rate limiter: {cap} fps (VRR is on by default).",
        ],
        "Legion Go" =>
        [
            $"Open Legion Space (Legion R button) › Thermal mode › Custom, and set the power limit to {watts} W.",
            $"Legion Space › Settings › Frame rate limit: {cap} fps.",
        ],
        "MSI Claw" =>
        [
            $"Open MSI Center M › User scenario › Manual, and set the power limit to {watts} W.",
            $"Intel Graphics Software › Frame rate limiter: {cap} fps.",
        ],
        _ =>
        [
            $"Set the power limit (TDP) to {watts} W in your device maker's app.",
            $"Cap the frame rate at {cap} fps in your graphics driver's settings.",
        ],
    };
}

/// <summary>Sample frame logs for --demo screenshots (#97): seven power limits, 6.2 h on battery.</summary>
public static class DemoTuning
{
    public static IReadOnlyList<FrameLog> Logs(string gameId)
    {
        (int W, double Fps, double Low, double Hours)[] data =
            [(8, 31, 25, 0.5), (10, 38, 32, 0.7), (12, 44, 38, 1.4), (15, 48, 41, 0.9), (18, 49, 42, 1.6), (22, 50, 42, 0.6), (25, 50, 43, 0.5)];
        var start = new DateTimeOffset(2026, 11, 1, 20, 0, 0, TimeSpan.Zero);
        return data.Select((d, i) => new FrameLog(gameId, start.AddDays(i), true, d.W, "Balanced", d.Fps, d.Low, d.Hours * 3600)).ToList();
    }
}
