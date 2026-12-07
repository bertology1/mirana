namespace GameAtlas.Core.Models;

/// <summary>Settings › Appearance › Font style (#82).</summary>
public enum FontStyleId { Atlas, PixelModern, Arcade, CrtTerminal, Clear }

/// <summary>
/// One font style: a display font for titles and numbers, and a UI font for everything you read. A pixel font has a
/// <see cref="PixelGrid"/>: how many of its square "pixels" make one em. It's only drawn at whole multiples of that,
/// so every font pixel lands on whole screen pixels after Windows display scaling.
/// </summary>
public sealed record FontStyleInfo(
    FontStyleId Id,
    string Name,
    string DisplayFile,
    string DisplayFamily,
    string UiFile,
    string UiFamily,
    double PixelGrid,
    double MinDisplaySize,
    bool SingleWeight,
    string Note)
{
    public bool IsPixel => PixelGrid > 0;
    /// <summary>Titles in this style are set in capitals (Arcade, CRT Terminal; #82).</summary>
    public bool UpperTitles => Id is FontStyleId.Arcade or FontStyleId.CrtTerminal;
}

public static class FontStyles
{
    public static IReadOnlyList<FontStyleInfo> All { get; } =
    [
        new(FontStyleId.Atlas, "Atlas", "Outfit.ttf", "Outfit", "Inter.ttf", "Inter", 0, 0, false,
            "Outfit + Inter. The app's standard look, clean at every size."),
        // Pixelify Sans steps are ~91 of 1000 units: 11 font pixels to the em.
        new(FontStyleId.PixelModern, "Pixel Modern", "PixelifySans.ttf", "Pixelify Sans", "Rubik.ttf", "Rubik", 11, 0, false,
            "Pixelify Sans + Rubik. Has several weights, so it stays readable in small titles."),
        // Press Start 2P is drawn on an 8 × 8 grid (125 of 1000 units).
        new(FontStyleId.Arcade, "Arcade", "PressStart2P.ttf", "Press Start 2P", "AtkinsonHyperlegibleNext.ttf", "Atkinson Hyperlegible Next", 8, 24, true,
            "Press Start 2P + Atkinson Hyperlegible Next. Loudest look; titles only at 24 px and up."),
        // VT323 steps are 80 of 1000 units: 12.5 font pixels to the em.
        new(FontStyleId.CrtTerminal, "CRT Terminal", "VT323.ttf", "VT323", "ChakraPetch-Regular.ttf", "Chakra Petch", 12.5, 0, true,
            "VT323 + Chakra Petch. Tall and narrow; numbers need large sizes."),
        new(FontStyleId.Clear, "Clear", "AtkinsonHyperlegibleNext.ttf", "Atkinson Hyperlegible Next", "AtkinsonHyperlegibleNext.ttf", "Atkinson Hyperlegible Next", 0, 0, false,
            "Atkinson Hyperlegible Next only. No pixel font, for easiest reading."),
    ];

    public static FontStyleInfo Get(FontStyleId id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];

    /// <summary>
    /// The nearest size (in logical px) at which a pixel font's pixels are whole screen pixels: size × scale is a whole
    /// multiple of the grid. Never smaller than one pixel per font pixel. Non-pixel fonts are returned unchanged.
    /// </summary>
    public static double SnapSize(double size, double pixelGrid, double rasterScale)
    {
        if (pixelGrid <= 0 || rasterScale <= 0) return size;
        var physical = size * rasterScale;
        var multiple = Math.Max(1, Math.Round(physical / pixelGrid, MidpointRounding.AwayFromZero));
        return multiple * pixelGrid / rasterScale;
    }
}
