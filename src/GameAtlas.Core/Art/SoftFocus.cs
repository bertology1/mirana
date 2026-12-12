namespace GameAtlas.Core.Art;

/// <summary>
/// #225: "Soft focus", a light blur of the Home backdrop, like a camera focusing on the tiles. Baked once into the
/// cached duotone (with the grain, #210), never drawn live, so it costs nothing at idle or while the art pans.
/// </summary>
public static class SoftFocus
{
    /// <summary>The blur on the screen at 1080p, in pixels.</summary>
    public const double ScreenRadius = 3;

    /// <summary>The focus band's top opacity: lighter with soft focus, which already calms the art (#224, #225).</summary>
    public static double BandOpacity(bool softFocus) => softFocus ? 0.60 / 0.70 : 1.0;

    /// <summary>The radius in image pixels for art drawn at <paramref name="screenPixelsPerImagePixel"/>.</summary>
    public static int RadiusForArt(int screenPixelsHigh, double screenPixelsPerImagePixel)
    {
        var screen = ScreenRadius * Math.Max(1, screenPixelsHigh) / 1080.0;
        return Math.Max(1, (int)Math.Round(screen / Math.Max(0.01, screenPixelsPerImagePixel)));
    }

    /// <summary>
    /// Blurs BGRA pixels in place: a box blur across and down, twice, which is close to a Gaussian. Edges repeat the
    /// last pixel, so the picture doesn't darken at its border. Alpha is left as it is.
    /// </summary>
    public static void Blur(byte[] bgra, int width, int height, int radius)
    {
        if (radius < 1 || width < 2 || height < 2) return;
        var temp = new byte[bgra.Length];
        for (var pass = 0; pass < 2; pass++)
        {
            Box(bgra, temp, width, height, radius, horizontal: true);
            Box(temp, bgra, width, height, radius, horizontal: false);
        }
    }

    private static void Box(byte[] src, byte[] dst, int width, int height, int radius, bool horizontal)
    {
        var lines = horizontal ? height : width;
        var length = horizontal ? width : height;
        var step = horizontal ? 4 : width * 4;
        var span = 2 * radius + 1;
        for (var line = 0; line < lines; line++)
        {
            var start = horizontal ? line * width * 4 : line * 4;
            for (var c = 0; c < 3; c++)
            {
                int At(int i) => src[start + Math.Clamp(i, 0, length - 1) * step + c];
                var sum = 0;
                for (var i = -radius; i <= radius; i++) sum += At(i);
                for (var i = 0; i < length; i++)
                {
                    dst[start + i * step + c] = (byte)((sum + span / 2) / span);
                    sum += At(i + radius + 1) - At(i - radius);
                }
            }
            for (var i = 0; i < length; i++) dst[start + i * step + 3] = src[start + i * step + 3];
        }
    }
}
