using GameAtlas.Core.Art;

namespace GameAtlas.App.Services;

/// <summary>
/// Turns an artwork address into a file on disk: web images are downloaded once into the art cache and read
/// from there on every later start. Local files pass through. If a download fails the address is returned,
/// so the image can still load straight from the web.
/// </summary>
public static class ArtFiles
{
    public static ArtCache? Cache { get; set; }

    public static bool IsWeb(string source) => source.StartsWith("http", StringComparison.OrdinalIgnoreCase);

    public static async Task<string> LocalAsync(string source)
    {
        if (!IsWeb(source) || Cache is null) return source;
        try { return await Cache.GetAsync(source) ?? source; }
        catch (Exception) { return source; }
    }
}
