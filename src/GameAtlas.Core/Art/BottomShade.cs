namespace GameAtlas.Core.Art;

/// <summary>
/// #277: Home's bottom fade behind the button prompts, part of the backdrop instead of the hint bar's scrim. 150 view
/// pixels tall, eased (smootherstep) from clear to <see cref="MaxAlpha"/> (80 %) at the bottom edge, in the page colour
/// #0B0F14. Baked into the duotone image before the film grain, so the grain stays even over it and nothing bands.
/// It can only be baked when the art's bottom edge is the screen's bottom edge (art that pans sideways or fits); art
/// that pans up and down would carry the fade with it, so the backdrop draws the same fade as a static layer instead.
/// </summary>
public static class BottomShade
{
    public const double Height = 150;
    public const double MaxAlpha = 0.8;
    public const byte R = 0x0B, G = 0x0F, B = 0x14;

    public static double Smootherstep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * t * (t * (6 * t - 15) + 10);
    }

    /// <summary>The fade's opacity <paramref name="fromBottom"/> view pixels above the bottom edge.</summary>
    public static double AlphaAt(double fromBottom) =>
        fromBottom >= Height ? 0 : MaxAlpha * Smootherstep(1 - Math.Max(0, fromBottom) / Height);

    /// <summary>
    /// Whether art <paramref name="width"/> × <paramref name="height"/>, laid out to fill a view
    /// <paramref name="viewWidth"/> × <paramref name="viewHeight"/> and centred, ends at the view's bottom edge (so a
    /// baked fade stays put while the art pans).
    /// </summary>
    public static bool CanBake(int width, int height, double viewWidth, double viewHeight)
    {
        if (width <= 0 || height <= 0 || viewWidth <= 0 || viewHeight <= 0) return false;
        var fill = Math.Max(viewWidth / width, viewHeight / height);
        return height * fill - viewHeight <= 1;
    }

    /// <summary>
    /// Darkens the bottom rows of a BGRA image shown <paramref name="viewPerImagePixel"/> view pixels per image pixel.
    /// Returns false (and leaves it alone) when <see cref="CanBake"/> says the fade would move with the art.
    /// </summary>
    public static bool Bake(byte[] bgra, int width, int height, double viewWidth, double viewHeight)
    {
        if (!CanBake(width, height, viewWidth, viewHeight)) return false;
        if (bgra.Length < width * height * 4) throw new ArgumentException("Buffer too small", nameof(bgra));
        var fill = Math.Max(viewWidth / width, viewHeight / height);
        for (var y = height - 1; y >= 0; y--)
        {
            var a = AlphaAt((height - y - 0.5) * fill);
            if (a <= 0) break;
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                bgra[i] = (byte)Math.Round(bgra[i] * (1 - a) + B * a);
                bgra[i + 1] = (byte)Math.Round(bgra[i + 1] * (1 - a) + G * a);
                bgra[i + 2] = (byte)Math.Round(bgra[i + 2] * (1 - a) + R * a);
            }
        }
        return true;
    }
}
