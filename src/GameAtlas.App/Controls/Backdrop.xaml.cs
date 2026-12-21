using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Art;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System.Power;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace GameAtlas.App.Controls;

/// <summary>
/// Full-screen artwork of the highlighted game behind the home screen and a game's pages.
/// Power: images load only once the selection has been still for 150 ms, are decoded at screen size
/// and cached, and crossfade with a one-off compositor transition.
/// Ken Burns motion (#42): the art is laid out at its filled size and glides across the part the screen can't show,
/// starting with its centre at 65 % of the width (clear of the text fade), to one end, to the other and back, at about
/// 45 px/s at 1080p (25–45 s a leg), with a gentle 1.00 → 1.06 zoom. Art no wider than the screen only zooms; tall art
/// pans vertically. Compositor animations of Translation and Scale only. It eases to a stop after 90 s without input
/// and never runs while Game Atlas is in the background or a game is running, with battery saver on, with Windows
/// animation effects off, behind text-heavy pages, or with the Backdrop motion setting off.
/// </summary>
public sealed partial class Backdrop : UserControl
{
    private const int FallbackDecodeWidth = 40;
    private const float MaxScale = 1.06f;
    /// <summary>Pan speed at 1080p, and the limits of one leg.</summary>
    private const double PanSpeed = 45;
    private static readonly TimeSpan MinLeg = TimeSpan.FromSeconds(25), MaxLeg = TimeSpan.FromSeconds(45);
    /// <summary>No input for this long: the pan eases to a stop until the next input (#42).</summary>
    private static readonly TimeSpan IdleAfter = TimeSpan.FromSeconds(90);
    /// <summary>#25, #121: the hero crossfades over 300 ms once the selection has rested for 120 ms.</summary>
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherQueueTimer _debounce;
    private UISettings? _ui;
    private bool _motionBroken; // a Windows API failed: no motion, everything else works
    private Game? _pending;
    private string? _shownKey;
    private string? _shownId;
    private bool _useA = true;
    private BackdropMode _mode = BackdropMode.On;
    private BackdropStyle _style = BackdropStyle.GameDuotone;
    private Game? _lastGame;
    private bool _motionSetting = true;
    private bool _active = true;
    private bool _dimmed;
    private Image? _moving;
    private bool _motionPending; // shown while motion wasn't allowed; starts when it is
    private bool _idle;
    private DispatcherQueueTimer? _idleTimer;

    /// <summary>
    /// Relative luminance (0–1) of the art behind the home screen's details, once per image (null: unknown).
    /// The home screen sets its details scrim from it (#16).
    /// </summary>
    public event Action<double?>? BrightnessChanged;

    public Backdrop()
    {
        InitializeComponent();
        Spotlight.SetGradient(new Vector2(0.70f, 0.46f), new Vector2(0.62f, 0.80f),
            (0.40f, Color.FromArgb(0x00, 0x00, 0x00, 0x00)),
            (1f, Color.FromArgb(0x99, 0x00, 0x00, 0x00)));
        SizeChanged += (_, e) =>
        {
            TopFade.Height = Math.Round(e.NewSize.Height * 0.3);
            BottomFade.Height = Math.Round(e.NewSize.Height * 0.25);
            PlaceLayer(LayerA);
            PlaceLayer(LayerB);
            if (_moving is { } moving && _shownId is not null && moving.Opacity > 0) StartMotion(moving, _shownId, delay: false);
        };
        BottomShadeLayer.Fill = ShadeBrush();
        BottomShadeLayer.OpacityTransition = new ScalarTransition { Duration = Fade };
        LayerA.OpacityTransition = new ScalarTransition { Duration = Fade };
        LayerB.OpacityTransition = new ScalarTransition { Duration = Fade };
        Tint.OpacityTransition = new ScalarTransition { Duration = Fade };
        PageDim.OpacityTransition = new ScalarTransition { Duration = Fade };
        _debounce = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _debounce.Interval = Motion.HeroDwell;
        _debounce.IsRepeating = false;
        _debounce.Tick += async (_, _) => await LoadAsync(_pending);

        // Motion setup runs once loaded, and any failure only turns the motion off: the backdrop must always work.
        Loaded += (_, _) => SetupMotion();
    }

    private bool _motionSetUp;

    /// <summary>#277: the static copy of Home's bottom fade, smootherstep in 16 stops (no banding), #0B0F14.</summary>
    private static LinearGradientBrush ShadeBrush()
    {
        var brush = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0.5, 0), EndPoint = new Windows.Foundation.Point(0.5, 1) };
        const int stops = 16;
        for (var i = 0; i <= stops; i++)
        {
            var offset = i / (double)stops;
            var alpha = GameAtlas.Core.Art.BottomShade.AlphaAt((1 - offset) * GameAtlas.Core.Art.BottomShade.Height);
            brush.GradientStops.Add(new GradientStop
            {
                Offset = offset,
                Color = Color.FromArgb((byte)Math.Round(alpha * 255), GameAtlas.Core.Art.BottomShade.R, GameAtlas.Core.Art.BottomShade.G, GameAtlas.Core.Art.BottomShade.B),
            });
        }
        return brush;
    }

    /// <summary>#277: the shown art has the bottom fade baked in, so the static copy is hidden.</summary>
    private void SetShadeBaked(bool baked) => BottomShadeLayer.Opacity = baked ? 0 : 1;

    private void SetupMotion()
    {
        if (_motionSetUp) return;
        _motionSetUp = true;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        try
        {
            ElementCompositionPreview.SetIsTranslationEnabled(MoverA, true);
            ElementCompositionPreview.SetIsTranslationEnabled(MoverB, true);
        }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion (translation)", ex); }
        try
        {
            _ui = new UISettings();
            _ui.AnimationsEnabledChanged += (_, _) => dispatcher.TryEnqueue(UpdateMotion);
        }
        catch (Exception ex) { CrashLog.Write("Backdrop motion (animation setting)", ex); } // falls back to "allowed"
        try { PowerManager.EnergySaverStatusChanged += (_, _) => dispatcher.TryEnqueue(() => { UpdateMotion(); UpdateSmoke(); }); }
        catch (Exception ex) { CrashLog.Write("Backdrop motion (battery saver)", ex); }
        UpdateMotion();
        SetupSmoke(); // #278
    }

    public BackdropMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            Visibility = value == BackdropMode.Off ? Visibility.Collapsed : Visibility.Visible;
            if (value == BackdropMode.Off) Clear();
            else ApplyOpacity();
            UpdateSmoke();
        }
    }

    /// <summary>
    /// The colour treatment (#121): Game duotone (default), Atlas duotone, Duotone + grain or the original art.
    /// Changing it re-shows the current game in the new style.
    /// </summary>
    public BackdropStyle Style
    {
        get => _style;
        set
        {
            if (_style == value) return;
            _style = value;
            if (_shownKey is not null) { _shownKey = null; _ = LoadAsync(_lastGame); }
        }
    }

    private bool _grainSetting = true;

    /// <summary>
    /// Settings › Appearance › Film grain (#205): on by default with the duotone styles. The grain is baked into the
    /// duotone (#210), so changing it re-shows the current game; both versions stay cached.
    /// </summary>
    /// <summary>#225: the art lightly blurred, baked into the cached duotone; the focus band is lighter with it.</summary>
    public bool SoftFocus
    {
        get => _softFocus;
        set
        {
            if (_softFocus == value) return;
            _softFocus = value;
            UpdateFocusBand();
            if (_shownKey is not null && _style != BackdropStyle.Original) { _shownKey = null; _ = LoadAsync(_lastGame); }
        }
    }

    private bool _softFocus;

    /// <summary>#224: the focus band shows on Home only (pages full of text have PageDim instead).</summary>
    private void UpdateFocusBand() =>
        FocusBand.Opacity = _dimmed ? 0 : GameAtlas.Core.Art.SoftFocus.BandOpacity(_softFocus);

    public bool GrainEnabled
    {
        get => _grainSetting;
        set
        {
            if (_grainSetting == value) return;
            _grainSetting = value;
            if (_shownKey is not null && _style != BackdropStyle.Original) { _shownKey = null; _ = LoadAsync(_lastGame); }
        }
    }

    /// <summary>The "Backdrop motion" setting.</summary>
    public bool MotionEnabled
    {
        get => _motionSetting;
        set { _motionSetting = value; UpdateMotion(); }
    }

    /// <summary>False while Game Atlas is in the background or a game is starting/running.</summary>
    public void SetActive(bool active)
    {
        _active = active;
        if (active && _motionSetUp) NoteInput(); // #303: back in front counts as input: idle ends
        UpdateMotion();
    }

    /// <summary>
    /// How dark <see cref="Dimmed"/> makes the artwork: 72 % behind pages and Wall of Fame; #351: lighter (55 %) for
    /// Stage Left, where it replaces the grid's own shade, which had a hard top edge under the top bar.
    /// </summary>
    public double DimLevel { get; set; } = 0.72;

    /// <summary>Darker artwork behind pages full of text, for readability. Motion pauses there.</summary>
    public bool Dimmed
    {
        get => _dimmed;
        set
        {
            _dimmed = value;
            PageDim.Opacity = value ? DimLevel : 0;
            UpdateFocusBand();
            UpdateMotion();
        }
    }

    /// <summary>Shows the game's art after the selection settles. Null clears it.</summary>
    public void Show(Game? game, bool immediately = false)
    {
        _pending = game;
        _debounce.Stop();
        var fade = Motion.Allowed ? Fade : TimeSpan.FromMilliseconds(1);
        foreach (var layer in new UIElement[] { LayerA, LayerB, Tint, PageDim })
            if (layer.OpacityTransition is { } t) t.Duration = fade;
        if (_mode == BackdropMode.Off) return;
        if (immediately) _ = LoadAsync(game);
        else _debounce.Start();
    }

    public void Clear()
    {
        _debounce.Stop();
        _shownKey = null;
        _shownId = null;
        StopMotion(LayerA);
        StopMotion(LayerB);
        _moving = null;
        LayerA.Opacity = LayerB.Opacity = Tint.Opacity = 0;
    }

    private double Strength => _mode == BackdropMode.Dimmed ? 0.4 : 1.0; // the vignette does the darkening now

    /// <summary>Off / Subtle / Strong edge fade. Static brushes: no cost per frame.</summary>
    public void SetVignette(VignetteStrength strength) =>
        Vignette.Opacity = strength switch { VignetteStrength.Off => 0, VignetteStrength.Strong => 1, _ => 0.7 };

    private static bool SystemAllowsMotion(UISettings? ui)
    {
        try { if (ui is not null && !ui.AnimationsEnabled) return false; }
        catch (Exception) { }
        try { if (PowerManager.EnergySaverStatus == EnergySaverStatus.On) return false; }
        catch (Exception) { }
        return true;
    }

    /// <summary>
    /// Average brightness of the area behind the details (left half, lower part of the screen), from a 48 px wide
    /// decode of the same image. One small decode per backdrop change; nothing runs per frame.
    /// </summary>
    private async Task MeasureAsync(string? source, string key)
    {
        double? luminance = null;
        if (source is null) luminance = 0.03; // the dark store tint
        else
        {
            // Unknown (unreadable art): the scrim stays at full strength.
            if (await ArtSampler.SampleAsync(source) is { } px)
                luminance = Readability.MeanLuminance(px.Pixels, px.Width, px.Height, 0, 0.4, 0.55, 0.92);
        }
        if (key == _shownKey) BrightnessChanged?.Invoke(luminance);
    }

    private bool MotionAllowed => _motionSetUp && !_motionBroken && _motionSetting && _active && !_dimmed && !_idle && _mode != BackdropMode.Off && SystemAllowsMotion(_ui);

    /// <summary>
    /// Any controller, keyboard or touch input. After 90 s without one the pan eases to a stop; the next input
    /// resumes it where it stopped (#42).
    /// </summary>
    public void NoteInput()
    {
        if (_idleTimer is null)
        {
            _idleTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
            _idleTimer.Interval = IdleAfter;
            _idleTimer.IsRepeating = false;
            _idleTimer.Tick += (_, _) => { _idle = true; UpdateMotion(); };
        }
        _idleTimer.Stop();
        _idleTimer.Start();
        if (_idle) { _idle = false; UpdateMotion(); }
    }

    /// <summary>
    /// Lays a layer's image out at its filled size (UniformToFill, uncropped), centred on the screen, so the part
    /// the screen can't show is there for the pan. Before the image's size is known it just fills the screen.
    /// </summary>
    private void PlaceLayer(Image layer)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (layer.Source is BitmapSource { PixelWidth: > 0, PixelHeight: > 0 } bitmap)
        {
            var fill = Math.Max(w / bitmap.PixelWidth, h / bitmap.PixelHeight);
            layer.Stretch = Stretch.Fill;
            layer.Width = Math.Ceiling(bitmap.PixelWidth * fill);
            layer.Height = Math.Ceiling(bitmap.PixelHeight * fill);
        }
        else
        {
            layer.Stretch = Stretch.UniformToFill;
            layer.Width = w;
            layer.Height = h;
        }
        Canvas.SetLeft(layer, Math.Round((w - layer.Width) / 2));
        Canvas.SetTop(layer, Math.Round((h - layer.Height) / 2));
    }

    private async Task LoadAsync(Game? game)
    {
        if (_mode == BackdropMode.Off) return;
        var key = game?.Id + "|" + game?.Art.Hero + "|" + game?.Art.Cover;
        if (key == _shownKey) return;
        _shownKey = key;

        if (game is null) { Clear(); return; }
        _lastGame = game;

        var width = (int)Math.Clamp(ActualWidth > 0 ? ActualWidth : 1280, 640, 2560);
        BitmapSource? image = null;
        var blurred = false;
        double? duoLuminance = null;
        var shadeBaked = false;
        if (_style != BackdropStyle.Original)
        {
            // #121: the duotone, made once per game and kept; any failure falls back to the original art.
            DuotoneArt.Result? duo = null;
            var view = (ActualWidth, ActualHeight, XamlRoot?.RasterizationScale ?? 1.0);
            try { duo = await DuotoneArt.LoadAsync(game, width, _style, FilmGrain.ShowsOn(_style, _grainSetting), view, _softFocus); }
            catch (Exception ex) { CrashLog.Write("Backdrop duotone", ex); }
            if (duo is not null) { image = duo.Image; blurred = duo.Blurred; duoLuminance = duo.Luminance; shadeBaked = duo.ShadeBaked; }
        }
        if (image is null)
        {
            image = await ImageLoader.LoadAsync(game.Art.Hero, width);
            if (image is null && game.Art.Cover is not null)
            {
                image = await ImageLoader.LoadAsync(game.Art.Cover, FallbackDecodeWidth);
                blurred = image is not null;
            }
        }
        if (key != _shownKey) return; // the selection moved on while loading

        Tint.Fill = StoreGradient(game.Store);
        SetShadeBaked(image is not null && shadeBaked);
        var (show, hide) = _useA ? (LayerA, LayerB) : (LayerB, LayerA);
        if (duoLuminance is { } measured) BrightnessChanged?.Invoke(measured);
        else _ = MeasureAsync(image is null ? null : blurred ? game.Art.Cover : game.Art.Hero, key);
        if (image is null)
        {
            show.Opacity = hide.Opacity = 0;
            Tint.Opacity = Strength;
            StopMotion(LayerA);
            StopMotion(LayerB);
            _moving = null;
            return;
        }
        _useA = !_useA;
        show.Source = image;
        show.Tag = blurred;
        PlaceLayer(show);
        if (image is BitmapImage { PixelWidth: <= 0 } pending)
            pending.ImageOpened += (_, _) =>
            {
                PlaceLayer(show);
                if (key == _shownKey && ReferenceEquals(_moving, show)) StartMotion(show, game.Id, delay: false);
            };
        Canvas.SetZIndex(Mover(show), 2);
        Canvas.SetZIndex(Mover(hide), 1);
        show.Opacity = blurred ? Strength * 0.7 : Strength;
        hide.Opacity = 0;
        Tint.Opacity = 0;
        _shownId = game.Id;
        StartMotion(show, game.Id);

        // A remote image that fails (e.g. a Steam CDN hero that doesn't exist) falls back to the tint.
        if (image is BitmapImage remote) remote.ImageFailed += (_, _) =>
        {
            if (key != _shownKey) return;
            show.Opacity = 0;
            Tint.Opacity = Strength;
            StopMotion(show);
        };
    }

    /// <summary>Starts the slow pass on the newly shown layer; the old layer keeps its pose while it fades out.</summary>
    private void StartMotion(Image layer, string seed, bool delay = true)
    {
        StopMotion(layer);
        _moving = layer;
        _motionPending = !MotionAllowed;
        if (_motionPending) return;
        try { RunMotion(layer, seed, delay); }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion", ex); }
    }

    private void RunMotion(Image layer, string seed, bool delay)
    {
        var visual = ElementCompositionPreview.GetElementVisual(Mover(layer));
        var screen = new Vector2((float)Math.Max(ActualWidth, 1), (float)Math.Max(ActualHeight, 1));
        visual.CenterPoint = new Vector3(screen / 2, 0);
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.42f, 0f), new Vector2(0.58f, 1f));
        var startDelay = delay ? Fade : TimeSpan.Zero; // starts from its start position once the crossfade is done

        // How far the art reaches past the screen on each side (zero when it's no bigger than the screen).
        var hidden = new Vector2((float)Math.Max(0, (layer.Width - screen.X) / 2), (float)Math.Max(0, (layer.Height - screen.Y) / 2));
        var horizontal = hidden.X >= hidden.Y;
        var reach = horizontal ? hidden.X : hidden.Y;
        var pxPerSecond = PanSpeed * screen.Y / 1080;
        TimeSpan Leg(double distance) =>
            TimeSpan.FromSeconds(Math.Clamp(distance / pxPerSecond, MinLeg.TotalSeconds, MaxLeg.TotalSeconds));

        if (reach >= 1)
        {
            // Start with the art's centre at 65 % of the width (clear of the text fade), or a little above centre for
            // tall art; then to one end, to the other, and back to the start, forever.
            Vector3 At(float offset) => horizontal ? new Vector3(offset, 0, 0) : new Vector3(0, offset, 0);
            var start = horizontal ? Math.Clamp(screen.X * 0.15f, -reach, reach) : 0f;
            var first = (Fnv(seed) & 1) == 0 ? reach : -reach; // which end first comes from the game id
            var legs = new double[] { Math.Abs(first - start), 2 * reach, Math.Abs(start + first) };
            var times = legs.Select(Leg).ToArray();
            var total = times.Aggregate(TimeSpan.Zero, (a, b) => a + b);
            var pan = compositor.CreateVector3KeyFrameAnimation();
            pan.InsertKeyFrame(0f, At(start));
            pan.InsertKeyFrame((float)(times[0] / total), At(first), ease);
            pan.InsertKeyFrame((float)((times[0] + times[1]) / total), At(-first), ease);
            pan.InsertKeyFrame(1f, At(start), ease);
            pan.Duration = total;
            pan.IterationBehavior = AnimationIterationBehavior.Forever;
            pan.DelayTime = startDelay;
            pan.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            visual.StartAnimation("Translation", pan);
        }
        else visual.Properties.InsertVector3("Translation", Vector3.Zero);

        // A gentle zoom about the screen's centre, in and out. Zooming in only ever covers more of the screen, so
        // together with a pan that stays inside the art's reach no edge ever shows.
        var zoom = compositor.CreateVector3KeyFrameAnimation();
        zoom.InsertKeyFrame(0f, Vector3.One);
        zoom.InsertKeyFrame(1f, new Vector3(MaxScale, MaxScale, 1f), ease);
        zoom.Duration = Leg(reach >= 1 ? 2 * reach : 0);
        zoom.IterationBehavior = AnimationIterationBehavior.Forever;
        zoom.Direction = AnimationDirection.Alternate;
        zoom.DelayTime = startDelay;
        zoom.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        visual.StartAnimation("Scale", zoom);
    }

    /// <summary>The canvas that carries a layer's Ken Burns motion.</summary>
    private Canvas Mover(Image layer) => ReferenceEquals(layer, LayerA) ? MoverA : MoverB;

    private void StopMotion(Image layer)
    {
        if (!_motionSetUp || _motionBroken) return;
        try { ResetVisual(layer); }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion (stop)", ex); }
    }

    private void ResetVisual(Image layer)
    {
        var visual = ElementCompositionPreview.GetElementVisual(Mover(layer));
        visual.StopAnimation("Scale");
        visual.StopAnimation("Translation");
        visual.Scale = Vector3.One;
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
    }

    /// <summary>Pauses or resumes the running pass (it resumes where it left off, so nothing jumps).</summary>
    private void UpdateMotion()
    {
        UpdateSmoke(); // #278: the smoke follows the same pauses (and stops on battery)
        if (_moving is not { } layer || !_motionSetUp || _motionBroken) return;
        try { UpdateMotion(layer); }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion (pause)", ex); }
    }

    private void UpdateMotion(Image layer)
    {
        var visual = ElementCompositionPreview.GetElementVisual(Mover(layer));
        var scale = visual.TryGetAnimationController("Scale");
        var drift = visual.TryGetAnimationController("Translation");
        if (scale is null && drift is null)
        {
            // Never started (motion was off when it was shown): start now if allowed.
            if (_motionPending && MotionAllowed && _shownId is not null && layer.Opacity > 0) StartMotion(layer, _shownId);
            return; // or the pass already finished: it stays where it ended

        }
        if (MotionAllowed) { Ease(scale, resume: true); Ease(drift, resume: true); }
        else if (_idle) { Ease(scale, resume: false); Ease(drift, resume: false); }
        else { scale?.Pause(); drift?.Pause(); }
    }

    /// <summary>
    /// Idle stops and the resume after it ease the playback rate over a second instead of stopping dead (#42).
    /// Other pauses (background, a game, a setting) stop at once.
    /// </summary>
    private void Ease(AnimationController? controller, bool resume)
    {
        if (controller is null) return;
        var rate = controller.Compositor.CreateScalarKeyFrameAnimation();
        rate.Duration = TimeSpan.FromSeconds(1);
        if (resume)
        {
            controller.Resume();
            rate.InsertKeyFrame(0f, 0f);
            rate.InsertKeyFrame(1f, 1f);
            controller.StartAnimation(nameof(AnimationController.PlaybackRate), rate);
        }
        else
        {
            rate.InsertKeyFrame(0f, controller.PlaybackRate);
            rate.InsertKeyFrame(1f, 0f);
            controller.StartAnimation(nameof(AnimationController.PlaybackRate), rate);
        }
    }

    private static uint Fnv(string s)
    {
        var h = 2166136261u;
        foreach (var c in s) h = (h ^ c) * 16777619u;
        return h;
    }

    private void ApplyOpacity()
    {
        foreach (var layer in new[] { LayerA, LayerB })
            if (layer.Opacity > 0) layer.Opacity = layer.Tag is true ? Strength * 0.7 : Strength;
        if (Tint.Opacity > 0) Tint.Opacity = Strength;
        UpdateMotion();
    }

    private static Brush StoreGradient(StoreId store)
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
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = c, Offset = 0 },
                new GradientStop { Color = Color.FromArgb(255, 0x10, 0x12, 0x18), Offset = 1 },
            },
        };
    }
}
