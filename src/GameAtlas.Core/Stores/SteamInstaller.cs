using System.Globalization;
using System.Text;
using GameAtlas.Core.Parsing;

namespace GameAtlas.Core.Stores;

/// <summary>A Steam library on this PC, for the install screen's "Install to" rows (#281).</summary>
/// <param name="Root">The library folder (the one holding <c>steamapps</c>).</param>
/// <param name="Drive">"Internal SSD (C:)": the volume's label and letter.</param>
/// <param name="IsDefault">Steam's own folder: where Steam installs unless told otherwise.</param>
public sealed record SteamLibrary(string Root, string Drive, bool IsDefault, long TotalBytes, long FreeBytes)
{
    public string Steamapps => Path.Combine(Root, "steamapps");
}

/// <summary>How a game fits on a library: the free space after, or why it can't go there.</summary>
public sealed record InstallFit(bool Fits, long FreeAfter, string Line, string? Problem);

/// <summary>
/// #281: installs a Steam game without Steam's install window, by asking the running Steam to do it with its own console
/// command: <c>steam.exe -silent +app_install &lt;appid&gt; &lt;library number&gt;</c>. A second steam.exe hands the
/// command to the Steam that runs and ends. Steam writes the game's manifest itself. (Until 0.30.846 Game Atlas wrote a
/// manifest for Steam to find; Steam reads those only as it starts, so a running Steam never saw the install.)
/// </summary>
public static class SteamInstaller
{
    public const int StateFlags = 1026;

    /// <summary>#291: how long to watch for Steam to take an install or update, and how many times to ask (once, then one retry).</summary>
    public static readonly TimeSpan PickupWait = TimeSpan.FromSeconds(30);
    public const int Attempts = 2;

    /// <summary>
    /// The arguments for steam.exe, or null for an app id that isn't a number. Without a library number Steam goes on with
    /// an install it already has, or uses its own default library.
    /// </summary>
    public static IReadOnlyList<string>? Command(string appId, int? library)
    {
        if (!uint.TryParse(appId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0) return null;
        var args = new List<string> { "-silent", "+app_install", id.ToString(CultureInfo.InvariantCulture) };
        if (library is { } n) args.Add(n.ToString(CultureInfo.InvariantCulture));
        return args;
    }

    /// <summary>
    /// Steam's number for a library: its key in libraryfolders.vdf ("0" is Steam's own folder). Null when Steam doesn't
    /// list it, so an install never goes to a drive the player didn't choose.
    /// </summary>
    public static int? LibraryNumber(string? libraryFoldersVdf, string root, bool isDefault)
    {
        static string Key(string path) => path.Replace('/', '\\').TrimEnd('\\');
        foreach (var (key, node) in (libraryFoldersVdf is null ? null : VdfNode.Parse(libraryFoldersVdf)["libraryfolders"])?.Children ?? [])
        {
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) continue;
            if ((node.Value ?? node.GetString("path")) is { } path && Key(path).Equals(Key(root), StringComparison.OrdinalIgnoreCase)) return n;
        }
        return isDefault ? 0 : null;
    }

    /// <summary>
    /// A manifest an earlier Game Atlas wrote that Steam never read: exactly its five fields. It makes a game look as if
    /// it's installing for ever, so it's removed before asking Steam.
    /// </summary>
    public static bool IsLeftover(string manifest)
    {
        if (VdfNode.Parse(manifest)["AppState"] is not { } state) return false;
        string[] ours = ["appid", "Universe", "name", "StateFlags", "installdir"];
        return state.GetString("StateFlags") == StateFlags.ToString(CultureInfo.InvariantCulture)
            && state.Children.Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(ours);
    }

    /// <summary>Removes such manifests of this app, or of every app; true when there was one.</summary>
    public static bool RemoveLeftovers(IEnumerable<string> steamappsFolders, string? appId = null)
    {
        var removed = false;
        foreach (var folder in steamappsFolders)
        {
            string[] paths;
            try { paths = Directory.GetFiles(folder, $"appmanifest_{appId ?? "*"}.acf"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var path in paths)
            {
                try
                {
                    if (!IsLeftover(File.ReadAllText(path))) continue;
                    File.Delete(path);
                    removed = true;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        return removed;
    }

    /// <summary>What Steam says when it won't install, in plain words, and whether asking again can help.</summary>
    public static (string Reason, bool TryAgain) Refusal(string steam) =>
        steam.Contains("subscription", StringComparison.OrdinalIgnoreCase) || steam.Contains("license", StringComparison.OrdinalIgnoreCase)
            ? ("The Steam account signed in doesn’t have this game.", false)
        : steam.Contains("disk space", StringComparison.OrdinalIgnoreCase) ? ("There isn’t enough space on the drive.", false)
        : steam.Contains("configuration", StringComparison.OrdinalIgnoreCase) ? ("Steam doesn’t have this game’s details yet. Try again in a minute.", true)
        : ($"Steam’s reason: {steam}.", true);

    /// <summary>The manifest's path in a library's steamapps folder.</summary>
    public static string ManifestPath(string steamapps, string appId) => Path.Combine(steamapps, $"appmanifest_{appId}.acf");

    /// <summary>The library that already has a manifest for this app (installed or mid-install), or null.</summary>
    public static string? ExistingManifest(IEnumerable<string> steamappsFolders, string appId) =>
        steamappsFolders.Select(f => ManifestPath(f, appId)).FirstOrDefault(File.Exists);

    public static string DownloadFolder(string steamapps, string appId) => Path.Combine(steamapps, "downloading", appId);

    /// <summary>
    /// #296: whether the download is really moving: the manifest counts downloaded or staged bytes, or the download
    /// folder holds data. Taking the install isn't enough; Steam can queue it and not start.
    /// </summary>
    public static bool Moving(string? manifest, long? folderBytes)
    {
        if (folderBytes > 0) return true;
        if (manifest is null || VdfNode.Parse(manifest)["AppState"] is not { } state) return false;
        _ = long.TryParse(state.GetString("BytesDownloaded"), out var downloaded);
        _ = long.TryParse(state.GetString("BytesStaged"), out var staged);
        return downloaded > 0 || staged > 0;
    }

    /// <summary>#296: the manifest's install fields for the log (no paths or names): "StateFlags 1026 · 0 of 74 GB".</summary>
    public static string Describe(string? manifest)
    {
        if (manifest is null) return "no manifest";
        if (VdfNode.Parse(manifest)["AppState"] is not { } state) return "unreadable manifest";
        string F(string key) => state.GetString(key) ?? "-";
        return $"StateFlags {F("StateFlags")} · downloaded {F("BytesDownloaded")} of {F("BytesToDownload")} · staged {F("BytesStaged")} of {F("BytesToStage")} · {state.Children.Count()} fields";
    }

    /// <summary>
    /// "212 GB free → 138 GB after", or why it can't go there: "Not enough space: needs 74 GB". With no known size,
    /// just the free space; it fits.
    /// </summary>
    public static InstallFit Fit(SteamLibrary library, long? size)
    {
        var free = Math.Max(0, library.FreeBytes);
        if (size is not { } need || need <= 0)
            return new InstallFit(true, free, $"{Activity.ActivityBoard.Size(free)} free", null);
        var after = free - need;
        if (after < 0) return new InstallFit(false, after, $"{Activity.ActivityBoard.Size(free)} free", $"Not enough space: needs {Activity.ActivityBoard.Size(need)}");
        return new InstallFit(true, after, $"{Activity.ActivityBoard.Size(free)} free → {Activity.ActivityBoard.Size(after)} after", null);
    }

    /// <summary>
    /// The install screen's libraries: Steam's own folder first (the default), then the others from libraryfolders.vdf,
    /// each once, with its drive's label and space from <paramref name="drive"/> (null: the drive isn't there now).
    /// </summary>
    public static IReadOnlyList<SteamLibrary> Libraries(string steamRoot, IEnumerable<string> others, Func<string, (string Drive, long Total, long Free)?> drive)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<SteamLibrary>();
        foreach (var (root, isDefault) in new[] { (steamRoot, true) }.Concat(others.Select(o => (o, false))))
        {
            var key = root.Replace('/', '\\').TrimEnd('\\');
            if (!seen.Add(key)) continue;
            if (drive(root) is not { } d) continue;
            result.Add(new SteamLibrary(root, d.Drive, isDefault, d.Total, d.Free));
        }
        return result;
    }

    /// <summary>The index to focus first: the default library if the game fits there, else the first that fits, else 0.</summary>
    public static int FirstFocus(IReadOnlyList<SteamLibrary> libraries, long? size)
    {
        var fits = libraries.Select((l, i) => (l, i)).Where(x => Fit(x.l, size).Fits).ToList();
        return fits.FirstOrDefault(x => x.l.IsDefault) is { l: not null } d ? d.i : fits.Count > 0 ? fits[0].i : 0;
    }
}

/// <summary>
/// #281: the install screen's state: the game, its size, one row per library and the focused row. A library without room
/// can be focused (so its reason can be read) but not chosen. Starting: the spinner after A, until the download starts.
/// </summary>
public sealed class SteamInstallModel(string title, string appId, long? downloadBytes, long? diskBytes, IReadOnlyList<SteamLibrary> libraries)
{
    public string Title { get; } = title;
    public string AppId { get; } = appId;
    public long? DownloadBytes { get; } = downloadBytes;
    /// <summary>The space it needs: the disk size when Steam lists it, else the download size.</summary>
    public long? NeedBytes { get; } = diskBytes ?? downloadBytes;
    public IReadOnlyList<SteamLibrary> Libraries { get; } = libraries;
    public int Focus { get; private set; } = SteamInstaller.FirstFocus(libraries, diskBytes ?? downloadBytes);
    public bool Starting { get; private set; }

    /// <summary>#291: Steam didn't start the download (Try again, or Open in Steam if the player chooses it).</summary>
    public bool Failed { get; private set; }

    /// <summary>Why, when Steam said so.</summary>
    public string? Reason { get; private set; }

    /// <summary>Steam didn't take it: the screen shows the message, with Steam's reason if there is one, and Try again.</summary>
    public void Fail(string? reason = null) { Starting = false; Failed = true; Reason = reason; }

    /// <summary>Try again: back to "Starting the download…" with the same library. False unless it had failed.</summary>
    public bool Retry()
    {
        if (!Failed) return false;
        Failed = false;
        Reason = null;
        Starting = true;
        return true;
    }

    public InstallFit FitOf(SteamLibrary library) => SteamInstaller.Fit(library, NeedBytes);

    /// <summary>"74 GB download", or null when Steam doesn't list a size.</summary>
    public string? SizeChip => DownloadBytes is { } d && d > 0 ? $"{Activity.ActivityBoard.Size(d)} download" : null;

    /// <summary>Moves the focus up or down; false at either end (focus stays on the screen).</summary>
    public bool Move(int delta)
    {
        if (Starting || Failed) return false;
        var next = Focus + delta;
        if (next < 0 || next >= Libraries.Count) return false;
        Focus = next;
        return true;
    }

    /// <summary>The library to install to, or null when the focused one hasn't room (or it's already starting).</summary>
    public SteamLibrary? PressA()
    {
        if (Starting || Failed || Libraries.Count == 0) return null;
        var library = Libraries[Focus];
        if (!FitOf(library).Fits) return null;
        Starting = true;
        return library;
    }
}
