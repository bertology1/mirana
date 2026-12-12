using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using Windows.UI;

namespace GameAtlas.App.Views;

public enum InGameControlsChoice { TurnOn, NotNow, GotIt }

/// <summary>
/// #171: asks once whether to turn on in-game controls (the Game Bar widget, #163), then shows how to open it. A card
/// over the dimmed page the player was on. Ask: A Turn on (focused), B Not now. On: A Got it (B too).
/// </summary>
public sealed partial class InGameControlsView : UserControl, IInputView
{
    private static readonly Color Card = C(0x141A22), Text = C(0xF4F7FA), Text2 = C(0xC9D2DC), Text3 = C(0xAEB8C4),
        Line = C(0xA893FF), Raised = C(0x1C2330), Dark = C(0x0B0F14), Green = C(0x3FBF5A);

    private readonly Grid _root = new() { Background = new SolidColorBrush(Color.FromArgb(0xC7, 5, 7, 11)) };
    private bool _on;

    public event Action<InGameControlsChoice>? Decided;

    public InGameControlsView()
    {
        Content = _root;
        TypeScale.Changed += Render;
    }

    /// <summary>The question, or (after Turn on) "In-game controls are on".</summary>
    public void ShowAsk() { _on = false; Render(); }

    public void ShowOn() { _on = true; Render(); }

    public void OnShown() => Render();

    public void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.A: Decided?.Invoke(_on ? InGameControlsChoice.GotIt : InGameControlsChoice.TurnOn); break;
            case GameAction.B: Decided?.Invoke(_on ? InGameControlsChoice.GotIt : InGameControlsChoice.NotNow); break;
        }
    }

    private void Render()
    {
        _root.Children.Clear();
        _root.Children.Add(_on ? OnCard() : AskCard());
    }

    private UIElement AskCard()
    {
        var left = new StackPanel { Spacing = 24 };
        left.Children.Add(Words("Game improvements", 16, Line, FontWeights.SemiBold, upper: true));
        left.Children.Add(Heading("Turn on in-game controls?"));
        left.Children.Add(Paragraph("Change frame generation without leaving your game. Press the Xbox button while playing, " +
            "and Game Atlas is at the top of Game Bar.", 20, Text2));

        var points = new StackPanel { Spacing = 16 };
        points.Children.Add(Point("A profile for every game", "Your Lossless Scaling settings are saved per game and load when it starts."));
        points.Children.Add(Point("Made for the controller", "D-pad to change, X to save, then back to the game."));
        points.Children.Add(Point("More to come", "Upscaling and shaders will join the same widget."));
        left.Children.Add(points);

        // A grid, not a horizontal stack: the text gets the width that's left and wraps inside it.
        var notice = new Grid { ColumnSpacing = 12 };
        notice.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        notice.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        notice.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Line), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) });
        var noticeText = Paragraph("Windows will ask for permission once, so Lossless Scaling can run hidden in the background.", 18, Text2);
        Grid.SetColumn(noticeText, 1);
        notice.Children.Add(noticeText);
        left.Children.Add(new Border
        {
            Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Card),
            BorderBrush = new SolidColorBrush(Line), BorderThickness = new Thickness(1), Child = notice,
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(Button("A", "Turn on", focused: true, () => Decided?.Invoke(InGameControlsChoice.TurnOn)));
        buttons.Children.Add(Button("B", "Not now", focused: false, () => Decided?.Invoke(InGameControlsChoice.NotNow)));
        left.Children.Add(buttons);
        left.Children.Add(Paragraph("You can change this any time in Settings › Game improvements.", 18, Text3));

        var row = new Grid { ColumnSpacing = 48 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        row.Children.Add(left);
        var preview = Preview();
        Grid.SetColumn(preview, 1);
        row.Children.Add(preview);
        return CardOf(row, 1120);
    }

    private UIElement OnCard()
    {
        var stack = new StackPanel { Spacing = 24 };
        stack.Children.Add(new Border
        {
            Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = new SolidColorBrush(Green),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = "✓", FontSize = 30, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Dark), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        stack.Children.Add(Heading("In-game controls are on"));
        var steps = new StackPanel { Spacing = 14 };
        string[] lines = ["Start a game.", "Press the Xbox button to open Game Bar.", "Pick Game Atlas, near the top of the list."];
        for (var i = 0; i < lines.Length; i++)
        {
            var step = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
            var number = Words((i + 1).ToString(), 22, Line, FontWeights.SemiBold);
            number.FontFamily = TypeScale.DisplayFont;
            number.Width = 24;
            step.Children.Add(number);
            step.Children.Add(Paragraph(lines[i], 20, Text2));
            steps.Children.Add(step);
        }
        stack.Children.Add(steps);
        stack.Children.Add(Paragraph("If you close the widget in Game Bar, it moves down the list. Get it back in Game Bar Settings › Widgets.", 18, Text3));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Button("A", "Got it", focused: true, () => Decided?.Invoke(InGameControlsChoice.GotIt)));
        stack.Children.Add(buttons);
        return CardOf(stack, 800);
    }

    /// <summary>A small, still picture of the widget (#171): what the player will find in Game Bar.</summary>
    private static FrameworkElement Preview()
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(Words("Game Atlas", 16, C(0xE6E8EC), FontWeights.SemiBold));
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        header.Children.Add(new Border
        {
            Width = 56, Height = 56, CornerRadius = new CornerRadius(10),
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop { Color = C(0xB8573A), Offset = 0 }, new GradientStop { Color = C(0x3B2A5C), Offset = 1 },
            }, 45),
        });
        var titles = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Words("Your game", 20, Text, FontWeights.SemiBold));
        titles.Children.Add(Words("On · 2x", 15, Text2, FontWeights.Medium));
        header.Children.Add(titles);
        stack.Children.Add(header);
        var chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        chip.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Green), VerticalAlignment = VerticalAlignment.Center });
        chip.Children.Add(Words("Profile saved", 15, Text, FontWeights.Medium));
        stack.Children.Add(new Border { Height = 30, Padding = new Thickness(12, 0, 12, 0), CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(Raised), HorizontalAlignment = HorizontalAlignment.Left, Child = chip });

        // Frame generation, focused: ring and toggle.
        var fg = new Grid { Padding = new Thickness(16, 0, 12, 0), Height = 56, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(C(0x1A2230)), BorderBrush = new SolidColorBrush(Colors.White), BorderThickness = new Thickness(3) };
        fg.Children.Add(Words("Frame generation", 16, Text, FontWeights.Medium));
        var toggle = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
        toggle.Children.Add(Words("On", 15, Text2, FontWeights.Medium));
        toggle.Children.Add(new Border
        {
            Width = 52, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Green), VerticalAlignment = VerticalAlignment.Center,
            Child = new Ellipse { Width = 20, Height = 20, Fill = new SolidColorBrush(Dark), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(4) },
        });
        fg.Children.Add(toggle);
        stack.Children.Add(fg);

        var multiplier = new Grid { Padding = new Thickness(14, 0, 10, 0), Height = 52, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Card) };
        multiplier.Children.Add(Words("Multiplier", 16, Text, FontWeights.Medium));
        var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var x in new[] { "2x", "3x", "4x" })
            pills.Children.Add(new Border
            {
                Height = 36, MinWidth = 54, CornerRadius = new CornerRadius(18), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(x == "2x" ? Text : Raised),
                Child = new TextBlock { Text = x, FontSize = TypeScale.Scaled(15), FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(x == "2x" ? Dark : Text2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        multiplier.Children.Add(pills);
        stack.Children.Add(multiplier);

        var save = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        save.Children.Add(Words("Save profile", 17, Dark, FontWeights.SemiBold));
        save.Children.Add(new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(C(0x3B8EEA)), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "X", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Dark), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        stack.Children.Add(new Border { Height = 52, CornerRadius = new CornerRadius(26), Background = new SolidColorBrush(Text), Child = save });
        return new Border
        {
            Padding = new Thickness(20), CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Dark),
            BorderBrush = new SolidColorBrush(C(0x34373D)), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, Child = stack,
        };
    }

    private static Border CardOf(UIElement content, double width) => new()
    {
        Width = width, Padding = new Thickness(56, 48, 56, 48), CornerRadius = new CornerRadius(20),
        Background = new SolidColorBrush(Card), HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, Child = content,
        Shadow = new ThemeShadow(), Translation = new System.Numerics.Vector3(0, 0, 48),
    };

    private static UIElement Point(string title, string text)
    {
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Line), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 0, 0) });
        var words = new StackPanel { Spacing = 4 };
        words.Children.Add(Words(title, 20, Text, FontWeights.SemiBold));
        words.Children.Add(Paragraph(text, 18, Text2));
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        return row;
    }

    /// <summary>A pill button with its controller glyph; the focused one has the ring, scale and Ultraviolet glow.</summary>
    private static UIElement Button(string glyph, string label, bool focused, Action tapped)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(glyph == "A" ? C(0x5DC21E) : C(0xE5534B)),
            Child = new TextBlock { Text = glyph, FontSize = 15, FontWeight = FontWeights.Bold, FontFamily = TypeScale.DisplayFont, Foreground = new SolidColorBrush(Dark), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        content.Children.Add(Words(label, 20, focused ? Dark : Text, FontWeights.SemiBold));
        var button = new Border
        {
            Height = 56, MinWidth = 200, Padding = new Thickness(28, 0, 28, 0), CornerRadius = new CornerRadius(28),
            Background = new SolidColorBrush(focused ? Text : Raised), Child = content,
            BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent), BorderThickness = new Thickness(focused ? 3 : 0),
        };
        if (focused)
        {
            button.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            button.RenderTransform = new ScaleTransform { ScaleX = 1.04, ScaleY = 1.04 };
            button.Shadow = new ThemeShadow();
            button.Translation = new System.Numerics.Vector3(0, 0, 24);
        }
        button.Tapped += (_, _) => tapped();
        return button;
    }

    private static TextBlock Heading(string text)
    {
        var t = Words(text, 40, Text, FontWeights.SemiBold);
        t.FontFamily = TypeScale.DisplayFont;
        t.TextWrapping = TextWrapping.WrapWholeWords;
        return t;
    }

    private static TextBlock Paragraph(string text, double size, Color color)
    {
        var t = Words(text, size, color, FontWeights.Normal);
        t.TextWrapping = TextWrapping.WrapWholeWords;
        t.LineHeight = TypeScale.Scaled(size) * 1.45;
        return t;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight, bool upper = false) => new()
    {
        Text = upper ? text.ToUpperInvariant() : text, FontSize = TypeScale.Scaled(size), FontWeight = weight,
        Foreground = new SolidColorBrush(color), CharacterSpacing = upper ? 80 : 0, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
