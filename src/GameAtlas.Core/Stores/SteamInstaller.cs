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

/// <summary>What Steam did with a manifest Game Atlas wrote, a few seconds after.</summary>
public enum InstallPickup { Waiting, Started }

/// <summary>
/// #281: installs a Steam game without Steam's window. Game Atlas writes a minimal <c>appmanifest_&lt;appid&gt;.acf</c>
/// into the chosen library with StateFlags 1026 (update required + update started); Steam, running hidden, sees it and
/// queues the download. It never overwrites a manifest, never touches Steam's passwords or tokens, and removes only a
/// manifest it wrote that Steam hasn't touched.
/// </summary>
public static class SteamInstaller
{
    public const int StateFlags = 1026;

    /// <summary>#291: how long to watch for Steam to take a manifest, and how many times to write it (once, then one retry).</summary>
    public static readonly TimeSpan PickupWait = TimeSpan.FromSeconds(30);
    public const int Attempts = 2;

    /// <summary>
    /// How long to watch for Steam to take an install of this size. A huge game takes Steam longer: it checks the
    /// drive and sets aside the space before it touches the manifest or the download folder, so 30 s gave up on it
    /// (and removed the manifest) while Steam was still getting ready. 30 s, plus 15 s for every 20 GB, at most 3 min.
    /// </summary>
    public static TimeSpan PickupWaitFor(long? bytes)
    {
        if (bytes is not { } b || b <= 0) return PickupWait;
        var extra = Math.Min(150, b / (20L * 1024 * 1024 * 1024) * 15);
        return PickupWait + TimeSpan.FromSeconds(extra);
    }

    /// <summary>The manifest Game Atlas writes: the fewest fields Steam needs to queue the install.</summary>
    public static string Manifest(string appId, string name, string installDir)
    {
        static string Q(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        var sb = new StringBuilder();
        sb.Append("\"AppState\"\n{\n");
        sb.Append($"\t\"appid\"\t\t\"{Q(appId)}\"\n");
        sb.Append("\t\"Universe\"\t\t\"1\"\n");
        sb.Append($"\t\"name\"\t\t\"{Q(name)}\"\n");
        sb.Append($"\t\"StateFlags\"\t\t\"{StateFlags.ToString(CultureInfo.InvariantCulture)}\"\n");
        sb.Append($"\t\"installdir\"\t\t\"{Q(installDir)}\"\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    /// <summary>
    /// The folder name under steamapps\common: Steam's own (from its app info) when known, else the game's name with
    /// the characters Windows doesn't allow in a folder name taken out.
    /// </summary>
    public static string InstallDir(string name, string? fromSteam)
    {
        if (!string.IsNullOrWhiteSpace(fromSteam) && IsSafeFolder(fromSteam)) return fromSteam.Trim();
        var bad = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']));
        var clean = new string(name.Where(c => !bad.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
        return clean.Length > 0 ? clean : "Game";
    }

    /// <summary>A single folder name: no path separators, no "..", nothing Windows refuses.</summary>
    public static bool IsSafeFolder(string name)
    {
        var n = name.Trim();
        if (n.Length == 0 || n is "." or ".." || n.EndsWith('.')) return false;
        return n.IndexOfAny(['<', '>', ':', '"', '/', '\\', '|', '?', '*']) < 0 && !n.Any(char.IsControl);
    }

    /// <summary>The manifest's path in a library's steamapps folder.</summary>
    public static string ManifestPath(string steamapps, string appId) => Path.Combine(steamapps, $"appmanifest_{appId}.acf");

    /// <summary>The library that already has a manifest for this app (installed or mid-install), or null.</summary>
    public static string? ExistingManifest(IEnumerable<string> steamappsFolders, string appId) =>
        steamappsFolders.Select(f => ManifestPath(f, appId)).FirstOrDefault(File.Exists);

    /// <summary>
    /// Writes the manifest, never over an existing one (CreateNew). Null when one appeared meanwhile or the folder
    /// can't be written; otherwise the text written, to tell later whether Steam has picked it up.
    /// </summary>
    public static string? Write(string steamapps, string appId, string name, string installDir)
    {
        if (!uint.TryParse(appId, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return null;
        var text = Manifest(appId, name, installDir);
        try
        {
            Directory.CreateDirectory(steamapps);
            using var stream = new FileStream(ManifestPath(steamapps, appId), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            var bytes = new UTF8Encoding(false).GetBytes(text);
            stream.Write(bytes);
            return text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Whether Steam has taken the install: it rewrote the manifest (more fields, a byte count or other StateFlags), or
    /// the game's download folder appeared. #296: a download folder that was already there before Game Atlas wrote the
    /// manifest (left from an earlier try) isn't evidence, and a manifest that can't be read for a moment is still
    /// waiting, not started.
    /// </summary>
    public static InstallPickup Pickup(string steamapps, string appId, string written, bool folderWasThere = false)
    {
        if (!folderWasThere && Directory.Exists(DownloadFolder(steamapps, appId))) return InstallPickup.Started;
        string now;
        try { now = File.ReadAllText(ManifestPath(steamapps, appId)); }
        catch (FileNotFoundException) { return InstallPickup.Waiting; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return InstallPickup.Waiting; } // look again
        return Touched(now, written) ? InstallPickup.Started : InstallPickup.Waiting;
    }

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

    /// <summary>True when the manifest isn't the one Game Atlas wrote any more.</summary>
    public static bool Touched(string now, string written)
    {
        if (Normal(now) == Normal(written)) return false;
        var state = VdfNode.Parse(now)["AppState"];
        if (state is null) return true;
        _ = long.TryParse(state.GetString("BytesToDownload"), out var toDownload);
        _ = int.TryParse(state.GetString("StateFlags"), out var flags);
        return toDownload > 0 || flags != StateFlags || state.Children.Count() > 6;
    }

    private static string Normal(string s) => s.Replace("\r\n", "\n").Trim();

    /// <summary>
    /// Removes the manifest only if it's still exactly what Game Atlas wrote (Steam never touched it). True when it's gone.
    /// </summary>
    public static bool RemoveIfUntouched(string steamapps, string appId, string written)
    {
        var path = ManifestPath(steamapps, appId);
        try
        {
            if (!File.Exists(path)) return true;
            if (Touched(File.ReadAllText(path), written)) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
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

    /// <summary>Steam didn't take it: the screen shows the message and Try again.</summary>
    public void Fail() { Starting = false; Failed = true; }

    /// <summary>Try again: back to "Starting the download…" with the same library. False unless it had failed.</summary>
    public bool Retry()
    {
        if (!Failed) return false;
        Failed = false;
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
