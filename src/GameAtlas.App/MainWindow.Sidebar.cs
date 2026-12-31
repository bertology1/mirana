using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Navigation;

namespace GameAtlas.App;

/// <summary>
/// #382: the sidebar on Home, Library, Apps, For You and Settings: it replaces the top bar's tabs, cog and picture.
/// LB/RB switch between the pages at the top, in the player's order (#457); a new ◀ on a page's first column moves the focus into it (<see cref="SidebarFocus"/>).
/// It isn't shown on first run, the launch splash or the pause screen, or while a page has a panel of its own open.
/// </summary>
public sealed partial class MainWindow
{
    private void InitSidebar()
    {
        SidebarFocus.Requested += OpenSidebar;
        SidebarFocus.CoverChanged += UpdateSidebar;
        Sidebar.Chosen += item => { if (!InputTaken) ChooseInSidebar(item); };
        UpdateSidebar();
    }

    /// <summary>The main pages, in <see cref="SidebarItem"/>'s order (the player's own is Sidebar.Items).</summary>
    private IInputView[] Sections => [Home, Library, Apps, ForYou, Settings];

    private bool IsSection(IInputView view) => Array.IndexOf(Sections, view) >= 0;

    /// <summary>Something over the pages has the input: a dialog, the terms, the pause screen, a launch, Game options.</summary>
    private bool InputTaken => _dialog is not null || TermsOpen || SteamInstall.IsOpen || UninstallConfirm.IsOpen || Collections.IsOpen ||
        ChooseDisc.IsOpen || QuitAsk.IsOpen || TextSheet.IsOpen || _paused is not null || _launching || GameOptions.IsOpen || GameMenuPanel.IsOpen || ListWindow.IsOpen || ShareOpen;

    private bool ShareOpen => Share.Visibility == Visibility.Visible;

    private bool SidebarShown => IsSection(_current) && !SidebarFocus.IsCovered(_current);

    private void UpdateSidebar()
    {
        if (!SidebarShown) CloseSidebar();
        Sidebar.Visibility = SidebarShown ? Visibility.Visible : Visibility.Collapsed;
        // #473: the sidebar has Wi-Fi, the battery and the time; the top right only on pages without it.
        TopStatus.Visibility = TopScrim.Visibility = IsSection(_current) ? Visibility.Collapsed : Visibility.Visible;
        if (IsSection(_current)) Sidebar.SetCurrent((SidebarItem)Array.IndexOf(Sections, _current));
    }

    private void ShowSidebarStatus()
    {
        var (time, half) = AppSidebar.Clock(DateTime.Now, System.Globalization.CultureInfo.CurrentCulture);
        var battery = BatteryPanel.Visibility == Visibility.Visible;
        var spoken = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(BatteryPanel);
        Sidebar.SetStatus(new(NetworkIcon.Visibility == Visibility.Visible ? NetworkIcon.Glyph : null, NetworkIcon.Opacity, ToolTipService.GetToolTip(NetworkIcon) as string ?? "",
            battery ? BatteryIcon.Glyph : null, BatteryText.Text, BatteryIcon.Foreground, spoken is { Length: > 0 } ? spoken : $"Battery {BatteryText.Text}", time, half));
    }

    private void PlaceSidebar()
    {
        const double k = PageLayout.Scale;
        Sidebar.SetScale(k);
        Sidebar.Margin = new Thickness(PageLayout.SidebarLeft, Math.Round(AppSidebar.Top * k), 0, Math.Round(AppSidebar.Bottom * k));
    }

    private void OpenSidebar()
    {
        if (!SidebarShown || InputTaken) { _services.Sounds.Play(UiSound.Bump); return; }
        _services.Sounds.Play(UiSound.Move);
        Sidebar.Open(true);
        CoverPage(true);
        RenderSidebar();
    }

    private void CloseSidebar()
    {
        if (!Sidebar.IsOpen) return;
        Sidebar.Open(false);
        CoverPage(false);
        RenderSidebar();
    }

    /// <summary>The page keeps its place with a faint outline, and its prompts go, while the sidebar has the focus.</summary>
    private void CoverPage(bool covered)
    {
        Home.SetCovered(covered || GameOptions.IsOpen);
        Library.SetCovered(covered || GameOptions.IsOpen);
        ForYou.SetCovered(covered || GameOptions.IsOpen);
        HintsBar.SetCovered(covered || GameOptions.IsOpen);
    }

    private void RenderSidebar()
    {
        var open = Sidebar.IsOpen;
        SidebarScrim.IsHitTestVisible = open;
        SidebarHints.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open) SidebarHints.SetHints(("B", "Back"), ("A", SidebarOpens()));
    }

    /// <summary>What A does: in the Library, its own icon shows the categories (#383).</summary>
    private string SidebarOpens() => Sidebar.Focused == SidebarItem.Library && ReferenceEquals(_current, Library) ? "Categories" : AppSidebar.Opens(Sidebar.Focused);

    /// <summary>Input while the sidebar is open. True when used; B and ▶ always leave it.</summary>
    private bool HandleSidebarAction(GameAction action)
    {
        if (!Sidebar.IsOpen) return false;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                _services.Sounds.Play(Sidebar.Move(action == GameAction.Up ? -1 : 1) ? UiSound.Move : UiSound.Bump);
                RenderSidebar();
                return true;
            case GameAction.A: ChooseInSidebar(Sidebar.Focused); return true;
            case GameAction.B or GameAction.Right:
                _services.Sounds.Play(UiSound.Back);
                CloseSidebar();
                return true;
            case GameAction.Left or GameAction.X or GameAction.Y or GameAction.LT or GameAction.RT:
                if (!InputRouter.IsRepeat) _services.Sounds.Play(UiSound.Bump);
                return true;
            default:
                CloseSidebar(); // LB/RB and View do what they always do
                return false;
        }
    }

    /// <summary>A, a tap or a click on an item.</summary>
    private void ChooseInSidebar(SidebarItem item)
    {
        var target = item == SidebarItem.Profile ? null : Sections[(int)item];
        CloseSidebar();
        if (target is null) { _services.Sounds.Play(UiSound.Open); OpenAvatar(); }
        else if (!ReferenceEquals(target, _current)) SwitchSection(target);
        else if (ReferenceEquals(target, Library)) Library.OpenCategories(); // #383
        else _services.Sounds.Play(UiSound.Back); // already there: back to the page
    }

    /// <summary>LB / RB: the page before or after. True when used.</summary>
    private bool HandleSectionAction(GameAction action)
    {
        if (action is not (GameAction.LB or GameAction.RB) || !IsSection(_current)) return false;
        StepPage(action == GameAction.RB ? 1 : -1);
        return true;
    }

    private void StepPage(int by)
    {
        if (!IsSection(_current)) return;
        if (AppSidebar.StepPage(Sidebar.Items, (SidebarItem)Array.IndexOf(Sections, _current), by) is not { } next) { _services.Sounds.Play(UiSound.Bump); return; }
        SwitchSection(Sections[(int)next]);
    }

    private void SwitchSection(IInputView target)
    {
        if (ReferenceEquals(target, _current)) return;
        _services.Sounds.Play(UiSound.Page);
        int Place(IInputView view) => Sidebar.Items.ToList().IndexOf((SidebarItem)Array.IndexOf(Sections, view));
        var direction = Place(target) > Place(_current) ? 1 : -1;
        var from = _current;
        _history.Clear(); // the pages are peers: B from the Library goes Home, not "back"
        if (ReferenceEquals(target, Settings)) _history.Push(from); // Settings is left again with B, to the page it was opened from
        Show(target);
        SlideIn((UIElement)target, direction);
    }

    private void SidebarScrim_Tapped(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        _services.Sounds.Play(UiSound.Back);
        CloseSidebar();
    }
}
