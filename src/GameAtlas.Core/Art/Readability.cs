namespace GameAtlas.Core.Art;

/// <summary>
/// How bright the backdrop is behind the game details, and how dark the details scrim needs to be (#16).
/// Worked out once per backdrop image from a tiny decode, never per frame.
/// </summary>
public static class Readability
{
    /// <summary>Weakest scrim, for dark art.</summary>
    public const double MinScrim = 0.55;
    /// <summary>Strongest scrim, for bright art.</summary>
    public const double MaxScrim = 0.85;

    /// <summary>
    /// Mean relative luminance (WCAG, 0–1) of a region of a BGRA8 image. The region is given as fractions of the
    /// image (x0, y0, x1, y1), e.g. (0, 0.4, 0.5, 0.9) for where the home screen's details sit.
    /// </summary>
    public static double MeanLuminance(ReadOnlySpan<byte> bgra, int width, int height,
        double x0 = 0, double y0 = 0, double x1 = 1, double y1 = 1)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) return 0;
        var left = Math.Clamp((int)Math.Floor(x0 * width), 0, width - 1);
        var right = Math.Clamp((int)Math.Ceiling(x1 * width), left + 1, width);
        var top = Math.Clamp((int)Math.Floor(y0 * height), 0, height - 1);
        var bottom = Math.Clamp((int)Math.Ceiling(y1 * height), top + 1, height);
        double sum = 0;
        var n = 0;
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
        {
            var i = (y * width + x) * 4;
            sum += Luminance(bgra[i + 2], bgra[i + 1], bgra[i]);
            n++;
        }
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>
    /// A vibrant colour from the art for the focus glow (#18): pixels are weighted by how saturated and bright
    /// they are, so a grey sky doesn't wash out an orange hero. The result is lifted to a readable brightness.
    /// Falls back to the app's accent for flat grey art.
    /// </summary>
    public static (byte R, byte G, byte B) GlowColor(ReadOnlySpan<byte> bgra, int width, int height)
    {
        (byte, byte, byte) accent = (0x5E, 0xE6, 0xD0);
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) return accent;
        double r = 0, g = 0, b = 0, total = 0;
        for (var i = 0; i < width * height * 4; i += 4)
        {
            double bb = bgra[i] / 255.0, gg = bgra[i + 1] / 255.0, rr = bgra[i + 2] / 255.0;
            var max = Math.Max(rr, Math.Max(gg, bb));
            var min = Math.Min(rr, Math.Min(gg, bb));
            var saturation = max <= 0 ? 0 : (max - min) / max;
            var w = saturation * saturation * max;
            r += rr * w; g += gg * w; b += bb * w; total += w;
        }
        if (total < width * height * 0.01) return accent; // almost no colour in the art
        r /= total; g /= total; b /= total;
        var peak = Math.Max(r, Math.Max(g, b));
        var lift = peak > 0 ? Math.Max(1, 0.9 / peak) : 1; // bright enough to glow on a dark background
        return ((byte)Math.Round(Math.Min(1, r * lift) * 255), (byte)Math.Round(Math.Min(1, g * lift) * 255), (byte)Math.Round(Math.Min(1, b * lift) * 255));
    }

    /// <summary>WCAG relative luminance of an sRGB colour.</summary>
    public static double Luminance(byte r, byte g, byte b) =>
        0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);

    /// <summary>WCAG contrast ratio between two relative luminances (1–21).</summary>
    public static double Contrast(double l1, double l2) =>
        (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);

    /// <summary>
    /// Scrim opacity for a backdrop of this luminance: the weakest on dark art, the strongest on bright art,
    /// in between linearly. Unknown brightness (null) gets the strong end, to be safe.
    /// </summary>
    public static double ScrimOpacity(double? luminance)
    {
        if (luminance is not { } l) return MaxScrim;
        var t = Math.Clamp((l - 0.04) / 0.26, 0, 1); // full strength from about the brightness of Hades' orange
        return MinScrim + (MaxScrim - MinScrim) * t;
    }

    private static double Linear(byte c)
    {
        var s = c / 255.0;
        return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
