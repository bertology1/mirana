using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Services;

/// <summary>
/// Store logos. Wherever the app refers to a store it shows the store's logo, never its name as text (tiles,
/// details line, Library filters, Settings, drawers, search, toasts). The logo files are in Assets/Stores (see the
/// README there); without one, a monogram stands in. The store's name is always the accessible name, so screen
/// readers announce it either way.
/// </summary>
public static class StoreIcons
{
    private static readonly Dictionary<StoreId, ImageSource?> Marks = [];

    /// <summary>The asset file name (without extension) for a store's logo.</summary>
    public static string FileName(StoreId store) => store switch
    {
        StoreId.Steam => "steam",
        StoreId.Xbox => "xbox",
        StoreId.Epic => "epic",
        StoreId.Gog => "gog",
        _ => store.ToString().ToLowerInvariant(),
    };

    /// <summary>The official mark, or null when it hasn't been added to the package (the fallback is used).</summary>
    public static ImageSource? Mark(StoreId store)
    {
        if (Marks.TryGetValue(store, out var cached)) return cached;
        ImageSource? source = null;
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "Assets", "Stores");
            var name = FileName(store);
            if (File.Exists(Path.Combine(dir, name + ".svg")))
                source = new SvgImageSource(new Uri($"ms-appx:///Assets/Stores/{name}.svg"));
            else if (File.Exists(Path.Combine(dir, name + ".png")))
                source = new BitmapImage(new Uri($"ms-appx:///Assets/Stores/{name}.png")) { DecodePixelWidth = 128 };
        }
        catch (Exception) { }
        Marks[store] = source;
        return source;
    }

    /// <summary>
    /// Stand-in for a missing mark in the tile's logo badge (#21): a monogram, so stores stay distinguishable at a
    /// glance until the official files are added. Xbox uses the system's controller glyph instead (null here).
    /// </summary>
    public static string? Monogram(StoreId store) => store switch
    {
        StoreId.Steam => "S",
        StoreId.Epic => "E",
        StoreId.Gog => "G",
        _ => null,
    };

    /// <summary>
    /// The store's logo as an element, <paramref name="size"/> px square, named for screen readers. Falls back to the
    /// monogram (or the controller glyph) in a small rounded square when the logo file isn't packaged.
    /// </summary>
    public static FrameworkElement Logo(StoreId store, double size)
    {
        FrameworkElement element;
        if (Mark(store) is { } mark)
        {
            element = new Image { Source = mark, Width = size, Height = size, Stretch = Stretch.Uniform };
        }
        else
        {
            UIElement inner = Monogram(store) is { } letter
                ? new TextBlock
                {
                    Text = letter, FontFamily = TypeScale.DisplayFont, FontSize = Math.Round(size * 0.55),
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(TypeScale.Primary),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                }
                : new FontIcon
                {
                    Glyph = FallbackGlyph(store), FontSize = Math.Round(size * 0.6), Foreground = new SolidColorBrush(TypeScale.Primary),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                };
            element = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.22),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), Child = inner,
            };
        }
        element.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(element, store.Display());
        ToolTipService.SetToolTip(element, store.Display());
        return element;
    }

    /// <summary>Neutral fallback glyph (Segoe Fluent Icons: Game controller / Shop).</summary>
    public static string FallbackGlyph(StoreId store) => store == StoreId.Xbox ? "" : "";
}
