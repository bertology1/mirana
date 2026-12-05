using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace GameAtlas.App.Services;

/// <summary>A text style from the type scale (#17).</summary>
public sealed record TypeToken(string Name, bool Display, double Size, ushort Weight, int Tracking = 0, bool Upper = false);

/// <summary>
/// The type system (#17): Outfit for display text (titles, tabs, panel titles), Inter for everything else, both bundled
/// (Assets/Fonts) so they work offline, with Segoe UI Variable as the fallback. Sizes are the 1080p design sizes in
/// logical pixels (Windows display scaling handles density), multiplied by the Text size setting (100/125/150 %).
/// Code that builds text uses the tokens directly; XAML marks a TextBlock with Tag="type:Title" etc. and
/// <see cref="Apply"/> styles it.
/// </summary>
public static class TypeScale
{
    public static readonly FontFamily DisplayFont = new("ms-appx:///Assets/Fonts/Outfit.ttf#Outfit, Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily UiFont = new("ms-appx:///Assets/Fonts/Inter.ttf#Inter, Segoe UI Variable Text, Segoe UI");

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
        t.FontFamily = token.Display ? DisplayFont : UiFont;
        t.FontSize = Size(token);
        t.FontWeight = new Windows.UI.Text.FontWeight { Weight = token.Weight };
        t.CharacterSpacing = token.Tracking;
        if (token == BodyToken) t.LineHeight = Math.Round(t.FontSize * 1.55);
        if (token.Upper && t.Text is { } s) t.Text = s.ToUpperInvariant();
        if (token == OverlineToken) t.Foreground = new SolidColorBrush(OverlineColor);
        return t;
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
