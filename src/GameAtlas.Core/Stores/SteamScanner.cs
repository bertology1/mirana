using GameAtlas.Core.Models;
using GameAtlas.Core.Parsing;
using GameAtlas.Core.Platform;

namespace GameAtlas.Core.Stores;

public sealed class SteamScanner(IRegistry registry, string? steamRootOverride = null) : IStoreScanner
{
    /// <summary>App ids that are tools or runtimes, not games.</summary>
    internal static readonly HashSet<string> NonGameAppIds =
    [
        "228980", // Steamworks Common Redistributables
        "1070560", "1391110", "1628350", // Steam Linux Runtimes
        "1493710", // Proton Experimental
        "250820", // SteamVR
        "1826330", // Steam Audio
    ];

    public StoreId Store => StoreId.Steam;

    public string? FindSteamRoot()
    {
        string?[] candidates =
        [
            steamRootOverride,
            registry.GetValue(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            registry.GetValue(RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            @"C:\Program Files (x86)\Steam",
        ];
        return candidates
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => Path.GetFullPath(c!.Replace('/', Path.DirectorySeparatorChar)))
            .FirstOrDefault(c => Directory.Exists(Path.Combine(c, "steamapps")));
    }

    public Task<IReadOnlyList<Game>> ScanAsync(CancellationToken ct = default) => Task.Run(() => Scan(ct), ct);

    private IReadOnlyList<Game> Scan(CancellationToken ct)
    {
        var root = FindSteamRoot() ?? throw new StoreNotInstalledException(Store);
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        var foldersFile = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(foldersFile))
            foreach (var lib in ParseLibraryFolders(File.ReadAllText(foldersFile)))
                libraries.Add(lib);

        var user = SteamAccount.CurrentUser(root);
        var playtimes = user is null ? new Dictionary<string, int>() : SteamAccount.Playtimes(root, user);

        var games = new List<Game>();
        foreach (var lib in libraries)
        {
            ct.ThrowIfCancellationRequested();
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                AppManifest? m;
                try { m = ParseAppManifest(File.ReadAllText(file)); }
                catch (IOException) { continue; }
                if (m is null || m.State is InstallState.NotInstalled or InstallState.Installing || IsTool(m)) continue;
                games.Add(new Game
                {
                    Id = $"steam:{m.AppId}",
                    Store = StoreId.Steam,
                    StoreGameId = m.AppId,
                    Title = m.Name,
                    InstallDir = Path.Combine(apps, "common", m.InstallDir),
                    Launch = new UriLaunch($"steam://rungameid/{m.AppId}"),
                    Art = FindArt(root, m.AppId),
                    LastPlayed = m.LastPlayed,
                    PlaytimeMinutes = playtimes.TryGetValue(m.AppId, out var minutes) ? minutes : null,
                    Install = m.State,
                    InstallProgress = m.Progress,
                });
            }
        }
        return games;
    }

    private static bool IsTool(AppManifest m) =>
        NonGameAppIds.Contains(m.AppId) ||
        m.Name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
        m.Name.StartsWith("Proton ", StringComparison.OrdinalIgnoreCase) ||
        m.Name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> ParseLibraryFolders(string vdf)
    {
        var root = VdfNode.Parse(vdf)["libraryfolders"];
        if (root is null) return [];
        var result = new List<string>();
        foreach (var (key, node) in root.Children)
        {
            if (!key.All(char.IsDigit)) continue;
            var path = node.Value ?? node.GetString("path"); // legacy: "1" "D:\\Lib"; new: "1" { "path" "..." }
            if (!string.IsNullOrWhiteSpace(path)) result.Add(path);
        }
        return result;
    }

    public sealed record AppManifest(string AppId, string Name, string InstallDir, InstallState State, DateTimeOffset? LastPlayed, double? Progress = null)
    {
        public bool FullyInstalled => State == InstallState.Installed;
    }

    // Steam's AppState StateFlags.
    private const int UpdateRequired = 2, FullyInstalled = 4, UpdateRunning = 256, UpdatePaused = 512, UpdateStarted = 1024, Downloading = 1048576;

    /// <summary>
    /// Install state from StateFlags: 4 installed; 6 installed with an update waiting; 1026 and friends downloading.
    /// A download for a game that was never fully installed (LastUpdated 0) is a first install.
    /// </summary>
    public static (InstallState State, double? Progress) ReadState(int flags, long lastUpdated, long downloaded, long toDownload)
    {
        double? progress = toDownload > 0 ? Math.Clamp(downloaded / (double)toDownload, 0, 1) : null;
        var active = (flags & (UpdateRunning | UpdateStarted | Downloading)) != 0;
        if (active || (flags & UpdatePaused) != 0)
            return (lastUpdated > 0 || (flags & FullyInstalled) != 0 ? InstallState.Updating : InstallState.Installing, progress);
        if ((flags & FullyInstalled) == 0) return (InstallState.NotInstalled, null);
        return ((flags & UpdateRequired) != 0 ? InstallState.UpdateAvailable : InstallState.Installed, null);
    }

    public static AppManifest? ParseAppManifest(string acf)
    {
        var state = VdfNode.Parse(acf)["AppState"];
        var appId = state?.GetString("appid");
        var name = state?.GetString("name");
        if (state is null || appId is null || name is null) return null;
        _ = int.TryParse(state.GetString("StateFlags"), out var flags);
        _ = long.TryParse(state.GetString("LastPlayed"), out var lastPlayed);
        _ = long.TryParse(state.GetString("LastUpdated"), out var lastUpdated);
        _ = long.TryParse(state.GetString("BytesDownloaded"), out var downloaded);
        _ = long.TryParse(state.GetString("BytesToDownload"), out var toDownload);
        var (install, progress) = ReadState(flags, lastUpdated, downloaded, toDownload);
        return new AppManifest(
            appId,
            name,
            state.GetString("installdir") ?? "",
            install,
            lastPlayed > 0 ? DateTimeOffset.FromUnixTimeSeconds(lastPlayed) : null,
            progress);
    }

    /// <summary>Prefer Steam's local library cache; fall back to the public CDN.</summary>
    internal static GameArt FindArt(string root, string appId)
    {
        var cache = Path.Combine(root, "appcache", "librarycache");
        var cdn = $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}";

        string? Local(string file)
        {
            var flat = Path.Combine(cache, $"{appId}_{file}"); // older layout
            if (File.Exists(flat)) return flat;
            var dir = Path.Combine(cache, appId); // newer layout, sometimes one hashed subfolder deeper
            if (!Directory.Exists(dir)) return null;
            var direct = Path.Combine(dir, file);
            if (File.Exists(direct)) return direct;
            return Directory.EnumerateDirectories(dir)
                .Select(d => Path.Combine(d, file))
                .FirstOrDefault(File.Exists);
        }

        return new GameArt(
            Cover: Local("library_600x900.jpg") ?? $"{cdn}/library_600x900.jpg",
            Hero: Local("library_hero.jpg") ?? $"{cdn}/library_hero.jpg",
            Logo: Local("logo.png") ?? $"{cdn}/logo.png");
    }
}
