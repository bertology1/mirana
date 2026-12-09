namespace GameAtlas.Core.Stores;

/// <summary>Why a delete was refused (#267). <see cref="Ok"/> means it may go ahead.</summary>
public enum SafetyRefusal
{
    Ok,
    NotAFullPath,
    NoLibrary,
    LibraryMissing,
    OutsideLibrary,
    IsLibrary,
    DriveRoot,
    Protected,
    HoldsProtected,
    LinkInPath,
    Missing,
}

/// <summary>The answer to "may this folder be deleted?": the resolved path when it may, the reason when it may not.</summary>
public sealed record SafetyVerdict(SafetyRefusal Refusal, string? Path = null)
{
    public bool Allowed => Refusal == SafetyRefusal.Ok;

    public string Reason => Refusal switch
    {
        SafetyRefusal.Ok => "allowed",
        SafetyRefusal.NotAFullPath => "not a full path",
        SafetyRefusal.NoLibrary => "no store library was found for it",
        SafetyRefusal.LibraryMissing => "the store library doesn't exist",
        SafetyRefusal.OutsideLibrary => "it isn't inside the store's library",
        SafetyRefusal.IsLibrary => "it's the library itself, not a game in it",
        SafetyRefusal.DriveRoot => "it's a drive's root",
        SafetyRefusal.Protected => "it's a protected folder",
        SafetyRefusal.HoldsProtected => "it holds a protected folder",
        SafetyRefusal.LinkInPath => "a link or junction is on the way to it",
        SafetyRefusal.Missing => "it doesn't exist",
        _ => Refusal.ToString(),
    };
}

/// <summary>What the safety check needs from the disk, so tests can stand in for Windows.</summary>
public interface IPathProbe
{
    bool DirectoryExists(string path);
    bool FileExists(string path);
    /// <summary>True for a symbolic link, junction or other reparse point (a file or a folder).</summary>
    bool IsLink(string path);
}

public sealed class DiskProbe : IPathProbe
{
    public static readonly DiskProbe Instance = new();
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public bool FileExists(string path) => File.Exists(path);
    public bool IsLink(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; } // can't tell: treat as unsafe
    }
}

/// <summary>
/// #267: the rules every uninstall Game Atlas does itself goes through. A folder may be deleted only when it's strictly
/// inside a store library that store's own records name (Steam's steamapps\common, the XboxGames folder, the GOG install
/// path), isn't a drive root, a protected folder (the user folder, Program Files, Windows, Game Atlas's own) or a folder
/// that holds one, and no folder from the library down to it is a link or junction (no escapes).
/// </summary>
public static class UninstallSafety
{
    private static readonly StringComparison Cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Folders never deleted, nor any folder holding one, whatever the library says.</summary>
    public static IReadOnlyList<string> ProtectedFolders(IEnumerable<string?> extra)
    {
        var list = new List<string?>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            AppContext.BaseDirectory, // Game Atlas itself
        };
        list.AddRange(extra);
        return list.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => Normalize(p!)).Distinct(StringComparer.FromComparison(Cmp)).ToList();
    }

    /// <summary>Checks a game's folder: it must be a folder strictly inside one of <paramref name="libraries"/>.</summary>
    public static SafetyVerdict CheckFolder(string? target, IEnumerable<string?> libraries, IReadOnlyList<string> protectedFolders, IPathProbe probe)
    {
        var verdict = CheckPath(target, libraries, protectedFolders, probe);
        if (!verdict.Allowed) return verdict;
        return probe.DirectoryExists(verdict.Path!) ? verdict : new(SafetyRefusal.Missing);
    }

    /// <summary>Checks one file (Steam's appmanifest): it must sit strictly inside one of <paramref name="libraries"/>.</summary>
    public static SafetyVerdict CheckFile(string? target, IEnumerable<string?> libraries, IReadOnlyList<string> protectedFolders, IPathProbe probe)
    {
        var verdict = CheckPath(target, libraries, protectedFolders, probe);
        if (!verdict.Allowed) return verdict;
        return probe.FileExists(verdict.Path!) ? verdict : new(SafetyRefusal.Missing);
    }

    private static SafetyVerdict CheckPath(string? target, IEnumerable<string?> libraries, IReadOnlyList<string> protectedFolders, IPathProbe probe)
    {
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathFullyQualified(target)) return new(SafetyRefusal.NotAFullPath);
        var path = Normalize(target);
        if (IsRoot(path)) return new(SafetyRefusal.DriveRoot);

        var libs = libraries.Where(l => !string.IsNullOrWhiteSpace(l) && Path.IsPathFullyQualified(l!)).Select(l => Normalize(l!)).ToList();
        if (libs.Count == 0) return new(SafetyRefusal.NoLibrary);
        if (libs.RemoveAll(IsRoot) > 0 && libs.Count == 0) return new(SafetyRefusal.DriveRoot); // a library at a drive's root is too wide
        if (libs.Any(l => string.Equals(l, path, Cmp))) return new(SafetyRefusal.IsLibrary);
        var library = libs.Where(l => IsInside(path, l)).OrderByDescending(l => l.Length).FirstOrDefault();
        if (library is null) return new(SafetyRefusal.OutsideLibrary);
        if (!probe.DirectoryExists(library)) return new(SafetyRefusal.LibraryMissing);

        foreach (var p in protectedFolders)
        {
            if (string.Equals(p, path, Cmp)) return new(SafetyRefusal.Protected);
            if (IsInside(p, path)) return new(SafetyRefusal.HoldsProtected);
        }

        // From the drive down to the target, no folder may be a link: a junction in the library (or above it) could
        // point the delete somewhere else entirely.
        var root = Path.GetPathRoot(path)!;
        var walk = root;
        foreach (var part in path[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            walk = Path.Combine(walk, part);
            if ((probe.DirectoryExists(walk) || probe.FileExists(walk)) && probe.IsLink(walk)) return new(SafetyRefusal.LinkInPath);
        }
        return new(SafetyRefusal.Ok, path);
    }

    private static bool IsRoot(string path) =>
        path.Length <= 3 || string.Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path) ?? ""), path, Cmp);

    /// <summary>A full path without "..", "." or a trailing separator.</summary>
    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <summary>True when <paramref name="path"/> is strictly inside <paramref name="folder"/>.</summary>
    public static bool IsInside(string path, string folder)
    {
        var f = Path.TrimEndingDirectorySeparator(folder);
        return path.Length > f.Length + 1 && path.StartsWith(f, Cmp) && path[f.Length] is '\\' or '/';
    }
}

/// <summary>What a delete removed, for the log.</summary>
public sealed record DeleteResult(int Files, long Bytes, int Links, IReadOnlyList<string> Failed)
{
    public bool Complete => Failed.Count == 0;
}

/// <summary>
/// #267: deletes a folder that <see cref="UninstallSafety"/> allowed, without following links: a link or junction inside
/// it is removed itself, never what it points to. Read-only files are made writable first.
/// </summary>
public static class SafeDelete
{
    public static DeleteResult Folder(SafetyVerdict verdict, CancellationToken ct = default)
    {
        if (!verdict.Allowed || verdict.Path is null) throw new InvalidOperationException($"Refused: {verdict.Reason}");
        var stats = new Stats();
        Remove(new DirectoryInfo(verdict.Path), stats, ct);
        return new(stats.Files, stats.Bytes, stats.Links, stats.Failed);
    }

    public static DeleteResult File(SafetyVerdict verdict)
    {
        if (!verdict.Allowed || verdict.Path is null) throw new InvalidOperationException($"Refused: {verdict.Reason}");
        var stats = new Stats();
        RemoveFile(new FileInfo(verdict.Path), stats);
        return new(stats.Files, stats.Bytes, stats.Links, stats.Failed);
    }

    private sealed class Stats
    {
        public int Files, Links;
        public long Bytes;
        public readonly List<string> Failed = [];
    }

    private static void Remove(DirectoryInfo dir, Stats stats, CancellationToken ct)
    {
        IEnumerable<FileSystemInfo> entries;
        try { entries = dir.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0 }).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stats.Failed.Add(dir.FullName); return; }
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                // The link itself goes; what it points to stays.
                try
                {
                    if (entry is DirectoryInfo d) d.Delete(false); else entry.Delete();
                    stats.Links++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stats.Failed.Add(entry.FullName); }
            }
            else if (entry is DirectoryInfo sub) Remove(sub, stats, ct);
            else RemoveFile((FileInfo)entry, stats);
        }
        try
        {
            if ((dir.Attributes & FileAttributes.ReadOnly) != 0) dir.Attributes &= ~FileAttributes.ReadOnly;
            dir.Delete(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stats.Failed.Add(dir.FullName); }
    }

    private static void RemoveFile(FileInfo file, Stats stats)
    {
        try
        {
            var length = file.Length;
            if (file.IsReadOnly) file.IsReadOnly = false;
            file.Delete();
            stats.Files++;
            stats.Bytes += length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stats.Failed.Add(file.FullName); }
    }
}
