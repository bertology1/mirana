using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Services;

/// <summary>Adds to scanned games, e.g. artwork. Known data is applied at once; network lookups after.</summary>
public interface ILibraryEnricher
{
    Task<IReadOnlyList<Game>> ApplyKnownAsync(IReadOnlyList<Game> games, CancellationToken ct);
    /// <summary>Returns the updated games, or null when nothing changed.</summary>
    Task<IReadOnlyList<Game>?> FetchMissingAsync(IReadOnlyList<Game> games, CancellationToken ct);
    /// <summary>Saves the stores' own artwork on this PC (#64, pass 1). Returns how many images were saved.</summary>
    Task<int> SaveStoreArtAsync(IReadOnlyList<Game> games, CancellationToken ct) => Task.FromResult(0);
}

public sealed class LibraryService(string cacheFile, IReadOnlyList<IStoreScanner> scanners, ILibraryEnricher? enricher = null,
    IReadOnlyList<IOwnedGamesSource>? owned = null)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private GameLibrary _library = GameLibrary.Empty;
    private bool _loaded;
    private Task<GameLibrary>? _syncing;

    public event EventHandler<GameLibrary>? Changed;

    public static IReadOnlyList<IStoreScanner> DefaultScanners(IRegistry registry) =>
        [new SteamScanner(registry), new EpicScanner(), new GogScanner(registry), new XboxScanner(), new OtherPlatforms.OtherPlatformsScanner()];

    /// <summary>Owned-game sources (#27): Steam and GOG, read from their apps on this PC.</summary>
    public static IReadOnlyList<IOwnedGamesSource> DefaultOwnedSources(IRegistry registry) =>
        [new SteamOwnedSource(new SteamScanner(registry)), new GogOwnedSource()];

    public GameLibrary Current => _library;

    public async Task<GameLibrary> LoadAsync(CancellationToken ct = default)
    {
        if (_loaded) return _library;
        await _gate.WaitAsync(ct);
        try
        {
            if (!_loaded)
            {
                _library = await Json.ReadAsync(cacheFile, GameAtlasJson.Default.GameLibrary, ct) ?? GameLibrary.Empty;
                _loaded = true;
            }
        }
        finally { _gate.Release(); }
        return _library;
    }

    public Game? Find(string id) => _library.Games.FirstOrDefault(g => g.Id == id);

    /// <summary>Re-scans every enabled store in parallel. One store failing never blocks the others.</summary>
    public Task<GameLibrary> SyncAsync(GameAtlasSettings settings, CancellationToken ct = default)
    {
        lock (this)
        {
            return _syncing ??= RunSync(settings, ct).ContinueWith(t =>
            {
                lock (this) _syncing = null;
                return t;
            }, TaskScheduler.Default).Unwrap();
        }
    }

    private async Task<GameLibrary> RunSync(GameAtlasSettings settings, CancellationToken ct)
    {
        var previous = await LoadAsync(ct);
        var enabled = scanners.Where(s => settings.IsEnabled(s.Store)).ToList();
        var scans = enabled.Select(async s =>
        {
            try
            {
                // #306: Other platforms scans the launchers in settings, keeping games whose files went missing.
                if (s is ILibraryAwareScanner aware) return (s.Store, Games: await aware.ScanAsync(settings, previous, ct), Error: (string?)null);
                return (s.Store, Games: await s.ScanAsync(ct), Error: (string?)null);
            }
            catch (StoreNotInstalledException e) { return (s.Store, Games: (IReadOnlyList<Game>)[], Error: e.Message); }
            catch (Exception e) when (e is not OperationCanceledException) { return (s.Store, Games: (IReadOnlyList<Game>)[], Error: e.Message); }
        });
        var ownedReads = (owned ?? []).Select(async o =>
        {
            if (!settings.IsEnabled(o.Store)) return OwnedGames.None(o.Store, AccountState.Off, "Store turned off");
            if (!settings.ShowsOwned(o.Store)) return OwnedGames.None(o.Store, AccountState.Off, "Not shown");
            try { return await o.ReadAsync(ct); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return OwnedGames.None(o.Store, AccountState.Error, e.Message);
            }
        });
        var results = await Task.WhenAll(scans);
        var ownedResults = await Task.WhenAll(ownedReads);

        var lastPlayed = previous.Games.ToDictionary(g => g.Id, g => g.LastPlayed);
        var games = Merge(results.SelectMany(r => r.Games), ownedResults.SelectMany(o => o.Games))
            .Select(g => g with { LastPlayed = Max(g.LastPlayed, lastPlayed.GetValueOrDefault(g.Id)) });

        IReadOnlyList<Game> list = games.ToList();
        if (enricher is not null) list = await enricher.ApplyKnownAsync(list, ct);

        var library = new GameLibrary
        {
            Games = Sort(list),
            Results = results.Select(r => new StoreSyncResult(r.Store, r.Error is null, r.Games.Count, r.Error)).ToList(),
            Accounts = Accounts(ownedResults.Select(o => o.Account)),
            SyncedAt = DateTimeOffset.UtcNow,
        };
        await SetAsync(library, ct);

        // Show the library first, then fill in what needs the network: the stores' own art saved on this PC (pass 1),
        // then SteamGridDB for installed games, one at a time (pass 2, #64).
        if (enricher is not null)
        {
            try { await enricher.SaveStoreArtAsync(library.Games, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { } // shown from the network until next time
            try
            {
                if (await enricher.FetchMissingAsync(library.Games, ct) is { } enriched)
                {
                    var byId = enriched.ToDictionary(g => g.Id);
                    // Keep anything that changed meanwhile (e.g. a game was launched), take only the art.
                    library = _library with
                    {
                        Games = _library.Games.Select(g => byId.TryGetValue(g.Id, out var e) ? g with { Art = e.Art, DefaultArt = e.DefaultArt } : g).ToList(),
                    };
                    await SetAsync(library, ct);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { } // artwork is best-effort
        }
        return library;
    }

    /// <summary>Replaces one game (e.g. after its artwork changed).</summary>
    public async Task UpdateGameAsync(Game game, CancellationToken ct = default)
    {
        var games = _library.Games.Select(g => g.Id == game.Id ? game with { LastPlayed = g.LastPlayed } : g).ToList();
        await SetAsync(_library with { Games = games }, ct);
    }

    /// <summary>#287: new artwork for many games at once (the square-art sync), saved in one write.</summary>
    public async Task UpdateArtAsync(IReadOnlyList<Game> updated, CancellationToken ct = default)
    {
        var byId = updated.GroupBy(g => g.Id).ToDictionary(x => x.Key, x => x.First());
        var games = _library.Games.Select(g => byId.TryGetValue(g.Id, out var u) ? g with { Art = u.Art, DefaultArt = u.DefaultArt } : g).ToList();
        await SetAsync(_library with { Games = games }, ct);
    }

    /// <summary>Records a launch so the game moves to the front of the home screen.</summary>
    public async Task MarkPlayedAsync(string id, CancellationToken ct = default)
    {
        var games = _library.Games.Select(g => g.Id == id ? g with { LastPlayed = DateTimeOffset.UtcNow } : g);
        await SetAsync(_library with { Games = Sort(games) }, ct);
    }

    private async Task SetAsync(GameLibrary library, CancellationToken ct)
    {
        _library = library;
        await _gate.WaitAsync(ct);
        try { await Json.WriteAsync(cacheFile, library, GameAtlasJson.Default.GameLibrary, ct); }
        finally { _gate.Release(); }
        Changed?.Invoke(this, library);
    }

    /// <summary>
    /// Installed games first (deduplicated, e.g. a game listed in two Steam libraries), then owned games that aren't
    /// installed. An installed game keeps its own data but takes the owned copy's play time when it has none.
    /// </summary>
    public static IReadOnlyList<Game> Merge(IEnumerable<Game> installed, IEnumerable<Game> ownedGames)
    {
        var byId = new Dictionary<string, Game>();
        var order = new List<string>();
        foreach (var g in installed)
            if (byId.TryAdd(g.Id, g)) order.Add(g.Id);
        foreach (var g in ownedGames)
        {
            if (byId.TryGetValue(g.Id, out var have))
            {
                if (have.PlaytimeMinutes is null && g.PlaytimeMinutes is not null) byId[g.Id] = have with { PlaytimeMinutes = g.PlaytimeMinutes };
                continue;
            }
            byId[g.Id] = g;
            order.Add(g.Id);
        }
        return order.Select(id => byId[id]).ToList();
    }

    /// <summary>One entry per store for Settings › Accounts. Epic and Xbox come later (#27).</summary>
    public static IReadOnlyList<StoreAccount> Accounts(IEnumerable<StoreAccount> fromSources)
    {
        var list = fromSources.ToDictionary(a => a.Store);
        foreach (var store in new[] { StoreId.Epic, StoreId.Xbox })
            list.TryAdd(store, new StoreAccount(store, AccountState.ComingLater, Detail: "Owned games coming later. Installed games show now."));
        return Enum.GetValues<StoreId>().Where(list.ContainsKey).Select(s => list[s]).ToList();
    }

    /// <summary>Most recently played first, then alphabetical.</summary>
    public static IReadOnlyList<Game> Sort(IEnumerable<Game> games) =>
        games.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue)
             .ThenBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
             .ToList();

    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset? b) =>
        a is null ? b : b is null ? a : (a > b ? a : b);
}
