using Microsoft.UI;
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
    private StackPanel? _hintRow;

    public event Action<UiSound>? Sound;

    public TextSheetView() => _chrome = new DialogChrome(this, 14, () => OnAction(GameAction.B));

    public bool IsOpen => _chrome.IsOpen;

    public void Show(string title, IReadOnlyList<TermsSection> sections)
    {
        _chrome.Show();
        Render(title, sections);
        TypeScale.Sync(this, force: true);
    }

    private string? _copy;
    private TextBlock? _copyLabel;

    /// <summary>The activity log: a long text with a Copy button (A, or a click or tap); B closes.</summary>
    public void ShowLog(string title, string note, string text)
    {
        _chrome.Show();
        Render(title, []);
        _copy = text;
        var body = (StackPanel)_scroller!.Content;
        body.Children.Add(Words(note, 16, Overline));
        // In parts, so no single text block gets extremely tall.
        foreach (var part in text.Split('\n').Chunk(40))
        {
            var block = Words(string.Join('\n', part), 14, Text2);
            block.TextWrapping = TextWrapping.Wrap; // long paths and stack traces break anywhere
            body.Children.Add(block);
        }
        _copyLabel = Words("Copy", 16, Text);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(PadGlyph.Create("A"));
        row.Children.Add(_copyLabel);
        var button = new Border
        {
            Child = row, Padding = new Thickness(12, 6, 16, 6), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(C(0x2A313C)), VerticalAlignment = VerticalAlignment.Center,
        };
        button.Tapped += (_, e) => { e.Handled = true; CopyText(); };
        _hintRow!.Children.Insert(0, button);
        TypeScale.Sync(this, force: true);
    }

    private void CopyText()
    {
        if (_copy is null || _copyLabel is null) return;
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(_copy);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            try { Windows.ApplicationModel.DataTransfer.Clipboard.Flush(); } catch (Exception) { } // so it stays after Game Atlas closes
            _copyLabel.Text = "Copied";
            Sound?.Invoke(UiSound.Confirm);
        }
        catch (Exception ex)
        {
            CrashLog.Note("Activity log", $"Couldn't copy: {ex.GetType().Name}");
            _copyLabel.Text = "Couldn't copy. Try again";
            Sound?.Invoke(UiSound.Bump);
        }
    }

    public void Close() => _chrome.Hide();

    /// <summary>#358: the right stick scrolls by this many pixels (smoothly, every poll).</summary>
    public void ScrollBy(double pixels)
    {
        if (_scroller is not { } s) return;
        s.ChangeView(null, Math.Clamp(s.VerticalOffset + pixels, 0, s.ScrollableHeight), null, disableAnimation: true);
    }

    private TextBlock? _gameText, _gameFacts, _gameCredit;
    private StackPanel? _gameCreditRow;
    private FrameworkElement? _gameBody;
    private string? _gameFor;

    /// <summary>
    /// #358: About this game: the whole description (up to 8 lines at 30 px before it scrolls; the right stick or
    /// Up/Down scroll it), then genre · year · developer and the credit, 22 px. Opens at once; pass
    /// <paramref name="loading"/> while the description is still being looked up, then call <see cref="UpdateGame"/>.
    /// </summary>
    public void ShowGame(string gameId, string title, GameAtlas.Core.Details.GameDetails details, bool loading)
    {
        _gameFor = gameId;
        _copy = null;
        _chrome.Show();
        _gameText = Words("", 30, Text);
        _gameText.LineHeight = TypeScale.Scaled(40);
        _gameFacts = Words("", 22, Text2);
        _gameCredit = Words("", 22, Overline);
        var body = new StackPanel { Spacing = 18, Padding = new Thickness(0, 0, 18, 0) };
        body.Children.Add(_gameText);
        body.Children.Add(_gameFacts);
        _gameCreditRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _gameCreditRow.Children.Add(_gameCredit);
        body.Children.Add(_gameCreditRow);
        _gameBody = body;
        _scroller = new ScrollViewer
        {
            // 8 lines at 30 px, then the facts and credit; longer text scrolls.
            Content = body, MaxHeight = TypeScale.Scaled(40 * 8 + 110), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsTabStop = false,
        };
        var heading = Words(title, 30, Text);
        heading.FontFamily = TypeScale.TitleFont;
        heading.Margin = new Thickness(0, 0, 0, 16);
        var hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(0, 18, 0, 0) };
        hints.Children.Add(Hint("B", RedB, "Back"));
        hints.Children.Add(Words("Right stick scrolls", 16, Overline));
        var panel = new StackPanel { Width = 960 };
        panel.Children.Add(heading);
        panel.Children.Add(_scroller);
        panel.Children.Add(hints);
        _chrome.SetCard(new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(14), Padding = new Thickness(36, 30, 36, 26),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(C(0x2A313C)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel,
        });
        Fill(details, loading, fade: false);
        TypeScale.Sync(this, force: true);
    }

    /// <summary>#358: the looked-up description arrived: it fades in over 150 ms (at once with Reduce motion).</summary>
    public void UpdateGame(string gameId, GameAtlas.Core.Details.GameDetails details)
    {
        if (!IsOpen || _gameFor != gameId) return;
        Fill(details, loading: false, fade: true);
    }

    private void Fill(GameAtlas.Core.Details.GameDetails d, bool loading, bool fade)
    {
        if (_gameText is null || _gameFacts is null || _gameCredit is null || _gameCreditRow is null || _gameBody is null) return;
        _gameText.Text = d.Text ?? (loading ? "" : "No description yet");
        _gameText.Foreground = new SolidColorBrush(d.Text is null ? Overline : Text);
        _gameFacts.Text = d.Facts;
        _gameFacts.Visibility = d.Facts.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _gameCredit.Text = d.Credit ?? "";
        while (_gameCreditRow.Children.Count > 1) _gameCreditRow.Children.RemoveAt(1);
        if (d.CreditStore is { } store) _gameCreditRow.Children.Add(StoreIcons.Logo(store, TypeScale.Scaled(26))); // #468
        _gameCreditRow.Visibility = d.Credit is null ? Visibility.Collapsed : Visibility.Visible;
        if (!fade || !Motion.Allowed) { _gameBody.Opacity = 1; return; }
        _gameBody.Opacity = 0;
        var animation = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { To = 1, Duration = new Duration(Motion.Focus) };
        var story = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animation, _gameBody);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animation, "Opacity");
        story.Children.Add(animation);
        story.Begin();
    }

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
        if (action == GameAction.A && _copy is not null) { CopyText(); return; }
        if (action is GameAction.A or GameAction.B)
        {
            Sound?.Invoke(UiSound.Back);
            Close();
        }
    }

    private void Render(string title, IReadOnlyList<TermsSection> sections)
    {
        _gameFor = null;
        _copy = null;
        var body = new StackPanel { Spacing = 14, Padding = new Thickness(0, 0, 18, 0) };
        foreach (var section in sections)
        {
            if (!string.IsNullOrEmpty(section.Heading)) body.Children.Add(Words(section.Heading, 18, Text));
            body.Children.Add(Words(string.IsNullOrEmpty(section.Heading) ? "• " + section.Body : section.Body, 16, Text2));
        }
        _scroller = new ScrollViewer
        {
            Content = body, MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsTabStop = false,
        };
        var heading = Words(title, 26, Text);
        heading.FontFamily = TypeScale.TitleFont;
        heading.Margin = new Thickness(0, 0, 0, 14);
        var hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(0, 16, 0, 0) };
        _hintRow = hints;
        hints.Children.Add(Hint("B", RedB, "Close"));
        var scroll = Words("Up and down scroll", 14, Overline);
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
        row.Children.Add(PadGlyph.Create(glyph)); // #293, #362: the shared glyph
        row.Children.Add(Words(label, 16, Text2));
        return HintTouch.Wrap(glyph, label, row); // #472
    }

    private static TextBlock Words(string text, double size, Color color) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontFamily = TypeScale.UiFont,
        Foreground = new SolidColorBrush(color), TextWrapping = TextWrapping.WrapWholeWords, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
