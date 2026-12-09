using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>
/// #265: what removing a Steam game deletes, read from Steam's own records: the library that holds
/// appmanifest_&lt;appid&gt;.acf (libraryfolders.vdf), the game's folder from the manifest's installdir, and its workshop
/// content. Nothing here is guessed from the game's title.
/// </summary>
public sealed record SteamRemoval(string AppId, string SteamApps, string Manifest, string GameDir, string? WorkshopDir)
{
    /// <summary>The library folders each delete must stay inside.</summary>
    public string Common => Path.Combine(SteamApps, "common");
    public string WorkshopContent => Path.Combine(SteamApps, "workshop", "content");
}

public static partial class SteamUninstall
{
    /// <summary>Finds the game in Steam's libraries; null when no library has its manifest or the manifest is odd.</summary>
    public static SteamRemoval? Resolve(string steamRoot, string appId)
    {
        if (!AppIdPattern().IsMatch(appId)) return null;
        var libraries = new List<string> { steamRoot };
        var foldersFile = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(foldersFile)) libraries.AddRange(SteamScanner.ParseLibraryFolders(File.ReadAllText(foldersFile)));
        }
        catch (IOException) { }
        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            var manifest = Path.Combine(apps, $"appmanifest_{appId}.acf");
            if (!File.Exists(manifest)) continue;
            SteamScanner.AppManifest? m;
            try { m = SteamScanner.ParseAppManifest(File.ReadAllText(manifest)); }
            catch (IOException) { return null; }
            if (m is null || m.AppId != appId || !IsPlainFolderName(m.InstallDir)) return null;
            var workshop = Path.Combine(apps, "workshop", "content", appId);
            return new(appId, apps, manifest, Path.Combine(apps, "common", m.InstallDir), Directory.Exists(workshop) ? workshop : null);
        }
        return null;
    }

    /// <summary>One folder name: no separators, no leading or trailing dot ("..", ".", "....x"), no characters Windows refuses, not blank.</summary>
    public static bool IsPlainFolderName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim() == name && !name.StartsWith('.') && !name.EndsWith('.') &&
        name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0 && !name.Any(char.IsControl);

    [GeneratedRegex(@"^\d{1,10}$")]
    private static partial Regex AppIdPattern();
}

/// <summary>#266: a GOG game's own uninstaller, run silently.</summary>
public static partial class GogUninstall
{
    public static readonly string[] SilentArgs = ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART"];

    /// <summary>
    /// The uninstaller in the game's folder (unins000.exe, the lowest number when there are several), only when the
    /// folder is the game's: it holds goggame-&lt;id&gt;.info. Null otherwise (the fallback is GOG Galaxy).
    /// </summary>
    public static string? FindUninstaller(string? installDir, string? gameId)
    {
        if (string.IsNullOrEmpty(installDir) || string.IsNullOrEmpty(gameId) || !GameIdPattern().IsMatch(gameId)) return null;
        try
        {
            if (!Directory.Exists(installDir) || !File.Exists(Path.Combine(installDir, $"goggame-{gameId}.info"))) return null;
            return Directory.EnumerateFiles(installDir, "unins*.exe", SearchOption.TopDirectoryOnly)
                .Where(f => UninstallerName().IsMatch(Path.GetFileName(f)))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Gone when its folder is, or the folder no longer holds the game's info file (only saves were left).</summary>
    public static bool IsGone(string? installDir, string? gameId) =>
        string.IsNullOrEmpty(installDir) || !Directory.Exists(installDir) ||
        (!string.IsNullOrEmpty(gameId) && !File.Exists(Path.Combine(installDir, $"goggame-{gameId}.info")));

    [GeneratedRegex(@"^\d{1,20}$")]
    private static partial Regex GameIdPattern();

    [GeneratedRegex(@"^unins\d{3}\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex UninstallerName();
}

/// <summary>An installed package as Windows lists it (#264), without the WinRT types so it can be tested.</summary>
public sealed record PackageInfo(string FamilyName, string FullName, string? InstalledPath, bool IsFramework = false,
    bool IsResource = false, bool IsBundle = false);

/// <summary>#263, #264: which installed package is the Xbox game, and the Settings link for it.</summary>
public static partial class XboxUninstall
{
    /// <summary>A package family name: Name_PublisherId (13 lower-case base-32 characters).</summary>
    public static bool IsFamilyName(string? pfn) => pfn is not null && FamilyPattern().IsMatch(pfn);

    /// <summary>
    /// The game's package: never Game Atlas's own, a framework or a resource package. The family must be the game's
    /// (its computed family name) or the package must be installed in the game's folder; null when neither holds.
    /// </summary>
    public static PackageInfo? Pick(IEnumerable<PackageInfo> packages, Game game, string ownFamily)
    {
        var candidates = packages.Where(p => !p.IsFramework && !p.IsResource &&
            !string.Equals(p.FamilyName, ownFamily, StringComparison.OrdinalIgnoreCase) && IsFamilyName(p.FamilyName)).ToList();
        var byFamily = candidates.Where(p => string.Equals(p.FamilyName, game.StoreGameId, StringComparison.OrdinalIgnoreCase)).ToList();
        var byFolder = candidates.Where(p => SameFolder(p.InstalledPath, game.InstallDir)).ToList();
        return byFamily.FirstOrDefault(p => byFolder.Contains(p)) ?? byFolder.FirstOrDefault() ?? byFamily.FirstOrDefault();
    }

    /// <summary>The package is installed in the game's folder (the folder itself, or the game's Content inside it).</summary>
    public static bool SameFolder(string? installed, string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(installed) || string.IsNullOrWhiteSpace(gameDir)) return false;
        var a = Path.TrimEndingDirectorySeparator(installed);
        var b = Path.TrimEndingDirectorySeparator(gameDir);
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || UninstallSafety.IsInside(b, a) && Depth(b) - Depth(a) <= 1;
    }

    private static int Depth(string p) => p.Count(c => c is '\\' or '/');

    /// <summary>
    /// Windows' page for one app. Only with a real, verified family name that isn't Game Atlas's own: without one, Windows
    /// opens the page of the app that asked, Game Atlas (#263). Null means don't open anything.
    /// </summary>
    public static string? SettingsLink(string? pfn, string ownFamily) =>
        IsFamilyName(pfn) && !string.Equals(pfn, ownFamily, StringComparison.OrdinalIgnoreCase)
            ? $"ms-settings:appsfeatures-app?{pfn}"
            : null;

    [GeneratedRegex(@"^[A-Za-z0-9.\-]{3,50}_[a-z0-9]{13}$")]
    private static partial Regex FamilyPattern();
}
