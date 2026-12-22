using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;

namespace GameAtlas.App.Controls;

/// <summary>#371: one game in the Library's grid: its poster, and its title on one line under it.</summary>
public sealed partial class LibraryCell : UserControl
{
    private readonly TextBlock _title = new()
    {
        FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left,
        TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, IsHitTestVisible = false,
    };

    public LibraryCell()
    {
        IsTabStop = false;
        var grid = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        Tile = new GameTile { DecodeWidth = 300, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        grid.Children.Add(_title);
        grid.Children.Add(Tile);
        // The tile already says the name; the line under it would only repeat it.
        AutomationProperties.SetAccessibilityView(_title, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Content = grid;
    }

    public GameTile Tile { get; }

    /// <summary>The room the title takes under a poster: 12 px, then one line.</summary>
    public static double CaptionHeight => 12 + Math.Ceiling(TypeScale.Scaled(20) * 1.36);

    public void SetTitle(string title)
    {
        _title.Text = title;
        _title.FontFamily = TypeScale.UiFont;
        _title.FontSize = TypeScale.Scaled(20);
    }

    public void Focus(TileFocus level)
    {
        Tile.FocusLevel = level;
        _title.Foreground = new SolidColorBrush(level == TileFocus.None ? TypeScale.SecondaryColor : TypeScale.Primary);
        Canvas.SetZIndex(this, level == TileFocus.None ? 0 : 1); // the focused poster's glow draws over its neighbours (#350)
    }

    public void SetSize(double width, double poster)
    {
        Width = width;
        Height = poster + CaptionHeight;
        Tile.Width = width;
        Tile.Height = poster;
    }
}
