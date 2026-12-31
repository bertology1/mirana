using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.ForYou;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Views;

/// <summary>For You › Deals (#451): the sale that's on or comes next, what's on sale from the wishlist, and what's coming up.</summary>
public sealed partial class ForYouView
{
    /// <summary>Art of our own, by season or colour, for when Steam's isn't there: sky from dark to light, two layers of land, what falls, and a sun.</summary>
    private sealed record Look((int Rgb, double At)[] Sky, int Far, int Near, int Bits, int? Sun = null);

    private static readonly Dictionary<string, Look> Looks = new()
    {
        ["winter"] = new([(0x0D2A52, 0), (0x1E5F8F, 0.55), (0x9FD0E0, 1)], 0xE8F4F8, 0xA9CFE0, 0xFFFFFF),
        ["spring"] = new([(0x12392F, 0), (0x2C7A5C, 0.55), (0xCFE6A6, 1)], 0x9CC983, 0x5F9E62, 0xFFC9DD),
        ["summer"] = new([(0x3C1A40, 0), (0xB04A3C, 0.55), (0xFFBF66, 1)], 0x8A3050, 0x4B1C3F, 0xFFE3A8, 0xFFF0C0),
        ["autumn"] = new([(0x2B1420, 0), (0x84381F, 0.55), (0xE59C48, 1)], 0xB8552A, 0x6E2A1C, 0xFFC46B),
        ["violet"] = new([(0x2A2154, 0), (0x6D58B8, 1)], 0xA899DC, 0x5B48A0, 0xE6E0FF),
        ["amber"] = new([(0x4F2A17, 0), (0xB06A35, 1)], 0xDCAE78, 0x8A5228, 0xFFE2B8),
        ["teal"] = new([(0x0F3B42, 0), (0x2F8F8A, 1)], 0x8FD0C4, 0x226B6B, 0xD6FFF5),
        ["rose"] = new([(0x4C1630, 0), (0xB04A6A, 1)], 0xE2A0B2, 0x8A2F4E, 0xFFE0EA),
        [""] = new([(0x17123C, 0), (0x4A3A9C, 0.55), (0xA997F0, 1)], 0x6D59C9, 0x33277A, 0xE6E0FF),
    };
    private static readonly (double X, double Y, double R)[] Bits = [(300, 70, 6), (118, 200, 9), (1010, 70, 5), (860, 60, 8), (560, 44, 5), (200, 110, 4), (720, 90, 5), (980, 190, 4)];

    private static Grid Scene(string look, double w, double h)
    {
        var c = Looks.GetValueOrDefault(look) ?? Looks[""];
        // 115°, as CSS counts it: from the top left to the bottom right, a little flatter than the diagonal.
        var angle = 115 * Math.PI / 180;
        var (dx, dy) = (Math.Sin(angle), -Math.Cos(angle));
        var half = (Math.Abs(w * dx) + Math.Abs(h * dy)) / 2;
        var sky = new LinearGradientBrush { StartPoint = new(0.5 - dx * half / w, 0.5 - dy * half / h), EndPoint = new(0.5 + dx * half / w, 0.5 + dy * half / h) };
        foreach (var (rgb, at) in c.Sky) sky.GradientStops.Add(new GradientStop { Color = C(rgb), Offset = at });

        const double wide = 1080, high = 504;
        var land = new Canvas { Width = wide, Height = high };
        if (c.Sun is { } sun) land.Children.Add(Dot(930, 280, 96, C(sun)));
        land.Children.Add(Line("M0 504 V230 L150 340 L290 280 L560 504Z M640 504 L930 250 L1080 380 V504Z", C(c.Far), fill: true));
        land.Children.Add(Line("M0 504 V400 L150 340 L330 504Z M800 504 L930 400 L1080 450 V504Z", C(c.Near), fill: true));
        foreach (var (x, y, r) in Bits) land.Children.Add(Dot(x, y, r, Color.FromArgb(217, (byte)(c.Bits >> 16), (byte)(c.Bits >> 8), (byte)c.Bits)));
        var box = new Grid { Width = K(w), Height = K(h), Background = sky };
        box.Children.Add(new Viewbox { Child = land, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom });
        return box;

        static Ellipse Dot(double x, double y, double r, Color ink)
        {
            var dot = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = new SolidColorBrush(ink) };
            Canvas.SetLeft(dot, x - r);
            Canvas.SetTop(dot, y - r);
            return dot;
        }
    }

    private void DrawDeals(ShopShown store)
    {
        var now = DateTimeOffset.Now;
        var soon = store.Calendar.ComingUp(now);
        var wide = Wide - Left - Right - 480 - 56;
        _lines.Add([Banner(store, now, wide)]);

        At(Words("On sale from your wishlist", 36, TypeScale.Primary, title: true), Left, 664);
        if (store.Sales.Count == 0)
        {
            var (title, text) = Shop.WishlistSays();
            var says = new StackPanel { Spacing = K(12), Children = { Words(title, 32, TypeScale.Primary), Words(text, 28, Second) } };
            foreach (var t in says.Children.OfType<TextBlock>()) t.TextWrapping = TextWrapping.WrapWholeWords;
            At(says, Left, 740, wide);
        }
        else
        {
            var offers = store.Sales.Select(Offer).ToList();
            _lines.Add(offers);
            Row(offers.Select(o => o.View), Left, 728, wide, 392, 24);
        }

        if (soon.Count == 0) return;
        var x = Wide - Right - 480;
        At(Words("Coming up", 36, TypeScale.Primary, title: true), x, 132);
        var y = 196.0;
        for (var i = 0; i < soon.Count; i++)
        {
            var large = i == 0 && soon[i].Look is ("winter" or "spring" or "summer" or "autumn"); // a season's sale
            Event(soon[i], store.Art.GetValueOrDefault(soon[i].Key)?.Plain ?? "", now, x, y, large ? 240 : 120, large ? 72 : 60, large ? 56 : 32);
            y += (large ? 312 : 180) + 24;
        }
    }

    private Spot Banner(ShopShown store, DateTimeOffset now, double wide)
    {
        const double high = 504, art = 1080;
        var words = store.Calendar.Words(now);
        var picture = words.Sale is { } sale && sale.IsOn(now) ? store.Art.GetValueOrDefault(sale.Key) : null;
        var scene = Scene(words.Sale?.Look ?? "", wide, high);
        var name = Words(words.Name, 116, Colors.White, title: true);
        (name.FontSize, name.HorizontalAlignment, name.VerticalAlignment) = (K(116), HorizontalAlignment.Center, VerticalAlignment.Top);
        name.Margin = new Thickness(K(24), K(116), K(24), 0);
        if (picture is not null)
        {
            // Steam's own art has the name in it. On a wide screen the same without words is behind it, and its sides fade into that.
            var behind = new Border { Width = K(wide), Height = K(high) };
            var titled = new Border { Width = K(art), Height = K(art * 9 / 16), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -K(33), 0, 0) };
            scene.Children.Add(behind);
            var middle = new Grid { Width = K(art), Height = K(high), HorizontalAlignment = HorizontalAlignment.Center, Children = { titled } };
            middle.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, K(art), K(high)) };
            scene.Children.Add(middle);
            void NoName() => name.Visibility = Visibility.Collapsed;
            if (wide > art + 1 && picture.Plain.Length > 0) _ = Picture(behind, picture.Plain, K(wide));
            if (picture.Wide.Length > 0)
            {
                _ = wide > art + 1 ? Faded(titled, picture.Wide, NoName) : Picture(titled, picture.Wide, K(art), NoName);
            }
            else _ = Picture(behind, picture.Plain, K(wide));
        }
        scene.Children.Add(name);
        var shade = Shade(0, 1, 0.97); // the art can have words of its own down there, and none may show
        (shade.Height, shade.VerticalAlignment) = (K(170), VerticalAlignment.Bottom);
        scene.Children.Add(shade);

        var wishes = store.Sales.Count;
        var when = string.Join(" · ", new[] { words.When, wishes > 0 ? $"{wishes} wishlist {(wishes == 1 ? "game" : "games")} on sale" : "" }.Where(t => t.Length > 0));
        var browse = new Border
        {
            Background = new SolidColorBrush(Colors.White), CornerRadius = new CornerRadius(K(12)), Padding = new Thickness(K(32), K(14), K(32), K(16)),
            Child = Words(words.Button, 28, Dark),
        };
        var foot = Beside(Words(when, 32, Colors.White), browse);
        (foot.VerticalAlignment, foot.Margin) = (VerticalAlignment.Bottom, new Thickness(K(32), 0, K(28), K(28)));
        scene.Children.Add(foot);

        var (view, paint) = Ringed(new Border { CornerRadius = new CornerRadius(K(14)), Child = scene }, 14, ring: 4);
        At(view, Left, 136, wide, high);
        return Reach(new Spot("banner", "it", $"{words.Name}, {when}", view, paint)
        {
            Does = words.Button,
            Open = () => { App.Services.Sounds.Play(UiSound.Open); StoreRequested?.Invoke($"steam://openurl/{words.Url}", words.Url); },
        });
    }

    /// <summary>The sale's art with its left and right edges fading out, so it runs into the picture behind it.</summary>
    private static async Task Faded(Border box, string path, Action loaded)
    {
        try
        {
            if (await Shop.Pictures.GetAsync(path) is not { } file) return;
            using var stream = File.OpenRead(file).AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var (w, h) = ((int)decoder.PixelWidth, (int)decoder.PixelHeight);
            if (w <= 0 || h <= 0 || (long)w * h > 8_000_000) return;
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            var pixels = data.DetachPixelData();
            var edge = Math.Max(1, w / 10);
            for (var x = 0; x < edge; x++)
            {
                var t = (x + 0.5) / edge;
                var on = t * t * (3 - 2 * t);
                for (var y = 0; y < h; y++)
                    foreach (var at in (ReadOnlySpan<int>)[(y * w + x) * 4, (y * w + w - 1 - x) * 4])
                        for (var c = 0; c < 4; c++) pixels[at + c] = (byte)(pixels[at + c] * on);
            }
            var picture = new WriteableBitmap(w, h);
            using (var to = picture.PixelBuffer.AsStream()) to.Write(pixels, 0, Math.Min(pixels.Length, w * h * 4));
            picture.Invalidate();
            box.Child = new Image { Source = picture, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            loaded();
        }
        catch (Exception ex) { CrashLog.Write("Sale art", ex); }
    }

    /// <summary>A game of the wishlist: its poster with the discount on it, and both prices below.</summary>
    private Spot Offer(WishSale s)
    {
        var name = Words(s.Name, 32, TypeScale.Primary, title: true);
        (name.TextWrapping, name.VerticalAlignment, name.Margin) = (TextWrapping.WrapWholeWords, VerticalAlignment.Bottom, new Thickness(K(16)));
        var picture = new Border();
        var off = new Border
        {
            Background = new SolidColorBrush(Good), CornerRadius = new CornerRadius(K(8)), Padding = new Thickness(K(12), K(4), K(12), K(6)), Margin = new Thickness(K(12)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = Words($"-{s.Price.Off}%", 28, Dark),
        };
        var poster = new Border { CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(C(0x222836)), Child = new Grid { Children = { name, picture, off } } };
        _ = Picture(picture, s.Art, K(224));
        var (tile, paint) = Ringed(poster, 14, grow: 1.04f);
        (tile.Width, tile.Height) = (K(224), K(336));
        var price = new StackPanel { Orientation = Orientation.Horizontal, Spacing = K(12), Children = { Words(SteamShop.Short(s.Price.Price), 30, TypeScale.Primary) } };
        if (s.Price.Was.Length > 0)
        {
            var was = Words(SteamShop.Short(s.Price.Was), 28, C(0xC4CAD6));
            was.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
            price.Children.Add(was);
        }
        var view = new StackPanel { Width = K(224), Spacing = K(12), Children = { tile, price } };
        return Reach(new Spot("sales", $"{s.AppId}", $"{s.Name}, {s.Price.Off}% off, {s.Price.Price}", view, on => { paint(on); Canvas.SetZIndex(view, on ? 1 : 0); })
        {
            Does = "Store page", Open = () => OpenStore(s.AppId),
        });
    }

    /// <summary>One that's coming: only to look at, so it never takes the focus.</summary>
    private void Event(BigSale sale, string plain, DateTimeOffset now, double x, double y, double art, double foot, double size)
    {
        var scene = Scene(sale.Look, 480, art);
        if (plain.Length > 0)
        {
            var picture = new Border { Width = K(480), Height = K(art) };
            scene.Children.Add(picture);
            _ = Picture(picture, plain, K(480));
        }
        scene.Children.Add(Shade(0.05, 0.45));
        var name = Words(sale.Name, size, Colors.White, title: true);
        (name.HorizontalAlignment, name.Margin) = (HorizontalAlignment.Center, new Thickness(K(16), 0, K(16), 0));
        scene.Children.Add(name);
        var (wait, dates) = SaleCalendar.Card(sale, now);
        var line = Beside(Words(wait, 28, TypeScale.Primary), Words(dates, 28, Second));
        (line.Height, line.Padding) = (K(foot), new Thickness(K(20), 0, K(20), 0));
        var card = new Border
        {
            CornerRadius = new CornerRadius(K(14)), Background = new SolidColorBrush(Color.FromArgb(235, 16, 20, 28)), Child = new StackPanel { Children = { scene, line } },
        };
        AutomationProperties.SetName(card, $"{sale.Name}, {wait}, {dates}");
        At(card, x, y, 480, art + foot);
    }
}
