using Microsoft.UI.Xaml.Media.Imaging;

namespace GameAtlas.App.Services;

/// <summary>
/// Loads artwork decoded at display size (not full resolution) to keep memory and GPU upload small,
/// and caches the result so revisiting a screen doesn't decode again.
/// </summary>
public static class ImageLoader
{
    private const int MaxCached = 300;
    private static readonly Dictionary<string, BitmapImage> Cache = [];
    private static readonly LinkedList<string> Order = new();

    public static async Task<BitmapImage?> LoadAsync(string? source, int decodeWidth)
    {
        if (string.IsNullOrEmpty(source)) return null;
        var key = $"{decodeWidth}|{source}";
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var bitmap = new BitmapImage { DecodePixelWidth = decodeWidth, DecodePixelType = DecodePixelType.Logical };
        var file = await ArtFiles.LocalAsync(source); // web art: downloaded once, then read from disk
        if (Cache.TryGetValue(key, out cached)) return cached; // loaded by another caller meanwhile
        if (ArtFiles.IsWeb(file))
        {
            // A web image that fails (404, not an image) is dropped from the cache at once, so no tile is handed a
            // broken image whose failure already happened (#109).
            bitmap.ImageFailed += (_, _) => { FailedTable.AddOrUpdate(bitmap, true); Cache.Remove(key); Order.Remove(key); };
            bitmap.UriSource = new Uri(file);
        }
        else
        {
            if (!File.Exists(file)) return null;
            try
            {
                await using var stream = File.OpenRead(file);
                await bitmap.SetSourceAsync(stream.AsRandomAccessStream());
            }
            catch (Exception)
            {
                return null;
            }
        }

        Cache[key] = bitmap;
        Order.AddLast(key);
        if (Order.Count > MaxCached)
        {
            Cache.Remove(Order.First!.Value);
            Order.RemoveFirst();
        }
        return bitmap;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapImage, object> FailedTable = new();

    /// <summary>True when this image already failed to load (#109).</summary>
    public static bool HasFailed(BitmapImage image) => FailedTable.TryGetValue(image, out _);

    /// <summary>
    /// The largest decode of <paramref name="source"/> already in memory that is at least <paramref name="minWidth"/>
    /// wide (the backdrop's hero, a tile's art), so a drawer header can show it at once without decoding again (#118).
    /// </summary>
    public static BitmapImage? Cached(string? source, int minWidth)
    {
        if (string.IsNullOrEmpty(source)) return null;
        BitmapImage? best = null;
        var bestWidth = 0;
        foreach (var (key, bitmap) in Cache)
        {
            var bar = key.IndexOf('|');
            if (bar < 0 || !key.AsSpan(bar + 1).SequenceEqual(source)) continue;
            if (!int.TryParse(key.AsSpan(0, bar), out var width) || width < minWidth || HasFailed(bitmap)) continue;
            if (best is null || width < bestWidth) { best = bitmap; bestWidth = width; }
        }
        return best;
    }

    /// <summary>Drops every decoded image (after Clear saved artwork, #64).</summary>
    public static void ForgetAll()
    {
        Cache.Clear();
        Order.Clear();
    }

    public static void Forget(string? source, int decodeWidth)
    {
        if (source is null) return;
        var key = $"{decodeWidth}|{source}";
        if (Cache.Remove(key)) Order.Remove(key);
    }
}
