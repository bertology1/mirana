using Microsoft.UI.Composition;
using Windows.System.Power;
using Windows.UI.ViewManagement;

namespace GameAtlas.App.Services;

/// <summary>
/// Motion timings (#25) in one place, and whether motion is allowed: off with the Reduce motion setting, with Windows'
/// "Animation effects" off, or in Energy saver. When it's off, changes happen at once (no fades, slides or Ken Burns).
/// </summary>
public static class Motion
{
    public static readonly TimeSpan Focus = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan Press = TimeSpan.FromMilliseconds(80);
    public static readonly TimeSpan HeroDwell = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan HeroFade = TimeSpan.FromMilliseconds(320);
    public static readonly TimeSpan Details = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan DetailsStagger = TimeSpan.FromMilliseconds(40);
    public static readonly TimeSpan Drawer = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan Section = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan Launch = TimeSpan.FromMilliseconds(500);

    /// <summary>Scale of a pressed button or tile.</summary>
    public const float PressScale = 0.97f;

    private static readonly UISettings? Ui = Create();

    /// <summary>The Reduce motion setting.</summary>
    public static bool Reduced { get; set; }

    public static bool Allowed => !Reduced && SystemAllows;

    public static bool SystemAllows
    {
        get
        {
            try { if (Ui is not null && !Ui.AnimationsEnabled) return false; }
            catch (Exception) { }
            try { if (PowerManager.EnergySaverStatus == EnergySaverStatus.On) return false; }
            catch (Exception) { }
            return true;
        }
    }

    /// <summary>A duration, or zero when motion is off.</summary>
    public static TimeSpan Or0(TimeSpan t) => Allowed ? t : TimeSpan.Zero;

    /// <summary>The standard ease-out curve, cubic-bezier(0.2, 0.8, 0.2, 1).</summary>
    public static CubicBezierEasingFunction Ease(Compositor c) =>
        c.CreateCubicBezierEasingFunction(new System.Numerics.Vector2(0.2f, 0.8f), new System.Numerics.Vector2(0.2f, 1f));

    private static UISettings? Create()
    {
        try { return new UISettings(); }
        catch (Exception) { return null; }
    }

    /// <summary>Press feedback (#25): down to 0.97 in 80 ms and back, on the compositor. Nothing with Reduce motion.</summary>
    public static void PressFeedback(Microsoft.UI.Xaml.UIElement element)
    {
        if (!Allowed) return;
        try
        {
            // Elements that already scale through XAML (focus) are pressed the same way, so the two don't fight.
            if (element.ScaleTransition is not null)
            {
                var before = element.Scale;
                element.Scale = before * PressScale;
                var timer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
                timer.Interval = Press;
                timer.IsRepeating = false;
                timer.Tick += (_, _) => element.Scale = before;
                timer.Start();
                return;
            }
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(element);
            var size = element.ActualSize;
            visual.CenterPoint = new System.Numerics.Vector3(size.X / 2, size.Y / 2, 0);
            var c = visual.Compositor;
            var a = c.CreateVector3KeyFrameAnimation();
            a.InsertKeyFrame(0.5f, new System.Numerics.Vector3(PressScale, PressScale, 1));
            a.InsertKeyFrame(1f, System.Numerics.Vector3.One, Ease(c));
            a.Duration = Press * 2;
            visual.StartAnimation("Scale", a);
        }
        catch (Exception) { } // cosmetic only
    }

    // ------------------------------------------------------------------ Entrances (#99)

    /// <summary>The longest a whole entrance may take, delays included (#99).</summary>
    public static readonly TimeSpan EntranceBudget = TimeSpan.FromMilliseconds(600);
    /// <summary>With Reduce motion or battery saver, every entrance is this opacity fade (#99).</summary>
    public static readonly TimeSpan ReducedFade = TimeSpan.FromMilliseconds(150);

    private static readonly HashSet<string> Played = [];
    private static readonly List<EntranceRun> Running = [];

    /// <summary>
    /// True the first time <paramref name="screen"/> (a tab, or a For You view) opens in this session, and never
    /// again: entrances play once, not when focus moves or you come back (#99).
    /// </summary>
    public static bool FirstVisit(string screen) => Played.Add(screen);

    /// <summary>For --demo captures: every screen plays again.</summary>
    public static void ResetVisits() => Played.Clear();

    /// <summary>
    /// The entrance helper every screen uses (#99): composition keyframe animations on opacity and translation or
    /// scale, started together with per-element delays, then nothing runs. The whole entrance fits in 600 ms (delays
    /// are squeezed if needed). With motion off it's a 150 ms fade and nothing moves. The first controller press
    /// calls <see cref="SkipAll"/>, which jumps everything to its end and lets the press through.
    /// </summary>
    /// <param name="elements">Only the ones on the first visible screen; anything further just appears.</param>
    /// <param name="delay">Each element's delay by its index (default: index × stagger).</param>
    public static EntranceRun Entrance(IReadOnlyList<Microsoft.UI.Xaml.UIElement> elements, EntranceKind kind, TimeSpan stagger,
        TimeSpan? duration = null, float distance = 14, float fromScale = 0.88f, Func<int, TimeSpan>? delay = null, bool fade = true)
    {
        var entrance = new EntranceRun();
        if (elements.Count == 0) return entrance;
        try
        {
            var c = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(elements[0]).Compositor;
            var reduced = !Allowed;
            var length = reduced ? ReducedFade : duration ?? TimeSpan.FromMilliseconds(260);
            var delays = Enumerable.Range(0, elements.Count).Select(i => reduced ? TimeSpan.Zero : delay?.Invoke(i) ?? stagger * i).ToArray();
            var last = delays.Max();
            if (last + length > EntranceBudget && last > TimeSpan.Zero)
            {
                var room = Math.Max(0, (EntranceBudget - length).TotalMilliseconds);
                var k = room / last.TotalMilliseconds;
                delays = [.. delays.Select(d => TimeSpan.FromMilliseconds(d.TotalMilliseconds * k))];
            }
            var ease = Ease(c);
            for (var i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var item = new EntranceRun.Item(e, e.Translation, e.Scale);
                if (fade || reduced)
                {
                    var o = c.CreateScalarKeyFrameAnimation();
                    o.Target = "Opacity";
                    o.InsertKeyFrame(0, 0);
                    o.InsertKeyFrame(1, 1, ease);
                    o.Duration = length;
                    o.DelayTime = delays[i];
                    o.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
                    e.StartAnimation(o);
                    item.Animations.Add(o);
                }
                if (!reduced && kind != EntranceKind.Fade)
                {
                    if (kind is EntranceKind.Settle or EntranceKind.GrowUp or EntranceKind.GrowRight)
                    {
                        if (e is Microsoft.UI.Xaml.FrameworkElement fe && fe.ActualWidth > 0)
                            e.CenterPoint = kind switch
                            {
                                EntranceKind.GrowUp => new System.Numerics.Vector3((float)fe.ActualWidth / 2, (float)fe.ActualHeight, 0),
                                EntranceKind.GrowRight => new System.Numerics.Vector3(0, (float)fe.ActualHeight / 2, 0),
                                _ => new System.Numerics.Vector3((float)fe.ActualWidth / 2, (float)fe.ActualHeight / 2, 0),
                            };
                        var start = kind switch
                        {
                            EntranceKind.GrowUp => new System.Numerics.Vector3(item.Scale.X, 0.001f, item.Scale.Z),
                            EntranceKind.GrowRight => new System.Numerics.Vector3(0.001f, item.Scale.Y, item.Scale.Z),
                            _ => item.Scale * fromScale,
                        };
                        var s = c.CreateVector3KeyFrameAnimation();
                        s.Target = "Scale";
                        s.InsertKeyFrame(0, start);
                        s.InsertKeyFrame(1, item.Scale, ease);
                        s.Duration = length;
                        s.DelayTime = delays[i];
                        s.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
                        e.StartAnimation(s);
                        item.Animations.Add(s);
                    }
                    else
                    {
                        var from = kind == EntranceKind.Slide ? new System.Numerics.Vector3(distance, 0, 0) : new System.Numerics.Vector3(0, distance, 0);
                        var t = c.CreateVector3KeyFrameAnimation();
                        t.Target = "Translation";
                        t.InsertKeyFrame(0, item.Translation + from);
                        t.InsertKeyFrame(1, item.Translation, ease);
                        t.Duration = length;
                        t.DelayTime = delays[i];
                        t.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
                        e.StartAnimation(t);
                        item.Animations.Add(t);
                    }
                }
                entrance.Items.Add(item);
            }
            entrance.EndsAt = DateTime.UtcNow + delays.Max() + length;
            Running.RemoveAll(r => r.Done);
            Running.Add(entrance);
        }
        catch (Exception) { entrance.Skip(); } // cosmetic only: show everything as it is
        return entrance;
    }

    /// <summary>
    /// A big number counts up from 0 (#100), e.g. "91%" over 700 ms. Text can't be animated on the compositor, so a
    /// timer changes it about 30 times a second, and only for those 700 ms; then nothing runs. With motion off it
    /// just shows the number.
    /// </summary>
    public static EntranceRun CountUp(Microsoft.UI.Xaml.Controls.TextBlock t, TimeSpan duration, TimeSpan delay = default)
    {
        var run = new EntranceRun();
        var text = t.Text ?? "";
        var m = System.Text.RegularExpressions.Regex.Match(text, @"^(\d+)(.*)$");
        if (!Allowed || !m.Success || !int.TryParse(m.Groups[1].Value, out var target) || target == 0) return run;
        var suffix = m.Groups[2].Value;
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (queue is null) return run;
        var timer = queue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(33);
        var started = DateTime.UtcNow + delay;
        t.Text = "0" + suffix;
        void Finish() { timer.Stop(); t.Text = text; }
        timer.Tick += (_, _) =>
        {
            var p = (DateTime.UtcNow - started).TotalMilliseconds / duration.TotalMilliseconds;
            if (p < 0) return;
            if (p >= 1) { Finish(); return; }
            var eased = 1 - Math.Pow(1 - p, 3);
            t.Text = $"{Math.Round(target * eased):0}{suffix}";
        };
        timer.Start();
        run.OnSkip.Add(Finish);
        run.EndsAt = started + duration;
        Running.RemoveAll(r => r.Done);
        Running.Add(run);
        return run;
    }

    /// <summary>
    /// Any press during an entrance (#99): every running entrance jumps to its end state. Returns at once; the press
    /// is then handled as normal, so nothing is lost or delayed.
    /// </summary>
    public static void SkipAll()
    {
        if (Running.Count == 0) return;
        foreach (var r in Running.ToArray()) r.Skip();
        Running.Clear();
    }
}

public enum EntranceKind
{
    /// <summary>Up from below (Library posters, details, cards).</summary>
    Rise,
    /// <summary>In from the right (Home tiles).</summary>
    Slide,
    /// <summary>Scales up to full size (Apps icon plates).</summary>
    Settle,
    /// <summary>Opacity only.</summary>
    Fade,
    /// <summary>A bar grows up from its baseline (scale Y from 0).</summary>
    GrowUp,
    /// <summary>A bar grows from its left end (scale X from 0).</summary>
    GrowRight,
}

/// <summary>A running entrance (#99); <see cref="Skip"/> jumps it to the end.</summary>
public sealed class EntranceRun
{
    internal sealed record Item(Microsoft.UI.Xaml.UIElement Element, System.Numerics.Vector3 Translation, System.Numerics.Vector3 Scale)
    {
        public List<CompositionAnimation> Animations { get; } = [];
    }

    internal List<Item> Items { get; } = [];
    internal List<Action> OnSkip { get; } = [];
    internal DateTime EndsAt { get; set; }
    public bool Done => DateTime.UtcNow >= EndsAt;

    public void Skip()
    {
        foreach (var item in Items)
        {
            try
            {
                foreach (var a in item.Animations) item.Element.StopAnimation(a);
                item.Element.Opacity = 1;
                item.Element.Translation = item.Translation;
                item.Element.Scale = item.Scale;
            }
            catch (Exception) { }
        }
        Items.Clear();
        foreach (var a in OnSkip) { try { a(); } catch (Exception) { } }
        OnSkip.Clear();
        EndsAt = DateTime.MinValue;
    }
}
