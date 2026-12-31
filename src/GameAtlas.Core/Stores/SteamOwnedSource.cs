using System.Text.RegularExpressions;
using GameAtlas.Core.Models;

namespace GameAtlas.Core.Stores;

/// <summary>
/// Steam games the signed-in account owns, from the Steam app's own files: the library cache (Steam keeps art for
/// every game in your library) and the account's local config, named and typed from Steam's app cache (appcache\appinfo.vdf, or its shard files since #321).
/// No separate sign-in: it follows whoever is signed in to Steam.
/// </summary>
public sealed partial class SteamOwnedSource(SteamScanner scanner) : IOwnedGamesSource
{
    public StoreId Store => StoreId.Steam;

    public Task<OwnedGames> ReadAsync(CancellationToken ct = default) => Task.Run(() => Read(ct), ct);

    private OwnedGames Read(CancellationToken ct)
    {
        var root = scanner.FindSteamRoot();
        if (root is null) return OwnedGames.None(Store, AccountState.AppNotInstalled, "Steam isn't installed");
        var user = SteamAccount.CurrentUser(root);
        if (user is null) return OwnedGames.None(Store, AccountState.NotSignedIn, "Sign in to the Steam app");

        var local = new Dictionary<string, (int Minutes, DateTimeOffset? Last)>();
        var config = Path.Combine(root, "userdata", user.AccountId, "config", "localconfig.vdf");
        try
        {
            if (user.AccountId.Length > 0 && File.Exists(config))
                foreach (var (id, minutes, last) in SteamAccount.ParseLocalApps(File.ReadAllText(config)))
                    local[id] = (minutes, last);
        }
        catch (IOException) { }

        var candidates = new HashSet<uint>();
        foreach (var id in local.Keys) if (uint.TryParse(id, out var n)) candidates.Add(n);
        foreach (var id in LibraryCacheIds(Path.Combine(root, "appcache", "librarycache"))) candidates.Add(id);
        ct.ThrowIfCancellationRequested();

        IReadOnlyDictionary<uint, SteamAppInfoEntry> info;
        try
        {
            info = SteamAppInfo.ReadFromSteam(root, candidates);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException)
        {
            return new OwnedGames(new StoreAccount(Store, AccountState.Error, user.PersonaName, Detail: "Couldn't read Steam's app cache"), []);
        }

        var games = Build(root, info.Values, local);
        return new OwnedGames(new StoreAccount(Store, AccountState.Connected, user.PersonaName, games.Count), games);
    }

    /// <summary>#453: every app id Steam's files on this PC know as the player's, without reading what they are. Used to never suggest one of them.</summary>
    public static IReadOnlyList<string> Ids(string root, IReadOnlyList<LocalPlay> played) =>
        [.. played.Select(p => p.AppId).Concat(LibraryCacheIds(Path.Combine(root, "appcache", "librarycache")).Select(id => id.ToString())).Distinct()];

    internal static List<Game> Build(string root, IEnumerable<SteamAppInfoEntry> apps, IReadOnlyDictionary<string, (int Minutes, DateTimeOffset? Last)> local) =>
        apps.Where(a => a.Type.Equals("game", StringComparison.OrdinalIgnoreCase)
                        && !SteamScanner.NonGameAppIds.Contains(a.AppId.ToString()))
            .Select(a =>
            {
                var id = a.AppId.ToString();
                var played = local.GetValueOrDefault(id);
                return new Game
                {
                    Id = $"steam:{id}",
                    Store = StoreId.Steam,
                    StoreGameId = id,
                    Title = a.Name,
                    Launch = new UriLaunch($"steam://install/{id}"),
                    Art = SteamScanner.FindArt(root, id, a.Assets),
                    Tags = a.Tags,
                    PlaytimeMinutes = played.Minutes > 0 ? played.Minutes : null,
                    LastPlayed = played.Last,
                    Install = InstallState.NotInstalled,
                };
            })
            .ToList();

    /// <summary>App ids with art in Steam's library cache: "620" folders (newer) or "620_library_600x900.jpg" files.</summary>
    internal static IEnumerable<uint> LibraryCacheIds(string cache)
    {
        if (!Directory.Exists(cache)) yield break;
        foreach (var entry in Directory.EnumerateFileSystemEntries(cache))
        {
            var m = CacheName().Match(Path.GetFileName(entry));
            if (m.Success && uint.TryParse(m.Groups[1].Value, out var id)) yield return id;
        }
    }

    [GeneratedRegex(@"^(\d+)(?:_|$)")]
    private static partial Regex CacheName();
}
