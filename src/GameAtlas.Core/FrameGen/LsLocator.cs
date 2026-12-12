using GameAtlas.Core.Parsing;
using GameAtlas.Core.Platform;

namespace GameAtlas.Core.FrameGen;

/// <summary>Lossless Scaling as installed by the user's own Steam (#122). Game Atlas never bundles or copies its files.</summary>
public sealed record LsInstall(string ExePath, Version FileVersion, string? SteamBuildId, string SettingsPath, bool SettingsExists)
{
    /// <summary>The folder LS is installed in (its Steam library's common\&lt;installdir&gt;).</summary>
    public string InstallDir => Path.GetDirectoryName(ExePath) ?? "";
}

/// <summary>What frame generation can do right now (#122, #124, #129).</summary>
public enum LsAvailability
{
    /// <summary>No appmanifest_993090 in any Steam library, or the exe is missing, or no Steam at all.</summary>
    NotInstalled,
    /// <summary>Installed, but the one-time setup (#123) hasn't been done or needs repairing.</summary>
    SetupNeeded,
    /// <summary>A Lossless Scaling version Game Atlas hasn't been tested with (#124): its settings are read-only.</summary>
    UnsupportedVersion,
    Ready,
}

/// <summary>
/// Finds Lossless Scaling (Steam app 993090) through Steam's own files, without launching Steam or LS (#122): Steam's
/// path from the registry, the libraries in libraryfolders.vdf that list 993090, the app manifest's installdir and
/// buildid, LosslessScaling.exe's file version, and whether %LocalAppData%\Lossless Scaling\Settings.xml exists yet.
/// Ownership is inferred from the install; no Steam Web API call.
/// </summary>
public sealed class LsLocator(IRegistry registry, Func<string, Version?> fileVersion, string localAppData)
{
    public const string AppId = "993090";
    public const string ExeName = "LosslessScaling.exe";
    public const string ProcessName = "LosslessScaling";
    public const string SettingsFolder = "Lossless Scaling";

    /// <summary>Steam's folder: HKCU SteamPath, else HKLM (WOW6432Node) InstallPath.</summary>
    public string? SteamRoot()
    {
        string?[] candidates =
        [
            registry.GetValue(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            registry.GetValue(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
        ];
        return candidates
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar))
            .FirstOrDefault(c => Directory.Exists(Path.Combine(c, "steamapps")));
    }

    /// <summary>The install, or null when LS isn't installed (no Steam, no library lists 993090, or the exe is gone).</summary>
    public LsInstall? Locate()
    {
        if (SteamRoot() is not { } root) return null;
        var libraries = new List<string>();
        var foldersFile = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        var parsed = File.Exists(foldersFile) ? ParseLibraries(SafeRead(foldersFile)) : [];
        // The libraries that list 993090 first (LS is often on a second drive such as D:\SteamLibrary), then the rest,
        // as an old libraryfolders.vdf has no apps lists.
        libraries.AddRange(parsed.Where(l => l.Apps.Contains(AppId)).Select(l => l.Path));
        libraries.AddRange(parsed.Where(l => l.Apps.Count == 0).Select(l => l.Path));
        if (!parsed.Any(l => l.Apps.Count > 0)) libraries.Add(root);
        foreach (var library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var manifest = Path.Combine(library, "steamapps", $"appmanifest_{AppId}.acf");
            if (!File.Exists(manifest)) continue;
            var (installDir, buildId) = ParseManifest(SafeRead(manifest));
            var exe = Path.Combine(library, "steamapps", "common", installDir ?? SettingsFolder, ExeName);
            if (!File.Exists(exe)) continue;
            var settings = SettingsPath(localAppData);
            return new LsInstall(exe, fileVersion(exe) ?? new Version(0, 0), buildId, settings, File.Exists(settings));
        }
        return null;
    }

    public static string SettingsPath(string localAppData) => Path.Combine(localAppData, SettingsFolder, "Settings.xml");

    /// <summary>Each library's path and the app ids its "apps" block lists (empty for the old format).</summary>
    public static IReadOnlyList<(string Path, IReadOnlySet<string> Apps)> ParseLibraries(string vdf)
    {
        var result = new List<(string, IReadOnlySet<string>)>();
        var root = VdfNode.Parse(vdf)["libraryfolders"];
        if (root is null) return result;
        foreach (var (key, node) in root.Children)
        {
            if (!key.All(char.IsDigit)) continue;
            var path = node.Value ?? node.GetString("path");
            if (string.IsNullOrWhiteSpace(path)) continue;
            var apps = new HashSet<string>(node["apps"]?.Children.Select(c => c.Key) ?? []);
            result.Add((path, apps));
        }
        return result;
    }

    /// <summary>installdir and buildid from an app manifest.</summary>
    public static (string? InstallDir, string? BuildId) ParseManifest(string acf)
    {
        var state = VdfNode.Parse(acf)["AppState"];
        return (state?.GetString("installdir"), state?.GetString("buildid"));
    }

    private static string SafeRead(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }
}
