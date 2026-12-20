using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.HomeInfo;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #334: Home's info ticker. When no activity is running, the bar's left side shows one card at a time: problems
/// (amber) first, then the cycle (storage, updates, play time, battery, releases). It moves on every 10 s while the
/// player is using Game Atlas, with a 250 ms cross-fade, and stops after 60 s without input. With Reduce motion it
/// only changes when focus moves (<see cref="Nudge"/>). Nothing runs while the window is in the background.
/// </summary>
public sealed partial class HintsBar
{
    private static IReadOnlyList<TickerCard> _tickerCards = [];
    private static int _tickerIndex;
    private static DateTime _lastInput = DateTime.UtcNow;
    private static bool _tickerAwake = true;
    private static event Action? TickerChanged;

    /// <summary>The card the ticker opens, when tapped or clicked (set by the main window).</summary>
    public static event Action<TickerCard>? TickerOpened;

    /// <summary>A section's bar that shows the ticker (Home's).</summary>
    public bool ShowsTicker { get; set; }

    /// <summary>Replaces the cards: problems first, then the cycle. The card showing stays when it's still there.</summary>
    public static void SetTicker(IReadOnlyList<TickerCard> problems, IReadOnlyList<TickerCard> cycle)
    {
        IReadOnlyList<TickerCard> next = [.. problems, .. cycle];
        if (next.SequenceEqual(_tickerCards)) return;
        var key = _tickerIndex < _tickerCards.Count ? _tickerCards[_tickerIndex].Key : null;
        _tickerCards = next;
        var keep = next.Select((c, i) => (c, i)).FirstOrDefault(x => x.c.Key == key);
        _tickerIndex = key is not null && keep.c is not null ? keep.i : 0;
        // A new problem takes the space at once.
        if (problems.Count > 0 && (key is null || !key.StartsWith("low:", StringComparison.Ordinal))) _tickerIndex = 0;
        TickerChanged?.Invoke();
    }

    /// <summary>Any controller, keyboard or mouse input: the ticker keeps moving for another 60 s.</summary>
    public static void TickerInput() => _lastInput = DateTime.UtcNow;

    /// <summary>The window is in front (true) or a game or the desktop is (false): nothing moves in the background.</summary>
    public static void TickerAwake(bool awake) { _tickerAwake = awake; TickerChanged?.Invoke(); }

    /// <summary>With Reduce motion the ticker moves on only when focus moves on Home.</summary>
    public static void Nudge()
    {
        if (!Motion.Reduced || _tickerCards.Count < 2 || _tickerCards.Any(c => c.Problem)) return;
        _tickerIndex = InfoTicker.Next(_tickerIndex, _tickerCards.Count);
        TickerChanged?.Invoke();
    }

    private DispatcherTimer? _tickerTimer;
    private string? _tickerShown;

    private void InitTicker()
    {
        TickerPanel.Tapped += (_, _) => { if (CurrentCard(out var card)) TickerOpened?.Invoke(card); };
        TickerTitle.FontFamily = TickerDetail.FontFamily = TypeScale.UiFont;
        Loaded += (_, _) => { if (!ShowsTicker) return; TickerChanged -= ApplyTicker; TickerChanged += ApplyTicker; ApplyTicker(); };
        Unloaded += (_, _) => { TickerChanged -= ApplyTicker; _tickerTimer?.Stop(); };
        TickerPanel.SizeChanged += (_, _) => { _tickerShown = null; ApplyTicker(); };
    }

    private static bool CurrentCard(out TickerCard card)
    {
        card = null!;
        if (_tickerCards.Count == 0) return false;
        card = _tickerCards[Math.Clamp(_tickerIndex, 0, _tickerCards.Count - 1)];
        return true;
    }

    /// <summary>Shows the ticker when this bar has one, nothing is running and there's a card; starts or stops the clock.</summary>
    private void ApplyTicker()
    {
        var show = ShowsTicker && ActivityPanel.Visibility != Visibility.Visible && CurrentCard(out _);
        TickerPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (ShowsTicker && ActivityPanel.Visibility != Visibility.Visible)
            LeftText.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        var moves = show && _tickerAwake && _tickerCards.Count > 1 && Motion.Allowed;
        if (moves)
        {
            _tickerTimer ??= NewTimer();
            if (!_tickerTimer.IsEnabled) _tickerTimer.Start();
        }
        else _tickerTimer?.Stop();
        if (show) ShowCard();
    }

    private DispatcherTimer NewTimer()
    {
        var t = new DispatcherTimer { Interval = InfoTicker.Every };
        t.Tick += (_, _) =>
        {
            if (!_tickerAwake || DateTime.UtcNow - _lastInput > InfoTicker.StopsAfter || _tickerCards.Count < 2) return;
            // While there are problems they keep the space (taking turns if there are several); else the cycle moves.
            var problems = _tickerCards.Count(c => c.Problem);
            var count = problems > 0 ? problems : _tickerCards.Count;
            if (count < 2) return;
            _tickerIndex = InfoTicker.Next(Math.Min(_tickerIndex, count - 1), count);
            TickerChanged?.Invoke();
        };
        return t;
    }

    private void ShowCard()
    {
        if (!CurrentCard(out var card)) return;
        var shown = $"{card}|{_tickerIndex}|{_tickerCards.Count}";
        if (shown == _tickerShown) return;
        var first = _tickerShown is null;
        _tickerShown = shown;
        if (first || !Motion.Allowed) { Fill(card); return; }
        // 250 ms cross-fade: out, swap, in.
        var half = new Duration(InfoTicker.Fade / 2);
        var fadeOut = new DoubleAnimation { To = 0, Duration = half };
        Storyboard.SetTarget(fadeOut, TickerPanel);
        Storyboard.SetTargetProperty(fadeOut, "Opacity");
        var sb = new Storyboard();
        sb.Children.Add(fadeOut);
        sb.Completed += (_, _) =>
        {
            Fill(card);
            var fadeIn = new DoubleAnimation { From = 0, To = 1, Duration = half };
            Storyboard.SetTarget(fadeIn, TickerPanel);
            Storyboard.SetTargetProperty(fadeIn, "Opacity");
            var sb2 = new Storyboard();
            sb2.Children.Add(fadeIn);
            sb2.Begin();
        };
        sb.Begin();
    }

    private void Fill(TickerCard card)
    {
        var amber = Color.FromArgb(255, 0xE8, 0xB9, 0x31);
        var tint = card.Problem ? amber : Accent.Fill;
        TickerTile.Background = new SolidColorBrush(Color.FromArgb(36, tint.R, tint.G, tint.B)); // 14 %
        TickerIcon.Glyph = card.Glyph;
        TickerIcon.Foreground = new SolidColorBrush(card.Problem ? amber : Accent.Line);
        // #352: one line: title · mini bar · value · dots.
        var (title, value) = TickerLine.Of(card);
        TickerTitle.Text = title;
        TickerTitle.Foreground = new SolidColorBrush(card.Problem ? amber : Color.FromArgb(255, 0xF4, 0xF7, 0xFA));
        SetLineValue(TickerDetail, value);
        TickerDetail.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        TickerBar.Visibility = card.Used is null ? Visibility.Collapsed : Visibility.Visible;
        var bar = TickerBar.Width; // 96 px
        TickerUsed.Width = bar * (card.Used ?? 0);
        // Games in the fill accent where their size is known; else the whole use is in the accent.
        TickerGames.Width = bar * (card.GamesShare ?? card.Used ?? 0);
        TickerUsed.Fill = new SolidColorBrush(card.Problem ? amber : Color.FromArgb(255, 0x6B, 0x74, 0x80));
        TickerDots.Children.Clear();
        if (_tickerCards.Count > 1)
            for (var i = 0; i < _tickerCards.Count; i++)
                TickerDots.Children.Add(new Ellipse
                {
                    Width = 6, Height = 6,
                    Fill = new SolidColorBrush(i == _tickerIndex ? Color.FromArgb(255, 0xF4, 0xF7, 0xFA) : Color.FromArgb(0x55, 0xF4, 0xF7, 0xFA)),
                });
        // Screen readers hear problems only; the cycle cards are left out of the reading order.
        AutomationProperties.SetAccessibilityView(TickerPanel, card.Problem ? AccessibilityView.Content : AccessibilityView.Raw);
        AutomationProperties.SetName(TickerPanel, card.Problem ? TickerLine.Spoken(card.Title, card.Detail ?? "") : "");
    }
}
