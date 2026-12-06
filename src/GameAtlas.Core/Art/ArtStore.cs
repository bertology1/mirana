using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Art;

/// <summary>Artwork found automatically on SteamGridDB, and when it was last looked up.</summary>
public sealed record AutoArt
{
    public GameArt Art { get; init; } = new();
    public int? SgdbGameId { get; init; }
    public DateTimeOffset CheckedAt { get; init; }
}

/// <summary>
/// Per-game artwork the user picked (art-overrides.json) and artwork found automatically
/// (art-auto.json). Both are keyed by game id, so they survive re-syncs.
/// </summary>
public sealed class ArtStore(string overridesFile, string autoFile)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, GameArt>? _overrides;
    private Dictionary<string, AutoArt>? _auto;

    public async Task<IReadOnlyDictionary<string, GameArt>> OverridesAsync()
    {
        await LoadAsync();
        return _overrides!;
    }

    public async Task<IReadOnlyDictionary<string, AutoArt>> AutoAsync()
    {
        await LoadAsync();
        return _auto!;
    }

    public async Task SetOverrideAsync(string gameId, ArtKind kind, string? path)
    {
        await LoadAsync();
        var current = _overrides!.GetValueOrDefault(gameId) ?? new GameArt();
        var next = current.With(kind, path);
        if (next.IsEmpty) _overrides!.Remove(gameId);
        else _overrides![gameId] = next;
        await Json.WriteAsync(overridesFile, _overrides, GameAtlasJson.Default.DictionaryStringGameArt);
    }

    /// <summary>Removes the user's choice for one slot, or for all of them when <paramref name="kind"/> is null.</summary>
    public async Task ResetAsync(string gameId, ArtKind? kind = null)
    {
        if (kind is { } k) { await SetOverrideAsync(gameId, k, null); return; }
        await LoadAsync();
        if (_overrides!.Remove(gameId))
            await Json.WriteAsync(overridesFile, _overrides, GameAtlasJson.Default.DictionaryStringGameArt);
    }

    public async Task SetAutoAsync(IReadOnlyDictionary<string, AutoArt> updates)
    {
        await LoadAsync();
        foreach (var (id, art) in updates) _auto![id] = art;
        await Json.WriteAsync(autoFile, _auto!, GameAtlasJson.Default.DictionaryStringAutoArt);
    }

    /// <summary>Written after the one-time repair below, so it runs once per install.</summary>
    private string RepairMarker => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(autoFile))!, "art-auto.repaired");

    /// <summary>
    /// Earlier versions saved failed lookups (offline, rate-limited) as "SteamGridDB has nothing" and
    /// waited 14 days to retry. Entries with no art and no SteamGridDB game are dropped once, so those
    /// games are looked up again on the next sync.
    /// </summary>
    private async Task RepairOnceAsync(Dictionary<string, AutoArt> auto)
    {
        try
        {
            if (File.Exists(RepairMarker)) return;
            var stuck = auto.Where(e => e.Value.Art.IsEmpty && e.Value.SgdbGameId is null).Select(e => e.Key).ToList();
            foreach (var id in stuck) auto.Remove(id);
            if (stuck.Count > 0) await Json.WriteAsync(autoFile, auto, GameAtlasJson.Default.DictionaryStringAutoArt);
            Directory.CreateDirectory(Path.GetDirectoryName(RepairMarker)!);
            await File.WriteAllTextAsync(RepairMarker, DateTimeOffset.UtcNow.ToString("O"));
        }
        // Never block loading the art: without the marker the repair just runs again next start.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private async Task LoadAsync()
    {
        if (_overrides is not null && _auto is not null) return;
        await _gate.WaitAsync();
        try
        {
            _overrides ??= await Json.ReadAsync(overridesFile, GameAtlasJson.Default.DictionaryStringGameArt) ?? [];
            if (_auto is null)
            {
                var auto = await Json.ReadAsync(autoFile, GameAtlasJson.Default.DictionaryStringAutoArt) ?? [];
                await RepairOnceAsync(auto);
                _auto = auto; // published only once repaired
            }
        }
        finally { _gate.Release(); }
    }
}
