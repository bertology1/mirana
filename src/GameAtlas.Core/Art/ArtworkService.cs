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
/// <param name="pace">
/// The least time between two SteamGridDB requests during a sync (#64): about one a second, so a sync never floods it.
/// Art the user asks for in Change artwork isn't paced.
/// </param>
/// <summary>Progress of the artwork pass of a sync (#64), for the hint bar.</summary>
public sealed record ArtSyncProgress(string? Game, int Done, int Total, int NewArtworks, bool Finished);

/// <summary>#287: how far the square-art sync is: installed games checked so far, of all of them.</summary>
public sealed record SquareSyncProgress(int Done, int Total, string? Game);

/// <summary>#287: how a square-art sync ended.</summary>
public enum SquareSyncOutcome
{
    /// <summary>Every installed game has square art, or SteamGridDB has none for it (it shows its poster cropped).</summary>
    Complete,
    /// <summary>The player cancelled.</summary>
    Cancelled,
    /// <summary>Offline, rate-limited, a SteamGridDB error or a failed download. What was found so far stays cached.</summary>
    Interrupted,
    /// <summary>No SteamGridDB key.</summary>
    NoKey,
}

public sealed record SquareSyncResult(SquareSyncOutcome Outcome, int Done, int Total, IReadOnlyList<Game>? Games);

public sealed class ArtworkService(SteamGridDbClient sgdb, ArtCache cache, ArtStore store, Func<ArtworkSettings> settings,
    bool autoLookups = true, TimeSpan? pace = null)
    : ILibraryEnricher
{
    /// <summary>How long to wait before looking up a game that SteamGridDB had nothing for.</summary>
    public static readonly TimeSpan RecheckAfter = TimeSpan.FromDays(14);
    /// <summary>Bounds the work one sync does; the rest are looked up on the next syncs.</summary>
    public const int MaxLookupsPerSync = 200;

    /// <summary>
    /// Where the artwork pass is (#64): the game being looked up, its place in the list and how many artworks were
    /// saved so far. <see cref="ArtSyncProgress.Finished"/> once the pass ends, however it ends.
    /// </summary>
    public event Action<ArtSyncProgress>? Progress;

    /// <summary>The artwork pass waits while this returns true (a game is running, #64).</summary>
    public Func<bool>? Paused { get; set; }

    /// <summary>Artworks saved by the last <see cref="FetchMissingAsync"/>.</summary>
    public int LastNewArtworks { get; private set; }

    private DateTimeOffset _lastRequest = DateTimeOffset.MinValue;

    /// <summary>
    /// #287: true while the square-art sync runs (the setting is pending: not saved yet). With the setting itself, the
    /// only times a sync looks up square art; posters (the default) never ask SteamGridDB for squares.
    /// </summary>
    public bool SquarePending { get; set; }

    private bool WantsSquare => settings().SquareTiles || SquarePending;

    public SteamGridDbClient Client => sgdb;

    /// <summary>One line per game looked up in the last <see cref="FetchMissingAsync"/>: what SteamGridDB returned. No keys.</summary>
    public IReadOnlyList<string> LastReport { get; private set; } = [];

    /// <summary>
    /// True when the last <see cref="FetchMissingAsync"/> stopped early because SteamGridDB or the network failed
    /// (offline, rate-limited, a bad key or a failed download). Nothing was saved for the games it didn't finish,
    /// so the app looks them up again once the network is back (#46).
    /// </summary>
    public bool LastRunInterrupted { get; private set; }

    private readonly TimeSpan _pace = pace ?? TimeSpan.FromSeconds(1);

    /// <summary>Before each SteamGridDB request in a sync: waits while a game runs, then keeps requests a second apart.</summary>
    private async Task PaceAsync(CancellationToken ct)
    {
        while (Paused?.Invoke() == true) await Task.Delay(TimeSpan.FromSeconds(2), ct);
        var wait = _lastRequest + _pace - DateTimeOffset.UtcNow;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
        _lastRequest = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Pass 1 of a sync (#64): the store's own poster, background and logo saved on this PC, so Home and the Library
    /// open without the network. Store servers only (never SteamGridDB), a few at a time; files already saved are skipped.
    /// Posters for every game, backgrounds and logos for installed games.
    /// </summary>
    public async Task<int> SaveStoreArtAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        var urls = games.SelectMany(g => (g.IsInstalled ? new[] { g.Art.Cover, g.Art.Hero, g.Art.Logo } : [g.Art.Cover])
                .Where(u => u is not null && u.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                            && !u.Contains("steamgriddb", StringComparison.OrdinalIgnoreCase))
                .Select(u => u!))
            .Distinct()
            .Where(u => !File.Exists(cache.PathFor(u)))
            .ToList();
        var saved = 0;
        await Parallel.ForEachAsync(urls, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (url, token) =>
        {
            if (await cache.GetAsync(url, token) is not null) Interlocked.Increment(ref saved);
        });
        return saved;
    }

    /// <summary>
    /// Settings › Library › Clear saved artwork (#64): forgets what the artwork pass found and deletes the saved images,
    /// except the ones the user picked. The next sync saves them again.
    /// </summary>
    public async Task<int> ClearSavedAsync()
    {
        var keep = (await store.OverridesAsync()).Values
            .SelectMany(a => new[] { a.Cover, a.Hero, a.Logo, a.Icon, a.Square })
            .Where(p => p is not null && !p.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            .Select(p => Path.GetFullPath(p!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        await store.ClearAutoAsync();
        var deleted = 0;
        if (!Directory.Exists(cache.Folder)) return 0;
        foreach (var file in Directory.EnumerateFiles(cache.Folder, "*", SearchOption.AllDirectories))
        {
            if (keep.Contains(Path.GetFullPath(file))) continue;
            try { File.Delete(file); deleted++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use: stays until next time
        }
        return deleted;
    }

    public async Task<IReadOnlyList<Game>> ApplyKnownAsync(IReadOnlyList<Game> games, CancellationToken ct)
    {
        await store.FixNonPosterCoversAsync(MeasureLocal);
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
        LastNewArtworks = 0;
        await store.RepairAsync();
        var auto = await store.AutoAsync();
        var now = DateTimeOffset.UtcNow;
        // Pass 2 (#64): installed games only, the most recently played first, one at a time.
        var todo = games.Where(g => g.IsInstalled)
            .OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue)
            .Where(g => NeedsLookup(g, auto.GetValueOrDefault(g.Id), now, WantsSquare)).Take(MaxLookupsPerSync).ToList();
        if (todo.Count == 0) { LastReport = ["SteamGridDB: nothing to look up"]; return null; }

        var saved = 0;
        try
        {
            for (var n = 0; n < todo.Count; n++)
            {
                var game = todo[n];
                ct.ThrowIfCancellationRequested();
                Progress?.Invoke(new ArtSyncProgress(game.Title, n + 1, todo.Count, LastNewArtworks, false));
                var complete = true; // false when a chosen image couldn't be downloaded
                var previous = auto.GetValueOrDefault(game.Id);
                int? gameId = previous?.SgdbGameId;
                var art = previous?.Art ?? new GameArt();
                var before = Count(art);
                double? aspect = previous?.CoverAspect;
                var squareNote = "not needed";
                var squareChecked = previous?.SquareChecked == true;

                var missing = Missing(StoreArt(game)).ToList();
                if (missing.Count > 0 && (gameId ??= await ResolveAsync(game, ct, paced: true)) is { } id)
                {
                    foreach (var kind in missing)
                    {
                        var category = kind switch
                        {
                            ArtKind.Hero => SgdbCategory.Hero,
                            ArtKind.Logo => SgdbCategory.Logo,
                            // The Cover slot is the Library's 2:3 poster (#92): never square art, which goes to Square.
                            _ => SgdbCategory.PortraitGrid,
                        };
                        await PaceAsync(ct);
                        var images = await sgdb.ImagesAsync(id, category, hideFlagged: settings().HideFlagged, ct: ct);
                        if (sgdb.LastStatus != SgdbStatus.Ok) break;
                        if (images.Count == 0) continue;
                        await PaceAsync(ct);
                        var local = await cache.GetAsync(Pick(images).Url, ct);
                        if (local is null) { complete = false; continue; }
                        if (kind == ArtKind.Cover && MeasureLocal(local) is { } got && !ImageSize.IsPoster(got)) continue; // not 2:3
                        art = art.With(kind, local);
                    }
                }

                // #287: only with square artwork on Home (or turning on): a portrait or landscape cover gets a square
                // version when SteamGridDB has one.
                var merged = StoreArt(game).Overlay(art);
                if (WantsSquare && sgdb.LastStatus == SgdbStatus.Ok && merged.Cover is { } cover && merged.Square is null)
                {
                    squareChecked = true;
                    aspect ??= await CoverAspectAsync(cover, ct);
                    if (aspect is { } a && !ImageSize.IsSquare(a) && (gameId ??= await ResolveAsync(game, ct, paced: true)) is { } sid)
                    {
                        await PaceAsync(ct);
                        var squares = await sgdb.ImagesAsync(sid, SgdbCategory.SquareGrid, hideFlagged: settings().HideFlagged, ct: ct);
                        string? square = null;
                        if (squares.Count > 0) { await PaceAsync(ct); square = await cache.GetAsync(Pick(squares).Url, ct); }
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
                // Saved game by game, so an interrupted sync (or a restart) carries on where it stopped (#64).
                await store.SetAutoAsync(new Dictionary<string, AutoArt>
                {
                    [game.Id] = new AutoArt { Art = art, SgdbGameId = gameId, CheckedAt = now, CoverAspect = aspect, SquareChecked = squareChecked },
                });
                saved++;
                LastNewArtworks += Math.Max(0, Count(art) - before);
            }
        }
        finally
        {
            LastReport = report;
            Progress?.Invoke(new ArtSyncProgress(null, todo.Count, todo.Count, LastNewArtworks, true));
        }
        if (saved == 0) return null;
        return await ApplyKnownAsync(games, ct);
    }

    /// <summary>
    /// #287: Settings › Square artwork on Home. Checks every installed game for a square version, one at a time and
    /// paced as in a sync, and saves each find at once (so a retry or a later turn-on carries on from the cache). A game
    /// already done (square art, or SteamGridDB checked and had none) costs no request. <paramref name="games"/> are
    /// the games as shown (store + found + picked art).
    /// </summary>
    public async Task<SquareSyncResult> SquareSyncAsync(IReadOnlyList<Game> games, IProgress<SquareSyncProgress>? progress, CancellationToken ct)
    {
        var installed = games.Where(g => g.IsInstalled).OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue).ToList();
        var total = installed.Count;
        var done = 0;
        var auto = await store.AutoAsync();
        bool Done(Game g) => g.Art.Square is not null || auto.GetValueOrDefault(g.Id)?.SquareChecked == true;
        var todo = installed.Where(g => !Done(g)).ToList();
        done = total - todo.Count;
        progress?.Report(new SquareSyncProgress(done, total, null));
        if (todo.Count == 0) return new SquareSyncResult(SquareSyncOutcome.Complete, done, total, null);
        if (!sgdb.IsAvailable) return new SquareSyncResult(SquareSyncOutcome.NoKey, done, total, null);

        try
        {
            foreach (var game in todo)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new SquareSyncProgress(done, total, game.Title));
                var previous = auto.GetValueOrDefault(game.Id);
                // A new entry is dated long ago, so the next sync still fills any other missing art straight away.
                var entry = previous ?? new AutoArt { CheckedAt = DateTimeOffset.MinValue };
                var art = entry.Art;
                var aspect = entry.CoverAspect;
                var gameId = entry.SgdbGameId;
                if (game.Art.Cover is { } cover)
                {
                    aspect ??= await CoverAspectAsync(cover, ct);
                    if (aspect is not { } a || !ImageSize.IsSquare(a))
                    {
                        gameId ??= await ResolveAsync(game, ct, paced: true);
                        if (sgdb.LastStatus != SgdbStatus.Ok) return new SquareSyncResult(SquareSyncOutcome.Interrupted, done, total, null);
                        if (gameId is { } sid)
                        {
                            await PaceAsync(ct);
                            var squares = await sgdb.ImagesAsync(sid, SgdbCategory.SquareGrid, hideFlagged: settings().HideFlagged, ct: ct);
                            if (sgdb.LastStatus != SgdbStatus.Ok) return new SquareSyncResult(SquareSyncOutcome.Interrupted, done, total, null);
                            if (squares.Count > 0)
                            {
                                await PaceAsync(ct);
                                var square = await cache.GetAsync(Pick(squares).Url, ct);
                                if (square is null) return new SquareSyncResult(SquareSyncOutcome.Interrupted, done, total, null);
                                art = art.With(ArtKind.Square, square);
                            }
                        }
                    }
                }
                await store.SetAutoAsync(new Dictionary<string, AutoArt>
                {
                    [game.Id] = entry with { Art = art, SgdbGameId = gameId, CoverAspect = aspect, SquareChecked = true },
                });
                done++;
                progress?.Report(new SquareSyncProgress(done, total, game.Title));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new SquareSyncResult(SquareSyncOutcome.Cancelled, done, total, null);
        }
        return new SquareSyncResult(SquareSyncOutcome.Complete, done, total, await ApplyKnownAsync(games, CancellationToken.None));
    }

    private static int Count(GameArt a) =>
        (a.Cover is null ? 0 : 1) + (a.Hero is null ? 0 : 1) + (a.Logo is null ? 0 : 1) + (a.Icon is null ? 0 : 1) + (a.Square is null ? 0 : 1);

    /// <summary>
    /// Whether a game needs a SteamGridDB lookup: missing art, or (with <paramref name="square"/>, #287) a cover whose
    /// shape isn't known yet or isn't square with no square version found. Games SteamGridDB had nothing for are
    /// retried after <see cref="RecheckAfter"/>.
    /// </summary>
    /// <summary>#330: from this build on, an Xbox game's package images are never its logo.</summary>
    private static readonly DateTimeOffset XboxLogoRule = new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero);

    public static bool NeedsLookup(Game g, AutoArt? auto, DateTimeOffset now, bool square = true)
    {
        if (auto is null) return Missing(StoreArt(g)).Any() || square && StoreArt(g).Square is null && StoreArt(g).Cover is not null;
        var merged = StoreArt(g).Overlay(auto.Art);
        if (square && merged.Square is null && merged.Cover is not null && !auto.SquareChecked) return true; // shape never checked
        // #330: Xbox games were checked while their package's store tile stood in for a logo; look for a real one once.
        if (g.Store == StoreId.Xbox && merged.Logo is null && auto.CheckedAt < XboxLogoRule) return true;
        var wantsSquare = square && merged.Square is null && auto.CoverAspect is { } a && !ImageSize.IsSquare(a);
        return (Missing(merged).Any() || wantsSquare) && now - auto.CheckedAt > RecheckAfter;
    }

    /// <summary>The cover's width / height. Steam's library_600x900 is portrait by definition; others are measured once.</summary>
    private async Task<double?> CoverAspectAsync(string cover, CancellationToken ct)
    {
        if (cover.Contains("library_600x900", StringComparison.OrdinalIgnoreCase)) return 600.0 / 900;
        var local = cover.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? await cache.GetAsync(cover, ct) : cover;
        return local is null ? null : ImageSize.Aspect(local);
    }

    /// <summary>Width / height of a local image file, or null for a web address or an unreadable file.</summary>
    private static double? MeasureLocal(string path) =>
        path.StartsWith("http", StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ? null : ImageSize.Aspect(path);

    private static string Size(string path) => ImageSize.Read(path) is { } sz ? $"{sz.Width}x{sz.Height}" : "?";

    /// <summary>SteamGridDB's top image, preferring the official and alternate styles.</summary>
    private static SgdbImage Pick(IReadOnlyList<SgdbImage> images) =>
        images.FirstOrDefault(i => i.Style is "official" or "alternate") ?? images[0];

    /// <summary>The SteamGridDB game: by Steam app id when there is one, otherwise the best title match.</summary>
    public Task<int?> ResolveAsync(Game game, CancellationToken ct = default) => ResolveAsync(game, ct, paced: false);

    private async Task<int?> ResolveAsync(Game game, CancellationToken ct, bool paced)
    {
        if (game.Store == StoreId.Steam && game.Shortcut is null) // #343: a shortcut's id isn't a Steam app id
        {
            if (paced) await PaceAsync(ct);
            if (await sgdb.GameBySteamAppIdAsync(game.StoreGameId, ct) is { } byId) return byId.Id;
            if (sgdb.LastStatus != SgdbStatus.Ok && paced) return null;
        }
        if (paced) await PaceAsync(ct);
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

    /// <summary>
    /// #294: whether the player changed this slot (what <see cref="ResetAsync"/> with the same kind puts back). The
    /// cover counts the square art too, as resetting the cover resets both.
    /// </summary>
    public async Task<bool> HasOverrideAsync(string gameId, ArtKind kind)
    {
        if ((await store.OverridesAsync()).GetValueOrDefault(gameId) is not { } art) return false;
        return art.Get(kind) is not null || (kind == ArtKind.Cover && art.Get(ArtKind.Square) is not null);
    }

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
