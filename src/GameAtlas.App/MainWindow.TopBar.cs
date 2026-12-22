using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using Windows.UI;
using TextShadow = GameAtlas.App.Controls.TextShadow;

namespace GameAtlas.App;

/// <summary>
/// The top bar (#20): sections on the left (LB Home · Library RB) with a 3 px Ultraviolet underline that glides to the active
/// one, and Wi-Fi, battery, clock and avatar on the right in tabular figures. Section switches slide the new screen
/// in by 40 px over 220 ms (#25).
/// </summary>
public sealed partial class MainWindow
{
    private void SetupTopBar()
    {
        TabUnderline.Width = 100;
        TabUnderline.TranslationTransition = new Vector3Transition { Duration = Motion.Section };
        TabUnderline.ScaleTransition = new Vector3Transition { Duration = Motion.Section };
        HomeTab.SizeChanged += (_, _) => UpdateTabs();
        LibraryTab.SizeChanged += (_, _) => UpdateTabs();
        AppsTab.SizeChanged += (_, _) => UpdateTabs();
        AnalyticsTab.SizeChanged += (_, _) => UpdateTabs();
        StyleTopBar();
        TextShadow.Attach(ClockText, ClockShadow); // #355
        TextShadow.Attach(BatteryText, BatteryShadow);
        TypeScale.Changed += () => { StyleTopBar(); UpdateTabs(); };
        Shell.SizeChanged += (_, _) => PlaceTopBar();
        TopBar.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 0.5) PlaceTopBar(); };
    }

    /// <summary>
    /// #152: one place on every page. The bar is a 48 px band 24 px from the top with 64 px sides (at 1080p, scaled
    /// with the window's height; <see cref="PageLayout"/>), so the section tabs sit at the same spot on Home, Library,
    /// Apps and For You, lined up with each page's content margin. The pages start under the bar.
    /// </summary>
    private Windows.Foundation.Size _dockCheckedAt;

    private void PlaceTopBar()
    {
        if (Shell.XamlRoot is null) return;
        TypeScale.SetRasterScale(Shell.XamlRoot.RasterizationScale); // pixel fonts snap to whole screen pixels (#82)
        var size = Shell.XamlRoot.Size;
        if (size.Width <= 0) return;
        PageLayout.Update(size.Height);
        if (size != _dockCheckedAt) { _dockCheckedAt = size; DockState.Update(_hwnd); } // #371: docking changes the resolution
        var top = PageLayout.TabsTop;
        var side = _current switch
        {
            ArtPickerView or SettingsView => size.Width < 1500 ? 40 : 64,
            _ => PageLayout.Margin,
        };
        TopBar.Padding = new Thickness(side, top, side, 0);
        TopBar.Height = PageLayout.BarBottom;
        // The picker's title (#56) and Settings' title (#57) sit in the top bar's row, where Home and Library sit.
        var band = PageLayout.BarBottom;
        ArtPicker.Margin = new Thickness(0, -band, 0, 0);
        Settings.Margin = new Thickness(0, -band, 0, 0);
        Settings.SetTitleBand(band, top, 0);
    }

    private void StyleTopBar()
    {
        foreach (var tab in SectionTabs) TypeScale.Style(tab, TypeScale.SectionToken);
        foreach (var t in new[] { ClockText, BatteryText })
        {
            t.FontFamily = TypeScale.UiFont;
            t.FontSize = TypeScale.Scaled(22); // #355: 22 px semibold, readable over bright art
            TypeScale.Tabular(t);
        }
    }

    private bool IsSection(IInputView view) => view is HomeView or LibraryView or AppsView or AnalyticsView;

    private TextBlock[] SectionTabs => [HomeTab, LibraryTab, AppsTab, AnalyticsTab];

    /// <summary>Inactive section tabs (#152): #AEB8C4.</summary>
    private static readonly Color InactiveTab = Color.FromArgb(255, 0xAE, 0xB8, 0xC4);

    /// <summary>The sections in tab order: Home · Library · Apps (#73) · Analytics (#76).</summary>
    private IInputView[] Sections => [Home, Library, Apps, Analytics];

    /// <summary>Active tab in the primary colour, the others #9AA6B5; the underline glides under the active one.</summary>
    private void UpdateTabs()
    {
        var visible = IsSection(_current);
        Tabs.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) return;
        var active = _current switch { LibraryView => LibraryTab, AppsView => AppsTab, AnalyticsView => AnalyticsTab, _ => HomeTab };
        foreach (var tab in SectionTabs)
            tab.Foreground = new SolidColorBrush(ReferenceEquals(tab, active) ? TypeScale.Primary : InactiveTab);
        if (active.ActualWidth <= 0) return;
        var x = active.TransformToVisual(Tabs).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        if (TabUnderline.TranslationTransition is { } t) t.Duration = Motion.Allowed ? Motion.Section : TimeSpan.FromMilliseconds(1);
        if (TabUnderline.ScaleTransition is { } s) s.Duration = Motion.Allowed ? Motion.Section : TimeSpan.FromMilliseconds(1);
        TabUnderline.Translation = new Vector3((float)x, 0, 0);
        TabUnderline.Scale = new Vector3((float)(active.ActualWidth / 100), 1, 1);
    }

    /// <summary>LB / RB between Home, Library and Apps. True when used.</summary>
    private bool HandleSectionAction(GameAction action)
    {
        if (action is not (GameAction.LB or GameAction.RB) || !IsSection(_current)) return false;
        var at = Array.IndexOf(Sections, _current);
        var next = at + (action == GameAction.RB ? 1 : -1);
        if (next < 0 || next >= Sections.Length) { _services.Sounds.Play(UiSound.Bump); return true; }
        var target = Sections[next];
        SwitchSection(target);
        return true;
    }

    private void SwitchSection(IInputView target)
    {
        if (ReferenceEquals(target, _current)) return;
        _services.Sounds.Play(UiSound.Page);
        var direction = Array.IndexOf(Sections, target) > Array.IndexOf(Sections, _current) ? 1 : -1;
        _history.Clear(); // sections are peers: B from the Library goes Home, not "back"
        Show(target);
        SlideIn((UIElement)target, direction);
    }

    /// <summary>Fade in and slide 40 px from the side it comes from (#25). Instant with Reduce motion.</summary>
    private static void SlideIn(UIElement view, int direction)
    {
        if (!Motion.Allowed) return;
        try
        {
            ElementCompositionPreview.SetIsTranslationEnabled(view, true);
            var visual = ElementCompositionPreview.GetElementVisual(view);
            var c = visual.Compositor;
            var ease = Motion.Ease(c);
            var move = c.CreateVector3KeyFrameAnimation();
            move.InsertKeyFrame(0, new Vector3(40 * direction, 0, 0));
            move.InsertKeyFrame(1, Vector3.Zero, ease);
            move.Duration = Motion.Section;
            var fade = c.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0, 0);
            fade.InsertKeyFrame(1, 1, ease);
            fade.Duration = Motion.Section;
            visual.StartAnimation("Translation", move);
            visual.StartAnimation("Opacity", fade);
        }
        catch (Exception ex) { CrashLog.Write("Section slide", ex); }
    }

    private void HomeTab_Tapped(object sender, TappedRoutedEventArgs e) => SwitchSection(Home);

    private void LibraryTab_Tapped(object sender, TappedRoutedEventArgs e) => SwitchSection(Library);

    private void AppsTab_Tapped(object sender, TappedRoutedEventArgs e) => SwitchSection(Apps);

    private void AnalyticsTab_Tapped(object sender, TappedRoutedEventArgs e) => SwitchSection(Analytics);

    private void SectionGlyph_Tapped(object sender, TappedRoutedEventArgs e) =>
        HandleSectionAction((sender as FrameworkElement)?.Tag as string == "1" ? GameAction.RB : GameAction.LB);

    /// <summary>Battery colour: amber at 20 % or less when not charging (#20).</summary>
    private static Color BatteryColor(int percent, bool charging) =>
        percent <= 20 && !charging ? Color.FromArgb(255, 0xE8, 0xB9, 0x31) : TypeScale.Primary;

    /// <summary>Y on Home: library search, starting empty with focus on the keyboard.</summary>
    private void OpenSearch()
    {
        Search.Start();
        Open(Search);
    }
}

public sealed partial class MainWindow
{
    // #164: the top bar's two buttons, reached with Up from a page's first row. -1: the page has focus.
    private int _topFocus = -1;

    private void EnterTopBar()
    {
        if (!IsSection(_current)) { _services.Sounds.Play(UiSound.Bump); return; }
        _services.Sounds.Play(UiSound.Move);
        _topFocus = 0;
        Home.SetCovered(true);
        Library.SetCovered(true);
        Controls.HintsBar.SetCovered(true);
        RenderTopBarFocus();
    }

    private void LeaveTopBar()
    {
        if (_topFocus < 0) return;
        _topFocus = -1;
        Home.SetCovered(false);
        Library.SetCovered(false);
        Controls.HintsBar.SetCovered(GameOptions.IsOpen);
        RenderTopBarFocus();
    }

    private void RenderTopBarFocus()
    {
        SettingsCog.BorderThickness = new Thickness(_topFocus == 0 ? 3 : 0);
        // #355: a bare icon like the others; the round fill shows only with focus, so it never reads as a second focus.
        SettingsCog.Background = new SolidColorBrush(_topFocus == 0
            ? Windows.UI.Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF) : Windows.UI.Color.FromArgb(0, 0xFF, 0xFF, 0xFF));
        ProfileButton.BorderThickness = new Thickness(_topFocus == 1 ? 3 : 0);
        if (_topFocus < 0) { TopBarHints.Visibility = Visibility.Collapsed; return; }
        TopBarHints.Visibility = Visibility.Visible;
        TopBarHints.SetHints(("◀▶", "Move"), ("B", "Back"), ("A", _topFocus == 0 ? "Settings" : "Profile"));
    }

    /// <summary>Input while the cog or the picture has focus. True when used.</summary>
    private bool HandleTopBarAction(GameAction action)
    {
        if (_topFocus < 0) return false;
        switch (action)
        {
            case GameAction.Left or GameAction.Right:
                var next = action == GameAction.Left ? 0 : 1;
                _services.Sounds.Play(next == _topFocus ? UiSound.Bump : UiSound.Move);
                _topFocus = next;
                RenderTopBarFocus();
                return true;
            case GameAction.A:
                var cog = _topFocus == 0;
                _services.Sounds.Play(UiSound.Open);
                LeaveTopBar();
                if (cog) Open(Settings); else OpenAvatar();
                return true;
            case GameAction.B or GameAction.Down:
                _services.Sounds.Play(UiSound.Move);
                LeaveTopBar();
                return true;
            case GameAction.Up or GameAction.X or GameAction.Y or GameAction.LT or GameAction.RT:
                _services.Sounds.Play(UiSound.Bump);
                return true;
            default:
                // LB/RB, View and Menu leave the top bar and do what they always do.
                LeaveTopBar();
                return false;
        }
    }

    private void SettingsCog_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        _services.Sounds.Play(UiSound.Open);
        LeaveTopBar();
        Open(Settings);
    }
}
