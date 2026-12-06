using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace GameAtlas.Core.Art;

/// <summary>
/// Downloads artwork once into a local folder; the app then decodes it at display size like any local file.
/// Store artwork (Steam, Epic, GOG covers and heroes) goes through here too, so the app only fetches an image
/// the first time it is shown, and still shows it offline afterwards.
/// </summary>
public sealed class ArtCache(HttpClient http, string folder)
{
    private readonly ConcurrentDictionary<string, Task<string?>> _downloads = new();

    public string Folder { get; } = folder;

    public string PathFor(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..20].ToLowerInvariant();
        var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".ico")) ext = ".img";
        return Path.Combine(Folder, hash + ext);
    }

    /// <summary>Returns the local file, downloading it if needed, or null when the download failed.</summary>
    public Task<string?> GetAsync(string url, CancellationToken ct = default)
    {
        var path = PathFor(url);
        if (File.Exists(path)) return Task.FromResult<string?>(path);
        // Several tiles, the backdrop and the colour sampler can ask for the same image at once: download it once.
        var download = _downloads.GetOrAdd(url, u => DownloadAsync(u, path, ct));
        _ = download.ContinueWith(_ => _downloads.TryRemove(url, out var _), TaskScheduler.Default);
        return download;
    }

    private async Task<string?> DownloadAsync(string url, string path, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            var tmp = $"{path}.{Guid.NewGuid():N}.part";
            await using (var file = File.Create(tmp))
                await response.Content.CopyToAsync(file, ct);
            File.Move(tmp, path, overwrite: true);
            return path;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
