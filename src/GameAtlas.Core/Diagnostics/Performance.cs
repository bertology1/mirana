using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAtlas.Core.Diagnostics;

/// <summary>#315: whether a number was taken on battery or plugged in; every measure is kept for both.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PowerSource>))]
public enum PowerSource { Battery, PluggedIn }

/// <summary>#315: one measure Game Atlas takes of itself on the device.</summary>
public sealed record PerfMeasure(string Id, string Name, string Unit, double Target, string How)
{
    /// <summary>Every target here is a ceiling: lower is better.</summary>
    public bool Meets(double value) => value <= Target;
}

/// <summary>#315: one number, as measured.</summary>
public sealed record PerfResult(string Measure, PowerSource Power, double Value, DateTimeOffset At, string? Note = null);

/// <summary>
/// #315: what Game Atlas measures of itself on the device, and the proposed target for each (to agree after the first
/// numbers come in). Measured by Game Atlas itself, in the Release build, with nothing extra installed.
/// </summary>
public static class Performance
{
    public const string ColdStart = "cold-start", WarmStart = "warm-start", Resume = "resume",
        IdleCpu = "idle-cpu", IdlePrivate = "idle-private", IdleWorkingSet = "idle-working-set",
        ScrollSlow = "scroll-slow", ScrollWorst = "scroll-worst",
        SyncTime = "sync-time", SyncPeak = "sync-peak",
        GameCpu = "game-cpu", GameWorkingSet = "game-working-set";

    /// <summary>A frame slower than this misses a refresh at 60 Hz.</summary>
    public const double FrameBudgetMs = 1000.0 / 60;

    public static readonly IReadOnlyList<PerfMeasure> Measures =
    [
        new(ColdStart, "Cold start (first start after a restart) to Home", "s", 3, "From the process starting to Home drawn with the first tile focused."),
        new(WarmStart, "Warm start to Home", "s", 1.5, "The same, for a start that isn't the first since the device started."),
        new(Resume, "Resume from sleep to Home", "s", 1, "From Windows resuming to the first frame drawn with Game Atlas in front."),
        new(IdleCpu, "Idle on Home: CPU", "%", 2, "10 s sampled after 60 s on Home with nothing pressed (share of all cores)."),
        new(IdlePrivate, "Idle on Home: private memory", "MB", 300, "Private bytes at the end of that sample."),
        new(IdleWorkingSet, "Idle on Home: working set", "MB", 350, "Working set at the end of that sample."),
        new(ScrollSlow, "Scrolling: frames over 16.7 ms", "%", 2, "While a direction is held on Home or in the Library."),
        new(ScrollWorst, "Scrolling: slowest frame", "ms", 50, "The single slowest frame of that hold."),
        new(SyncTime, "Library sync", "s", 60, "Time for a full sync (details and store art; SteamGridDB art comes after)."),
        new(SyncPeak, "Library sync: peak working set", "MB", 600, "The highest working set during the sync."),
        new(GameCpu, "While a game runs: CPU", "%", 0.5, "10 s sampled after 60 s with a game in front."),
        new(GameWorkingSet, "While a game runs: working set", "MB", 250, "Working set at the end of that sample."),
    ];

    public static PerfMeasure? Find(string id) => Measures.FirstOrDefault(m => m.Id == id);

    /// <summary>A share of the whole processor: CPU time used over the wall time, across every core.</summary>
    public static double CpuPercent(TimeSpan cpuUsed, TimeSpan wall, int cores) =>
        wall <= TimeSpan.Zero || cores <= 0 ? 0 : Math.Round(cpuUsed.TotalMilliseconds / wall.TotalMilliseconds / cores * 100, 2);

    public static double Megabytes(long bytes) => Math.Round(bytes / (1024.0 * 1024), 1);

    /// <summary>A start is cold when it's the first since the device started (the marker holds that boot's time).</summary>
    public static bool IsColdStart(DateTimeOffset boot, DateTimeOffset? lastStartBoot) =>
        lastStartBoot is not { } last || Math.Abs((boot - last).TotalSeconds) > 30;

    /// <summary>Frame times of a held direction: share over the 60 Hz budget, and the slowest. Null if too short to say.</summary>
    public static (double SlowPercent, double WorstMs, int Frames)? Frames(IReadOnlyList<double> frameMs)
    {
        if (frameMs.Count < 30) return null;
        var slow = frameMs.Count(f => f > FrameBudgetMs + 0.5); // half a millisecond of timer noise
        return (Math.Round(slow * 100.0 / frameMs.Count, 1), Math.Round(frameMs.Max(), 1), frameMs.Count);
    }

    public static string Format(double value, string unit) => unit switch
    {
        "s" => value.ToString("0.00", CultureInfo.InvariantCulture) + " s",
        "%" => value.ToString("0.0#", CultureInfo.InvariantCulture) + "%",
        "ms" => value.ToString("0.0", CultureInfo.InvariantCulture) + " ms",
        _ => value.ToString("0", CultureInfo.InvariantCulture) + " " + unit,
    };

    /// <summary>
    /// The report as Markdown (it goes into docs/performance.md): each measure's target and its latest number on battery
    /// and plugged in, whether it meets the target, and the three that miss by the most.
    /// </summary>
    public static string Report(IReadOnlyList<PerfResult> results, string version, string device)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Game Atlas {version} on {device}");
        sb.AppendLine();
        sb.AppendLine("| Measure | Target | Battery | Plugged in |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var m in Measures)
            sb.AppendLine($"| {m.Name} | ≤ {Format(m.Target, m.Unit)} | {Cell(m, Latest(results, m.Id, PowerSource.Battery))} | {Cell(m, Latest(results, m.Id, PowerSource.PluggedIn))} |");
        var misses = HotSpots(results);
        sb.AppendLine();
        sb.AppendLine(misses.Count == 0 ? "Nothing measured so far misses its target." : "Misses its target by the most:");
        foreach (var (m, r) in misses) sb.AppendLine($"- {m.Name}: {Format(r.Value, m.Unit)} ({(r.Power == PowerSource.Battery ? "battery" : "plugged in")}), target ≤ {Format(m.Target, m.Unit)}");
        var missing = Measures.Sum(m => (Latest(results, m.Id, PowerSource.Battery) is null ? 1 : 0) + (Latest(results, m.Id, PowerSource.PluggedIn) is null ? 1 : 0));
        if (missing > 0) { sb.AppendLine(); sb.AppendLine($"{missing} of {Measures.Count * 2} numbers still to measure."); }
        return sb.ToString();
    }

    /// <summary>The report as plain lines for a dialog: "Cold start: 3.80 s ✗ on battery · 2.60 s ✓ plugged in".</summary>
    public static string Summary(IReadOnlyList<PerfResult> results)
    {
        var lines = new List<string>();
        foreach (var m in Measures)
        {
            var b = Latest(results, m.Id, PowerSource.Battery);
            var p = Latest(results, m.Id, PowerSource.PluggedIn);
            if (b is null && p is null) continue;
            var parts = new List<string>();
            if (b is not null) parts.Add($"{Format(b.Value, m.Unit)} {(m.Meets(b.Value) ? "✓" : "✗")} on battery");
            if (p is not null) parts.Add($"{Format(p.Value, m.Unit)} {(m.Meets(p.Value) ? "✓" : "✗")} plugged in");
            lines.Add($"{m.Name}: {string.Join(" · ", parts)} (target ≤ {Format(m.Target, m.Unit)})");
        }
        var missing = Measures.Count * 2 - Measured(results);
        if (lines.Count == 0) return "Nothing measured yet. Use Game Atlas as usual, on battery and plugged in: start it, leave Home alone for a minute, scroll, sync and play.";
        if (missing > 0) lines.Add($"{missing} of {Measures.Count * 2} numbers still to measure.");
        return string.Join("\n", lines);
    }

    /// <summary>How many of the 24 numbers (12 measures, battery and plugged in) have been measured.</summary>
    public static int Measured(IReadOnlyList<PerfResult> results) =>
        Measures.Sum(m => (Latest(results, m.Id, PowerSource.Battery) is null ? 0 : 1) + (Latest(results, m.Id, PowerSource.PluggedIn) is null ? 0 : 1));

    /// <summary>The worst three misses, by how far over the target they are.</summary>
    public static IReadOnlyList<(PerfMeasure Measure, PerfResult Result)> HotSpots(IReadOnlyList<PerfResult> results) =>
        Measures.SelectMany(m => new[] { Latest(results, m.Id, PowerSource.Battery), Latest(results, m.Id, PowerSource.PluggedIn) }
                .Where(r => r is not null && !m.Meets(r.Value)).Select(r => (m, r!)))
            .OrderByDescending(x => x.Item2.Value / Math.Max(0.001, x.m.Target))
            .Take(3).ToList();

    public static PerfResult? Latest(IReadOnlyList<PerfResult> results, string measure, PowerSource power) =>
        results.Where(r => r.Measure == measure && r.Power == power).MaxBy(r => r.At);

    private static string Cell(PerfMeasure m, PerfResult? r) =>
        r is null ? "—" : $"{Format(r.Value, m.Unit)} {(m.Meets(r.Value) ? "✓" : "✗")}{(r.Note is { Length: > 0 } n ? $" ({n})" : "")}";
}

/// <summary>#315: the numbers, one JSON line each (perf.jsonl in the data folder), newest last. Never sent anywhere.</summary>
public sealed class PerfStore(string file)
{
    private readonly object _gate = new();
    private const int Keep = 500;

    public IReadOnlyList<PerfResult> All()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(file)) return [];
                var list = new List<PerfResult>();
                foreach (var line in File.ReadLines(file))
                {
                    try { if (JsonSerializer.Deserialize(line, PerfJson.Default.PerfResult) is { } r) list.Add(r); }
                    catch (JsonException) { }
                }
                return list;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        }
    }

    public void Add(PerfResult result)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
                File.AppendAllText(file, JsonSerializer.Serialize(result, PerfJson.Default.PerfResult) + "\n");
                var lines = File.ReadAllLines(file);
                if (lines.Length > Keep * 2) File.WriteAllLines(file, lines[^Keep..]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PerfResult))]
internal sealed partial class PerfJson : JsonSerializerContext;
