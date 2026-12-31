using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Input;
using Windows.Foundation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #362: the one button glyph every screen uses (hint bar, Home's buttons, view pills, dialogs, sheets), so they all
/// show the same set at the same time. Xbox: coloured letter buttons (also every Windows handheld and Xbox-mode pad).
/// PlayStation: drawn shapes (cross blue, circle red, square pink, triangle green) on a dark button with a light ring,
/// never font characters. Switch: grey buttons with letters, by position. Keyboard and mouse: keycaps (#293).
/// 36 px on the board, with a light ring that reads over bright art.
/// </summary>
public static class PadGlyph
{
    private static readonly Color Dark = Color.FromArgb(255, 0x0B, 0x0E, 0x13);
    private static readonly Color ButtonFill = Color.FromArgb(255, 0x1E, 0x23, 0x2C);
    private static readonly Color Ring = Color.FromArgb(0xCC, 0xE3, 0xE8, 0xEE);
    private static readonly Color Pill = Color.FromArgb(255, 0xE3, 0xE8, 0xEE);

    /// <summary>The glyph's size: 36 on the board, larger with bigger text.</summary>
    public static double Size => Math.Round(36 * PageLayout.Scale * Math.Max(1, TypeScale.Factor * 0.9));

    /// <summary>The letters in it: 24 on the board.</summary>
    private static double Letter(double size) => Math.Round(size * GameAtlas.Core.Navigation.DesignBoard.GlyphLetter / 36);

    /// <summary>
    /// #470: a mark's letters (or a badge's figures) in the middle by what is seen, across and down: the box is cut to the
    /// capitals, then moved by the room the font leaves round the letter (<see cref="GameAtlas.Core.Navigation.LetterInk"/>).
    /// Call it again when the text, the size or the font changes.
    /// </summary>
    public static TextBlock Centre(TextBlock t)
    {
        t.TextLineBounds = TextLineBounds.Tight;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.VerticalAlignment = VerticalAlignment.Center;
        t.UseLayoutRounding = false; // half a pixel shows in a mark this small
        var (x, y) = GameAtlas.Core.Navigation.LetterInk.Shift(TypeScale.Current.UiFamily, t.Text);
        t.RenderTransform = new TranslateTransform { X = x * t.FontSize, Y = y * t.FontSize };
        return t;
    }

    /// <param name="button">The Xbox name the screens use: "A".."Y", "LB", "RB", "LT", "RT", "⧉" (View), "◀▶".</param>
    /// <param name="onAccent">Inside an accent button (Home's Play): a dark button with the accent's ink.</param>
    public static FrameworkElement Create(string button, bool onAccent = false)
    {
        if (ControllerGlyphs.Keyboard) return Keycap(button);
        var size = Size;
        var family = ControllerGlyphs.Kind;
        FrameworkElement glyph = PadGlyphs.IsFace(button) ? Face(button, family, size, onAccent) : Other(button, family, size, onAccent);
        AutomationProperties.SetName(glyph, ControllerGlyphs.Spoken(button));
        return glyph;
    }

    private static Border Face(string button, PadFamily family, double size, bool onAccent)
    {
        var (fill, ink, ring) = (family, onAccent) switch
        {
            (_, true) => (Dark, Accent.Line, (Color?)null),
            (PadFamily.PlayStation, _) => (ButtonFill, ShapeColor(button), Ring),
            (PadFamily.Switch, _) => (Color.FromArgb(255, 0x3A, 0x40, 0x4A), Color.FromArgb(255, 0xF4, 0xF7, 0xFA), Ring),
            _ => (XboxColor(button), Dark, (Color?)null),
        };
        UIElement content = family == PadFamily.PlayStation
            ? DrawShape(button, size * 0.46, ink)
            : Centre(new TextBlock
            {
                Text = PadGlyphs.Label(family, button), FontFamily = TypeScale.UiFont, FontSize = Letter(size),
                Foreground = new SolidColorBrush(ink),
            });
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(fill),
            BorderBrush = ring is { } r ? new SolidColorBrush(r) : null,
            BorderThickness = new Thickness(ring is null ? 0 : 1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
    }

    /// <summary>The PlayStation shape, drawn: no font needed.</summary>
    private static FrameworkElement DrawShape(string button, double s, Color ink)
    {
        var brush = new SolidColorBrush(ink);
        var stroke = Math.Max(2, Math.Round(s * 0.16));
        var box = new Grid { Width = s, Height = s, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        switch (button)
        {
            case "A": // cross
                box.Children.Add(new Line { X1 = stroke / 2, Y1 = stroke / 2, X2 = s - stroke / 2, Y2 = s - stroke / 2, Stroke = brush, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                box.Children.Add(new Line { X1 = s - stroke / 2, Y1 = stroke / 2, X2 = stroke / 2, Y2 = s - stroke / 2, Stroke = brush, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                break;
            case "B": // circle
                box.Children.Add(new Ellipse { Width = s, Height = s, Stroke = brush, StrokeThickness = stroke });
                break;
            case "X": // square
                box.Children.Add(new Rectangle { Width = s * 0.9, Height = s * 0.9, Stroke = brush, StrokeThickness = stroke, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                break;
            default: // triangle
                var half = stroke / 2;
                box.Children.Add(new Polygon
                {
                    Points = { new Point(s / 2, half + s * 0.04), new Point(s - half, s * 0.9 - half), new Point(half, s * 0.9 - half) },
                    Stroke = brush, StrokeThickness = stroke, StrokeLineJoin = PenLineJoin.Round,
                });
                break;
        }
        return box;
    }

    /// <summary>Bumpers, triggers, View and the d-pad: a light pill with the family's name for it (L1, ZL, Create).</summary>
    private static Border Other(string button, PadFamily family, double size, bool onAccent)
    {
        var ink = onAccent ? Accent.Line : Dark;
        var label = PadGlyphs.Label(family, button);
        UIElement content = family == PadFamily.Xbox && button is ("⧉" or "☰")
            ? new FontIcon { Glyph = button == "☰" ? "\uE700" : "\uE8A9", FontSize = Math.Round(size * 0.5), Foreground = new SolidColorBrush(ink) }
            : Centre(new TextBlock
            {
                Text = label, FontFamily = TypeScale.UiFont, FontSize = Letter(size), Foreground = new SolidColorBrush(ink),
            });
        return new Border
        {
            MinWidth = size, Height = size, Padding = new Thickness(7, 0, 7, 0), CornerRadius = new CornerRadius(5.5),
            Background = new SolidColorBrush(onAccent ? Dark : Pill), VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
    }

    /// <summary>Xbox face-button colours (#19).</summary>
    private static Color XboxColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
        "B" => Color.FromArgb(255, 0xE5, 0x53, 0x3D),
        "X" => Color.FromArgb(255, 0x3A, 0x8D, 0xDE),
        _ => Color.FromArgb(255, 0xE8, 0xB9, 0x31),
    };

    /// <summary>PlayStation shape colours: cross blue, circle red, square pink, triangle green.</summary>
    private static Color ShapeColor(string button) => button switch
    {
        "A" => Color.FromArgb(255, 0x8C, 0xB4, 0xF0),
        "B" => Color.FromArgb(255, 0xF0, 0x6E, 0x6E),
        "X" => Color.FromArgb(255, 0xE9, 0x9B, 0xD6),
        _ => Color.FromArgb(255, 0x5F, 0xD6, 0xB4),
    };

    /// <summary>#293: the keycap, plus the mouse button when the action has one (Enter + left click, F + right-click).</summary>
    private static FrameworkElement Keycap(string button)
    {
        var size = Size;
        var keycap = new Border
        {
            MinWidth = size, Height = size, Padding = new Thickness(7, 0, 7, 0), CornerRadius = new CornerRadius(5.5),
            Background = new SolidColorBrush(ButtonFill),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0xC9, 0xD0, 0xDA)),
            BorderThickness = new Thickness(1.5, 1.5, 1.5, 3), // the heavier bottom edge of a key
            VerticalAlignment = VerticalAlignment.Center,
            Child = Centre(new TextBlock
            {
                Text = KeyboardGlyphs.Key(button), FontFamily = TypeScale.UiFont, FontSize = Letter(size),
                Foreground = new SolidColorBrush(Color.FromArgb(255, 0xF4, 0xF7, 0xFA)),
            }),
        };
        if (KeyboardGlyphs.Mouse(button) is var mouse && mouse == MouseButton.None) return keycap;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(keycap);
        row.Children.Add(Mouse(size, mouse == MouseButton.Left));
        return row;
    }

    /// <summary>A mouse outline the glyph's height with its left or right button filled.</summary>
    private static FrameworkElement Mouse(double height, bool left)
    {
        var width = Math.Round(height * 0.68);
        var ink = Color.FromArgb(255, 0xC9, 0xD0, 0xDA);
        var body = new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.45, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.55, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.ColumnDefinitions.Add(new ColumnDefinition());
        var radius = width / 2;
        var button = new Border
        {
            Background = new SolidColorBrush(ink), Margin = new Thickness(left ? 1.5 : 0.75, 1.5, left ? 0.75 : 1.5, 0.75),
            CornerRadius = left ? new CornerRadius(radius - 1.5, 0, 0, 0) : new CornerRadius(0, radius - 1.5, 0, 0),
        };
        Grid.SetColumn(button, left ? 0 : 1);
        body.Children.Add(button);
        var outline = new Border { BorderBrush = new SolidColorBrush(ink), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(radius) };
        Grid.SetRowSpan(outline, 2);
        Grid.SetColumnSpan(outline, 2);
        body.Children.Add(outline);
        var split = new Border { Width = 1.5, Background = new SolidColorBrush(ink), HorizontalAlignment = HorizontalAlignment.Center };
        Grid.SetColumnSpan(split, 2);
        body.Children.Add(split);
        return body;
    }
}
