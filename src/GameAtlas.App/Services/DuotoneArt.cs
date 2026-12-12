using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Services;

/// <summary>
/// The backdrop's duotone art (#121): the game's hero (or, failing that, its poster, which the backdrop shows blurred)
/// decoded at screen width, its pair picked (the game's own, or the Atlas pair), one colour-matrix pass, the film grain
/// baked in when it's on (#210), and the result kept in memory with the brightness the readability scrim needs. Once
/// per game, style and grain setting; switching back to a game shows the cached image at once. The work runs off the UI thread; only the bitmap is made on it.
/// </summary>
public static class DuotoneArt
{
    /// <param name="ShadeBaked">#277: Home's bottom fade is baked in (under the grain); otherwise the backdrop draws it.</param>
    public sealed record Result(WriteableBitmap Image, bool Blurred, double Luminance, bool ShadeBaked = false);

    private const int MaxCached = 8;
    private const int BlurWidth = 40;
    private static readonly Dictionary<string, Result> Cache = [];
    private static readonly LinkedList<string> Order = new();

    /// <param name="grain">Bake the film grain in (#210), so it pans and zooms with the art. Not on a blurred poster.</param>
    /// <param name="view">The backdrop's size in view pixels and the screen's scale, to size the grain's specks.</param>
    public static async Task<Result?> LoadAsync(Game game, int width, BackdropStyle style, bool grain = false,
        (double Width, double Height, double Scale) view = default, bool softFocus = false)
    {
        var atlas = style == BackdropStyle.AtlasDuotone;
        var key = $"{game.Id}|{game.Art.Hero}|{game.Art.Cover}|{atlas}|{width}|{grain}|{softFocus}|{view.Width}x{view.Height}";
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var blurred = false;
        var px = await ArtSampler.SampleAsync(game.Art.Hero, (uint)width);
        if (px is null && game.Art.Cover is not null)
        {
            px = await ArtSampler.SampleAsync(game.Art.Cover, BlurWidth);
            blurred = px is not null;
        }
        if (px is not { } art) return null;

        var shadeBaked = false;
        var luminance = await Task.Run(() =>
        {
            var (dark, light) = atlas
                ? (Duotone.AtlasDark, Duotone.CapForText(Duotone.AtlasLight))
                : Duotone.PairFor(art.Pixels, art.Width, art.Height);
            Duotone.Apply(art.Pixels, dark, light);
            var measured = Readability.MeanLuminance(art.Pixels, art.Width, art.Height, 0, 0.4, 0.55, 0.92);
            var scale = view.Scale > 0 ? view.Scale : 1;
            var fill = view.Width > 0 && view.Height > 0 ? Math.Max(view.Width / art.Width, view.Height / art.Height) : 1;
            // #225: soft focus, about 3 px on the screen at 1080p, before the grain so the grain stays crisp.
            // A poster that's already blurred (no hero art) isn't blurred again.
            if (softFocus && !blurred)
                SoftFocus.Blur(art.Pixels, art.Width, art.Height, SoftFocus.RadiusForArt((int)Math.Round(view.Height * scale), fill * scale));
            // #277: the bottom fade, before the grain so the grain stays even over it. Not on a tiny blurred poster.
            if (!blurred) shadeBaked = BottomShade.Bake(art.Pixels, art.Width, art.Height, view.Width, view.Height);
            if (grain && !blurred)
            {
                // Each speck about 2 px on the screen at 1080p: the art is laid out filling the view (PlaceLayer).
                var texel = FilmGrain.TexelForArt((int)Math.Round(view.Height * scale), fill * scale);
                FilmGrain.Bake(art.Pixels, art.Width, art.Height, texel);
            }
            return measured;
        });

        var bitmap = new WriteableBitmap(art.Width, art.Height);
        using (var stream = bitmap.PixelBuffer.AsStream()) await stream.WriteAsync(art.Pixels);
        bitmap.Invalidate();

        var result = new Result(bitmap, blurred, luminance, shadeBaked);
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
}
