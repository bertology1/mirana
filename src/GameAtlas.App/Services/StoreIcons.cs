using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Services;

/// <summary>
/// The store icon shown on game tiles (#15). Each store's official mark is used when its file is in
/// Assets/Stores (see the README there for sources and guidelines); otherwise a neutral glyph plus the
/// store's name. The name is always the accessible name, so screen readers announce it either way.
/// </summary>
public static class StoreIcons
{
    private static readonly Dictionary<StoreId, ImageSource?> Marks = [];

    /// <summary>The asset file name for a store's monochrome mark.</summary>
    public static string FileName(StoreId store) => store switch
    {
        StoreId.Steam => "steam.svg",
        StoreId.Xbox => "xbox.svg",
        StoreId.Epic => "epic.svg",
        StoreId.Gog => "gog.svg",
        _ => store.ToString().ToLowerInvariant() + ".svg",
    };

    /// <summary>The official mark, or null when it hasn't been added to the package (the fallback is used).</summary>
    public static ImageSource? Mark(StoreId store)
    {
        if (Marks.TryGetValue(store, out var cached)) return cached;
        ImageSource? source = null;
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Assets", "Stores", FileName(store));
            if (File.Exists(file)) source = new SvgImageSource(new Uri($"ms-appx:///Assets/Stores/{FileName(store)}"));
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

    /// <summary>Neutral fallback glyph (Segoe Fluent Icons: Game controller / Shop).</summary>
    public static string FallbackGlyph(StoreId store) => store == StoreId.Xbox ? "" : "";
}
