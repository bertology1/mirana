using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GameAtlas.Core.Models;
using GameAtlas.Core.Parsing;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Activity;

/// <summary>A Steam download or update in progress, from its appmanifest (#237).</summary>
public sealed record SteamDownload(string AppId, string Name, InstallState State, bool Paused, long Downloaded, long ToDownload,
    long Staged = 0, long ToStage = 0, string? Library = null)
{
    public string GameId => $"steam:{AppId}";

    /// <summary>
    /// How far along it is: the further of the download and the staging (Steam can move one while the other stays put).
    /// Null while Steam hasn't written any count yet (reported on 0.20: the bar sat at 0% for a whole install), so the
    /// bottom bar says "Downloading" without a stuck 0% instead.
    /// </summary>
    public double? Progress
    {
        get
        {
            double? Ratio(long done, long total) => total > 0 && done > 0 ? Math.Clamp(done / (double)total, 0, 1) : null;
            var a = Ratio(Downloaded, ToDownload);
            var b = Ratio(Staged, ToStage);
            return a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);
        }
    }

    /// <summary>The raw counts, for the log: shows on a device what Steam writes while it downloads.</summary>
    public string Raw => $"{Downloaded}/{ToDownload} downloaded, {Staged}/{ToStage} staged";
}

/// <summary>
/// #237: Steam's installs and updates right now, read from every library's <c>appmanifest_*.acf</c> (StateFlags,
/// BytesDownloaded, BytesToDownload). Only the small manifest files are read, so it's cheap once a second.
/// </summary>
public static class SteamDownloads
{
    private const int UpdatePaused = 512;

    /// <summary>The steamapps folders of every Steam library on this PC.</summary>
    public static IReadOnlyList<string> Folders(string steamRoot)
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steamRoot };
        try
        {
            var file = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (File.Exists(file)) foreach (var lib in SteamScanner.ParseLibraryFolders(File.ReadAllText(file))) libraries.Add(lib);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return libraries.Select(l => Path.Combine(l, "steamapps")).Where(Directory.Exists).ToList();
    }

    public static IReadOnlyList<SteamDownload> Read(IEnumerable<string> steamappsFolders)
    {
        var result = new List<SteamDownload>();
        foreach (var folder in steamappsFolders)
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "appmanifest_*.acf").ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files)
            {
                string text;
                try { text = File.ReadAllText(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                if (Parse(text) is { } d) result.Add(d with { Library = folder });
            }
        }
        return result;
    }

    /// <summary>A manifest's download, or null when nothing is downloading or paused for it.</summary>
    public static SteamDownload? Parse(string acf)
    {
        var state = VdfNode.Parse(acf)["AppState"];
        var appId = state?.GetString("appid");
        var name = state?.GetString("name");
        if (state is null || appId is null || name is null) return null;
        _ = int.TryParse(state.GetString("StateFlags"), out var flags);
        _ = long.TryParse(state.GetString("LastUpdated"), out var lastUpdated);
        _ = long.TryParse(state.GetString("BytesDownloaded"), out var downloaded);
        _ = long.TryParse(state.GetString("BytesToDownload"), out var toDownload);
        _ = long.TryParse(state.GetString("BytesStaged"), out var staged);
        _ = long.TryParse(state.GetString("BytesToStage"), out var toStage);
        var (install, _) = SteamScanner.ReadState(flags, lastUpdated, downloaded, toDownload);
        if (install is not (InstallState.Installing or InstallState.Updating)) return null;
        return new SteamDownload(appId, name, install, (flags & UpdatePaused) != 0, downloaded, toDownload, staged, toStage);
    }

    /// <summary>
    /// #282: how far a download is and its size, from every source there is: the manifest's counts, the totals Steam
    /// logs when the download starts (content_log.txt), and how much has landed in steamapps\downloading (Steam often
    /// rewrites the manifest only when it pauses or finishes, so its counts can stay at 0 for a whole install).
    /// Progress is null until one of them moves; Total is 0 until one is known.
    /// </summary>
    public static (double? Progress, long Total) Measure(SteamDownload d, SteamContentLog.Start? start, double? folderRatio)
    {
        var total = Math.Max(d.ToDownload, start?.DownloadTotal ?? 0);
        if (total <= 0) total = Math.Max(d.ToStage, Math.Max(start?.StoreTotal ?? 0, start?.StageTotal ?? 0));
        var progress = (d.Progress, folderRatio) switch
        {
            ({ } a, { } b) => Math.Max(a, b),
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => (double?)null,
        };
        return (progress, total);
    }

    /// <summary>The size on disk the download folder grows to: what Steam stages, else what it logged it would write.</summary>
    public static long DiskTotal(SteamDownload d, SteamContentLog.Start? start) =>
        d.ToStage > 0 ? d.ToStage
        : start?.StageTotal > 0 ? start.StageTotal
        : start?.StoreTotal > 0 ? start.StoreTotal
        : Math.Max(d.ToDownload, start?.DownloadTotal ?? 0);

    /// <summary>
    /// The bytes in this download's <c>steamapps\downloading\&lt;appid&gt;</c> folder, where Steam puts the files it
    /// fetches before moving them into place; null when there's no such folder. Stops at 20,000 files.
    /// </summary>
    public static long? DownloadingBytes(SteamDownload d)
    {
        if (d.Library is null) return null;
        var dir = Path.Combine(d.Library, "downloading", d.AppId);
        try
        {
            if (!Directory.Exists(dir)) return null;
            long sum = 0;
            var n = 0;
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", options))
            {
                sum += f.Length;
                if (++n >= 20_000) break;
            }
            return sum;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>#296: installs Game Atlas asked for that Steam took but hasn't started (by app id).</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Waiting = new();

    /// <summary>The bottom bar's line for a download from its manifest alone.</summary>
    public static ActivityItem Describe(SteamDownload d, TimeSpan? left) =>
        Describe(d, d.Progress, Math.Max(d.ToDownload, d.ToStage), left);

    /// <summary>
    /// The bottom bar's line for a download: install, update, or a paused one as a problem. "42% · 31.2 of 74 GB · 18 min
    /// left"; before anything moves, "Preparing… · 74 GB" (or "Preparing…" without a size) with a moving bar (#282).
    /// </summary>
    public static ActivityItem Describe(SteamDownload d, double? progress, long total, TimeSpan? left, SteamStatus? status = null)
    {
        if (d.Paused)
            return new ActivityItem($"steam:{d.AppId}", ActivityKind.Problem, $"Download paused: {d.Name}",
                total > 0 && progress is { } pp ? $"{ActivityBoard.Bytes((long)Math.Round(pp * total), total)} · resume it in Steam" : "Resume it in Steam",
                progress, d.GameId);
        if (status?.Stopped is { } reason)
            return new ActivityItem($"steam:{d.AppId}", ActivityKind.Problem, $"Download stopped: {d.Name}", reason, progress, d.GameId);
        var install = d.State == InstallState.Installing;
        // What Steam says it's doing comes before the counts: while it reserves space for a big game or puts the files in
        // place there's nothing to count, and that can take many minutes.
        var detail = status?.Line is { } line ? total > 0 && status.WithSize ? $"{line} · {ActivityBoard.Size(total)}" : line
            : progress is { } p && total > 0
            ? ActivityBoard.DownloadDetail((long)Math.Round(p * total), total, left)
            : progress is { } q ? $"{Math.Floor(100 * q)}%"
            : status?.Phase == SteamPhase.Downloading ? total > 0 ? $"Downloading… · {ActivityBoard.Size(total)}" : "Downloading…"
            : Waiting.ContainsKey(d.AppId) ? "Waiting for Steam to start · hold View" // #296: not an endless Preparing
            : total > 0 ? $"Preparing… · {ActivityBoard.Size(total)}" : "Preparing…";
        return new ActivityItem($"steam:{d.AppId}", install ? ActivityKind.Install : ActivityKind.Update,
            install ? $"Installing {d.Name}" : $"Updating {d.Name}",
            install ? detail : $"Patch download · {detail}", progress, d.GameId);
    }
}

/// <summary>
/// #282: the download folder's share of the total, as long as it can be trusted: if the folder is already (nearly) full
/// size the first time it's seen, Steam preallocated it and its size says nothing about progress, so it's ignored for
/// that download. Never more than 99% (the last 1% is Steam moving files into place). One per download.
/// </summary>
public sealed class FolderGauge
{
    private bool? _trusted;

    public double? Ratio(long? bytes, long total)
    {
        if (bytes is not { } b || total <= 0) return null;
        _trusted ??= b < total * 0.9;
        if (_trusted != true || b <= 0) return null;
        return Math.Min(b / (double)total, 0.99);
    }
}

/// <summary>What Steam is doing with one download, from its log.</summary>
public enum SteamPhase { None, Checking, Reserving, Downloading, Finishing }

/// <summary>What to say about a download besides its counts: what Steam is doing, or why it isn't.</summary>
/// <param name="Stopped">Why Steam gave up on it, in plain words; null unless it did.</param>
/// <param name="Queued">Steam is busy with another download first.</param>
/// <param name="SteamClosed">Steam isn't running, so nothing can move.</param>
public sealed record SteamStatus(SteamPhase Phase, string? Stopped = null, bool Queued = false, bool SteamClosed = false)
{
    /// <summary>The line in place of the counts; null while the counts say it better.</summary>
    public string? Line => SteamClosed ? "Waiting for Steam to open"
        : Phase switch
        {
            SteamPhase.Reserving => "Reserving space…",
            SteamPhase.Checking => "Checking files…",
            SteamPhase.Finishing => "Putting files in place…",
            SteamPhase.None when Queued => "Next in Steam’s queue",
            _ => null,
        };

    public bool WithSize => !SteamClosed && Phase is SteamPhase.Reserving or SteamPhase.None;
}

/// <summary>
/// Follows Steam's <c>logs\content_log.txt</c>, the only place that says what a download is doing while it runs: Steam
/// rewrites the manifest only when a download starts, pauses or ends, and it reserves a big game's whole size on disk
/// first, so neither the manifest nor the download folder moves (reported on Dota 2: "Preparing…" for the whole install).
/// The lines it reads:
/// <code>
/// [2026-10-27 00:30:17] AppID 570 update started : download 0/90036629856, store 0/0, reuse 0/0, delta 0/0, stage 0/93104081798
/// [2026-10-27 00:30:17] AppID 570 App update changed : Running Update,Downloading,Staging,
/// [2026-10-27 00:31:17] Current download rate: 60.106 Mbps
/// [2026-10-27 00:31:20] AppID 570 update canceled : Failed to preallocate (Not enough disk space) "11.5 GB"
/// </code>
/// The bytes so far are what it had at the start plus the rate Steam logs about once a minute times the time since. Only
/// what was added to the file since the last look is read. Safe to use from more than one thread.
/// </summary>
public sealed class SteamContentLog
{
    /// <summary>The sizes in an "update started" line.</summary>
    public sealed record Start(long DownloadTotal, long StoreTotal, long StageTotal = 0);

    /// <summary>One app now. Downloaded is an estimate, null until Steam has logged a start and a rate.</summary>
    public sealed record Live(Start? Start, SteamPhase Phase, long? Downloaded, double BytesPerSecond, string? Stopped, string? Refused = null);

    private sealed class App
    {
        public Start? Start;
        public SteamPhase Phase;
        public double Done;       // up to CountedTo
        public DateTime CountedTo;
        public double Rate;       // bytes a second; 0 until the first rate line of this run
        public bool Rated;
        public double Shown;      // never goes back while one download runs
        public string? Stopped;
        public string? Refused;   // Steam's words when it wouldn't take an install
    }

    private const int FirstRead = 4 * 1024 * 1024;
    /// <summary>Steam logs its rate about once a minute: a rate older than this says nothing about now.</summary>
    private static readonly TimeSpan RateHolds = TimeSpan.FromSeconds(90);

    private static readonly Regex Line = new(@"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\] (.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Started = new(
        @"^AppID (\d+) update started\s*:\s*download (\d+)/(\d+),\s*store \d+/(\d+)(?:.*?stage \d+/(\d+))?", RegexOptions.CultureInvariant);
    private static readonly Regex Changed = new(@"^AppID (\d+) (?:App )?update changed\s*:\s*(.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Canceled = new(@"^AppID (\d+) update canceled\s*:.*?\(([^)]+)\)", RegexOptions.CultureInvariant);
    private static readonly Regex Failed = new(@"^Failed installing AppID (\d+) \(([^)]+)\)", RegexOptions.CultureInvariant);
    private static readonly Regex RateLine = new(@"^Current download rate:\s*([\d.]+) Mbps", RegexOptions.CultureInvariant);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, App> _apps = [];
    private long _position = -1;

    /// <summary>Reads what Steam added since the last time (at first, the last 4 MB). Nothing happens without a log.</summary>
    public void Read(string steamRoot)
    {
        lock (_lock)
        {
            try
            {
                var file = Path.Combine(steamRoot, "logs", "content_log.txt");
                if (!File.Exists(file)) return;
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (_position < 0) _position = Math.Max(0, stream.Length - FirstRead);
                else if (stream.Length < _position) _position = 0; // Steam started a new file
                stream.Seek(_position, SeekOrigin.Begin);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                var bytes = memory.ToArray();
                var end = Array.LastIndexOf(bytes, (byte)'\n') + 1; // a line Steam is still writing waits for the next look
                _position += end;
                Feed(Encoding.UTF8.GetString(bytes, 0, end));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Takes in more of the log.</summary>
    public void Feed(string text)
    {
        lock (_lock)
        {
            foreach (var raw in text.Split('\n'))
            {
                var m = Line.Match(raw.TrimEnd('\r'));
                if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                    Take(at, m.Groups[2].Value);
            }
        }
    }

    private void Take(DateTime at, string line)
    {
        if (Started.Match(line) is { Success: true } s)
        {
            var app = Of(s.Groups[1].Value);
            app.Start = new Start(Number(s.Groups[3]), Number(s.Groups[4]), Number(s.Groups[5]));
            app.Done = app.Shown = Number(s.Groups[2]);
            app.CountedTo = at;
            app.Rated = false;
            app.Rate = 0;
            app.Stopped = null;
        }
        else if (Changed.Match(line) is { Success: true } c)
        {
            var app = Of(c.Groups[1].Value);
            var next = PhaseOf(c.Groups[2].Value);
            if (app.Phase == SteamPhase.Downloading && next != SteamPhase.Downloading) Count(app, at);
            else if (app.Phase != SteamPhase.Downloading) app.CountedTo = at;
            app.Phase = next;
            if (next != SteamPhase.None) app.Stopped = app.Refused = null;
        }
        else if (Canceled.Match(line) is { Success: true } x)
        {
            Of(x.Groups[1].Value).Stopped = Reason(x.Groups[2].Value);
        }
        else if (Failed.Match(line) is { Success: true } f)
        {
            Of(f.Groups[1].Value).Refused = f.Groups[2].Value;
        }
        else if (RateLine.Match(line) is { Success: true } r &&
                 double.TryParse(r.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var mbps))
        {
            // The rate is for the whole of Steam, which downloads one game at a time.
            foreach (var app in _apps.Values.Where(a => a.Phase == SteamPhase.Downloading))
            {
                app.Rate = mbps * 125_000;
                app.Rated = true;
                Count(app, at);
            }
        }
        else if (line.StartsWith("Client version", StringComparison.Ordinal))
        {
            foreach (var app in _apps.Values) app.Phase = SteamPhase.None; // Steam started again: nothing runs yet
        }
    }

    private App Of(string id) => _apps.TryGetValue(id, out var app) ? app : _apps[id] = new App();

    private static long Number(Group g) => long.TryParse(g.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>Adds what came in up to <paramref name="at"/> at the last rate.</summary>
    private static void Count(App app, DateTime at)
    {
        app.Done += Since(app, at);
        app.CountedTo = at;
    }

    private static double Since(App app, DateTime at)
    {
        var span = at - app.CountedTo;
        return span <= TimeSpan.Zero ? 0 : app.Rate * Math.Min(span.TotalSeconds, RateHolds.TotalSeconds);
    }

    private static SteamPhase PhaseOf(string flags)
    {
        var set = flags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (set.Contains("Stopping")) return SteamPhase.None;
        if (set.Contains("Downloading")) return SteamPhase.Downloading;
        if (set.Contains("Preallocating")) return SteamPhase.Reserving;
        if (set.Contains("Committing") || set.Contains("Staging")) return SteamPhase.Finishing;
        return set.Contains("Validating") || set.Contains("Reconfiguring") ? SteamPhase.Checking : SteamPhase.None;
    }

    /// <summary>Steam's reason in plain words; null for a pause or a change of queue, which aren't faults.</summary>
    private static string? Reason(string steam) =>
        steam.Contains("disk space", StringComparison.OrdinalIgnoreCase) || steam.Contains("disk quota", StringComparison.OrdinalIgnoreCase)
            ? "Not enough space on the drive"
        : steam.Contains("disk write", StringComparison.OrdinalIgnoreCase) ? "Steam couldn’t write to the drive"
        : steam.Contains("disk read", StringComparison.OrdinalIgnoreCase) ? "Steam couldn’t read the drive"
        : null;

    /// <summary>What the log says about an app at this time (the log's own clock: local time); null when it says nothing.</summary>
    public Live? Get(string appId, DateTime now)
    {
        lock (_lock)
        {
            if (!_apps.TryGetValue(appId, out var app)) return null;
            var running = app.Phase == SteamPhase.Downloading;
            long? downloaded = null;
            if (app.Start is { DownloadTotal: > 0 } start && (app.Rated || app.Shown > 0))
            {
                app.Shown = Math.Max(app.Shown, Math.Min(app.Done + (running ? Since(app, now) : 0), start.DownloadTotal * 0.99));
                downloaded = (long)app.Shown;
            }
            var fresh = running && app.Rated && now - app.CountedTo <= RateHolds;
            return new Live(app.Start, app.Phase, downloaded, fresh ? app.Rate : 0, app.Stopped, app.Refused);
        }
    }

    /// <summary>Whether Steam is busy with an app other than this one.</summary>
    public bool BusyWithAnother(string appId)
    {
        lock (_lock) return _apps.Any(a => a.Key != appId && a.Value.Phase != SteamPhase.None);
    }

    /// <summary>A new install of this app begins: what the log said about an earlier try doesn't count.</summary>
    public void Forget(string appId)
    {
        lock (_lock) _apps.Remove(appId);
    }
}
