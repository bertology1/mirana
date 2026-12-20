using System.Text.RegularExpressions;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Handheld;

/// <summary>#344: what Free up space can remove. Only these; nothing else is ever deleted.</summary>
public enum CleanupKind { Leftovers, Temp, CrashDumps, ShaderCache, ArtCache }

/// <summary>One thing to remove: a folder (a leftover game folder, a shader cache) or a file, with its measured size.</summary>
public sealed record CleanupItem(string Path, long Bytes, bool IsFolder);

/// <summary>One row of Free up space: what it is, why it's safe, its measured size, and whether it starts ticked.</summary>
public sealed record CleanupCategory(CleanupKind Kind, string Title, string Explanation, string? Note, bool TickedAtFirst, IReadOnlyList<CleanupItem> Items)
{
    public long Bytes => Items.Sum(i => i.Bytes);
}

/// <summary>Where each category lives, resolved from known locations only (never typed or picked by the player).</summary>
/// <param name="SteamApps">Each Steam library's steamapps folder.</param>
public sealed record CleanupRoots(IReadOnlyList<string> SteamApps, string? Temp, string? CrashDumps, string? ArtCache);

/// <summary>What the scanner reads from the disk, so tests can stand in for Windows.</summary>
public interface ICleanupDisk : IPathProbe
{
    IEnumerable<string> Directories(string folder);
    /// <summary>The files directly in a folder, with size and last write time.</summary>
    IEnumerable<(string Path, long Bytes, DateTime LastWriteUtc)> Files(string folder);
    string? ReadText(string file);
}

/// <summary>What a clean up removed, for the activity line and the log.</summary>
public sealed record CleanupResult(long Bytes, int Removed, int Skipped, IReadOnlyList<string> Log);

/// <summary>
/// #344: Free up space. Finds files that are safe to remove in five categories and measures them (sizes are never
/// estimated): folders in a Steam library's steamapps\common that no appmanifest points to, files in the user's temp
/// folder older than 7 days, the user's own crash dumps, Steam's shader caches and Game Atlas's artwork cache. Every
/// item goes through #267's path rules again right before it's deleted: strictly inside its category's folder, not a
/// drive root or a protected folder, and no link or junction on the way.
/// </summary>
public static partial class Cleanup
{
    public static readonly TimeSpan TempAge = TimeSpan.FromDays(7);

    public static string Title(CleanupKind kind) => kind switch
    {
        CleanupKind.Leftovers => "Leftovers from uninstalled games",
        CleanupKind.Temp => "Windows temporary files",
        CleanupKind.CrashDumps => "Crash dumps and error reports",
        CleanupKind.ShaderCache => "Shader caches",
        _ => "Game Atlas artwork cache",
    };

    public static string Explanation(CleanupKind kind) => kind switch
    {
        CleanupKind.Leftovers => "Folders in your Steam libraries that no installed game uses",
        CleanupKind.Temp => "Temporary files older than 7 days; files in use are skipped",
        CleanupKind.CrashDumps => "Reports saved when an app crashed; only your own",
        CleanupKind.ShaderCache => "Steam's saved shaders for each game",
        _ => "Covers, logos and backgrounds Game Atlas saved",
    };

    public static string? Note(CleanupKind kind) => kind switch
    {
        CleanupKind.ShaderCache => "Games may stutter while they rebuild them",
        CleanupKind.ArtCache => "Downloads again when needed",
        _ => null,
    };

    public static bool TickedAtFirst(CleanupKind kind) => kind is CleanupKind.Leftovers or CleanupKind.Temp or CleanupKind.CrashDumps;

    /// <summary>The folder each item of a category must be strictly inside.</summary>
    public static IReadOnlyList<string> RootsOf(CleanupKind kind, CleanupRoots roots) => (kind switch
    {
        CleanupKind.Leftovers => roots.SteamApps.Select(s => Path.Combine(s, "common")),
        CleanupKind.ShaderCache => roots.SteamApps.Select(s => Path.Combine(s, "shadercache")),
        CleanupKind.Temp => [roots.Temp],
        CleanupKind.CrashDumps => [roots.CrashDumps],
        _ => [roots.ArtCache],
    }).Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r!).ToList();

    public static IReadOnlyList<CleanupCategory> Scan(CleanupRoots roots, ICleanupDisk disk, DateTime nowUtc, CancellationToken ct = default) =>
        Enum.GetValues<CleanupKind>().Select(kind =>
        {
            ct.ThrowIfCancellationRequested();
            return new CleanupCategory(kind, Title(kind), Explanation(kind), Note(kind), TickedAtFirst(kind), Items(kind, roots, disk, nowUtc, ct));
        }).ToList();

    private static List<CleanupItem> Items(CleanupKind kind, CleanupRoots roots, ICleanupDisk disk, DateTime nowUtc, CancellationToken ct)
    {
        var items = new List<CleanupItem>();
        switch (kind)
        {
            case CleanupKind.Leftovers:
                foreach (var steamapps in roots.SteamApps)
                {
                    var common = Path.Combine(steamapps, "common");
                    if (!disk.DirectoryExists(common)) continue;
                    var used = InstallDirs(steamapps, disk);
                    foreach (var dir in Safe(() => disk.Directories(common)))
                    {
                        if (used.Contains(Path.GetFileName(dir)) || disk.IsLink(dir)) continue;
                        items.Add(new CleanupItem(dir, FolderSize(dir, disk, ct), true));
                    }
                }
                break;
            case CleanupKind.ShaderCache:
                foreach (var root in RootsOf(kind, roots))
                    foreach (var dir in Safe(() => disk.DirectoryExists(root) ? disk.Directories(root) : []))
                        if (!disk.IsLink(dir)) items.Add(new CleanupItem(dir, FolderSize(dir, disk, ct), true));
                break;
            case CleanupKind.Temp:
                foreach (var root in RootsOf(kind, roots))
                    AddFiles(root, disk, items, f => nowUtc - f.LastWriteUtc > TempAge, ct);
                break;
            default:
                foreach (var root in RootsOf(kind, roots))
                    AddFiles(root, disk, items, _ => true, ct);
                break;
        }
        return items.Where(i => i.Bytes > 0 || i.IsFolder).ToList();
    }

    /// <summary>The installdir of every appmanifest in a steamapps folder: the folders in common that are in use.</summary>
    public static HashSet<string> InstallDirs(string steamapps, ICleanupDisk disk)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, _, _) in Safe(() => disk.Files(steamapps)))
        {
            var name = Path.GetFileName(file);
            if (!name.StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".acf", StringComparison.OrdinalIgnoreCase)) continue;
            if (disk.ReadText(file) is { } text && InstallDir().Match(text) is { Success: true } m) used.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
        }
        return used;
    }

    private static void AddFiles(string root, ICleanupDisk disk, List<CleanupItem> items, Func<(string Path, long Bytes, DateTime LastWriteUtc), bool> keep, CancellationToken ct)
    {
        if (!disk.DirectoryExists(root) || disk.IsLink(root)) return;
        foreach (var f in Safe(() => disk.Files(root)))
            if (keep(f) && !disk.IsLink(f.Path)) items.Add(new CleanupItem(f.Path, f.Bytes, false));
        foreach (var dir in Safe(() => disk.Directories(root)))
        {
            ct.ThrowIfCancellationRequested();
            if (!disk.IsLink(dir)) AddFiles(dir, disk, items, keep, ct);
        }
    }

    /// <summary>A folder's size, never following links.</summary>
    public static long FolderSize(string folder, ICleanupDisk disk, CancellationToken ct = default)
    {
        long total = 0;
        foreach (var f in Safe(() => disk.Files(folder))) if (!disk.IsLink(f.Path)) total += f.Bytes;
        foreach (var dir in Safe(() => disk.Directories(folder)))
        {
            ct.ThrowIfCancellationRequested();
            if (!disk.IsLink(dir)) total += FolderSize(dir, disk, ct);
        }
        return total;
    }

    /// <summary>The check right before a delete: strictly inside the category's folder, by #267's rules.</summary>
    public static SafetyVerdict Check(CleanupKind kind, CleanupItem item, CleanupRoots roots, IReadOnlyList<string> protectedFolders, IPathProbe probe)
    {
        var allowed = RootsOf(kind, roots);
        // The roots themselves must not be protected folders or drive roots (a temp folder set to C:\ is refused).
        if (allowed.Count == 0) return new SafetyVerdict(SafetyRefusal.NoLibrary);
        return item.IsFolder
            ? UninstallSafety.CheckFolder(item.Path, allowed, protectedFolders, probe)
            : UninstallSafety.CheckFile(item.Path, allowed, protectedFolders, probe);
    }

    /// <summary>Deletes the ticked categories' items that pass <see cref="Check"/>; anything refused or locked is skipped.</summary>
    public static CleanupResult Run(IEnumerable<CleanupCategory> ticked, CleanupRoots roots, IReadOnlyList<string> protectedFolders, IPathProbe probe,
        Func<SafetyVerdict, bool, DeleteResult> delete, CancellationToken ct = default)
    {
        long bytes = 0;
        int removed = 0, skipped = 0;
        var log = new List<string>();
        foreach (var category in ticked)
            foreach (var item in category.Items)
            {
                ct.ThrowIfCancellationRequested();
                var verdict = Check(category.Kind, item, roots, protectedFolders, probe);
                if (!verdict.Allowed)
                {
                    skipped++;
                    log.Add($"{category.Kind}: refused {item.Path} ({verdict.Reason})");
                    continue;
                }
                try
                {
                    var r = delete(verdict, item.IsFolder);
                    bytes += r.Bytes;
                    if (r.Complete) removed++; else skipped++;
                    log.Add($"{category.Kind}: removed {item.Path} ({r.Bytes} bytes{(r.Complete ? "" : $", {r.Failed.Count} in use and kept")})");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    skipped++;
                    log.Add($"{category.Kind}: skipped {item.Path} ({e.GetType().Name})");
                }
            }
        return new CleanupResult(bytes, removed, skipped, log);
    }

    /// <summary>"1.2 GB", "340 MB", "12 KB": sizes as Windows shows them (1024-based).</summary>
    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.#} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} bytes",
    };

    private static IEnumerable<T> Safe<T>(Func<IEnumerable<T>> list)
    {
        try { return list().ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex InstallDir();
}

/// <summary>The real disk, for the app.</summary>
public sealed class CleanupDisk : ICleanupDisk
{
    public static readonly CleanupDisk Instance = new();
    private static readonly EnumerationOptions Options = new() { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = 0 };

    public bool DirectoryExists(string path) => Directory.Exists(path);
    public bool FileExists(string path) => File.Exists(path);
    public bool IsLink(string path) => DiskProbe.Instance.IsLink(path);
    public IEnumerable<string> Directories(string folder) => Directory.EnumerateDirectories(folder, "*", Options);
    public IEnumerable<(string Path, long Bytes, DateTime LastWriteUtc)> Files(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", Options).Select(f => (f.FullName, f.Length, f.LastWriteTimeUtc));
    public string? ReadText(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
