using GameAtlas.Core.Models;
using GameAtlas.Core.Parsing;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Activity;

/// <summary>A Steam download or update in progress, from its appmanifest (#237).</summary>
public sealed record SteamDownload(string AppId, string Name, InstallState State, bool Paused, long Downloaded, long ToDownload,
    long Staged = 0, long ToStage = 0)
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
                if (Parse(text) is { } d) result.Add(d);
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

    /// <summary>The bottom bar's line for a download: install, update, or a paused one as a problem.</summary>
    public static ActivityItem Describe(SteamDownload d, TimeSpan? left)
    {
        if (d.Paused)
            return new ActivityItem($"steam:{d.AppId}", ActivityKind.Problem, $"Download paused: {d.Name}",
                d.ToDownload > 0 ? $"{ActivityBoard.Bytes(d.Downloaded, d.ToDownload)} · resume it in Steam" : "Resume it in Steam", d.Progress, d.GameId);
        var install = d.State == InstallState.Installing;
        // No count yet: "Downloading", not "0% · 0 B of 40 GB" frozen for the whole install.
        var detail = d.Progress is { } p
            ? ActivityBoard.DownloadDetail((long)Math.Round(p * Math.Max(d.ToDownload, d.ToStage)), Math.Max(d.ToDownload, d.ToStage), left)
            : "Downloading";
        return new ActivityItem($"steam:{d.AppId}", install ? ActivityKind.Install : ActivityKind.Update,
            install ? $"Installing {d.Name}" : $"Updating {d.Name}",
            install ? detail : (detail.Length > 0 ? $"Patch download · {detail}" : "Patch download"), d.Progress, d.GameId);
    }
}
