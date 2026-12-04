using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Art;

/// <summary>
/// Combines store artwork, automatic SteamGridDB fill-in and the user's own choices.
/// The game's <see cref="Game.DefaultArt"/> is store + automatic art; <see cref="Game.Art"/> adds the overrides.
/// </summary>
public sealed class ArtworkService(SteamGridDbClient sgdb, ArtCache cache, ArtStore store, Func<ArtworkSettings> settings)
    : ILibraryEnricher
{
    /// <summary>How long to wait before looking up a game that SteamGridDB had nothing for.</summary>
    public static readonly TimeSpan RecheckAfter = TimeSpan.FromDays(14);
    /// <summary>Bounds the work one sync does; the rest are looked up on the next syncs.</summary>
    public const int MaxLookupsPerSync = 20;

    public SteamGridDbClient Client => sgdb;

    public async Task<IReadOnlyList<Game>> ApplyKnownAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        var auto = await store.AutoAsync();
        var overrides = await store.OverridesAsync();
        return games.Select(g => Compose(g, auto, overrides)).ToList();
    }

    public async Task<IReadOnlyList<Game>?> FetchMissingAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        if (!settings().AutoFill || !sgdb.IsAvailable) return null;
        var auto = await store.AutoAsync();
        var now = DateTimeOffset.UtcNow;
        var todo = games
            .Where(g => Missing(StoreArt(g)).Any())
            .Where(g => !auto.TryGetValue(g.Id, out var a) || (Missing(StoreArt(g).Overlay(a.Art)).Any() && now - a.CheckedAt > RecheckAfter))
            .Take(MaxLookupsPerSync)
            .ToList();
        if (todo.Count == 0) return null;

        var found = new Dictionary<string, AutoArt>();
        foreach (var game in todo)
        {
            ct.ThrowIfCancellationRequested();
            var gameId = auto.GetValueOrDefault(game.Id)?.SgdbGameId ?? await ResolveAsync(game, ct);
            var art = auto.GetValueOrDefault(game.Id)?.Art ?? new GameArt();
            if (gameId is { } id)
            {
                foreach (var kind in Missing(StoreArt(game)))
                {
                    var category = kind switch
                    {
                        ArtKind.Hero => SgdbCategory.Hero,
                        ArtKind.Logo => SgdbCategory.Logo,
                        _ => SgdbCategory.SquareGrid,
                    };
                    var images = await sgdb.ImagesAsync(id, category, hideFlagged: settings().HideFlagged, ct: ct);
                    if (images.Count == 0 && kind == ArtKind.Cover)
                        images = await sgdb.ImagesAsync(id, SgdbCategory.PortraitGrid, hideFlagged: settings().HideFlagged, ct: ct);
                    if (images.Count == 0) continue;
                    var local = await cache.GetAsync(images[0].Url, ct);
                    if (local is not null) art = art.With(kind, local);
                }
            }
            found[game.Id] = new AutoArt { Art = art, SgdbGameId = gameId, CheckedAt = now };
        }
        await store.SetAutoAsync(found);
        return await ApplyKnownAsync(games, ct);
    }

    /// <summary>The SteamGridDB game: by Steam app id when there is one, otherwise the best title match.</summary>
    public async Task<int?> ResolveAsync(Game game, CancellationToken ct = default)
    {
        if (game.Store == StoreId.Steam && await sgdb.GameBySteamAppIdAsync(game.StoreGameId, ct) is { } byId) return byId.Id;
        var results = await sgdb.SearchAsync(game.Title, ct);
        var exact = results.FirstOrDefault(r => Normalize(r.Name) == Normalize(game.Title));
        return (exact ?? results.FirstOrDefault())?.Id;
    }

    /// <summary>Choices for the picker.</summary>
    public async Task<IReadOnlyList<SgdbImage>> ChoicesAsync(Game game, SgdbCategory category, string? style, CancellationToken ct = default)
    {
        var auto = await store.AutoAsync();
        var id = auto.GetValueOrDefault(game.Id)?.SgdbGameId ?? await ResolveAsync(game, ct);
        if (id is null) return [];
        if (auto.GetValueOrDefault(game.Id) is not { SgdbGameId: not null })
            await store.SetAutoAsync(new Dictionary<string, AutoArt>
            {
                [game.Id] = (auto.GetValueOrDefault(game.Id) ?? new AutoArt()) with { SgdbGameId = id },
            });
        return await sgdb.ImagesAsync(id.Value, category, style, settings().HideFlagged, ct);
    }

    /// <summary>Downloads the chosen image and saves it as the game's override. Returns the updated game, or null on failure.</summary>
    public async Task<Game?> ApplyAsync(Game game, SgdbCategory category, SgdbImage image, CancellationToken ct = default)
    {
        var local = await cache.GetAsync(image.Url, ct);
        if (local is null) return null;
        await store.SetOverrideAsync(game.Id, category.Kind(), local);
        return Compose(game, await store.AutoAsync(), await store.OverridesAsync());
    }

    public async Task<Game> ResetAsync(Game game, ArtKind? kind = null)
    {
        await store.ResetAsync(game.Id, kind);
        return Compose(game, await store.AutoAsync(), await store.OverridesAsync());
    }

    public async Task<bool> HasOverrideAsync(string gameId) => (await store.OverridesAsync()).ContainsKey(gameId);

    private static Game Compose(Game g, IReadOnlyDictionary<string, AutoArt> auto, IReadOnlyDictionary<string, GameArt> overrides)
    {
        var defaults = StoreArt(g).Overlay(auto.GetValueOrDefault(g.Id)?.Art);
        return g with { DefaultArt = defaults, Art = defaults.Overlay(overrides.GetValueOrDefault(g.Id)) };
    }

    /// <summary>Store + automatic art: a fresh scan has only Art; a composed game has DefaultArt.</summary>
    private static GameArt StoreArt(Game g) => g.DefaultArt ?? g.Art;

    private static IEnumerable<ArtKind> Missing(GameArt art)
    {
        if (art.Cover is null) yield return ArtKind.Cover;
        if (art.Hero is null) yield return ArtKind.Hero;
        if (art.Logo is null) yield return ArtKind.Logo;
    }

    private static string Normalize(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
