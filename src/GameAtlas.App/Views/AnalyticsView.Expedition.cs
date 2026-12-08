using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// Expedition (#80): the yearly recap. Slides advance with A, with a progress bar along the top; Y shares the card,
/// B exits. Says "since you installed" with less than a year of history.
/// </summary>
public sealed partial class AnalyticsView
{
    private static readonly Color RecapFill = Color.FromArgb(255, 0x0E, 0x18, 0x12);
    private Expedition? _expedition;
    private int _slide;

    private UIElement BuildExpeditionEntry()
    {
        var ex = AnalyticsCalculator.Expedition(_input!);
        var sp = new StackPanel { Spacing = 18 };
        var t = Big(ex.Title, 56, Green);
        sp.Children.Add(t);
        sp.Children.Add(Plain(ex.Hours > 0
            ? $"Your {(ex.SinceInstalled ? "time" : "year")} on the map is ready: {Math.Round(ex.Hours):0} hours, {ex.GamesBeaten} {(ex.GamesBeaten == 1 ? "game" : "games")} beaten, {ex.Slides.Count} cards."
            : "Your recap fills in as you play from Game Atlas: play time, your longest session, night-owl hours, your rarest achievement and the games you beat.", 22));
        if (ex.SinceInstalled) sp.Children.Add(Muted("Less than a year of history so far, so it covers the time since you installed Game Atlas."));
        sp.Children.Add(HintChip("A", "Open recap"));
        var card = Card(sp, focused: true, GreenFill, Green);
        card.Inner.Padding = new Thickness(48, 44, 48, 44);
        // #153: on the page grid, three columns wide.
        var page = PageGrid(0);
        Place(page, card, 0, span: 3).VerticalAlignment = VerticalAlignment.Top;
        return page;
    }

    private void OpenRecap()
    {
        if (_input is null) return;
        App.Services.Sounds.Play(UiSound.Open);
        _expedition = AnalyticsCalculator.Expedition(_input);
        _slide = 0;
        _recap.Visibility = Visibility.Visible;
        RenderRecap();
        ShowHints();
    }

    private void CloseRecap()
    {
        _recap.Visibility = Visibility.Collapsed;
        ShowHints();
    }

    private void RenderRecap()
    {
        if (_expedition is not { } ex || ex.Slides.Count == 0) return;
        _slide = Math.Clamp(_slide, 0, ex.Slides.Count - 1);
        var slide = ex.Slides[_slide];
        _recap.Children.Clear();
        _recap.Background = new SolidColorBrush(RecapFill);

        var root = new Grid { Margin = new Thickness(96, 48, 96, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var bar = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < ex.Slides.Count; i++)
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            var seg = new Rectangle { Height = 6, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(i <= _slide ? Green : Color.FromArgb(255, 0x2A, 0x3A, 0x30)) };
            Grid.SetColumn(seg, i);
            bar.Children.Add(seg);
        }
        root.Children.Add(bar);
        var kicker = TypeScale.Text(ex.Title, TypeScale.OverlineToken);
        kicker.FontSize = TypeScale.Scaled(24);
        kicker.Foreground = new SolidColorBrush(Green);
        kicker.Margin = new Thickness(0, 40, 0, 0);
        Grid.SetRow(kicker, 1);
        root.Children.Add(kicker);

        var body = new Grid { ColumnSpacing = 96, VerticalAlignment = VerticalAlignment.Center };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (slide.Game is { } game)
        {
            var cover = Cover(game, 440, 660, 10);
            cover.BorderBrush = new SolidColorBrush(Green);
            cover.BorderThickness = new Thickness(3);
            var holder = new Grid();
            holder.Children.Add(cover);
            var name = Big(game.Title, 40, TypeScale.Primary);
            name.TextWrapping = TextWrapping.WrapWholeWords;
            name.Margin = new Thickness(36, 0, 36, 32);
            name.VerticalAlignment = VerticalAlignment.Bottom;
            name.MaxWidth = 380;
            holder.Children.Add(new Rectangle
            {
                Width = 440, Height = 300, VerticalAlignment = VerticalAlignment.Bottom, RadiusX = 10, RadiusY = 10,
                Fill = Fade(),
            });
            holder.Children.Add(name);
            body.Children.Add(holder);
        }
        var text = new StackPanel { Spacing = 24, VerticalAlignment = VerticalAlignment.Center };
        var k = Plain(slide.Kicker, 30);
        k.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        if (slide.Kicker != ex.Title) text.Children.Add(k);
        var big = Big(slide.Big, 112, TypeScale.Primary);
        big.TextWrapping = TextWrapping.WrapWholeWords;
        text.Children.Add(big);
        var line = Plain(slide.Line, 30);
        line.MaxWidth = 860;
        line.HorizontalAlignment = HorizontalAlignment.Left;
        text.Children.Add(line);
        if (slide.Stats.Count > 0)
        {
            var stats = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 56, Margin = new Thickness(0, 30, 0, 0) };
            foreach (var (value, label) in slide.Stats)
            {
                var s = new StackPanel { Spacing = 6 };
                s.Children.Add(Big(value, 52, Amber));
                s.Children.Add(Plain(label, 20));
                stats.Children.Add(s);
            }
            text.Children.Add(stats);
        }
        Grid.SetColumn(text, slide.Game is null ? 0 : 1);
        if (slide.Game is null) Grid.SetColumnSpan(text, 2);
        body.Children.Add(text);
        Grid.SetRow(body, 2);
        root.Children.Add(body);

        var hints = new HintsBar();
        hints.SetHints(("A", _slide + 1 < ex.Slides.Count ? "Next" : "Finish"), ("Y", "Share this card"), ("B", "Exit"));
        hints.Margin = new Thickness(-96, 0, -96, 0);
        Grid.SetRow(hints, 3);
        root.Children.Add(hints);
        _recap.Children.Add(root);
    }

    private static LinearGradientBrush Fade()
    {
        var b = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0, 1) };
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0, 0, 0, 0), Offset = 0 });
        b.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xCC, 0, 0, 0), Offset = 1 });
        return b;
    }

    private void RecapAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.A or GameAction.Right:
                if (_expedition is null || _slide + 1 >= _expedition.Slides.Count) { sounds.Play(UiSound.Back); CloseRecap(); return; }
                sounds.Play(UiSound.Page);
                _slide++;
                RenderRecap();
                break;
            case GameAction.Left:
                if (_slide == 0) { sounds.Play(UiSound.Bump); return; }
                sounds.Play(UiSound.Page);
                _slide--;
                RenderRecap();
                break;
            case GameAction.Y when _expedition is { } ex:
                _share.Show(ShareCard.ForSlide(ex, ex.Slides[_slide]));
                break;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                CloseRecap();
                break;
        }
    }
}
