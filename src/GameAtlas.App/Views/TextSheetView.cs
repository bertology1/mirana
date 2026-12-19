using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Terms;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #325: a long text (what's new, trademarks, privacy, Beta Terms, font licences) in a scrolling sheet on the dim layer
/// and shadow every dialog uses (#290). Up/Down scroll, LB/RB scroll a page, B (or A) closes it. Built in code.
/// </summary>
public sealed partial class TextSheetView : UserControl
{
    private static readonly Color Card = C(0x141820), Text = C(0xF4F7FA), Text2 = C(0xC9D2DC), Overline = C(0x9AA6B5),
        RedB = C(0xE5484D), Dark = C(0x0B0F14);

    private readonly DialogChrome _chrome;
    private ScrollViewer? _scroller;

    public event Action<UiSound>? Sound;

    public TextSheetView() => _chrome = new DialogChrome(this, 14, () => OnAction(GameAction.B));

    public bool IsOpen => _chrome.IsOpen;

    public void Show(string title, IReadOnlyList<TermsSection> sections)
    {
        _chrome.Show();
        Render(title, sections);
        TypeScale.Sync(this, force: true);
    }

    public void Close() => _chrome.Hide();

    public void OnAction(GameAction action)
    {
        if (_scroller is not { } s) { if (action is GameAction.A or GameAction.B) Close(); return; }
        var step = action switch
        {
            GameAction.Up => -80.0,
            GameAction.Down => 80.0,
            GameAction.LB => -s.ViewportHeight * 0.9,
            GameAction.RB => s.ViewportHeight * 0.9,
            _ => 0,
        };
        if (step != 0)
        {
            var target = Math.Clamp(s.VerticalOffset + step, 0, s.ScrollableHeight);
            if (Math.Abs(target - s.VerticalOffset) < 1) { Sound?.Invoke(UiSound.Bump); return; }
            s.ChangeView(null, target, null, disableAnimation: !Motion.Allowed);
            return;
        }
        if (action is GameAction.A or GameAction.B)
        {
            Sound?.Invoke(UiSound.Back);
            Close();
        }
    }

    private void Render(string title, IReadOnlyList<TermsSection> sections)
    {
        var body = new StackPanel { Spacing = 14, Padding = new Thickness(0, 0, 18, 0) };
        foreach (var section in sections)
        {
            if (!string.IsNullOrEmpty(section.Heading)) body.Children.Add(Words(section.Heading, 18, Text, FontWeights.SemiBold));
            body.Children.Add(Words(string.IsNullOrEmpty(section.Heading) ? "• " + section.Body : section.Body, 16, Text2, FontWeights.Normal));
        }
        _scroller = new ScrollViewer
        {
            Content = body, MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsTabStop = false,
        };
        var heading = Words(title, 26, Text, FontWeights.SemiBold);
        heading.FontFamily = TypeScale.TitleFont;
        heading.Margin = new Thickness(0, 0, 0, 14);
        var hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(0, 16, 0, 0) };
        hints.Children.Add(Hint("B", RedB, "Close"));
        var scroll = Words("Up and down scroll", 14, Overline, FontWeights.Normal);
        hints.Children.Add(scroll);
        var panel = new StackPanel { Width = 680 };
        panel.Children.Add(heading);
        panel.Children.Add(_scroller);
        panel.Children.Add(hints);
        _chrome.SetCard(new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(14), Padding = new Thickness(28, 24, 28, 22),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(C(0x2A313C)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel,
        });
    }

    private static FrameworkElement Hint(string glyph, Color colour, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (ControllerGlyphs.Keyboard) row.Children.Add(HintsBar.ButtonGlyph(glyph)); // #293
        else row.Children.Add(new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(colour),
            Child = new TextBlock
            {
                Text = ControllerGlyphs.Label(glyph), FontSize = TypeScale.Scaled(14), FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Dark), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        });
        row.Children.Add(Words(label, 16, Text2, FontWeights.Medium));
        return row;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont,
        Foreground = new SolidColorBrush(color), TextWrapping = TextWrapping.WrapWholeWords, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
