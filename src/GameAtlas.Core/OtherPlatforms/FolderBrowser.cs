namespace GameAtlas.Core.OtherPlatforms;

public enum BrowseKind { Up, UseFolder, Drive, Folder, Program }

/// <summary>One row of the controller folder browser (#306).</summary>
public sealed record BrowseEntry(BrowseKind Kind, string Label, string Path, string? Detail = null);

/// <summary>
/// Add launcher's controller-friendly browser (#306): drives, then folders, then (when picking the program) .exe files.
/// A opens a folder or picks; "Up a folder" goes back. Hidden and system folders are left out; a folder that can't
/// be read shows as empty rather than failing.
/// </summary>
public static class FolderBrowser
{
    /// <summary>The rows for <paramref name="path"/> (null: the drives). Folders and programs A–Z, folders first.</summary>
    public static IReadOnlyList<BrowseEntry> List(string? path, bool programs, Func<IReadOnlyList<(string Root, string Label)>>? drives = null)
    {
        var list = new List<BrowseEntry>();
        if (string.IsNullOrEmpty(path))
        {
            foreach (var (root, label) in (drives ?? Drives)())
                list.Add(new BrowseEntry(BrowseKind.Drive, label, root));
            return list;
        }
        list.Add(new BrowseEntry(BrowseKind.Up, "Up a folder", Parent(path) ?? ""));
        if (!programs) list.Add(new BrowseEntry(BrowseKind.UseFolder, "Use this folder", path));
        try
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            list.AddRange(Directory.EnumerateDirectories(path, "*", options)
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .Select(d => new BrowseEntry(BrowseKind.Folder, System.IO.Path.GetFileName(d), d)));
            if (programs)
                list.AddRange(Directory.EnumerateFiles(path, "*.exe", options)
                    .Order(StringComparer.CurrentCultureIgnoreCase)
                    .Select(f => new BrowseEntry(BrowseKind.Program, System.IO.Path.GetFileName(f), f)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list;
    }

    /// <summary>The folder above, or null at a drive's root (Up then shows the drives).</summary>
    public static string? Parent(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        if (trimmed.Length == 0) return null;
        var parent = System.IO.Path.GetDirectoryName(trimmed);
        return string.IsNullOrEmpty(parent) || parent == trimmed ? null : parent;
    }

    /// <summary>Ready drives as "C: · This PC", "D: · SD card" (removable drives).</summary>
    public static IReadOnlyList<(string Root, string Label)> Drives()
    {
        var list = new List<(string, string)>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType is DriveType.CDRom or DriveType.NoRootDirectory or DriveType.Unknown) continue;
                list.Add((d.RootDirectory.FullName, DriveLabel(d.Name, d.DriveType, SafeLabel(d))));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list;
    }

    private static string? SafeLabel(DriveInfo d)
    {
        try { return d.VolumeLabel; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string DriveLabel(string name, DriveType type, string? volume)
    {
        var letter = name.TrimEnd('\\', '/');
        var kind = type switch
        {
            DriveType.Removable => "SD card or USB drive",
            DriveType.Network => "Network drive",
            _ => string.IsNullOrWhiteSpace(volume) ? "This PC" : volume.Trim(),
        };
        return $"{letter} · {kind}";
    }

    /// <summary>The Game folder step's second line: "SD card or USB drive · 44 files found".</summary>
    public static string FolderDetail(string folder, int matching)
    {
        var kind = "This PC";
        try
        {
            var root = System.IO.Path.GetPathRoot(folder);
            if (!string.IsNullOrEmpty(root))
            {
                var d = new DriveInfo(root);
                kind = d.DriveType switch { DriveType.Removable => "SD card or USB drive", DriveType.Network => "Network drive", _ => "This PC" };
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
        return $"{kind} · {(matching == 1 ? "1 file" : $"{matching} files")} found";
    }
}
