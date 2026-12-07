using System.Text.Json;
using System.Text.Json.Serialization;
using GameAtlas.Core.Art;

namespace GameAtlas.Core.ForYou;

/// <summary>
/// Portrait posters for For You's catalogue games. RAWG only has landscape screenshots, which look wrong cropped
/// into a 2:3 poster, so the poster comes from SteamGridDB (600×900 grids), found by title. One lookup at a time,
/// remembered in a file (no poster is remembered too), so each game is looked up once.
/// </summary>
public sealed class PosterLookup(SteamGridDbClient sgdb, string cacheFile)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, string>? _cache;

    /// <summary>The poster's URL, or null when SteamGridDB has none (or can't be reached).</summary>
    public async Task<string?> PosterAsync(string title, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        var key = title.Trim().ToLowerInvariant();
        await _gate.WaitAsync(ct);
        try
        {
            var cache = _cache ??= Load();
            if (cache.TryGetValue(key, out var known)) return known.Length > 0 ? known : null;
            if (!sgdb.IsAvailable) return null;
            var games = await sgdb.SearchAsync(title, ct);
            var game = games.FirstOrDefault(g => string.Equals(g.Name, title, StringComparison.OrdinalIgnoreCase)) ?? games.FirstOrDefault();
            string url = "";
            if (game is not null)
            {
                var grids = await sgdb.ImagesAsync(game.Id, SgdbCategory.PortraitGrid, ct: ct);
                var pick = grids.Where(i => !i.Animated).OrderByDescending(i => i.Score).FirstOrDefault();
                url = pick is null ? "" : pick.Thumb is { Length: > 0 } thumb ? thumb : pick.Url;
            }
            // Only a real answer is remembered; a failed request (offline, rate-limited) is tried again next time.
            if (url.Length > 0 || sgdb.LastStatus == SgdbStatus.Ok)
            {
                cache[key] = url;
                Save(cache);
            }
            return url.Length > 0 ? url : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return null; }
        finally { _gate.Release(); }
    }

    private Dictionary<string, string> Load()
    {
        try { return File.Exists(cacheFile) ? JsonSerializer.Deserialize(File.ReadAllText(cacheFile), PosterJson.Default.DictionaryStringString) ?? [] : []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    private void Save(Dictionary<string, string> cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
            File.WriteAllText(cacheFile, JsonSerializer.Serialize(cache, PosterJson.Default.DictionaryStringString));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class PosterJson : JsonSerializerContext;
