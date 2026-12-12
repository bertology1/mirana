using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.System.Power;

namespace GameAtlas.App.Controls;

/// <summary>
/// #278: a low band of soft smoke in the page colour just above Home's prompts, drifting slowly sideways. A ready-made
/// tileable texture (Assets/Smoke.png, made by scripts/generate-smoke.py, its top already eased out), 170 px tall, under
/// the left shadow so the wisps sink into it on the left. Copies of the tile side by side in one container visual, and
/// the container moves one tile to the left every 40 s with a compositor animation, forever: no work on the UI thread.
/// It drifts only when plugged in; on battery, with Reduce motion, on another page, while idle (the screen about to
/// dim) and while a game runs it stops where it is. Settings › Appearance › Bottom shadow › Smooth removes it.
/// </summary>
public sealed partial class Backdrop
{
    public const double SmokeHeight = 170;
    private static readonly TimeSpan SmokeLoop = TimeSpan.FromSeconds(40);

    private ContainerVisual? _smoke;
    private LoadedImageSurface? _smokeSurface;
    private BottomShadow _bottomShadow = BottomShadow.Smoke;
    private bool _smokeBroken;
    private bool _smokeRunning;
    private float _smokeTile;

    /// <summary>Settings › Appearance › Bottom shadow (#278): Smoke (default) or Smooth (the plain fade only).</summary>
    public BottomShadow BottomShadow
    {
        get => _bottomShadow;
        set
        {
            _bottomShadow = value;
            UpdateSmoke();
        }
    }

    private bool SmokeShown => _bottomShadow == BottomShadow.Smoke && !_dimmed && _mode != BackdropMode.Off && !_smokeBroken;

    private bool SmokeMoves => SmokePausedBecause() is null;

    /// <summary>#303: null while it drifts, else why it's still.</summary>
    private string? SmokePausedBecause()
    {
        bool energySaver = false, animationsOff = false;
        try { energySaver = PowerManager.EnergySaverStatus == EnergySaverStatus.On; } catch (Exception) { }
        try { animationsOff = _ui is not null && !_ui.AnimationsEnabled; } catch (Exception) { }
        return SmokeDrift.PausedBecause(SmokeShown, PluggedIn(), Motion.Reduced, energySaver, animationsOff, _active, _idle);
    }

    private string? _smokeLogged = "";

    /// <summary>#303: one line in log.txt each time the smoke starts or stops, with the reason.</summary>
    private void NoteSmoke(string? why)
    {
        if (why == _smokeLogged) return;
        _smokeLogged = why;
        CrashLog.Note("Smoke", why is null ? "Drifting" : $"Still: {why}");
    }

    private static bool PluggedIn()
    {
        try
        {
            // No battery (a desktop) or charging/plugged in.
            return PowerManager.BatteryStatus == BatteryStatus.NotPresent || PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent;
        }
        catch (Exception) { return false; }
    }

    private void SetupSmoke()
    {
        try
        {
            var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            PowerManager.PowerSupplyStatusChanged += (_, _) => dispatcher.TryEnqueue(UpdateSmoke);
            PowerManager.BatteryStatusChanged += (_, _) => dispatcher.TryEnqueue(UpdateSmoke);
        }
        catch (Exception ex) { CrashLog.Write("Smoke (power)", ex); }
        SmokeHost.SizeChanged += (_, _) => { if (_smoke is not null) LayoutSmoke(); };
        UpdateSmoke();
    }

    private void BuildSmoke()
    {
        var compositor = ElementCompositionPreview.GetElementVisual(SmokeHost).Compositor;
        _smokeSurface = LoadedImageSurface.StartLoadFromUri(new Uri("ms-appx:///Assets/Smoke.png"));
        _smokeSurface.LoadCompleted += (_, e) =>
        {
            if (e.Status != LoadedImageSourceLoadStatus.Success) { _smokeBroken = true; CrashLog.Note("Smoke", $"texture: {e.Status}"); UpdateSmoke(); return; }
            LayoutSmoke();
        };
        _smoke = compositor.CreateContainerVisual();
        ElementCompositionPreview.SetElementChildVisual(SmokeHost, _smoke);
    }

    /// <summary>Enough copies of the tile, at 170 px tall, to cover the width plus one tile for the drift.</summary>
    private void LayoutSmoke()
    {
        if (_smoke is null || _smokeSurface is null) return;
        var size = _smokeSurface.DecodedSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        var compositor = _smoke.Compositor;
        var height = (float)SmokeHeight;
        var tile = (float)(size.Width * SmokeHeight / size.Height);
        var copies = (int)Math.Ceiling(Math.Max(SmokeHost.ActualWidth, 1) / tile) + 1;
        if (Math.Abs(tile - _smokeTile) < 0.5f && _smoke.Children.Count == copies) return;
        _smokeTile = tile;
        _smoke.Children.RemoveAll();
        var brush = compositor.CreateSurfaceBrush(_smokeSurface);
        brush.Stretch = CompositionStretch.Fill;
        for (var i = 0; i < copies; i++)
        {
            var sprite = compositor.CreateSpriteVisual();
            sprite.Brush = brush;
            sprite.Size = new Vector2(tile, height);
            sprite.Offset = new Vector3(i * tile, 0, 0);
            _smoke.Children.InsertAtTop(sprite);
        }
        _smokeRunning = false;
        UpdateSmoke();
    }

    private void UpdateSmoke()
    {
        if (!_motionSetUp) return;
        try
        {
            SmokeHost.Visibility = SmokeShown ? Visibility.Visible : Visibility.Collapsed;
            if (!SmokeShown) { PauseSmoke(); return; }
            if (_smoke is null) { BuildSmoke(); return; }
            if (_smokeTile <= 0) return;
            var why = SmokePausedBecause();
            NoteSmoke(why);
            if (why is null) ResumeSmoke(); else PauseSmoke();
        }
        catch (Exception ex) { _smokeBroken = true; SmokeHost.Visibility = Visibility.Collapsed; CrashLog.Write("Smoke", ex); }
    }

    /// <summary>
    /// #303: starts the drift, or carries on with it. A paused drift is started afresh at the point it stopped, rather
    /// than resumed: after sleep, a hidden host or a game in front, the compositor can drop or stall the old animation,
    /// and resuming that left the smoke standing still for good.
    /// </summary>
    private void ResumeSmoke()
    {
        if (_smoke is null) return;
        var old = _smoke.TryGetAnimationController("Offset");
        if (_smokeRunning && old is not null && !_smokePaused) return; // already drifting
        var progress = old?.Progress ?? _smokeProgress;
        if (old is not null) _smoke.StopAnimation("Offset");
        var compositor = _smoke.Compositor;
        var drift = compositor.CreateVector3KeyFrameAnimation();
        drift.InsertKeyFrame(0f, Vector3.Zero, compositor.CreateLinearEasingFunction());
        drift.InsertKeyFrame(1f, new Vector3(-_smokeTile, 0, 0), compositor.CreateLinearEasingFunction());
        drift.Duration = SmokeLoop;
        drift.IterationBehavior = AnimationIterationBehavior.Forever;
        _smoke.StartAnimation("Offset", drift);
        if (_smoke.TryGetAnimationController("Offset") is { } controller && progress is > 0f and < 1f)
        {
            try { controller.Progress = progress; } catch (Exception) { } // a jump back to the start is fine
        }
        _smokeRunning = true;
        _smokePaused = false;
    }

    private bool _smokePaused;
    private float _smokeProgress;

    private void PauseSmoke()
    {
        if (_smoke?.TryGetAnimationController("Offset") is not { } controller) return;
        try { _smokeProgress = controller.Progress; } catch (Exception) { }
        controller.Pause();
        _smokePaused = true;
    }
}
