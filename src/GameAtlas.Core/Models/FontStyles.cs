namespace GameAtlas.Core.Models;

/// <summary>
/// Settings › Appearance › Font style (#82, #221). Stored as a number: 1–4 were Pixel Modern, Arcade, CRT Terminal and
/// Clear, which #221 removed (<see cref="FontStyles.Migrate"/>), so the new styles take new numbers.
/// </summary>
public enum FontStyleId { Atlas = 0, Famicom = 5, Bitcount = 6 }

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
    bool SingleWeight,
    string Note)
{
    public bool IsPixel => PixelGrid > 0;
}

public static class FontStyles
{
    /// <summary>The OFL fonts the app ships (#221: Settings › About › Licences).</summary>
    public static IReadOnlyList<(string Name, string LicenceFile)> Licensed { get; } =
    [
        ("Outfit", "Outfit-OFL.txt"),
        ("Inter", "Inter-OFL.txt"),
        ("DotGothic16", "DotGothic16-OFL.txt"),
        ("Bitcount Prop Single", "BitcountPropSingle-OFL.txt"),
        ("Atkinson Hyperlegible Next", "AtkinsonHyperlegibleNext-OFL.txt"),
    ];

    /// <summary>#233: the style for new installs and settings files without one.</summary>
    public const FontStyleId Default = FontStyleId.Bitcount;

    /// <summary>In the order Settings lists them: the default (Bitcount, #233) first.</summary>
    public static IReadOnlyList<FontStyleInfo> All { get; } =
    [
        // Bitcount's dots are 50 of 1000 units apart: 20 to the em, so 20 px body text is one dot per pixel. The file is
        // the variable font fixed at weight 500, for reading at arm's length.
        new(FontStyleId.Bitcount, "Bitcount", "BitcountPropSingle.ttf", "Bitcount Prop Single", "BitcountPropSingle.ttf", "Bitcount Prop Single", 20, true,
            "Bitcount Prop Single for everything. Dot-matrix display; text at 20 px."),
        new(FontStyleId.Atlas, "Atlas", "Outfit.ttf", "Outfit", "Inter.ttf", "Inter", 0, false,
            "Outfit + Inter. Clean at every size."),
        // DotGothic16 is drawn on a 16 × 16 grid (62.5 of 1000 units).
        new(FontStyleId.Famicom, "Famicom", "DotGothic16.ttf", "DotGothic16", "DotGothic16.ttf", "DotGothic16", 16, true,
            "DotGothic16 for everything. A Japanese 16-bit RPG menu, with Japanese characters too."),
    ];

    /// <summary>Accessibility › Easy-read text (#221): Atkinson Hyperlegible Next for all text, whatever the style.</summary>
    public static FontStyleInfo EasyRead { get; } = new(FontStyleId.Atlas, "Easy-read text", "AtkinsonHyperlegibleNext.ttf",
        "Atkinson Hyperlegible Next", "AtkinsonHyperlegibleNext.ttf", "Atkinson Hyperlegible Next", 0, false,
        "Atkinson Hyperlegible Next for all text.");

    /// <summary>The style with this id; Atlas for an id this build doesn't know.</summary>
    public static FontStyleInfo Get(FontStyleId id) => All.FirstOrDefault(s => s.Id == id) ?? All.First(s => s.Id == FontStyleId.Atlas);

    /// <summary>The name, marked "(default)" for the default style (#233).</summary>
    public static string Label(FontStyleId id) => id == Default ? $"{Get(id).Name} (default)" : Get(id).Name;

    /// <summary>What the app draws: Easy-read text overrides any style.</summary>
    public static FontStyleInfo Effective(FontStyleId id, bool easyRead) => easyRead ? EasyRead : Get(id);

    /// <summary>
    /// Settings saved before #221: "Clear" (4) becomes Atlas with Easy-read text on; Pixel Modern, Arcade and CRT
    /// Terminal (1–3) become Atlas.
    /// </summary>
    public static GameAtlasSettings Migrate(GameAtlasSettings s) => (int)s.FontStyle switch
    {
        4 => s with { FontStyle = FontStyleId.Atlas, EasyReadText = true },
        _ when !Enum.IsDefined(s.FontStyle) => s with { FontStyle = FontStyleId.Atlas },
        _ => s,
    };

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
