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
/// Ken Burns motion: one slow compositor pass (scale 1.00 → 1.08 plus a drift whose direction comes from
/// the game id) that then stops, so an idle screen costs nothing after it. It never runs while Game Atlas
/// is in the background or a game is running, with battery saver on, with Windows animation effects off,
/// behind text-heavy pages, or with the Backdrop motion setting off.
/// </summary>
public sealed partial class Backdrop : UserControl
{
    private const int FallbackDecodeWidth = 40;
    private const float MaxScale = 1.08f;
    // #25: 320 ms crossfade, after a 120 ms dwell so fast scrolling doesn't thrash.
    private static TimeSpan Fade => GameAtlas.App.Services.UiStyle.Fade(GameAtlas.Core.Ui.Motion.HeroCrossfade);

    private readonly DispatcherQueueTimer _debounce;
    private UISettings? _ui;
    private bool _motionBroken; // a Windows API failed: no motion, everything else works
    private Game? _pending;
    private string? _shownKey;
    private string? _shownId;
    private bool _useA = true;
    private BackdropMode _mode = BackdropMode.On;
    private bool _motionSetting = true;
    private bool _active = true;
    private bool _dimmed;
    private Image? _moving;
    private bool _motionPending; // shown while motion wasn't allowed; starts when it is

    /// <summary>
    /// Relative luminance (0–1) of the art behind the home screen's details, once per image (null: unknown).
    /// The home screen sets its details scrim from it (#16).
    /// </summary>
    public event Action<double?>? BrightnessChanged;
    /// <summary>The focused tile's glow colour, sampled from the same art (#18).</summary>
    public event Action<Windows.UI.Color>? GlowChanged;

    public Backdrop()
    {
        InitializeComponent();
        EdgeVignette.SetGradient(new Vector2(0.66f, 0.42f), new Vector2(0.85f, 0.95f),
            (0.35f, Color.FromArgb(0x00, 0x10, 0x12, 0x18)),
            (0.7f, Color.FromArgb(0x40, 0x10, 0x12, 0x18)),
            (1f, Color.FromArgb(0xA6, 0x10, 0x12, 0x18)));
        SizeChanged += (_, e) =>
        {
            TopFade.Height = Math.Round(e.NewSize.Height * 0.3);
            BottomFade.Height = Math.Round(e.NewSize.Height * 0.25);
        };
        LayerA.OpacityTransition = new ScalarTransition { Duration = Fade };
        LayerB.OpacityTransition = new ScalarTransition { Duration = Fade };
        Tint.OpacityTransition = new ScalarTransition { Duration = Fade };
        PageDim.OpacityTransition = new ScalarTransition { Duration = Fade };
        _debounce = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _debounce.Interval = TimeSpan.FromMilliseconds(GameAtlas.Core.Ui.Motion.HeroDwell);
        _debounce.IsRepeating = false;
        _debounce.Tick += async (_, _) => await LoadAsync(_pending);

        // Motion setup runs once loaded, and any failure only turns the motion off: the backdrop must always work.
        Loaded += (_, _) => SetupMotion();
    }

    private bool _motionSetUp;

    private void SetupMotion()
    {
        if (_motionSetUp) return;
        _motionSetUp = true;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        try
        {
            ElementCompositionPreview.SetIsTranslationEnabled(LayerA, true);
            ElementCompositionPreview.SetIsTranslationEnabled(LayerB, true);
        }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion (translation)", ex); }
        try
        {
            _ui = new UISettings();
            _ui.AnimationsEnabledChanged += (_, _) => dispatcher.TryEnqueue(UpdateMotion);
        }
        catch (Exception ex) { CrashLog.Write("Backdrop motion (animation setting)", ex); } // falls back to "allowed"
        try { PowerManager.EnergySaverStatusChanged += (_, _) => dispatcher.TryEnqueue(UpdateMotion); }
        catch (Exception ex) { CrashLog.Write("Backdrop motion (battery saver)", ex); }
        UpdateMotion();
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
        UpdateMotion();
    }

    /// <summary>Darker artwork behind pages full of text, for readability. Motion pauses there.</summary>
    public bool Dimmed
    {
        get => _dimmed;
        set
        {
            _dimmed = value;
            PageDim.Opacity = value ? 0.72 : 0;
            UpdateMotion();
        }
    }

    /// <summary>Shows the game's art after the selection settles. Null clears it.</summary>
    public void Show(Game? game, bool immediately = false)
    {
        _pending = game;
        _debounce.Stop();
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
        (byte R, byte G, byte B)? glow = null;
        if (source is null) luminance = 0.03; // the dark store tint
        else
        {
            try
            {
                IRandomAccessStream stream = source.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? await RandomAccessStreamReference.CreateFromUri(new Uri(source)).OpenReadAsync()
                    : File.OpenRead(source).AsRandomAccessStream();
                using (stream)
                {
                    var decoder = await BitmapDecoder.CreateAsync(stream);
                    const uint w = 48;
                    var h = Math.Max(1u, (uint)Math.Round(w * (double)decoder.PixelHeight / Math.Max(1, decoder.PixelWidth)));
                    var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                        new BitmapTransform { ScaledWidth = w, ScaledHeight = h, InterpolationMode = BitmapInterpolationMode.Linear },
                        ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                    var pixels = data.DetachPixelData();
                    luminance = Readability.MeanLuminance(pixels, (int)w, (int)h, 0, 0.4, 0.55, 0.92);
                    glow = Readability.GlowColor(pixels, (int)w, (int)h);
                }
            }
            catch (Exception) { } // unknown: the scrim stays at full strength
        }
        if (key != _shownKey) return;
        BrightnessChanged?.Invoke(luminance);
        var (r, g, b) = glow ?? ((byte)0x5E, (byte)0xE6, (byte)0xD0);
        GlowChanged?.Invoke(Windows.UI.Color.FromArgb(255, r, g, b));
    }

    private bool MotionAllowed => _motionSetUp && !_motionBroken && _motionSetting && _active && !_dimmed && _mode != BackdropMode.Off && SystemAllowsMotion(_ui);

    private async Task LoadAsync(Game? game)
    {
        if (_mode == BackdropMode.Off) return;
        var key = game?.Id + "|" + game?.Art.Hero + "|" + game?.Art.Cover;
        if (key == _shownKey) return;
        _shownKey = key;

        if (game is null) { Clear(); return; }

        var width = (int)Math.Clamp(ActualWidth > 0 ? ActualWidth : 1280, 640, 2560);
        BitmapImage? image = await ImageLoader.LoadAsync(game.Art.Hero, width);
        var blurred = false;
        if (image is null && game.Art.Cover is not null)
        {
            image = await ImageLoader.LoadAsync(game.Art.Cover, FallbackDecodeWidth);
            blurred = image is not null;
        }
        if (key != _shownKey) return; // the selection moved on while loading

        Tint.Fill = StoreGradient(game.Store);
        var (show, hide) = _useA ? (LayerA, LayerB) : (LayerB, LayerA);
        _ = MeasureAsync(image is null ? null : blurred ? game.Art.Cover : game.Art.Hero, key);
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
        Canvas.SetZIndex(show, 2);
        Canvas.SetZIndex(hide, 1);
        show.Opacity = blurred ? Strength * 0.7 : Strength;
        hide.Opacity = 0;
        Tint.Opacity = 0;
        _shownId = game.Id;
        StartMotion(show, game.Id);

        // A remote image that fails (e.g. a Steam CDN hero that doesn't exist) falls back to the tint.
        image.ImageFailed += (_, _) =>
        {
            if (key != _shownKey) return;
            show.Opacity = 0;
            Tint.Opacity = Strength;
            StopMotion(show);
        };
    }

    /// <summary>Starts the slow pass on the newly shown layer; the old layer keeps its pose while it fades out.</summary>
    private void StartMotion(Image layer, string seed)
    {
        StopMotion(layer);
        _moving = layer;
        _motionPending = !MotionAllowed;
        if (_motionPending) return;
        try { RunMotion(layer, seed); }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion", ex); }
    }

    private void RunMotion(Image layer, string seed)
    {

        var visual = ElementCompositionPreview.GetElementVisual(layer);
        var size = new Vector2((float)Math.Max(ActualWidth, 1), (float)Math.Max(ActualHeight, 1));
        visual.CenterPoint = new Vector3(size / 2, 0);

        // Direction and length from the game id, so a game always moves the same way.
        var h = Fnv(seed);
        var dx = ((h & 1) == 0 ? 1 : -1) * size.X * 0.025f;
        var dy = ((h & 2) == 0 ? 1 : -1) * size.Y * 0.02f;
        var duration = TimeSpan.FromSeconds(22 + h % 8); // 22–29 s

        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.3f, 0f), new Vector2(0.7f, 1f));
        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0f, Vector3.One);
        scale.InsertKeyFrame(1f, new Vector3(MaxScale, MaxScale, 1f), ease);
        scale.Duration = duration;
        // The drift stays inside the 4% the zoom adds on each side, so no edge ever shows.
        var drift = compositor.CreateVector3KeyFrameAnimation();
        drift.InsertKeyFrame(0f, Vector3.Zero);
        drift.InsertKeyFrame(1f, new Vector3(dx, dy, 0f), ease);
        drift.Duration = duration;

        visual.StartAnimation("Scale", scale);
        visual.StartAnimation("Translation", drift);
    }

    private void StopMotion(Image layer)
    {
        if (!_motionSetUp || _motionBroken) return;
        try { ResetVisual(layer); }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion (stop)", ex); }
    }

    private static void ResetVisual(Image layer)
    {
        var visual = ElementCompositionPreview.GetElementVisual(layer);
        visual.StopAnimation("Scale");
        visual.StopAnimation("Translation");
        visual.Scale = Vector3.One;
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
    }

    /// <summary>Pauses or resumes the running pass (it resumes where it left off, so nothing jumps).</summary>
    private void UpdateMotion()
    {
        if (_moving is not { } layer || !_motionSetUp || _motionBroken) return;
        try { UpdateMotion(layer); }
        catch (Exception ex) { _motionBroken = true; CrashLog.Write("Backdrop motion (pause)", ex); }
    }

    private void UpdateMotion(Image layer)
    {
        var visual = ElementCompositionPreview.GetElementVisual(layer);
        var scale = visual.TryGetAnimationController("Scale");
        var drift = visual.TryGetAnimationController("Translation");
        if (scale is null && drift is null)
        {
            // Never started (motion was off when it was shown): start now if allowed.
            if (_motionPending && MotionAllowed && _shownId is not null && layer.Opacity > 0) StartMotion(layer, _shownId);
            return; // or the pass already finished: it stays where it ended

        }
        if (MotionAllowed) { scale?.Resume(); drift?.Resume(); }
        else { scale?.Pause(); drift?.Pause(); }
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
