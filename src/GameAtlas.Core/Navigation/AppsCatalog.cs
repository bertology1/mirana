using GameAtlas.Core.Models;

namespace GameAtlas.Core.Navigation;

/// <summary>An entry in the Apps tab (#73, #74): a store app (Steam, Epic) or one the user added.</summary>
public sealed record AppEntry(string Id, string Name, LaunchTarget Launch, string? Icon, StoreId? Store, bool AddedForYou, Game? Game);

/// <summary>Splits the library into games and apps, and keeps the user's own apps (#73, #74).</summary>
public static class AppsCatalog
{
    /// <summary>Microsoft Store, added to Apps on first run (#74).</summary>
    public static UserApp MicrosoftStore { get; } = new()
    {
        Id = "user:ms-windows-store",
        Name = "Microsoft Store",
        Launch = new UriLaunch("ms-windows-store:"),
        AddedForYou = true,
    };

    /// <summary>The kind the user chose for this game, else the store's.</summary>
    public static GameKind KindOf(Game game, IReadOnlyDictionary<string, GameKind> overrides) =>
        overrides.TryGetValue(game.Id, out var kind) ? kind : game.Kind;

    /// <summary>The games for Home, the Library and search: everything that isn't an app.</summary>
    public static IReadOnlyList<Game> Games(IReadOnlyList<Game> all, IReadOnlyDictionary<string, GameKind> overrides) =>
        all.Where(g => KindOf(g, overrides) == GameKind.Game).ToList();

    /// <summary>The Apps tab: the user's apps in the order added (Microsoft Store first on a fresh install), then store apps A–Z.</summary>
    public static IReadOnlyList<AppEntry> Apps(IReadOnlyList<Game> all, IReadOnlyDictionary<string, GameKind> overrides, IReadOnlyList<UserApp> userApps)
    {
        var result = userApps.Select(a => new AppEntry(a.Id, a.Name, a.Launch, a.Icon, null, a.AddedForYou, null)).ToList();
        result.AddRange(all.Where(g => KindOf(g, overrides) == GameKind.App && g.IsInstalled)
            .OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new AppEntry(g.Id, g.Title, g.Launch, g.Art.Icon ?? g.Art.Tile, g.Store, false, g)));
        return result;
    }

    /// <summary>First run: Microsoft Store is added once; if the user removes it, it stays removed.</summary>
    public static GameAtlasSettings Seed(GameAtlasSettings s) => s.AppsSeeded ? s : s with
    {
        AppsSeeded = true,
        UserApps = s.UserApps.Any(a => a.Id == MicrosoftStore.Id) ? s.UserApps : [MicrosoftStore, .. s.UserApps],
    };

    /// <summary>Adds an app (once per id) at the end, before the Add app tile.</summary>
    public static GameAtlasSettings Add(GameAtlasSettings s, UserApp app) =>
        s.UserApps.Any(a => a.Id == app.Id) ? s : s with { UserApps = [.. s.UserApps, app] };

    /// <summary>Remove from Apps: a user app is deleted; a store app goes back to Games.</summary>
    public static GameAtlasSettings Remove(GameAtlasSettings s, string id) => id.StartsWith("user:", StringComparison.Ordinal)
        ? s with { UserApps = s.UserApps.Where(a => a.Id != id).ToList() }
        : Move(s, id, GameKind.Game);

    /// <summary>"Move to Apps" / "Move to Games": remembered per game, across syncs.</summary>
    public static GameAtlasSettings Move(GameAtlasSettings s, string gameId, GameKind kind) =>
        s with { KindOverrides = new Dictionary<string, GameKind>(s.KindOverrides) { [gameId] = kind } };

    /// <summary>A stable id for an app picked in Add app: its AUMID or its program path.</summary>
    public static string IdFor(LaunchTarget launch) => "user:" + launch switch
    {
        AppxLaunch a => a.Aumid,
        ExeLaunch e => e.Path.ToLowerInvariant(),
        UriLaunch u => u.Uri,
        _ => Guid.NewGuid().ToString("N"),
    };
}
