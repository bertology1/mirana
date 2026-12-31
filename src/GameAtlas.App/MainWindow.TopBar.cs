using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Models;
using Windows.UI;
using TextShadow = GameAtlas.App.Controls.TextShadow;

namespace GameAtlas.App;

/// <summary>
/// The top bar (#20): Wi-Fi, battery and clock on the right in tabular figures. The pages are in the sidebar (#382,
/// MainWindow.Sidebar.cs). Switching pages slides the new one in by 40 px over 220 ms (#25).
/// </summary>
public sealed partial class MainWindow
{
    private void SetupTopBar()
    {
        StyleTopBar();
        TextShadow.Attach(ClockText, ClockShadow); // #355
        TextShadow.Attach(BatteryText, BatteryShadow);
        TypeScale.Changed += StyleTopBar;
        TypeScale.Changed += PlaceTopBar; // its height follows the text size, and the pages start under it
        Shell.SizeChanged += (_, _) => PlaceTopBar();
        TopBar.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 0.5) PlaceTopBar(); };
    }

    /// <summary>
    /// #152: one place on every page. The bar is a 48 px band 24 px from the top with 64 px sides (<see cref="PageLayout"/>). The pages start under it, beside the sidebar.
    /// </summary>
    private Windows.Foundation.Size _dockCheckedAt;

    private void PlaceTopBar()
    {
        if (Shell.XamlRoot is null) return;
        var size = Shell.XamlRoot.Size;
        if (size.Width <= 0) return;
        if (size != _dockCheckedAt) { _dockCheckedAt = size; DockState.Update(_hwnd); } // #371: docking changes the resolution
        // #463: the board first, then what's on it.
        var display = Shell.XamlRoot.RasterizationScale;
        var next = GameAtlas.Core.Navigation.DesignBoard.For(size.Width, size.Height);
        (Board.Width, Board.Height) = (next.Width, next.Height);
        PageLayout.Update(size.Width, size.Height, display);
        TypeScale.SetRasterScale(PageLayout.Raster); // Famicom snaps to whole screen pixels (#82)
        PlaceSidebar();
        var top = PageLayout.TabsTop;
        var side = _current switch
        {
            SettingsView => PageLayout.Board.Width < 1500 ? 40 : 64,
            _ => PageLayout.Margin,
        };
        TopBar.Padding = new Thickness(side, top, side, 0);
        TopBar.Height = PageLayout.BarBottom;
        // Settings' title (#57) sits in the top bar's row.
        var band = PageLayout.BarBottom;
        Settings.Margin = new Thickness(0, -band, 0, 0);
        Settings.SetTitleBand(band, top, 0);
        Library.Margin = new Thickness(0, -band, 0, 0); // #383: the genres are beside the clock
    }

    /// <summary>#447: the tile size set for the screen in use, in every grid at once, with the same game focused.</summary>
    /// <summary>#456: the accent colour: the pages redraw, and the tiles' glows take the new colour.</summary>
    private void ApplyAccent(GameAtlasSettings settings)
    {
        if (!Accent.Set(settings.Accent)) return;
        TypeScale.Redraw();
        Library.RefreshCategories();
        foreach (var view in AllViews) RecolourTiles(view);
    }

    private static void RecolourTiles(DependencyObject parent)
    {
        if (parent is Controls.GameTile tile) { tile.RefreshAccent(); return; }
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            RecolourTiles(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i));
    }

    private void ApplyTileSize(GameAtlasSettings settings)
    {
        var size = settings.TileSizeFor(DockState.Docked);
        if (size == Controls.TileGrid.Size) return;
        Controls.TileGrid.Size = size;
        try { Home.SetTileSize(); Library.SetTileSize(); Apps.SetTileSize(); }
        catch (Exception ex) { CrashLog.Write("Tile size", ex); }
    }

    private void StyleTopBar()
    {
        foreach (var t in new[] { ClockText, BatteryText })
        {
            t.FontFamily = TypeScale.UiFont;
            t.FontSize = TypeScale.Scaled(22); // #355: 22 px, readable over bright art
            TypeScale.Tabular(t);
        }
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

    /// <summary>Battery colour: amber at 20 % or less when not charging (#20).</summary>
    private static Color BatteryColor(int percent, bool charging) =>
        percent <= 20 && !charging ? Color.FromArgb(255, 0xE8, 0xB9, 0x31) : TypeScale.Primary;

    /// <summary>Y on Home, the Library and Apps (#448): library search, starting empty with focus on the keyboard.</summary>
    private void OpenSearch()
    {
        Search.Start();
        Open(Search);
    }
}
