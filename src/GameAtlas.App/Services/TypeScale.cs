using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Services;

/// <summary>A text style from the type scale (#17).</summary>
public sealed record TypeToken(string Name, bool Display, double Size, ushort Weight, int Tracking = 0, bool Upper = false);

/// <summary>
/// The type system (#17, #82): by default Outfit for display text (titles, tabs, panel titles), Inter for everything else, both bundled
/// (Assets/Fonts) so they work offline, with Segoe UI Variable as the fallback. Sizes are the 1080p design sizes in
/// logical pixels (Windows display scaling handles density), multiplied by the Text size setting (100/125/150 %).
/// Code that builds text uses the tokens directly; XAML marks a TextBlock with Tag="type:Title" etc. and
/// <see cref="Apply"/> styles it.
/// </summary>
public static class TypeScale
{
    /// <summary>The font style (#82). Atlas: Outfit + Inter.</summary>
    public static FontStyleInfo Current { get; private set; } = FontStyles.Get(FontStyleId.Atlas);

    /// <summary>
    /// Display font for text that sets its own size (panel titles, tile fallbacks). Never a pixel font: those are drawn
    /// only through the tokens and <see cref="Number"/>, which snap them to their pixel grid (#82).
    /// </summary>
    public static FontFamily DisplayFont { get; private set; } = Family("Outfit.ttf", "Outfit", "Segoe UI Variable Display");
    public static FontFamily UiFont { get; private set; } = Family("Inter.ttf", "Inter", "Segoe UI Variable Text");
    /// <summary>The style's display font, pixel or not: titles and numbers.</summary>
    public static FontFamily TitleFont { get; private set; } = DisplayFont;

    /// <summary>Windows display scaling of the main window, so pixel fonts land on whole screen pixels.</summary>
    public static double RasterScale { get; private set; } = 1.0;

    private static FontFamily Family(string file, string family, string fallback) =>
        new($"ms-appx:///Assets/Fonts/{file}#{family}, {fallback}, Segoe UI");

    public static void SetStyle(FontStyleId id)
    {
        var style = FontStyles.Get(id);
        if (style == Current) return;
        Current = style;
        UiFont = Family(style.UiFile, style.UiFamily, "Segoe UI Variable Text");
        TitleFont = Family(style.DisplayFile, style.DisplayFamily, "Segoe UI Variable Display");
        DisplayFont = style.IsPixel ? UiFont : TitleFont;
        Changed?.Invoke();
    }

    public static void SetRasterScale(double scale)
    {
        if (scale <= 0 || Math.Abs(scale - RasterScale) < 0.001) return;
        RasterScale = scale;
        if (Current.IsPixel) Changed?.Invoke();
    }

    /// <summary>
    /// A big number or stat (Analytics, hours played) in the style's display font: a pixel font is snapped to its grid,
    /// a single-weight one is never made synthetically bold.
    /// </summary>
    public static TextBlock Number(TextBlock t, double size, ushort weight = 700)
    {
        t.FontFamily = TitleFont;
        t.FontSize = Current.IsPixel ? FontStyles.SnapSize(size * Factor, Current.PixelGrid, RasterScale) : Math.Round(size * Factor);
        t.FontWeight = new Windows.UI.Text.FontWeight { Weight = Current.SingleWeight ? (ushort)400 : weight };
        t.CharacterSpacing = 0;
        return t;
    }

    public static readonly TypeToken DisplayToken = new("Display", true, 80, 800, Tracking: -25);
    public static readonly TypeToken TitleToken = new("Title", true, 36, 700);
    public static readonly TypeToken SectionToken = new("Section", true, 22, 600);
    public static readonly TypeToken BodyToken = new("Body", false, 20, 400);
    public static readonly TypeToken HintToken = new("Hint", false, 19, 500);
    public static readonly TypeToken SecondaryToken = new("Secondary", false, 16, 500);
    public static readonly TypeToken OverlineToken = new("Overline", false, 14, 600, Tracking: 80, Upper: true);

    private static readonly TypeToken[] Tokens = [DisplayToken, TitleToken, SectionToken, BodyToken, HintToken, SecondaryToken, OverlineToken];

    /// <summary>Text size setting: 1.0, 1.25 or 1.5.</summary>
    public static double Factor { get; private set; } = 1.0;

    public static event Action? Changed;

    public static void SetFactor(double factor)
    {
        factor = Math.Clamp(factor, 1.0, 1.5);
        if (Math.Abs(factor - Factor) < 0.001) return;
        Factor = factor;
        Changed?.Invoke();
    }

    public static double Display => Size(DisplayToken);
    public static double Title => Size(TitleToken);
    public static double Section => Size(SectionToken);
    public static double Body => Size(BodyToken);
    public static double Hint => Size(HintToken);
    public static double Secondary => Size(SecondaryToken);
    public static double Overline => Size(OverlineToken);

    /// <summary>A size from the scale, times the Text size setting. Never below 15 px except the overline (14).</summary>
    public static double Size(TypeToken t) => Math.Round(t.Size * Factor);

    /// <summary>Any other size (e.g. 18 for a secondary line), times the Text size setting, at least 15 px.</summary>
    public static double Scaled(double size) => Math.Round(Math.Max(15, size) * Factor);

    // Colour tokens (contrast on the panel surface #10161E): primary 16.9:1, secondary 11.9:1, overline 7.4:1, disabled 5.7:1.
    public static readonly Color Primary = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);
    public static readonly Color SecondaryColor = Color.FromArgb(255, 0xC9, 0xD2, 0xDC);
    public static readonly Color OverlineColor = Color.FromArgb(255, 0x9A, 0xA6, 0xB5);
    public static readonly Color Disabled = Color.FromArgb(255, 0x85, 0x92, 0xA1);

    /// <summary>Styles a TextBlock with a token.</summary>
    public static TextBlock Style(TextBlock t, TypeToken token)
    {
        var size = Size(token);
        // Arcade's pixel font only from 24 px up; smaller display text uses the paired font (#82).
        var pixelTitle = token.Display && Current.IsPixel && size >= Current.MinDisplaySize;
        t.FontFamily = !token.Display ? UiFont : pixelTitle ? TitleFont : DisplayFont;
        t.FontSize = pixelTitle ? FontStyles.SnapSize(size, Current.PixelGrid, RasterScale) : size;
        t.FontWeight = new Windows.UI.Text.FontWeight { Weight = pixelTitle && Current.SingleWeight ? (ushort)400 : token.Weight };
        t.CharacterSpacing = pixelTitle ? 0 : token.Tracking;
        if (token == BodyToken) t.LineHeight = Math.Round(t.FontSize * 1.55);
        if (token.Upper && t.Text is { } s) t.Text = s.ToUpperInvariant();
        else if (token.Display) Capitals(t, pixelTitle && Current.UpperTitles);
        if (token == OverlineToken) t.Foreground = new SolidColorBrush(OverlineColor);
        return t;
    }

    // The text a title had before it was set in capitals, and what it was changed to: if the text has changed since,
    // the new text is the original.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, Tuple<string, string>> Originals = new();

    /// <summary>Arcade and CRT Terminal set titles in capitals (#82); other styles get the text back as written.</summary>
    private static void Capitals(TextBlock t, bool upper)
    {
        var text = t.Text ?? "";
        var original = Originals.TryGetValue(t, out var pair) && pair.Item2 == text ? pair.Item1 : text;
        var shown = upper ? original.ToUpperInvariant() : original;
        if (shown != text) t.Text = shown;
        if (upper) Originals.AddOrUpdate(t, Tuple.Create(original, shown));
        else Originals.Remove(t);
    }

    /// <summary>A new TextBlock in a token's style.</summary>
    public static TextBlock Text(string text, TypeToken token) => Style(new TextBlock { Text = text }, token);

    /// <summary>Digits that don't jump (clock, battery %, play time).</summary>
    public static void Tabular(TextBlock t) => Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);

    /// <summary>Styles every TextBlock under <paramref name="root"/> whose Tag is "type:&lt;Token&gt;".</summary>
    public static void Apply(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        if (root is TextBlock { Tag: string tag } t && tag.StartsWith("type:", StringComparison.Ordinal))
        {
            var name = tag[5..];
            if (Tokens.FirstOrDefault(k => k.Name == name) is { } token) Style(t, token);
        }
        for (var i = 0; i < count; i++) Apply(VisualTreeHelper.GetChild(root, i));
    }
}
