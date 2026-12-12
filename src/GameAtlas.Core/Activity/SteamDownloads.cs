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
        if (total <= 0) total = Math.Max(d.ToStage, start?.StoreTotal ?? 0);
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
    public static ActivityItem Describe(SteamDownload d, double? progress, long total, TimeSpan? left)
    {
        if (d.Paused)
            return new ActivityItem($"steam:{d.AppId}", ActivityKind.Problem, $"Download paused: {d.Name}",
                total > 0 && progress is { } pp ? $"{ActivityBoard.Bytes((long)Math.Round(pp * total), total)} · resume it in Steam" : "Resume it in Steam",
                progress, d.GameId);
        var install = d.State == InstallState.Installing;
        var detail = progress is { } p && total > 0
            ? ActivityBoard.DownloadDetail((long)Math.Round(p * total), total, left)
            : progress is { } q ? $"{Math.Floor(100 * q)}%"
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

/// <summary>
/// #282: the totals Steam logs in <c>logs\content_log.txt</c> when a download starts:
/// "AppID 570 update started : download 0/63513627584, store 0/71000000000, reuse 0/0, delta 0/0, stage 0/0". Steam
/// writes them there even when the manifest's own counts stay at 0. Only the end of the file is read.
/// </summary>
public static class SteamContentLog
{
    public sealed record Start(long DownloadTotal, long StoreTotal);

    private static readonly System.Text.RegularExpressions.Regex StartLine = new(
        @"AppID (\d+) update started\s*:\s*download (\d+)/(\d+),\s*store (\d+)/(\d+)",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The latest start line of each app in the text; later lines replace earlier ones.</summary>
    public static IReadOnlyDictionary<string, Start> Starts(string text)
    {
        var result = new Dictionary<string, Start>();
        foreach (System.Text.RegularExpressions.Match m in StartLine.Matches(text))
        {
            _ = long.TryParse(m.Groups[3].Value, out var download);
            _ = long.TryParse(m.Groups[5].Value, out var store);
            result[m.Groups[1].Value] = new Start(download, store);
        }
        return result;
    }

    /// <summary>The start lines in Steam's content log (its last 512 KB); empty when there's no log.</summary>
    public static IReadOnlyDictionary<string, Start> Read(string steamRoot)
    {
        var file = Path.Combine(steamRoot, "logs", "content_log.txt");
        try
        {
            if (!File.Exists(file)) return new Dictionary<string, Start>();
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            const int tail = 512 * 1024;
            if (stream.Length > tail) stream.Seek(-tail, SeekOrigin.End);
            using var reader = new StreamReader(stream);
            return Starts(reader.ReadToEnd());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new Dictionary<string, Start>(); }
    }
}
