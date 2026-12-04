using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;

namespace GameAtlas.Core.Services;

public sealed class LibraryService(string cacheFile, IReadOnlyList<IStoreScanner> scanners)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private GameLibrary _library = GameLibrary.Empty;
    private bool _loaded;
    private Task<GameLibrary>? _syncing;

    public event EventHandler<GameLibrary>? Changed;

    public static IReadOnlyList<IStoreScanner> DefaultScanners(IRegistry registry) =>
        [new SteamScanner(registry), new EpicScanner(), new GogScanner(registry), new XboxScanner()];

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
            try { return (s.Store, Games: await s.ScanAsync(ct), Error: (string?)null); }
            catch (StoreNotInstalledException e) { return (s.Store, Games: (IReadOnlyList<Game>)[], Error: e.Message); }
            catch (Exception e) when (e is not OperationCanceledException) { return (s.Store, Games: (IReadOnlyList<Game>)[], Error: e.Message); }
        });
        var results = await Task.WhenAll(scans);

        var lastPlayed = previous.Games.ToDictionary(g => g.Id, g => g.LastPlayed);
        var games = results
            .SelectMany(r => r.Games)
            .GroupBy(g => g.Id).Select(g => g.First()) // a game listed in two Steam libraries
            .Select(g => g with { LastPlayed = Max(g.LastPlayed, lastPlayed.GetValueOrDefault(g.Id)) });

        var library = new GameLibrary
        {
            Games = Sort(games),
            Results = results.Select(r => new StoreSyncResult(r.Store, r.Error is null, r.Games.Count, r.Error)).ToList(),
            SyncedAt = DateTimeOffset.UtcNow,
        };
        await SetAsync(library, ct);
        return library;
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

    /// <summary>Most recently played first, then alphabetical.</summary>
    public static IReadOnlyList<Game> Sort(IEnumerable<Game> games) =>
        games.OrderByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue)
             .ThenBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
             .ToList();

    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset? b) =>
        a is null ? b : b is null ? a : (a > b ? a : b);
}
