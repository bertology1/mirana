using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Services;
using Windows.Foundation;

namespace GameAtlas.App;

/// <summary>
/// The launch transition (#32): the selected tile flies into the splash's cover card while the page fades and the
/// backdrop dims, then the logo and status slide in. Everything runs on the compositor alongside the launch; the
/// launch itself is never delayed. B flies the cover back to its tile; when the game takes focus the splash fades
/// to black and stops. With Reduce motion (or Windows' animations off) it's a 200 ms crossfade.
/// </summary>
public sealed partial class MainWindow
{
    // Timings from the spec, in ms from A.
    private static readonly TimeSpan T80 = TimeSpan.FromMilliseconds(80);
    private static readonly TimeSpan PageFade = TimeSpan.FromMilliseconds(160);   // 80–240
    private static readonly TimeSpan Flight = TimeSpan.FromMilliseconds(440);     // 80–520
    private static readonly TimeSpan DimIn = TimeSpan.FromMilliseconds(260);      // 80–340
    private static readonly TimeSpan InfoDelay = TimeSpan.FromMilliseconds(380);  // 380–640
    private static readonly TimeSpan InfoIn = TimeSpan.FromMilliseconds(260);
    private static readonly TimeSpan RingAt = TimeSpan.FromMilliseconds(640);
    private static readonly TimeSpan FlyBack = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ToBlack = TimeSpan.FromMilliseconds(280);
    private static readonly TimeSpan Crossfade = TimeSpan.FromMilliseconds(200);
    private const float DimLevel = 0.55f;

    private FrameworkElement? _launchSource;
    private bool _launchFailed;
    private bool _leaving;
    private int _splashRun;

    /// <summary>The tile the launch starts from, on the current page.</summary>
    private FrameworkElement? LaunchSource(Game game)
    {
        if (ReferenceEquals(_current, Home)) return Home.TileFor(game);
        if (ReferenceEquals(_current, Library)) return Library.TileFor(game);
        return null;
    }

    private void StartSplash(Game game, FrameworkElement? source)
    {
        try { ShowSplash(game, source); }
        catch (Exception ex)
        {
            CrashLog.Write("Launch transition", ex); // never let the animation stop the launch
            ResetLaunchVisuals();
            Splash.Visibility = Visibility.Visible;
        }
    }

    private void ShowSplash(Game game, FrameworkElement? source)
    {
        var run = ++_splashRun;
        _launchFailed = false;
        _leaving = false;
        _launchSource = source;

        SplashTitle.Text = game.Title;
        SplashTitle.Visibility = Visibility.Visible;
        SplashLogo.Source = null;
        SetSplashStatus(game);
        SplashHint.Text = "B  Back to Game Atlas";
        SplashRing.Visibility = Visibility.Visible;
        SplashRing.IsActive = false; // starts at 640 ms

        // The backdrop already shows this game's art on Home: keep it in place, just dim it. Elsewhere, bring the
        // game's own art in over a plain background.
        var backdropShowsIt = ReferenceEquals(_current, Home) && _settings.Backdrop != BackdropMode.Off && Home.Selected?.Id == game.Id;
        SplashBase.Visibility = backdropShowsIt ? Visibility.Collapsed : Visibility.Visible;
        SplashHero.Source = null;
        SplashBlur.Source = null;

        // The cover card starts as the tile's own image, so the hand-off doesn't flicker.
        var tile = source as GameTile;
        SplashCover.Source = tile?.CoverSource;
        SplashCoverFace.Background = tile?.CardFill ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        SplashCoverTitle.Text = game.Title;
        SplashCoverTitle.FontFamily = TypeScale.DisplayFont;
        SplashCoverTitle.Visibility = SplashCover.Source is null ? Visibility.Visible : Visibility.Collapsed;
        var card = Math.Round(Math.Clamp(Splash.ActualHeight > 0 ? Splash.ActualHeight * 0.57 : 620, 300, 620));
        SplashCoverCard.Width = SplashCoverCard.Height = card;
        // Reported on 0.20: the art lost the drop shadow it has on Home. It keeps the tile's resting shadow, scaled up
        // with the art (a 300 px tile landing on a 600 px card gets twice the offset and blur).
        SizeSplashShadow(card, card / (tile is { ActualWidth: > 0 } t ? t.ActualWidth : 300));

        Splash.Visibility = Visibility.Visible;
        Backdrop.SetActive(false);
        Splash.UpdateLayout(); // outside any layout pass: from an input handler

        if (Motion.Allowed) Fly(source, backdropShowsIt);
        else Fade();

        _ = LoadSplashArtAsync(game, run, backdropShowsIt, (int)card);
        var ring = _dispatcher.CreateTimer();
        ring.Interval = Motion.Allowed ? RingAt : Crossfade;
        ring.IsRepeating = false;
        ring.Tick += (_, _) => { if (run == _splashRun && _launching && !_launchFailed) SplashRing.IsActive = true; };
        ring.Start();
    }

    private LayerVisual? _splashShadowLayer;
    private DropShadow? _splashShadow;
    private ShapeVisual? _splashShadowShape;
    private CompositionRoundedRectangleGeometry? _splashShadowGeometry;

    /// <summary>
    /// The cover card's drop shadow: the same as a resting tile's (black, offset 8, blur 24, 50 %, cast from the rounded
    /// card), times <paramref name="scale"/>. Built once; a layer bigger than the card by the shadow's reach, as on the
    /// tiles (#72), so it isn't clipped. Cosmetic only: a failure leaves the card without it.
    /// </summary>
    private void SizeSplashShadow(double card, double scale)
    {
        try
        {
            scale = Math.Clamp(scale, 1, 4);
            if (_splashShadowLayer is null)
            {
                var c = ElementCompositionPreview.GetElementVisual(SplashCoverShadow).Compositor;
                _splashShadowGeometry = c.CreateRoundedRectangleGeometry();
                var fill = c.CreateSpriteShape(_splashShadowGeometry);
                fill.FillBrush = c.CreateColorBrush(Microsoft.UI.Colors.Black);
                _splashShadowShape = c.CreateShapeVisual();
                _splashShadowShape.Shapes.Add(fill);
                _splashShadowLayer = c.CreateLayerVisual();
                _splashShadowLayer.Children.InsertAtTop(_splashShadowShape);
                _splashShadow = c.CreateDropShadow();
                _splashShadow.Color = Microsoft.UI.Colors.Black;
                _splashShadow.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
                _splashShadowLayer.Shadow = _splashShadow;
                ElementCompositionPreview.SetElementChildVisual(SplashCoverShadow, _splashShadowLayer);
            }
            var reach = (float)(GameTile.ShadowReach * scale);
            var size = new Vector2((float)card);
            _splashShadowGeometry!.CornerRadius = new Vector2(16);
            _splashShadowGeometry.Size = size;
            _splashShadowShape!.Size = size;
            _splashShadowShape.Offset = new Vector3(reach, reach, 0);
            _splashShadowLayer.Size = size + new Vector2(2 * reach);
            _splashShadowLayer.Offset = new Vector3(-reach, -reach, 0);
            _splashShadow!.Offset = new Vector3(0, (float)(8 * scale), 0);
            _splashShadow.BlurRadius = (float)(24 * scale);
            _splashShadow.Opacity = 0.5f;
        }
        catch (Exception ex) { CrashLog.Write("Splash shadow", ex); }
    }

    private void Fly(FrameworkElement? source, bool backdropShowsIt)
    {
        var c = Vis(Splash).Compositor;
        var ease = Motion.Ease(c);

        // The page and top bar fade and drop 16 px (80–240 ms).
        PageMotion(0, 16, PageFade, T80);
        // The backdrop dims (80–340 ms); elsewhere the plain base comes in with it.
        Animate(SplashDim, "Opacity", 0f, DimLevel, DimIn, T80, ease);
        if (!backdropShowsIt) Animate(SplashBase, "Opacity", 0f, 1f, DimIn, T80, ease);
        // Logo and status: fade in and slide 24 px from the left (380–640 ms).
        Animate(SplashInfo, "Opacity", 0f, 1f, InfoIn, InfoDelay, ease);
        Animate(SplashInfo, "Translation", new Vector3(-24, 0, 0), Vector3.Zero, InfoIn, InfoDelay, ease);
        Animate(SplashHint, "Opacity", 0f, 0.8f, InfoIn, InfoDelay, ease);

        // The tile flies into the card (80–520 ms). Without a tile on screen (Search), the card just fades in.
        var from = Bounds(source);
        var to = Bounds(SplashCoverCard);
        if (from is { } f && to is { } t && t.Width > 0)
        {
            var scale = (float)(f.Width / t.Width);
            var start = new Vector3((float)(f.X - t.X), (float)(f.Y - t.Y), 0);
            Vis(SplashCoverCard).CenterPoint = Vector3.Zero;
            Animate(SplashCoverCard, "Opacity", 1f, 1f, Flight, TimeSpan.Zero, ease);
            Animate(SplashCoverCard, "Translation", start, Vector3.Zero, Flight, T80, ease);
            Animate(SplashCoverCard, "Scale", new Vector3(scale, scale, 1), Vector3.One, Flight, T80, ease);
            source!.Opacity = 0; // the tile is "in flight"
        }
        else
        {
            Animate(SplashCoverCard, "Opacity", 0f, 1f, DimIn, InfoDelay, ease);
        }
    }

    /// <summary>Reduce motion: one 200 ms crossfade, no flight or slides.</summary>
    private void Fade()
    {
        var c = Vis(Splash).Compositor;
        SetStatic(SplashDim, DimLevel);
        SetStatic(SplashBase, 1);
        SetStatic(SplashInfo, 1);
        SetStatic(SplashHint, 0.8f);
        SetStatic(SplashCoverCard, 1);
        Animate(Splash, "Opacity", 0f, 1f, Crossfade, TimeSpan.Zero, c.CreateLinearEasingFunction());
        PageMotion(0, 0, Crossfade, TimeSpan.Zero);
    }

    /// <summary>The sharper cover, the logo and (away from Home) the game's own art, as they arrive.</summary>
    private async Task LoadSplashArtAsync(Game game, int run, bool backdropShowsIt, int card)
    {
        try
        {
            var cover = await ImageLoader.LoadAsync(game.Art.Tile ?? game.Art.Cover, card);
            if (run != _splashRun || !_launching) return;
            if (cover is not null)
            {
                SplashCover.Source = cover;
                SplashCoverTitle.Visibility = Visibility.Collapsed;
            }
            if (!backdropShowsIt)
            {
                var width = (int)Math.Clamp(Splash.ActualWidth > 0 ? Splash.ActualWidth : 1920, 1280, 3840);
                var hero = await ImageLoader.LoadAsync(game.Art.Hero, width);
                if (run != _splashRun || !_launching) return;
                if (hero is not null)
                {
                    SplashHero.Source = hero;
                    if (Motion.Allowed) Animate(SplashHero, "Opacity", 0f, 1f, DimIn, TimeSpan.Zero, Motion.Ease(Vis(SplashHero).Compositor));
                }
                else
                {
                    SplashBlur.Source = await ImageLoader.LoadAsync(game.Art.Cover, 40); // tiny decode, stretched: blurred
                }
            }
            var logo = await ImageLoader.LoadAsync(game.Art.TitleLogo, 520);
            if (run != _splashRun || !_launching || logo is null) return;
            SplashLogo.Source = logo;
            SplashTitle.Visibility = Visibility.Collapsed;
            logo.ImageFailed += (_, _) => { SplashLogo.Source = null; SplashTitle.Visibility = Visibility.Visible; };
        }
        catch (Exception ex) { CrashLog.Write("Splash art", ex); }
    }

    /// <summary>"Starting via" and the store's logo, never its name (#38).</summary>
    private void SetSplashStatus(Game game)
    {
        SplashStatus.Text = LaunchErrors.Status(game);
        var via = LaunchErrors.Via(game);
        SplashVia.Content = via is { } store ? StoreIcons.Logo(store, 28) : null;
        SplashVia.Visibility = via is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetSplashStatus(string text)
    {
        SplashStatus.Text = text;
        SplashVia.Content = null;
        SplashVia.Visibility = Visibility.Collapsed;
    }

    /// <summary>The launch failed: the cover stays and the status line says why; A or B goes back.</summary>
    private void ShowLaunchError(string message)
    {
        _launchFailed = true;
        _splashTimer.Stop();
        SplashRing.IsActive = false;
        SplashRing.Visibility = Visibility.Collapsed;
        SetSplashStatus(message);
        SplashHint.Text = "A  Back";
    }

    /// <summary>B: the cover flies back into its tile (300 ms) and the page returns; the game keeps starting.</summary>
    private void LeaveSplash()
    {
        if (_leaving) return;
        _leaving = true;
        CrashLog.Note("Launch", "B: leaving the splash");
        var run = _splashRun;
        var to = Bounds(_launchSource);
        if (!Motion.Allowed || to is null || SplashCoverCard.ActualWidth <= 0)
        {
            EndLaunch();
            return;
        }
        var c = Vis(Splash).Compositor;
        var ease = Motion.Ease(c);
        var batch = c.CreateScopedBatch(CompositionBatchTypes.Animation);
        var rest = RestingBounds(SplashCoverCard);
        var scale = (float)(to.Value.Width / rest.Width);
        Vis(SplashCoverCard).CenterPoint = Vector3.Zero;
        Animate(SplashCoverCard, "Translation", null, new Vector3((float)(to.Value.X - rest.X), (float)(to.Value.Y - rest.Y), 0), FlyBack, TimeSpan.Zero, ease);
        Animate(SplashCoverCard, "Scale", null, new Vector3(scale, scale, 1), FlyBack, TimeSpan.Zero, ease);
        foreach (var e in new UIElement[] { SplashInfo, SplashHint, SplashDim, SplashBase })
            Animate(e, "Opacity", null, 0f, FlyBack, TimeSpan.Zero, ease);
        PageMotion(1, 0, FlyBack, TimeSpan.Zero);
        batch.End();
        batch.Completed += (_, _) => _dispatcher.TryEnqueue(() => { if (run == _splashRun && _launching) EndLaunch(); });
    }

    /// <summary>The game has focus: fade to black (280 ms), then remove the splash so nothing renders.</summary>
    private void FadeOutSplash()
    {
        if (Splash.Visibility != Visibility.Visible || !Motion.Allowed)
        {
            EndLaunch();
            return;
        }
        var run = _splashRun;
        var c = Vis(Splash).Compositor;
        var batch = c.CreateScopedBatch(CompositionBatchTypes.Animation);
        Animate(SplashDim, "Opacity", null, 1f, ToBlack, TimeSpan.Zero, c.CreateLinearEasingFunction());
        batch.End();
        batch.Completed += (_, _) => _dispatcher.TryEnqueue(() => { if (run == _splashRun && _launching) EndLaunch(); });
    }

    private void EndLaunch()
    {
        _launching = false;
        _launchFailed = false;
        _leaving = false;
        _splashRun++;
        _splashTimer.Stop();
        SplashRing.IsActive = false; // a hidden but active ProgressRing still animates
        Splash.Visibility = Visibility.Collapsed;
        SplashHero.Source = null; // let the decoded images go
        SplashLogo.Source = null;
        SplashBlur.Source = null;
        SplashCover.Source = null;
        ResetLaunchVisuals();
        Backdrop.SetActive(_windowActive);
        // Once more after XAML's next frame: the page must never stay hidden behind a finished launch.
        _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_launching) return;
            var page = Pages.Opacity;
            var bar = TopBar.Opacity;
            CrashLog.Note("Launch", $"ended; page opacity {page:0.##}, top bar {bar:0.##}, splash {Splash.Visibility}");
            if (page < 1 || bar < 1) ResetLaunchVisuals();
        });
    }

    /// <summary>Everything the transition touched back to rest: the page, the top bar, the tile and the splash parts.</summary>
    private void ResetLaunchVisuals()
    {
        // The page and top bar: a XAML storyboard, stopped and put back (#32: a composition reset didn't hold on them).
        _pageMotion?.Stop();
        _pageMotion = null;
        foreach (var e in new FrameworkElement[] { Pages, TopBar, Sidebar })
        {
            e.Opacity = 1;
            if (e.RenderTransform is TranslateTransform t) t.Y = 0;
        }
        foreach (var e in new UIElement[] { Splash, SplashDim, SplashBase, SplashInfo, SplashHint, SplashCoverCard, SplashHero })
        {
            try
            {
                var v = Vis(e);
                v.StopAnimation("Opacity");
                v.StopAnimation("Scale");
                v.StopAnimation("Translation");
                v.Opacity = 1;
                v.Scale = Vector3.One;
                ElementCompositionPreview.SetIsTranslationEnabled(e, true);
                v.Properties.InsertVector3("Translation", Vector3.Zero);
            }
            catch (Exception) { }
        }
        if (_launchSource is not null) _launchSource.Opacity = 1;
        _launchSource = null;
    }

    private static Visual Vis(UIElement e) => ElementCompositionPreview.GetElementVisual(e);

    private Storyboard? _pageMotion;

    /// <summary>Fades the page and top bar to <paramref name="opacity"/> and moves them to <paramref name="y"/>, from where they are.</summary>
    private void PageMotion(double opacity, double y, TimeSpan duration, TimeSpan delay)
    {
        _pageMotion?.Pause();
        var board = new Storyboard();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var e in new FrameworkElement[] { Pages, TopBar, Sidebar })
        {
            if (e.RenderTransform is not TranslateTransform) e.RenderTransform = new TranslateTransform();
            var fade = new DoubleAnimation { To = opacity, Duration = duration, BeginTime = delay, EasingFunction = ease };
            Storyboard.SetTarget(fade, e);
            Storyboard.SetTargetProperty(fade, "Opacity");
            board.Children.Add(fade);
            var move = new DoubleAnimation { To = y, Duration = duration, BeginTime = delay, EasingFunction = ease };
            Storyboard.SetTarget(move, e.RenderTransform);
            Storyboard.SetTargetProperty(move, "Y");
            board.Children.Add(move);
        }
        _pageMotion = board;
        board.Begin();
    }

    private static void SetStatic(UIElement e, float opacity)
    {
        var v = Vis(e);
        v.StopAnimation("Opacity");
        v.Opacity = opacity;
    }

    /// <summary>Starts a keyframe animation; a null start continues from the current value.</summary>
    private static void Animate(UIElement e, string property, float? from, float to, TimeSpan duration, TimeSpan delay, CompositionEasingFunction ease)
    {
        var v = Vis(e);
        var a = v.Compositor.CreateScalarKeyFrameAnimation();
        if (from is { } f) a.InsertKeyFrame(0f, f);
        a.InsertKeyFrame(1f, to, ease);
        a.Duration = duration;
        a.DelayTime = delay;
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        v.StartAnimation(property, a);
    }

    private static void Animate(UIElement e, string property, Vector3? from, Vector3 to, TimeSpan duration, TimeSpan delay, CompositionEasingFunction ease)
    {
        var v = Vis(e);
        if (property == "Translation") ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        var a = v.Compositor.CreateVector3KeyFrameAnimation();
        if (from is { } f) a.InsertKeyFrame(0f, f);
        a.InsertKeyFrame(1f, to, ease);
        a.Duration = duration;
        a.DelayTime = delay;
        a.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        v.StartAnimation(property, a);
    }

    /// <summary>An element's on-screen rectangle relative to the splash, or null when it isn't laid out.</summary>
    private Rect? Bounds(FrameworkElement? e)
    {
        if (e is null || e.ActualWidth <= 0 || e.XamlRoot is null) return null;
        try { return e.TransformToVisual(Splash).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight)); }
        catch (Exception) { return null; }
    }

    /// <summary>The card's layout rectangle, ignoring the composition transform it's animating with.</summary>
    private Rect RestingBounds(FrameworkElement card)
    {
        // TransformToVisual reports the layout position; the composition translation and scale aren't part of it.
        var origin = card.TransformToVisual(Splash).TransformPoint(new Point(0, 0));
        return new Rect(origin.X, origin.Y, card.ActualWidth, card.ActualHeight);
    }
}
