using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Art;

/// <summary>
/// Combines store artwork, automatic SteamGridDB fill-in and the user's own choices.
/// The game's <see cref="Game.DefaultArt"/> is store + automatic art; <see cref="Game.Art"/> adds the overrides.
/// </summary>
/// <param name="autoLookups">
/// False pauses the background fill-in (every sync looking games up on SteamGridDB). Art the user picks still works,
/// and art already found stays.
/// </param>
/// <param name="pace">Wait between games, to stay well under SteamGridDB's rate limit.</param>
public sealed class ArtworkService(SteamGridDbClient sgdb, ArtCache cache, ArtStore store, Func<ArtworkSettings> settings,
    bool autoLookups = true, TimeSpan? pace = null)
    : ILibraryEnricher
{
    /// <summary>How long to wait before looking up a game that SteamGridDB had nothing for.</summary>
    public static readonly TimeSpan RecheckAfter = TimeSpan.FromDays(14);
    /// <summary>Bounds the work one sync does; the rest are looked up on the next syncs.</summary>
    public const int MaxLookupsPerSync = 20;

    public SteamGridDbClient Client => sgdb;

    /// <summary>One line per game looked up in the last <see cref="FetchMissingAsync"/>: what SteamGridDB returned. No keys.</summary>
    public IReadOnlyList<string> LastReport { get; private set; } = [];

    /// <summary>
    /// True when the last <see cref="FetchMissingAsync"/> stopped early because SteamGridDB or the network failed
    /// (offline, rate-limited, a bad key or a failed download). Nothing was saved for the games it didn't finish,
    /// so the app looks them up again once the network is back (#46).
    /// </summary>
    public bool LastRunInterrupted { get; private set; }

    private readonly TimeSpan _pace = pace ?? TimeSpan.FromMilliseconds(400);

    public async Task<IReadOnlyList<Game>> ApplyKnownAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        var auto = await store.AutoAsync();
        var overrides = await store.OverridesAsync();
        return games.Select(g => Compose(g, auto, overrides)).ToList();
    }

    public async Task<IReadOnlyList<Game>?> FetchMissingAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        if (!autoLookups) { LastReport = ["SteamGridDB: automatic lookups are paused"]; return null; }
        if (!settings().AutoFill || !sgdb.IsAvailable)
        {
            LastReport = [settings().AutoFill ? "SteamGridDB: no key or proxy" : "SteamGridDB: automatic artwork is off"];
            return null;
        }
        var report = new List<string>();
        LastRunInterrupted = false;
        await store.RepairAsync();
        var auto = await store.AutoAsync();
        var now = DateTimeOffset.UtcNow;
        // Installed games first: they're on Home. Owned-only games wait for later syncs.
        var todo = games.OrderByDescending(g => g.IsInstalled)
            .Where(g => NeedsLookup(g, auto.GetValueOrDefault(g.Id), now)).Take(MaxLookupsPerSync).ToList();
        if (todo.Count == 0) { LastReport = ["SteamGridDB: nothing to look up"]; return null; }

        var found = new Dictionary<string, AutoArt>();
        foreach (var game in todo)
        {
            ct.ThrowIfCancellationRequested();
            if (found.Count > 0 || report.Count > 0) await Task.Delay(_pace, ct);
            var complete = true; // false when a chosen image couldn't be downloaded
            var previous = auto.GetValueOrDefault(game.Id);
            int? gameId = previous?.SgdbGameId;
            var art = previous?.Art ?? new GameArt();
            double? aspect = previous?.CoverAspect;
            var squareNote = "not needed";

            var missing = Missing(StoreArt(game)).ToList();
            if (missing.Count > 0 && (gameId ??= await ResolveAsync(game, ct)) is { } id)
            {
                foreach (var kind in missing)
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
                    var local = await cache.GetAsync(Pick(images).Url, ct);
                    if (local is not null) art = art.With(kind, local);
                    else complete = false;
                }
            }

            // Home tiles are square: a portrait or landscape cover gets a square version when SteamGridDB has one.
            var merged = StoreArt(game).Overlay(art);
            if (merged.Cover is { } cover && merged.Square is null)
            {
                aspect ??= await CoverAspectAsync(cover, ct);
                if (aspect is { } a && !ImageSize.IsSquare(a) && (gameId ??= await ResolveAsync(game, ct)) is { } sid)
                {
                    var squares = await sgdb.ImagesAsync(sid, SgdbCategory.SquareGrid, hideFlagged: settings().HideFlagged, ct: ct);
                    var square = squares.Count > 0 ? await cache.GetAsync(Pick(squares).Url, ct) : null;
                    if (square is not null) art = art.With(ArtKind.Square, square);
                    else if (squares.Count > 0) complete = false;
                    squareNote = squares.Count == 0 ? "0 found" : square is null ? $"{squares.Count} found, none saved"
                        : $"{squares.Count} found, saved {Size(square)} ({Pick(squares).Style ?? "no style"})";
                }
                else squareNote = aspect is null ? "cover size unknown" : gameId is null ? "game not found" : "cover already square";
            }
            report.Add($"{game.Id} \"{game.Title}\": sgdb={gameId?.ToString() ?? "none"} cover={aspect:0.00} square: {squareNote} status={sgdb.LastStatus}");
            // A failed request or download means "don't know", not "no art": save nothing and stop, so these games
            // are looked up again on the next sync instead of in 14 days (#46).
            if (sgdb.LastStatus != SgdbStatus.Ok || !complete)
            {
                LastRunInterrupted = true;
                report.Add($"stopped: {(complete ? sgdb.LastStatus.ToString() : "download failed")}; nothing saved for {game.Id} and later games");
                break;
            }
            found[game.Id] = new AutoArt { Art = art, SgdbGameId = gameId, CheckedAt = now, CoverAspect = aspect, SquareChecked = true };
        }
        LastReport = report;
        if (found.Count == 0) return null;
        await store.SetAutoAsync(found);
        return await ApplyKnownAsync(games, ct);
    }

    /// <summary>
    /// Whether a game needs a SteamGridDB lookup: missing art, or a cover whose shape isn't known yet or isn't square
    /// with no square version found. Games SteamGridDB had nothing for are retried after <see cref="RecheckAfter"/>.
    /// </summary>
    public static bool NeedsLookup(Game g, AutoArt? auto, DateTimeOffset now)
    {
        if (auto is null) return Missing(StoreArt(g)).Any() || StoreArt(g).Square is null && StoreArt(g).Cover is not null;
        var merged = StoreArt(g).Overlay(auto.Art);
        if (merged.Square is null && merged.Cover is not null && !auto.SquareChecked) return true; // shape never checked
        var wantsSquare = merged.Square is null && auto.CoverAspect is { } a && !ImageSize.IsSquare(a);
        return (Missing(merged).Any() || wantsSquare) && now - auto.CheckedAt > RecheckAfter;
    }

    /// <summary>The cover's width / height. Steam's library_600x900 is portrait by definition; others are measured once.</summary>
    private async Task<double?> CoverAspectAsync(string cover, CancellationToken ct)
    {
        if (cover.Contains("library_600x900", StringComparison.OrdinalIgnoreCase)) return 600.0 / 900;
        var local = cover.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? await cache.GetAsync(cover, ct) : cover;
        return local is null ? null : ImageSize.Aspect(local);
    }

    private static string Size(string path) => ImageSize.Read(path) is { } sz ? $"{sz.Width}x{sz.Height}" : "?";

    /// <summary>SteamGridDB's top image, preferring the official and alternate styles.</summary>
    private static SgdbImage Pick(IReadOnlyList<SgdbImage> images) =>
        images.FirstOrDefault(i => i.Style is "official" or "alternate") ?? images[0];

    /// <summary>The SteamGridDB game: by Steam app id when there is one, otherwise the best title match.</summary>
    public async Task<int?> ResolveAsync(Game game, CancellationToken ct = default)
    {
        if (game.Store == StoreId.Steam && await sgdb.GameBySteamAppIdAsync(game.StoreGameId, ct) is { } byId) return byId.Id;
        var results = await sgdb.SearchAsync(game.Title, ct);
        var exact = results.FirstOrDefault(r => Normalize(r.Name) == Normalize(game.Title));
        return (exact ?? results.FirstOrDefault())?.Id;
    }

    /// <summary>Where a downloaded image is kept, so the picker can tell which one is in use.</summary>
    public string LocalPathFor(string url) => cache.PathFor(url);

    /// <summary>SteamGridDB games whose name matches <paramref name="title"/>, for "Wrong game?".</summary>
    public Task<IReadOnlyList<SgdbGame>> SearchGamesAsync(string title, CancellationToken ct = default) => sgdb.SearchAsync(title, ct);

    /// <summary>The SteamGridDB game the picker shows images for: the user's choice, else the automatic match.</summary>
    public async Task<int?> SgdbGameIdAsync(Game game, CancellationToken ct = default) =>
        (await store.AutoAsync()).GetValueOrDefault(game.Id)?.SgdbGameId ?? await ResolveAsync(game, ct);

    /// <summary>"Wrong game?": show images for another SteamGridDB game from now on. Art already found stays.</summary>
    public async Task SetSgdbGameAsync(Game game, int sgdbGameId)
    {
        var current = (await store.AutoAsync()).GetValueOrDefault(game.Id) ?? new AutoArt { CheckedAt = DateTimeOffset.UtcNow };
        await store.SetAutoAsync(new Dictionary<string, AutoArt> { [game.Id] = current with { SgdbGameId = sgdbGameId } });
    }

    /// <summary>Where the art in one slot comes from, for the picker's "Now using".</summary>
    public async Task<string> SourceAsync(Game game, ArtKind kind)
    {
        if ((await store.OverridesAsync()).GetValueOrDefault(game.Id)?.Get(kind) is not null) return "Your pick";
        if ((await store.AutoAsync()).GetValueOrDefault(game.Id)?.Art.Get(kind) is not null) return "SteamGridDB";
        return StoreArt(game).Get(kind) is not null ? "Store artwork" : "Nothing yet";
    }

    /// <summary>Choices for the picker.</summary>
    public async Task<IReadOnlyList<SgdbImage>> ChoicesAsync(Game game, SgdbCategory category, string? style, CancellationToken ct = default,
        bool animated = false)
    {
        var auto = await store.AutoAsync();
        var id = auto.GetValueOrDefault(game.Id)?.SgdbGameId ?? await ResolveAsync(game, ct);
        if (id is null) return [];
        if (auto.GetValueOrDefault(game.Id) is not { SgdbGameId: not null })
            await store.SetAutoAsync(new Dictionary<string, AutoArt>
            {
                [game.Id] = (auto.GetValueOrDefault(game.Id) ?? new AutoArt()) with { SgdbGameId = id },
            });
        return await sgdb.ImagesAsync(id.Value, category, style, settings().HideFlagged, ct, animated);
    }

    /// <summary>Downloads the chosen image and saves it as the game's override. Returns the updated game, or null on failure.</summary>
    public async Task<Game?> ApplyAsync(Game game, SgdbCategory category, SgdbImage image, CancellationToken ct = default)
    {
        var local = await cache.GetAsync(image.Url, ct);
        if (local is null) return null;
        await store.SetOverrideAsync(game.Id, category.Kind(), local);
        // A cover the user picked is also what the square tiles show, whatever its shape.
        if (category.Kind() == ArtKind.Cover) await store.SetOverrideAsync(game.Id, ArtKind.Square, local);
        return Compose(game, await store.AutoAsync(), await store.OverridesAsync());
    }

    public async Task<Game> ResetAsync(Game game, ArtKind? kind = null)
    {
        await store.ResetAsync(game.Id, kind);
        if (kind == ArtKind.Cover) await store.ResetAsync(game.Id, ArtKind.Square);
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
