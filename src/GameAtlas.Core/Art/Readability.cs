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
    /// A glow colour for the focused tile (#18): the average of the most saturated quarter of the pixels, brightened so it
    /// reads as light on a dark UI. Grey or empty images give null (the caller uses its accent colour).
    /// </summary>
    public static (byte R, byte G, byte B)? AccentColor(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) return null;
        var pixels = new List<(double Sat, byte R, byte G, byte B)>(width * height);
        for (var i = 0; i < width * height * 4; i += 4)
        {
            byte b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            var max = Math.Max(r, Math.Max(g, b));
            var min = Math.Min(r, Math.Min(g, b));
            if (max < 40) continue; // near-black says nothing about the art's colour
            pixels.Add(((max - min) / (double)max, r, g, b));
        }
        if (pixels.Count == 0) return null;
        var top = pixels.OrderByDescending(p => p.Sat).Take(Math.Max(1, pixels.Count / 4)).ToList();
        if (top.Average(p => p.Sat) < 0.2) return null;
        double ar = top.Average(p => p.R), ag = top.Average(p => p.G), ab = top.Average(p => p.B);
        var peak = Math.Max(ar, Math.Max(ag, ab));
        var k = peak < 1 ? 1 : 230 / peak; // brighten (or tame) so the strongest channel sits at ~230
        static byte C(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
        return (C(ar * k), C(ag * k), C(ab * k));
    }

    /// <summary>
    /// The visible part of a logo with transparent margins (#22), as fractions of the image (left, top, right, bottom),
    /// so it can be fitted to its box by what you see. Null when the image is empty or has no margins worth trimming.
    /// </summary>
    public static (double X0, double Y0, double X1, double Y1)? AlphaBounds(ReadOnlySpan<byte> bgra, int width, int height, byte threshold = 24)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) return null;
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (bgra[(y * width + x) * 4 + 3] > threshold)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        if (maxX < 0) return null;
        var bounds = (minX / (double)width, minY / (double)height, (maxX + 1) / (double)width, (maxY + 1) / (double)height);
        var area = (bounds.Item3 - bounds.Item1) * (bounds.Item4 - bounds.Item2);
        return area > 0.97 ? null : bounds;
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
