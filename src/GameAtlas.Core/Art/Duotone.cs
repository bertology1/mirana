using System.Text.Json.Serialization;

namespace GameAtlas.Core.Art;

/// <summary>An sRGB colour with channels from 0 to 1.</summary>
public readonly record struct Rgb(double R, double G, double B)
{
    public static Rgb FromBytes(byte r, byte g, byte b) => new(r / 255.0, g / 255.0, b / 255.0);
    public (byte R, byte G, byte B) ToBytes() => (Byte(R), Byte(G), Byte(B));
    private static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}

/// <summary>The backdrop's look (#121).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BackdropStyle>))]
public enum BackdropStyle { GameDuotone, AtlasDuotone, DuotoneGrain, Original }

/// <summary>
/// Duotone backdrops (#121): one colour matrix maps each pixel's luminance onto a line from a dark colour (shadows) to
/// a light one (highlights): out = dark + lum × (light − dark), lum = .2126 R + .7152 G + .0722 B, as the mockup's
/// feColorMatrix. "Game duotone" takes the pair from the game's own art (its darkest shade, its most vibrant colour);
/// art that is nearly black and white gets the Atlas pair (ink → Atlas teal). The highlight is capped so white text
/// keeps at least 4.5:1 where it sits on the art under the spotlight scrim.
/// </summary>
public static class Duotone
{
    public static readonly Rgb AtlasDark = new(0.0235, 0.0706, 0.1020); // #06121A
    public static readonly Rgb AtlasLight = Rgb.FromBytes(61, 219, 196);  // Atlas teal
    /// <summary>
    /// The spotlight scrim, #040507, at its lightest under the text: .6 at 38 % of the width, about .45 where the
    /// longest description lines end (it reaches 0 at 65 %).
    /// </summary>
    public static readonly Rgb Scrim = Rgb.FromBytes(4, 5, 7);
    public const double ScrimAlpha = 0.45;
    public const double MinContrast = 4.5;
    /// <summary>Below this mean saturation the art counts as black and white.</summary>
    public const double GreyArt = 0.12;
    private const double Lr = 0.2126, Lg = 0.7152, Lb = 0.0722;

    /// <summary>The 4×5 colour matrix (feColorMatrix order: rows R, G, B, A; columns R, G, B, A, offset).</summary>
    public static double[] Matrix(Rgb dark, Rgb light)
    {
        double[] Row(double d, double l) => [Lr * (l - d), Lg * (l - d), Lb * (l - d), 0, d];
        return [.. Row(dark.R, light.R), .. Row(dark.G, light.G), .. Row(dark.B, light.B), 0, 0, 0, 1, 0];
    }

    /// <summary>Applies the pair to BGRA pixels in place (alpha untouched). One pass, once per image.</summary>
    public static void Apply(Span<byte> bgra, Rgb dark, Rgb light)
    {
        // A lookup per channel value, then one sum per pixel.
        Span<double> lr = stackalloc double[256], lg = stackalloc double[256], lb = stackalloc double[256];
        for (var i = 0; i < 256; i++) { lr[i] = Lr * i / 255.0; lg[i] = Lg * i / 255.0; lb[i] = Lb * i / 255.0; }
        Span<byte> outR = stackalloc byte[256], outG = stackalloc byte[256], outB = stackalloc byte[256];
        for (var i = 0; i < 256; i++)
        {
            var t = i / 255.0;
            var (r, g, b) = new Rgb(dark.R + t * (light.R - dark.R), dark.G + t * (light.G - dark.G), dark.B + t * (light.B - dark.B)).ToBytes();
            outR[i] = r; outG[i] = g; outB[i] = b;
        }
        for (var p = 0; p + 3 < bgra.Length; p += 4)
        {
            var lum = lb[bgra[p]] + lg[bgra[p + 1]] + lr[bgra[p + 2]];
            var k = (int)Math.Round(Math.Clamp(lum, 0, 1) * 255);
            bgra[p] = outB[k];
            bgra[p + 1] = outG[k];
            bgra[p + 2] = outR[k];
        }
    }

    /// <summary>
    /// The game's pair from a small decode of its art: the light colour is the hue with the most vivid, bright pixels
    /// (made fully bright, then capped for text), the dark one the hue of its shadows at 12 % brightness. Grey art,
    /// or art that can't be read, gets the Atlas pair.
    /// </summary>
    public static (Rgb Dark, Rgb Light) PairFor(ReadOnlySpan<byte> bgra, int width, int height)
    {
        var count = Math.Min(bgra.Length / 4, width * height);
        if (count == 0) return (AtlasDark, CapForText(AtlasLight));
        const int Bins = 36;
        Span<double> bright = stackalloc double[Bins], shadow = stackalloc double[Bins];
        Span<double> brightSat = stackalloc double[Bins], shadowSat = stackalloc double[Bins];
        double saturation = 0;
        for (var i = 0; i < count; i++)
        {
            var (h, s, v) = Hsv(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]);
            saturation += s;
            var bin = (int)(h / 360 * Bins) % Bins;
            if (v >= 0.35) { bright[bin] += s * s * v; brightSat[bin] += s * s * v * s; }
            if (v < 0.6) { shadow[bin] += s * (1 - v); shadowSat[bin] += s * (1 - v) * s; }
        }
        if (saturation / count < GreyArt) return (AtlasDark, CapForText(AtlasLight));
        var lightBin = Peak(bright);
        var darkBin = Peak(shadow);
        if (bright[lightBin] <= 0) return (AtlasDark, CapForText(AtlasLight));
        if (shadow[darkBin] <= 0) darkBin = lightBin;
        var lightSat = Math.Clamp(brightSat[lightBin] / bright[lightBin], 0.55, 0.8);
        var darkSat = shadow[darkBin] > 0 ? Math.Clamp(shadowSat[darkBin] / shadow[darkBin], 0.45, 0.7) : 0.6;
        var light = FromHsv((lightBin + 0.5) * 360 / Bins, lightSat, 1);
        var dark = FromHsv((darkBin + 0.5) * 360 / Bins, darkSat, 0.12);
        return (dark, CapForText(light));
    }

    /// <summary>White on the highlight under the scrim: the luminance of the blend of the two.</summary>
    public static double TextContrast(Rgb light)
    {
        var blend = new Rgb(
            ScrimAlpha * Scrim.R + (1 - ScrimAlpha) * light.R,
            ScrimAlpha * Scrim.G + (1 - ScrimAlpha) * light.G,
            ScrimAlpha * Scrim.B + (1 - ScrimAlpha) * light.B);
        var (r, g, b) = blend.ToBytes();
        return Readability.Contrast(1.0, Readability.Luminance(r, g, b));
    }

    /// <summary>Darkens the highlight, keeping its hue, until white text over it under the scrim reaches 4.5:1.</summary>
    public static Rgb CapForText(Rgb light)
    {
        var scale = 1.0;
        var capped = light;
        while (TextContrast(capped) < MinContrast && scale > 0.2)
        {
            scale -= 0.02;
            capped = new Rgb(light.R * scale, light.G * scale, light.B * scale);
        }
        return capped;
    }

    private static int Peak(ReadOnlySpan<double> bins)
    {
        var best = 0;
        for (var i = 1; i < bins.Length; i++) if (bins[i] > bins[best]) best = i;
        return best;
    }

    private static (double H, double S, double V) Hsv(byte r8, byte g8, byte b8)
    {
        double r = r8 / 255.0, g = g8 / 255.0, b = b8 / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        var h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d + 6) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return (h, max == 0 ? 0 : d / max, max);
    }

    public static Rgb FromHsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = (h % 360) switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new Rgb(r + m, g + m, b + m);
    }
}
