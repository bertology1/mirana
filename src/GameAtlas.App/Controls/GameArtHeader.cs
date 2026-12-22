using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// The game's artwork at the top of every game drawer (#118): the X Game options drawer, Launch options and Now
/// playing. 280 px of wide art: the hero, else Steam's header capsule (which carries the logo), else the poster
/// blurred, else the title on the store's colour. The logo sits on the art when there is one, else the title in the
/// display face (800, 58 px, upper case, soft shadow). "GAME OPTIONS" (with a back arrow on submenus) at the top
/// left; the store logo and hours played at the bottom left. The scrim fades into the drawer, so there's no edge.
/// The art comes from the image already decoded for the backdrop or tile when there is one, and cross-fades in
/// over 150 ms; showing the same game again (a submenu, going back) doesn't reload it.
/// </summary>
public sealed partial class GameArtHeader : Grid
{
    public const double ArtHeight = 280;
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(150);

    private readonly Rectangle _colour = new();
    private readonly Image _blur = new() { Stretch = Stretch.UniformToFill, Opacity = 0 };
    private readonly Image _art = new() { Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
    private readonly Image _logo = new() { Stretch = Stretch.Uniform, MaxHeight = 110, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0 };
    private readonly Grid _logoBox = new();
    private readonly Grid _titleShadowHost = new(); // the title and, behind it, its shadow
    private readonly Grid _titleShadow = new();
    private readonly TextBlock _title = new()
    {
        FontSize = 58, FontWeight = new Windows.UI.Text.FontWeight { Weight = 800 }, LineHeight = 58, CharacterSpacing = 20,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        TextWrapping = TextWrapping.WrapWholeWords, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis,
        Foreground = new SolidColorBrush(Color.FromArgb(255, 0xF4, 0xF7, 0xFA)),
    };
    private readonly TextBlock _overline = new()
    {
        FontSize = 14, FontWeight = FontWeights.Bold, CharacterSpacing = 120, VerticalAlignment = VerticalAlignment.Center,
        Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
    };
    private readonly FontIcon _back = new() { Glyph = "", FontSize = 14, Visibility = Visibility.Collapsed, Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)) };
    private readonly ContentControl _store = new() { IsTabStop = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _meta = new()
    {
        FontSize = 18, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center,
        Foreground = new SolidColorBrush(Color.FromArgb(255, 0xC9, 0xD2, 0xDC)),
    };
    private string? _shownKey;

    /// <param name="background">The drawer's own colour: the scrim fades into it.</param>
    public GameArtHeader(Color background)
    {
        Height = ArtHeight;
        IsHitTestVisible = false;
        // Wide art at the top; it's clipped to the header.
        Clip = new RectangleGeometry();
        SizeChanged += (_, e) => ((RectangleGeometry)Clip).Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height);

        foreach (var image in new UIElement[] { _blur, _art, _logo })
            image.OpacityTransition = new ScalarTransition { Duration = Fade };
        Children.Add(_colour);
        Children.Add(_blur);
        Children.Add(_art);

        // linear-gradient(180deg, rgba(bg,0) 30%, rgba(bg,.75) 75%, bg 100%)
        var scrim = new LinearGradientBrush { StartPoint = new(0.5, 0), EndPoint = new(0.5, 1) };
        foreach (var (alpha, at) in new[] { (0.0, 0.0), (0.0, 0.30), (0.75, 0.75), (1.0, 1.0) })
            scrim.GradientStops.Add(new GradientStop { Color = Color.FromArgb((byte)Math.Round(alpha * 255), background.R, background.G, background.B), Offset = at });
        Children.Add(new Rectangle { Fill = scrim });

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(28, 24, 28, 0), VerticalAlignment = VerticalAlignment.Top };
        top.Children.Add(_back);
        top.Children.Add(_overline);
        Children.Add(top);

        var bottom = new StackPanel { Margin = new Thickness(28, 0, 28, 20), VerticalAlignment = VerticalAlignment.Bottom, Spacing = 12 };
        _titleShadowHost.Children.Add(_titleShadow);
        _titleShadowHost.Children.Add(_title);
        _logoBox.Children.Add(_titleShadowHost);
        _logoBox.Children.Add(_logo);
        bottom.Children.Add(_logoBox);
        var meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        meta.Children.Add(_store);
        meta.Children.Add(_meta);
        bottom.Children.Add(meta);
        Children.Add(bottom);

        ApplyFonts();
        TypeScale.Changed += ApplyFonts;
        Loaded += (_, _) => AttachTitleShadow();
    }

    /// <summary>A lower header for a short screen: the logo or title shrinks to the room under the overline.</summary>
    public void SetHeight(double height)
    {
        Height = height;
        var room = Math.Max(40, height - 50 - 56); // above: the overline; below: the store and hours
        _logo.MaxHeight = Math.Min(110, room);
        _title.FontSize = _title.LineHeight = Math.Min(58, Math.Floor(room / 2));
    }

    private void ApplyFonts()
    {
        _title.FontFamily = TypeScale.DisplayFont;
        _overline.FontFamily = _meta.FontFamily = TypeScale.UiFont;
    }

    /// <summary>The overline ("GAME OPTIONS"), with a back arrow beside it on submenus.</summary>
    public void SetOverline(string text, bool submenu)
    {
        _overline.Text = text.ToUpperInvariant();
        _back.Visibility = submenu ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Hours played and the like, after the store logo.</summary>
    public void SetMeta(string? text) => _meta.Text = text ?? "";

    public static string? Played(Game game) =>
        game.PlaytimeMinutes is int m and > 0 ? m >= 60 ? $"{m / 60:N0} h played" : $"{m} min played" : null;

    /// <summary>Shows the game's art; the same game again keeps what's showing (no reload, no flash).</summary>
    public void Show(Game game)
    {
        _title.Text = game.Title.ToUpperInvariant();
        _store.Content = StoreIcons.Logo(game.Store, 24);
        var key = game.Id + "|" + game.Art.Hero + "|" + game.Art.Logo + "|" + game.Art.Cover;
        if (key == _shownKey) return;
        _shownKey = key;
        _colour.Fill = StoreColour(game.Store);
        _art.Opacity = _blur.Opacity = _logo.Opacity = 0;
        _titleShadowHost.Visibility = Visibility.Visible;
        _ = LoadAsync(game, key);
    }

    private async Task LoadAsync(Game game, string key)
    {
        var width = (int)Math.Round(Math.Max(ActualWidth, 640) * (XamlRoot?.RasterizationScale ?? 1));
        try
        {
            // 1. The hero: the backdrop's decode is usually in memory already.
            var art = ImageLoader.Cached(game.Art.Hero, width / 2) ?? await ImageLoader.LoadAsync(game.Art.Hero, width);
            if (key != _shownKey) return;
            var capsule = false;
            // 2. Steam's header capsule (it carries the logo).
            if (art is null && game.Store == StoreId.Steam && game.Shortcut is null) // #343: shortcuts have no store page
            {
                art = await ImageLoader.LoadAsync($"https://shared.steamstatic.com/store_item_assets/steam/apps/{game.StoreGameId}/header.jpg", width);
                if (key != _shownKey) return;
                capsule = art is not null;
            }
            if (art is not null)
            {
                _art.Source = art;
                _art.Opacity = 1;
                if (capsule) { _titleShadowHost.Visibility = Visibility.Collapsed; return; }
            }
            else
            {
                // 3. The poster, blurred (a tiny decode stretched). 4. Otherwise the store colour stays.
                var blur = await ImageLoader.LoadAsync(game.Art.Cover, 32);
                if (key != _shownKey) return;
                if (blur is not null) { _blur.Source = blur; _blur.Opacity = 0.7; }
            }

            var logo = ImageLoader.Cached(game.Art.Logo, 300) ?? await ImageLoader.LoadAsync(game.Art.Logo, 720);
            if (key != _shownKey || logo is null) return;
            _logo.Source = logo;
            _logo.Opacity = 1;
            _titleShadowHost.Visibility = Visibility.Collapsed;
            logo.ImageFailed += (_, _) =>
            {
                if (key != _shownKey) return;
                _logo.Opacity = 0;
                _titleShadowHost.Visibility = Visibility.Visible;
            };
        }
        catch (Exception ex) { CrashLog.Write("Game art header", ex); }
    }

    /// <summary>text-shadow: 0 2px 16px rgba(0,0,0,.5) under the title, from its own alpha.</summary>
    private void AttachTitleShadow()
    {
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(_titleShadow).Compositor;
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = 16;
            shadow.Offset = new Vector3(0, 2, 0);
            shadow.Color = Color.FromArgb(0x80, 0, 0, 0);
            shadow.Mask = _title.GetAlphaMask();
            var sprite = compositor.CreateSpriteVisual();
            sprite.Shadow = shadow;
            sprite.Size = new Vector2((float)_title.ActualWidth, (float)_title.ActualHeight);
            _title.SizeChanged += (_, e) => sprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height);
            ElementCompositionPreview.SetElementChildVisual(_titleShadow, sprite);
        }
        catch (Exception ex) { CrashLog.Write("Title shadow", ex); } // cosmetic only
    }

    private static Brush StoreColour(StoreId store)
    {
        var c = store switch
        {
            StoreId.Steam => Color.FromArgb(255, 0x1B, 0x3B, 0x5C),
            StoreId.Xbox => Color.FromArgb(255, 0x10, 0x4A, 0x1E),
            StoreId.Gog => Color.FromArgb(255, 0x3E, 0x1E, 0x5C),
            _ => Color.FromArgb(255, 0x2E, 0x2E, 0x36),
        };
        return new LinearGradientBrush
        {
            StartPoint = new(0, 0), EndPoint = new(1, 1),
            GradientStops =
            {
                new GradientStop { Color = c, Offset = 0 },
                new GradientStop { Color = Color.FromArgb(255, 0x14, 0x17, 0x1E), Offset = 1 },
            },
        };
    }
}
