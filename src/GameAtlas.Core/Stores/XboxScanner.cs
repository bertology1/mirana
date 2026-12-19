using System.Text;
using System.Xml.Linq;
using GameAtlas.Core.Models;
using GameAtlas.Core.Parsing;
using GameAtlas.Core.Platform;

namespace GameAtlas.Core.Stores;

/// <summary>
/// Finds Xbox / PC Game Pass games. The Xbox app installs GDK games into a gaming folder on each
/// drive (default "XboxGames"), recorded in a hidden "&lt;drive&gt;\.GamingRoot" file. Each game folder
/// holds Content\appxmanifest.xml and Content\MicrosoftGame.config.
/// Games are launched through their AUMID, so the Xbox app's own checks (licence, updates) still apply.
/// </summary>
public sealed class XboxScanner(IEnumerable<string>? gamingFoldersOverride = null) : IStoreScanner
{
    public StoreId Store => StoreId.Xbox;

    public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.Run(() => Scan(ct), ct);

    private IReadOnlyList<Game> Scan(CancellationToken ct)
    {
        var folders = (gamingFoldersOverride ?? FindGamingFolders()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (folders.Count == 0) throw new StoreNotInstalledException(Store);
        var games = new List<Game>();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var gameDir in Directory.EnumerateDirectories(folder))
            {
                ct.ThrowIfCancellationRequested();
                var content = Path.Combine(gameDir, "Content");
                if (!File.Exists(Path.Combine(content, "appxmanifest.xml"))) continue;
                try
                {
                    if (ReadGame(content, Path.GetFileName(gameDir)) is { } g) games.Add(g);
                }
                catch (Exception e) when (e is IOException or System.Xml.XmlException or UnauthorizedAccessException) { }
            }
        }
        return games;
    }

    /// <summary>Gaming folders from every fixed drive's .GamingRoot file, plus the default name.</summary>
    public static IEnumerable<string> FindGamingFolders()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
            var root = drive.RootDirectory.FullName;
            var marker = Path.Combine(root, ".GamingRoot");
            if (File.Exists(marker))
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(marker); } catch (IOException) { continue; }
                foreach (var p in ParseGamingRoot(bytes)) yield return Path.IsPathRooted(p) ? p : Path.Combine(root, p);
            }
            var fallback = Path.Combine(root, "XboxGames");
            if (Directory.Exists(fallback)) yield return fallback;
        }
    }

    /// <summary>.GamingRoot: "RGBX" magic, a 4-byte header field, then NUL-separated UTF-16LE paths.</summary>
    public static IReadOnlyList<string> ParseGamingRoot(byte[] bytes)
    {
        if (bytes.Length < 8 || Encoding.ASCII.GetString(bytes, 0, 4) != "RGBX") return [];
        var text = Encoding.Unicode.GetString(bytes, 8, (bytes.Length - 8) & ~1);
        return text.Split('\0', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public static Game? ReadGame(string contentDir, string folderName)
    {
        var manifest = XDocument.Load(Path.Combine(contentDir, "appxmanifest.xml"));
        var identity = manifest.Descendants().FirstOrDefault(e => e.Name.LocalName == "Identity");
        var app = manifest.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application");
        var name = identity?.Attribute("Name")?.Value;
        var publisher = identity?.Attribute("Publisher")?.Value;
        var appId = app?.Attribute("Id")?.Value;
        if (name is null || publisher is null || appId is null) return null;

        XElement? shell = null;
        var configPath = Path.Combine(contentDir, "MicrosoftGame.config");
        if (File.Exists(configPath))
            shell = XDocument.Load(configPath).Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals");

        var title = new[]
            {
                manifest.Descendants().FirstOrDefault(e => e.Name.LocalName == "DisplayName")?.Value,
                shell?.Attribute("DefaultDisplayName")?.Value,
                app?.Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements")?.Attribute("DisplayName")?.Value,
            }
            .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && !t.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            ?? folderName;

        string? Asset(string? relative) =>
            string.IsNullOrEmpty(relative) ? null : AssetResolver.ResolveQualified(AssetResolver.Combine(contentDir, relative));

        var visuals = app?.Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
        var pfn = PackageFamily.FamilyName(name, publisher);
        return new Game
        {
            Id = $"xbox:{pfn}",
            Store = StoreId.Xbox,
            StoreGameId = pfn,
            Title = title,
            InstallDir = contentDir,
            Launch = new AppxLaunch($"{pfn}!{appId}"),
            Art = new GameArt(
                Cover: Asset(shell?.Attribute("Square480x480Logo")?.Value) ?? Asset(visuals?.Attribute("Square150x150Logo")?.Value),
                // #330: no Logo: a package's StoreLogo is a square store tile, not a title logo. SteamGridDB fills it in,
                // or Home shows the game's name.
                Hero: Asset(shell?.Attribute("SplashScreenImage")?.Value)),
        };
    }
}
