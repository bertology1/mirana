using GameAtlas.Core.Models;
using GameAtlas.Core.Services;

namespace GameAtlas.Core.Details;

/// <summary>
/// RAWG details per game, cached on disk (details\&lt;id&gt;.json) for 30 days. Lookups only happen in
/// <see cref="RefreshAsync"/> (after a sync, in the background); the home screen only ever reads the
/// cache, so scrolling never waits on the network. A match the user fixed ("Wrong game?") is kept in
/// rawg-matches.json and always wins.
/// </summary>
public sealed class GameDetailsService(RawgClient rawg, string folder, TimeProvider? time = null)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromDays(30);
    public const int MaxLookupsPerRefresh = 25;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<string, GameDetails?> _memory = [];
    private Dictionary<string, int>? _matches;

    public RawgClient Client => rawg;

    /// <summary>Raised (on a background thread) when a game's details were fetched.</summary>
    public event Action<string>? Updated;

    private string MatchesFile => Path.Combine(folder, "rawg-matches.json");

    private string FileFor(string gameId)
    {
        var safe = string.Concat(gameId.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ':' ? '_' : c));
        return Path.Combine(folder, safe + ".json");
    }

    /// <summary>Cached details only; never touches the network.</summary>
    public async Task<GameDetails?> GetCachedAsync(string gameId)
    {
        lock (_memory) if (_memory.TryGetValue(gameId, out var hit)) return hit;
        var details = await Json.ReadAsync(FileFor(gameId), GameAtlasJson.Default.GameDetails);
        lock (_memory) _memory[gameId] = details;
        return details;
    }

    /// <summary>Fetches missing or stale details, a bounded number at a time.</summary>
    public async Task RefreshAsync(IReadOnlyList<Game> games, CancellationToken ct = default)
    {
        if (!rawg.IsAvailable) return;
        var matches = await MatchesAsync();
        var done = 0;
        foreach (var game in games)
        {
            if (done >= MaxLookupsPerRefresh) break;
            ct.ThrowIfCancellationRequested();
            var cached = await GetCachedAsync(game.Id);
            if (cached is not null && _time.GetUtcNow() - cached.FetchedAt < Ttl) continue;
            done++;
            var id = matches.TryGetValue(game.Id, out var fixedId) ? fixedId : await MatchAsync(game, ct);
            if (id is null && rawg.LastStatus != Art.SgdbStatus.Ok) break; // offline / bad key: stop for now
            var details = id is { } n ? await rawg.DetailsAsync(n, ct) : new GameDetails { Found = false, FetchedAt = _time.GetUtcNow() };
            if (details is null) { if (rawg.LastStatus != Art.SgdbStatus.Ok) break; continue; }
            await SaveAsync(game.Id, details);
        }
    }

    /// <summary>The best RAWG match: an exact title match on PC first, then any exact match, then a close PC match.</summary>
    public async Task<int?> MatchAsync(Game game, CancellationToken ct = default)
    {
        var results = await rawg.SearchAsync(CleanTitle(game.Title), precise: true, ct);
        return Best(game.Title, results)?.Id;
    }

    public static RawgGame? Best(string title, IReadOnlyList<RawgGame> results)
    {
        var key = Normalize(CleanTitle(title));
        if (key.Length == 0) return null;
        return results.FirstOrDefault(r => r.OnPc && Normalize(r.Name) == key)
            ?? results.FirstOrDefault(r => Normalize(r.Name) == key)
            ?? results.FirstOrDefault(r => r.OnPc && (Normalize(r.Name).StartsWith(key) || key.StartsWith(Normalize(r.Name))) && Normalize(r.Name).Length > 2);
    }

    /// <summary>Candidates for the "Wrong game?" picker.</summary>
    public Task<IReadOnlyList<RawgGame>> SearchAsync(string query, CancellationToken ct = default) =>
        rawg.SearchAsync(query, precise: false, ct);

    /// <summary>Saves the user's choice and fetches its details now.</summary>
    public async Task<GameDetails?> ChooseAsync(string gameId, int rawgId, CancellationToken ct = default)
    {
        var matches = await MatchesAsync();
        matches[gameId] = rawgId;
        await Json.WriteAsync(MatchesFile, matches, GameAtlasJson.Default.DictionaryStringInt32);
        var details = await rawg.DetailsAsync(rawgId, ct);
        if (details is not null) await SaveAsync(gameId, details);
        return details;
    }

    private async Task SaveAsync(string gameId, GameDetails details)
    {
        await Json.WriteAsync(FileFor(gameId), details, GameAtlasJson.Default.GameDetails);
        lock (_memory) _memory[gameId] = details;
        Updated?.Invoke(gameId);
    }

    private async Task<Dictionary<string, int>> MatchesAsync() =>
        _matches ??= await Json.ReadAsync(MatchesFile, GameAtlasJson.Default.DictionaryStringInt32) ?? [];

    /// <summary>Drops trademark signs and edition suffixes that stores add but RAWG doesn't use.</summary>
    public static string CleanTitle(string title)
    {
        var t = title.Replace("™", "").Replace("®", "").Replace("©", "").Trim();
        foreach (var suffix in new[] { " - Game of the Year Edition", " Game of the Year Edition", " GOTY Edition", " Definitive Edition",
                     " - Definitive Edition", " Complete Edition", " Deluxe Edition", " (PC)", " for Windows", " Windows 10", " - PC" })
            if (t.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) t = t[..^suffix.Length].TrimEnd(' ', '-', ':');
        return t;
    }

    private static string Normalize(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
