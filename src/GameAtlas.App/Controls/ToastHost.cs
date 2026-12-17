using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Notifications;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// Console-style notifications (#110). A 64 px circle pops in (0.55 → 1.06 → 1, 200 ms), stretches from the centre
/// into a pill that fits the text (300 ms, up to 640 px), the text slides in, it holds 4 s (6 s with an action), then
/// the text fades (150 ms), the pill folds back into the circle (250 ms) and the circle shrinks away (180 ms). One at
/// a time, 300 ms apart. Composition animations only (scale, opacity, translation and a rounded clip for the width),
/// never layout. It never takes focus: it isn't hit-testable and the controller keeps working underneath. With
/// Reduce motion it only fades.
/// </summary>
public sealed partial class ToastHost : Grid
{
    private const double Height64 = 64, MaxWidth640 = 640, IconLeft = 8, TextLeft = 72, TextRight = 26;

    private readonly ToastQueue _queue = new();
    private readonly Dictionary<Toast, Action> _actions = new(ReferenceEqualityComparer.Instance);
    private readonly Grid _pill = new() { Height = Height64, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0 };
    private readonly Border _surface = new()
    {
        CornerRadius = new CornerRadius(32), Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x14, 0x1A, 0x22)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
    };
    private readonly Border _icon = new()
    {
        Width = 48, Height = 48, CornerRadius = new CornerRadius(24), HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(IconLeft, 0, 0, 0),
    };
    private readonly Ellipse _ring = new()
    {
        Width = 48, Height = 48, StrokeThickness = 3, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(IconLeft, 0, 0, 0), Opacity = 0, Stroke = new SolidColorBrush(Color.FromArgb(255, 0xFF, 0xC8, 0x3D)),
    };
    private readonly TextBlock _line1 = new() { FontSize = 19, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
    private readonly TextBlock _line2 = new() { FontSize = 16, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
    private readonly StackPanel _text = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(TextLeft, 0, TextRight, 0) };
    private bool _pumping;
    private bool _gameRunning;

    /// <summary>Big moments (game beaten, a release-day reminder) can play a soft chime.</summary>
    public event Action? BigMoment;

    public ToastPosition Position { get; set; } = ToastPosition.BottomCentre;

    /// <summary>The most recent toast with an action, for the Device drawer and Hold View.</summary>
    public (Toast Toast, Action Open)? LatestAction =>
        _queue.LatestAction is { } t && _actions.TryGetValue(t, out var a) ? (t, a) : null;

    /// <summary>The toast on screen.</summary>
    public Toast? Showing => _queue.Showing;

    public ToastHost()
    {
        IsHitTestVisible = false;
        _line1.Foreground = new SolidColorBrush(TypeScale.Primary);
        _line2.Foreground = new SolidColorBrush(Color.FromArgb(255, 0xAE, 0xB8, 0xC4));
        _line1.FontFamily = _line2.FontFamily = TypeScale.UiFont;
        _text.Children.Add(_line1);
        _text.Children.Add(_line2);
        _pill.Children.Add(_surface);
        _pill.Children.Add(_ring);
        _pill.Children.Add(_icon);
        _pill.Children.Add(_text);
        Children.Add(_pill);
        _pill.Visibility = Visibility.Collapsed;
    }

    /// <summary>While a game runs, toasts wait and play when you're back (except in-game ones).</summary>
    public bool GameRunning
    {
        get => _gameRunning;
        set
        {
            _gameRunning = value;
            if (!value) _ = PumpAsync();
        }
    }

    public void Show(Toast toast, Action? open = null)
    {
        if (open is not null) _actions[toast] = open;
        _queue.Add(toast);
        // A merged repeat is a new record: keep its action.
        if (open is not null)
            foreach (var w in _queue.Waiting)
                if (w.Text == toast.Text && !_actions.ContainsKey(w)) _actions[w] = open;
        _ = PumpAsync();
    }

    /// <summary>The action of the toast on screen, for Hold View; null when it has none.</summary>
    public Action? ShowingAction => _queue.Showing is { } s && _actions.TryGetValue(s, out var a) ? a : null;

    private async Task PumpAsync()
    {
        if (_pumping) return;
        _pumping = true;
        try
        {
            while (_queue.Next(_gameRunning) is { } toast)
            {
                try { await PlayAsync(toast); }
                // #300: "Access is denied" from the compositor while the desktop isn't ours (Windows shutting down,
                // restarting, locked or asleep): not an error in the app. Noted, never reported as a crash.
                catch (UnauthorizedAccessException) { CrashLog.Note("Toast", "not shown: the desktop isn't available (Access is denied)"); }
                catch (Exception ex) { CrashLog.Write("Toast", ex); }
                _pill.Visibility = Visibility.Collapsed;
                _queue.Finished();
                await Task.Delay(ToastQueue.Gap);
            }
        }
        finally { _pumping = false; }
    }

    private static Color KindColor(ToastKind kind) => kind switch
    {
        ToastKind.Done => Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
        ToastKind.Attention => Color.FromArgb(255, 0xF5, 0xB0, 0x41),
        ToastKind.Error => Color.FromArgb(255, 0xE5, 0x48, 0x4D),
        ToastKind.Big => Color.FromArgb(255, 0xFF, 0xC8, 0x3D),
        _ => Color.FromArgb(255, 0x5A, 0xC8, 0xFA),
    };

    private static string KindGlyph(ToastKind kind) => kind switch
    {
        ToastKind.Done => "\uE73E",      // check
        ToastKind.Attention => "\uE7BA", // warning
        ToastKind.Error => "\uE711",     // cross
        ToastKind.Big => "\uE734",       // star
        _ => "\uE946",                   // info
    };

    private void Fill(Toast toast)
    {
        _line1.Text = toast.Line;
        _line2.Text = toast.SecondLine ?? "";
        _line2.Visibility = string.IsNullOrEmpty(toast.SecondLine) ? Visibility.Collapsed : Visibility.Visible;
        if (toast.Store is { } store)
        {
            // Stores by their logo, never by name.
            _icon.Background = new SolidColorBrush(Color.FromArgb(255, 0x26, 0x31, 0x3E));
            var logo = StoreIcons.Logo(store, 30);
            logo.HorizontalAlignment = HorizontalAlignment.Center;
            logo.VerticalAlignment = VerticalAlignment.Center;
            _icon.Child = logo;
        }
        else
        {
            _icon.Background = new SolidColorBrush(KindColor(toast.Kind));
            _icon.Child = new FontIcon
            {
                Glyph = KindGlyph(toast.Kind), FontSize = 22, Foreground = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
        }
    }

    /// <summary>The pill's width for its text: up to 640 px, long text ends in "…".</summary>
    private double FitWidth()
    {
        _line1.MaxWidth = _line2.MaxWidth = double.PositiveInfinity;
        _line1.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        _line2.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var textWidth = Math.Max(_line1.DesiredSize.Width, _line2.Visibility == Visibility.Visible ? _line2.DesiredSize.Width : 0);
        var width = Math.Clamp(Math.Ceiling(TextLeft + textWidth + TextRight), Height64, MaxWidth640);
        _line1.MaxWidth = _line2.MaxWidth = width - TextLeft - TextRight;
        return width;
    }

    private void Place(double width)
    {
        _pill.Width = width;
        var bottom = Position is ToastPosition.BottomCentre or ToastPosition.BottomLeft or ToastPosition.BottomRight;
        _pill.VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        _pill.HorizontalAlignment = Position switch
        {
            ToastPosition.BottomLeft or ToastPosition.TopLeft => HorizontalAlignment.Left,
            ToastPosition.BottomRight or ToastPosition.TopRight => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center,
        };
        // Always above the hint bar (72 px) at the bottom, and below the top bar at the top.
        _pill.Margin = bottom ? new Thickness(48, 0, 48, 88) : new Thickness(48, 96, 48, 0);
    }

    private async Task PlayAsync(Toast toast)
    {
        Fill(toast);
        var width = FitWidth();
        Place(width);
        _pill.Visibility = Visibility.Visible;
        _pill.Opacity = 1;
        _text.Opacity = 1;
        _ring.Opacity = 0;
        _pill.UpdateLayout();
        var c = ElementCompositionPreview.GetElementVisual(_pill).Compositor;
        if (toast.Kind == ToastKind.Big) BigMoment?.Invoke();

        if (!Motion.Allowed)
        {
            // Reduce motion: fade in and out at full size.
            Fade(c, _pill, 0, 1, 150, 0);
            await Task.Delay(150 + (int)toast.Hold.TotalMilliseconds);
            Fade(c, _pill, 1, 0, 150, 0);
            await Task.Delay(160);
            return;
        }

        var ease = Motion.Ease(c);
        var inset = (float)((width - Height64) / 2);
        var iconShift = new Vector3(inset, 0, 0); // the icon sits in the middle of the circle

        // The pill is clipped to a circle at its centre, then the clip opens to the full width.
        var geometry = c.CreateRoundedRectangleGeometry();
        geometry.CornerRadius = new Vector2(32, 32);
        geometry.Size = new Vector2((float)Height64, (float)Height64);
        geometry.Offset = new Vector2(inset, 0);
        var visual = ElementCompositionPreview.GetElementVisual(_pill);
        visual.Clip = c.CreateGeometricClip(geometry);

        // 1 · Pop in: 0.55 → 1.06 → 1 around the circle's centre, and fade in (200 ms).
        _pill.CenterPoint = new Vector3((float)width / 2, 32, 0);
        var pop = c.CreateVector3KeyFrameAnimation();
        pop.Target = "Scale";
        pop.InsertKeyFrame(0, new Vector3(0.55f, 0.55f, 1));
        pop.InsertKeyFrame(0.7f, new Vector3(1.06f, 1.06f, 1), ease);
        pop.InsertKeyFrame(1, Vector3.One, ease);
        pop.Duration = TimeSpan.FromMilliseconds(200);
        _pill.StartAnimation(pop);
        Fade(c, _pill, 0, 1, 200, 0);
        _icon.Translation = iconShift;
        _ring.Translation = iconShift;
        _text.Opacity = 0;

        // 2 · Expand from the centre (300 ms).
        Animate(geometry, "Size", new Vector2((float)Height64), new Vector2((float)width, (float)Height64), 300, 200, ease);
        Animate(geometry, "Offset", new Vector2(inset, 0), Vector2.Zero, 300, 200, ease);
        Move(c, _icon, iconShift, Vector3.Zero, 300, 200, ease);
        Move(c, _ring, iconShift, Vector3.Zero, 300, 200, ease);

        // 3 · Text in: slides 10 px and fades.
        Move(c, _text, new Vector3(10, 0, 0), Vector3.Zero, 200, 420, ease);
        Fade(c, _text, 0, 1, 200, 420);

        // Big moments: one ring pulse around the icon.
        if (toast.Kind == ToastKind.Big)
        {
            _ring.CenterPoint = new Vector3(24, 24, 0);
            var grow = c.CreateVector3KeyFrameAnimation();
            grow.Target = "Scale";
            grow.InsertKeyFrame(0, Vector3.One);
            grow.InsertKeyFrame(1, new Vector3(1.6f, 1.6f, 1), ease);
            grow.Duration = TimeSpan.FromMilliseconds(700);
            grow.DelayTime = TimeSpan.FromMilliseconds(520);
            grow.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            _ring.StartAnimation(grow);
            Fade(c, _ring, 0.9f, 0, 700, 520);
        }

        await Task.Delay(620 + (int)toast.Hold.TotalMilliseconds);

        // 4 · Text out (150 ms), fold back to the circle (250 ms), 5 · shrink away (180 ms).
        Fade(c, _text, 1, 0, 150, 0);
        Animate(geometry, "Size", new Vector2((float)width, (float)Height64), new Vector2((float)Height64), 250, 150, ease);
        Animate(geometry, "Offset", Vector2.Zero, new Vector2(inset, 0), 250, 150, ease);
        Move(c, _icon, Vector3.Zero, iconShift, 250, 150, ease);
        var shrink = c.CreateVector3KeyFrameAnimation();
        shrink.Target = "Scale";
        shrink.InsertKeyFrame(0, Vector3.One);
        shrink.InsertKeyFrame(1, new Vector3(0.6f, 0.6f, 1), ease);
        shrink.Duration = TimeSpan.FromMilliseconds(180);
        shrink.DelayTime = TimeSpan.FromMilliseconds(400);
        shrink.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        _pill.StartAnimation(shrink);
        Fade(c, _pill, 1, 0, 180, 400);
        await Task.Delay(590);
        visual.Clip = null;
        _pill.Scale = Vector3.One;
        _icon.Translation = Vector3.Zero;
        _ring.Translation = Vector3.Zero;
        _text.Translation = Vector3.Zero;
    }

    private static void Fade(Compositor c, UIElement e, float from, float to, int ms, int delay)
    {
        var a = c.CreateScalarKeyFrameAnimation();
        a.Target = "Opacity";
        a.InsertKeyFrame(0, from);
        a.InsertKeyFrame(1, to);
        a.Duration = TimeSpan.FromMilliseconds(ms);
        a.DelayTime = TimeSpan.FromMilliseconds(delay);
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        e.StartAnimation(a);
    }

    private static void Move(Compositor c, UIElement e, Vector3 from, Vector3 to, int ms, int delay, CompositionEasingFunction ease)
    {
        var a = c.CreateVector3KeyFrameAnimation();
        a.Target = "Translation";
        a.InsertKeyFrame(0, from);
        a.InsertKeyFrame(1, to, ease);
        a.Duration = TimeSpan.FromMilliseconds(ms);
        a.DelayTime = TimeSpan.FromMilliseconds(delay);
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        e.StartAnimation(a);
    }

    private static void Animate(CompositionObject target, string property, Vector2 from, Vector2 to, int ms, int delay, CompositionEasingFunction ease)
    {
        var a = target.Compositor.CreateVector2KeyFrameAnimation();
        a.InsertKeyFrame(0, from);
        a.InsertKeyFrame(1, to, ease);
        a.Duration = TimeSpan.FromMilliseconds(ms);
        a.DelayTime = TimeSpan.FromMilliseconds(delay);
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        target.StartAnimation(property, a);
    }
}
