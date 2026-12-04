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
        if (source.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            bitmap.UriSource = new Uri(source);
        }
        else
        {
            if (!File.Exists(source)) return null;
            try
            {
                await using var stream = File.OpenRead(source);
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

    public static void Forget(string? source, int decodeWidth)
    {
        if (source is null) return;
        var key = $"{decodeWidth}|{source}";
        if (Cache.Remove(key)) Order.Remove(key);
    }
}
