using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.OtherPlatforms;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #308: Game options › Choose disc. A small dialog on the dim layer and shadow every dialog uses (#290): the
/// header "PS1 · OPENS WITH RETROLOFT", the game's name, then Disc 1, Disc 2… rows with a disc icon and the game's name
/// (never a file name); "Last played" on the last one used. Up/Down move, A plays that disc, B closes. Built in code.
/// </summary>
public sealed partial class ChooseDiscView : UserControl
{
    private static readonly Color Card = C(0x141820), Row = C(0x1C2330), Text = C(0xF4F7FA), Text2 = C(0xAEB8C4),
        Overline = C(0x9AA6B5), GreenA = C(0x3FBF5A), RedB = C(0xE5484D), Dark = C(0x0B0F14);

    private readonly DialogChrome _chrome;
    private Game? _game;
    private int _last;
    private int _focus;
    private TaskCompletionSource<int?>? _answer;

    public event Action<UiSound>? Sound;

    public ChooseDiscView() => _chrome = new DialogChrome(this, 14, () => OnAction(GameAction.B));

    public bool IsOpen => _chrome.IsOpen;

    /// <summary>Shows the discs; the task ends with the disc to play (0-based), or null when closed.</summary>
    public Task<int?> AskAsync(Game game, int lastPlayed)
    {
        _answer?.TrySetResult(null);
        _game = game;
        _last = lastPlayed;
        _focus = Math.Clamp(lastPlayed, 0, Math.Max(0, (game.Other?.Discs.Count ?? 1) - 1));
        _answer = new TaskCompletionSource<int?>();
        _chrome.Show();
        Render();
        TypeScale.Sync(this, force: true);
        return _answer.Task;
    }

    public void Close() => Answer(null);

    public void OnAction(GameAction action)
    {
        if (_game?.Other is not { } o) return;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_focus + (action == GameAction.Up ? -1 : 1), 0, o.Discs.Count - 1);
                Sound?.Invoke(next == _focus ? UiSound.Bump : UiSound.Move);
                _focus = next;
                Render();
                break;
            case GameAction.A:
                Sound?.Invoke(UiSound.Confirm);
                Answer(_focus);
                break;
            case GameAction.B:
                Sound?.Invoke(UiSound.Back);
                Answer(null);
                break;
        }
    }

    private void Answer(int? disc)
    {
        _chrome.Hide();
        _game = null;
        var answer = _answer;
        _answer = null;
        answer?.TrySetResult(disc);
    }

    private void Render()
    {
        _chrome.SetCard(null);
        if (_game is not { Other: { } o } game) return;
        var panel = new StackPanel { Spacing = 6, Width = 400 };
        var header = Words($"{o.Platform} · Opens with {o.ProgramName}".ToUpperInvariant(), 13, Overline, FontWeights.SemiBold);
        header.CharacterSpacing = 120;
        header.Margin = new Thickness(14, 0, 14, 0);
        panel.Children.Add(header);
        var title = Words(game.Title, 24, Text, FontWeights.SemiBold);
        title.FontFamily = TypeScale.TitleFont;
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.Margin = new Thickness(14, 2, 14, 10);
        panel.Children.Add(title);
        for (var i = 0; i < o.Discs.Count; i++) panel.Children.Add(DiscRow(game, i));
        var note = Words("Disc changes while you play happen inside the program.", 14, Overline, FontWeights.Normal);
        note.TextWrapping = TextWrapping.WrapWholeWords;
        note.Margin = new Thickness(14, 10, 14, 0);
        panel.Children.Add(note);
        var hints = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(14, 14, 0, 0) };
        hints.Children.Add(Hint("A", GreenA, "Play disc"));
        hints.Children.Add(Hint("B", RedB, "Close"));
        panel.Children.Add(hints);
        _chrome.SetCard(new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 18, 12, 18),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(C(0x2A313C)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = panel,
        });
    }

    private FrameworkElement DiscRow(Game game, int index)
    {
        var focused = index == _focus;
        var disc = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
            Background = new RadialGradientBrushLite().Brush,
            Child = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Dark) },
        };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(OtherPlatformsLibrary.DiscLabel(index), 17, Text, FontWeights.SemiBold));
        words.Children.Add(Words($"{game.Title} ({OtherPlatformsLibrary.DiscLabel(index)})", 13, Text2, FontWeights.Normal));
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(disc);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        if (index == _last)
        {
            var last = Words("Last played", 13, Accent.Line, FontWeights.Medium);
            Grid.SetColumn(last, 2);
            grid.Children.Add(last);
        }
        var row = new Border
        {
            Padding = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(focused ? Row : Colors.Transparent),
            BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent),
            Child = grid,
        };
        AutomationProperties.SetName(row, OtherPlatformsLibrary.DiscLabel(index) + (index == _last ? ", last played" : ""));
        row.Tapped += (_, _) =>
        {
            if (index != _focus) { _focus = index; Render(); return; }
            Answer(index);
        };
        return row;
    }

    /// <summary>The disc icon's silver face.</summary>
    private sealed class RadialGradientBrushLite
    {
        public Brush Brush { get; } = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops =
            {
                new GradientStop { Color = C(0xCFD6DF), Offset = 0 },
                new GradientStop { Color = C(0x9AA6B5), Offset = 0.55 },
                new GradientStop { Color = C(0x7D8794), Offset = 1 },
            },
        };
    }

    private static FrameworkElement Hint(string glyph, Color colour, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (ControllerGlyphs.Keyboard) row.Children.Add(HintsBar.ButtonGlyph(glyph)); // #293
        else row.Children.Add(new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(colour),
            Child = Words(ControllerGlyphs.Label(glyph), 14, Dark, FontWeights.Bold, center: true),
        });
        row.Children.Add(Words(label, 16, Text2, FontWeights.Medium));
        return row;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight, bool center = false) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont,
        Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
