using System.Security.Cryptography;
using System.Text;

namespace GameAtlas.Core.Art;

/// <summary>Downloads artwork once into a local folder; the app then decodes it at display size like any local file.</summary>
public sealed class ArtCache(HttpClient http, string folder)
{
    public string Folder { get; } = folder;

    public string PathFor(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..20].ToLowerInvariant();
        var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".ico")) ext = ".img";
        return Path.Combine(Folder, hash + ext);
    }

    /// <summary>Returns the local file, downloading it if needed, or null when the download failed.</summary>
    public async Task<string?> GetAsync(string url, CancellationToken ct = default)
    {
        var path = PathFor(url);
        if (File.Exists(path)) return path;
        try
        {
            Directory.CreateDirectory(Folder);
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return null;
            var tmp = path + ".part";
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
