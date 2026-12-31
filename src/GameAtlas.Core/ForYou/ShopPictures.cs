using GameAtlas.Core.Art;

namespace GameAtlas.Core.ForYou;

/// <summary>
/// #454: the pictures of For You's games and sales, kept so they show at once and offline. A picture that changes gets another address, so
/// what's kept is never an old one. At most about 100 MB: the ones not needed for longest go first, and any not needed for two weeks.
/// </summary>
public sealed class ShopPictures(HttpClient http, string folder)
{
    public const long MostBytes = 100_000_000;
    public static readonly TimeSpan Unused = TimeSpan.FromDays(14);
    private readonly ArtCache _cache = new(http, folder);

    /// <summary>The addresses to try for a path as Steam tells it; `images/…` are its announcements'.</summary>
    public static IReadOnlyList<string> Urls(string path) => path.Length == 0 ? [] : path.StartsWith("images/", StringComparison.Ordinal)
        ? [$"https://clan.akamai.steamstatic.com/{path}", $"https://clan.fastly.steamstatic.com/{path}"]
        : [$"https://shared.akamai.steamstatic.com/store_item_assets/{path}", $"https://shared.fastly.steamstatic.com/store_item_assets/{path}"];

    /// <summary>The kept file, or null.</summary>
    public string? Kept(string path) => Urls(path).Select(_cache.PathFor).FirstOrDefault(File.Exists);

    /// <summary>The kept file, fetched when it isn't there yet; null when it can't be.</summary>
    public async Task<string?> GetAsync(string path, CancellationToken ct = default)
    {
        if (Kept(path) is { } kept) return kept;
        foreach (var url in Urls(path)) if (await _cache.GetAsync(url, ct) is { } file) return file;
        return null;
    }

    /// <summary>Fetches what isn't kept yet, and drops what's no longer needed.</summary>
    public async Task KeepAsync(IEnumerable<string> paths, Func<bool> mayAsk, DateTimeOffset now, CancellationToken ct = default)
    {
        foreach (var path in paths.Where(p => p.Length > 0).Distinct())
        {
            if (!mayAsk()) return;
            if (await GetAsync(path, ct) is not { } file) continue;
            try { File.SetLastWriteTimeUtc(file, now.UtcDateTime); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Prune(now);
    }

    public void Prune(DateTimeOffset now, long most = MostBytes)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            var files = new DirectoryInfo(folder).GetFiles().OrderBy(f => f.LastWriteTimeUtc).ToList();
            var size = files.Sum(f => f.Length);
            foreach (var f in files)
            {
                if (size <= most && now.UtcDateTime - f.LastWriteTimeUtc < Unused) break;
                size -= f.Length;
                f.Delete();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
