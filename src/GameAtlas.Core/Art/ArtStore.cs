using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Art;

/// <summary>Artwork found automatically on SteamGridDB, and when it was last looked up.</summary>
public sealed record AutoArt
{
    public GameArt Art { get; init; } = new();
    public int? SgdbGameId { get; init; }
    public DateTimeOffset CheckedAt { get; init; }
    /// <summary>Width / height of the cover, measured once from its header; null until measured.</summary>
    public double? CoverAspect { get; init; }
    /// <summary>True once the cover's shape was checked (and a square version looked for if needed).</summary>
    public bool SquareChecked { get; init; }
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

    /// <summary>Forgets everything the automatic artwork pass found (Clear saved artwork, #64). The user's picks stay.</summary>
    public async Task ClearAutoAsync()
    {
        await LoadAsync();
        _auto!.Clear();
        await Json.WriteAsync(autoFile, _auto!, GameAtlasJson.Default.DictionaryStringAutoArt);
    }

    /// <summary>
    /// One-time repair (#46): older versions saved games as "checked, no art" when a lookup failed, which kept them
    /// from being looked up for 14 days. Entries with no art and no SteamGridDB game are dropped once, so they're
    /// looked up again on the next sync.
    /// </summary>
    public async Task RepairAsync()
    {
        var marker = autoFile + ".repaired";
        if (File.Exists(marker)) return;
        await LoadAsync();
        var stuck = _auto!.Where(e => e.Value.Art.IsEmpty && e.Value.SgdbGameId is null).Select(e => e.Key).ToList();
        foreach (var id in stuck) _auto.Remove(id);
        if (stuck.Count > 0) await Json.WriteAsync(autoFile, _auto, GameAtlasJson.Default.DictionaryStringAutoArt);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(marker))!);
            await File.WriteAllTextAsync(marker, $"{stuck.Count}");
        }
        catch (IOException) { } // tried again next time
    }

    /// <summary>
    /// #92: earlier syncs saved SteamGridDB square art into the Cover slot, which hid the store's poster in the Library.
    /// A saved cover that isn't 2:3 is moved to the Square slot (or dropped if there is one), so the store poster shows
    /// again with no re-sync. Runs once; covers the user picked (overrides) are left alone.
    /// </summary>
    public async Task FixNonPosterCoversAsync(Func<string, double?> measure)
    {
        var marker = autoFile + ".covers92";
        if (File.Exists(marker)) return;
        await LoadAsync();
        var fixedCount = 0;
        foreach (var (id, entry) in _auto!.ToList())
        {
            if (entry.Art.Cover is not { } cover) continue;
            var aspect = measure(cover);
            if (aspect is not { } a || ImageSize.IsPoster(a)) continue;
            var art = entry.Art.With(ArtKind.Cover, null);
            if (art.Square is null && ImageSize.IsSquare(a)) art = art.With(ArtKind.Square, cover);
            _auto[id] = entry with { Art = art, CoverAspect = null, SquareChecked = false };
            fixedCount++;
        }
        if (fixedCount > 0) await Json.WriteAsync(autoFile, _auto, GameAtlasJson.Default.DictionaryStringAutoArt);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(marker))!);
            await File.WriteAllTextAsync(marker, $"{fixedCount}");
        }
        catch (IOException) { } // tried again next time
    }

    private async Task LoadAsync()
    {
        if (_overrides is not null && _auto is not null) return;
        await _gate.WaitAsync();
        try
        {
            _overrides ??= await Json.ReadAsync(overridesFile, GameAtlasJson.Default.DictionaryStringGameArt) ?? [];
            _auto ??= await Json.ReadAsync(autoFile, GameAtlasJson.Default.DictionaryStringAutoArt) ?? [];
        }
        finally { _gate.Release(); }
    }
}
