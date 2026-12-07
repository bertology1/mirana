using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Services;

/// <summary>
/// The backdrop's duotone art (#121): the game's hero (or, failing that, its poster, which the backdrop shows blurred)
/// decoded at screen width, its pair picked (the game's own, or the Atlas pair), one colour-matrix pass, and the
/// result kept in memory with the brightness the readability scrim needs. Once per game and style; switching back to
/// a game shows the cached image at once. The work runs off the UI thread; only the bitmap is made on it.
/// </summary>
public static class DuotoneArt
{
    public sealed record Result(WriteableBitmap Image, bool Blurred, double Luminance);

    private const int MaxCached = 8;
    private const int BlurWidth = 40;
    private static readonly Dictionary<string, Result> Cache = [];
    private static readonly LinkedList<string> Order = new();

    public static async Task<Result?> LoadAsync(Game game, int width, BackdropStyle style)
    {
        var atlas = style == BackdropStyle.AtlasDuotone;
        var key = $"{game.Id}|{game.Art.Hero}|{game.Art.Cover}|{atlas}|{width}";
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var blurred = false;
        var px = await ArtSampler.SampleAsync(game.Art.Hero, (uint)width);
        if (px is null && game.Art.Cover is not null)
        {
            px = await ArtSampler.SampleAsync(game.Art.Cover, BlurWidth);
            blurred = px is not null;
        }
        if (px is not { } art) return null;

        var luminance = await Task.Run(() =>
        {
            var (dark, light) = atlas
                ? (Duotone.AtlasDark, Duotone.CapForText(Duotone.AtlasLight))
                : Duotone.PairFor(art.Pixels, art.Width, art.Height);
            Duotone.Apply(art.Pixels, dark, light);
            return Readability.MeanLuminance(art.Pixels, art.Width, art.Height, 0, 0.4, 0.55, 0.92);
        });

        var bitmap = new WriteableBitmap(art.Width, art.Height);
        using (var stream = bitmap.PixelBuffer.AsStream()) await stream.WriteAsync(art.Pixels);
        bitmap.Invalidate();

        var result = new Result(bitmap, blurred, luminance);
        Cache[key] = result;
        Order.AddLast(key);
        if (Order.Count > MaxCached)
        {
            Cache.Remove(Order.First!.Value);
            Order.RemoveFirst();
        }
        return result;
    }

    /// <summary>Drops the cached images (artwork changed).</summary>
    public static void ForgetAll()
    {
        Cache.Clear();
        Order.Clear();
    }

    /// <summary>
    /// The still film grain for "Duotone + grain": white specks whose alpha is the noise, made once at the screen's
    /// size and shown at 16 % over the art. It never moves or animates.
    /// </summary>
    public static WriteableBitmap Grain(int width, int height)
    {
        var bitmap = new WriteableBitmap(width, height);
        var pixels = new byte[width * height * 4];
        var random = new Random(3);
        // Two octaves: fine noise plus a softer one at half resolution, as fractalNoise at a high base frequency.
        var coarse = new byte[(width / 2 + 1) * (height / 2 + 1)];
        random.NextBytes(coarse);
        var fine = new byte[width * height];
        random.NextBytes(fine);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var a = (byte)((fine[y * width + x] * 2 + coarse[(y / 2) * (width / 2 + 1) + x / 2]) / 3);
                var i = (y * width + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = a; // premultiplied white
                pixels[i + 3] = a;
            }
        }
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(pixels);
        bitmap.Invalidate();
        return bitmap;
    }
}
