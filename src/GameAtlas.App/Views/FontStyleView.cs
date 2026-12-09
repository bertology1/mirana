using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Views;

/// <summary>
/// Settings › Appearance › Font style (#82, #221): three cards (Atlas, Famicom, Bitcount), each previewing a style in
/// its own fonts: a title, a big number and a line of body text. Left/Right choose, A applies (the whole app restyles at once), B goes back.
/// Pixel fonts in the previews are snapped to their grid, the same as everywhere else.
/// </summary>
public sealed partial class FontStyleView : UserControl, IInputView
{
    private static readonly Color Card = Color.FromArgb(255, 0x16, 0x1B, 0x24);
    private static readonly Color AppliedFill = Color.FromArgb(255, 0x1A, 0x22, 0x14);
    private static readonly Color Green = Color.FromArgb(255, 0x9B, 0xE0, 0x4A);
    private static readonly Color Amber = Color.FromArgb(255, 0xF5, 0xB0, 0x41);

    private readonly Grid _cards = new() { ColumnSpacing = 24 };
    private readonly HintsBar _hints = new();
    private readonly TextBlock _title = TypeScale.Text("Font style", TypeScale.TitleToken);
    private readonly TextBlock _crumb = TypeScale.Text("Settings › Appearance", TypeScale.SecondaryToken);
    private readonly TextBlock _intro = TypeScale.Text(
        "Atlas is the default. Famicom and Bitcount set everything in a retro pixel font. Easy-read text (Accessibility) overrides any style.",
        TypeScale.BodyToken);
    private readonly List<Border> _borders = [];
    private FontStyleId _applied = FontStyleId.Atlas;
    private int _index;

    public event Action? BackRequested;
    public event Action<FontStyleId>? StyleChosen;

    public FontStyleView()
    {
        _crumb.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _intro.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _intro.TextWrapping = TextWrapping.WrapWholeWords;
        var head = new StackPanel { Spacing = 8, Margin = new Thickness(96, 48, 96, 40) };
        head.Children.Add(_crumb);
        head.Children.Add(_title);
        head.Children.Add(_intro);
        for (var i = 0; i < FontStyles.All.Count; i++) _cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _cards.Margin = new Thickness(96, 0, 96, 0);
        _cards.Height = 560;
        _cards.VerticalAlignment = VerticalAlignment.Top;

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(head);
        Grid.SetRow(_cards, 1);
        page.Children.Add(_cards);
        Grid.SetRow(_hints, 2);
        page.Children.Add(_hints);
        Content = page;
        _hints.SetHints(("B", "Back"), ("A", "Apply"));
        TypeScale.Changed += () =>
        {
            TypeScale.Style(_title, TypeScale.TitleToken);
            TypeScale.Style(_crumb, TypeScale.SecondaryToken);
            TypeScale.Style(_intro, TypeScale.BodyToken);
            Build();
        };
    }

    public void SetApplied(FontStyleId id)
    {
        _applied = id;
        _index = Math.Max(0, FontStyles.All.ToList().FindIndex(s => s.Id == id));
        Build();
    }

    private void Build()
    {
        _cards.Children.Clear();
        _borders.Clear();
        for (var i = 0; i < FontStyles.All.Count; i++)
        {
            var card = BuildCard(FontStyles.All[i]);
            var index = i;
            card.Tapped += (_, _) => { _index = index; Apply(); };
            Grid.SetColumn(card, i);
            _cards.Children.Add(card);
            _borders.Add(card);
        }
        Paint();
    }

    private Border BuildCard(FontStyleInfo style)
    {
        var applied = style.Id == _applied;
        var scale = XamlRoot?.RasterizationScale ?? TypeScale.RasterScale;
        FontFamily Font(string file, string family) => new($"ms-appx:///Assets/Fonts/{file}#{family}, Segoe UI");
        var ui = Font(style.UiFile, style.UiFamily);
        var title = Font(style.DisplayFile, style.DisplayFamily);
        // Sized for the style shown on the card, not the one in use (#221: pixel styles snap to their own grid).
        double Size(double s)
        {
            var size = Math.Round(Math.Max(15, s) * TypeScale.Factor);
            return style.IsPixel ? FontStyles.SnapSize(size, style.PixelGrid, scale) : size;
        }
        Windows.UI.Text.FontWeight Weight(ushort w) => new() { Weight = style.SingleWeight ? (ushort)400 : w };

        var name = new TextBlock
        {
            Text = style.Id == FontStyleId.Atlas ? $"{style.Name} · default" : style.Name,
            FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(17), FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(applied ? Green : TypeScale.OverlineColor),
        };
        var heading = new TextBlock
        {
            Text = style.Id == FontStyleId.Famicom ? "Level clear · ステージクリア" : "Level clear", FontFamily = title, FontSize = Size(36),
            FontWeight = Weight(700), Foreground = new SolidColorBrush(TypeScale.Primary), TextWrapping = TextWrapping.WrapWholeWords,
        };
        var number = new TextBlock
        {
            Text = "62%", FontFamily = title, FontSize = Size(64), FontWeight = Weight(800),
            Foreground = new SolidColorBrush(style.Id == FontStyleId.Bitcount ? Green : Amber),
        };
        var body = new TextBlock
        {
            Text = "About 11 hours to the first ending.", FontFamily = ui, FontSize = Size(20), FontWeight = Weight(400),
            Foreground = new SolidColorBrush(TypeScale.Primary), TextWrapping = TextWrapping.WrapWholeWords, LineHeight = Math.Round(Size(20) * 1.45),
        };
        var note = new TextBlock
        {
            Text = style.Note, FontFamily = ui, FontSize = Size(16), FontWeight = Weight(400),
            Foreground = new SolidColorBrush(TypeScale.SecondaryColor), TextWrapping = TextWrapping.WrapWholeWords,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        var top = new StackPanel { Spacing = 18 };
        top.Children.Add(name);
        top.Children.Add(heading);
        top.Children.Add(number);
        top.Children.Add(body);
        var content = new Grid();
        content.Children.Add(top);
        content.Children.Add(note);

        var inner = new Border
        {
            Child = content, Padding = new Thickness(26, 30, 26, 26), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(applied ? AppliedFill : Card),
            BorderBrush = new SolidColorBrush(applied ? Green : Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(applied ? 2 : 1),
        };
        var ring = new Border { Child = inner, Padding = new Thickness(5), CornerRadius = new CornerRadius(16), BorderBrush = new SolidColorBrush(Colors.White) };
        AutomationProperties.SetName(ring, $"{style.Name}{(applied ? ", in use" : "")}. {style.Note}");
        return ring;
    }

    private void Paint()
    {
        for (var i = 0; i < _borders.Count; i++)
        {
            _borders[i].BorderThickness = new Thickness(i == _index ? 3 : 0);
            _borders[i].Margin = new Thickness(i == _index ? 0 : 3);
        }
    }

    private void Apply()
    {
        var id = FontStyles.All[_index].Id;
        App.Services.Sounds.Play(UiSound.Confirm);
        if (id == _applied) return;
        StyleChosen?.Invoke(id);
    }

    public void OnShown()
    {
        Build();
    }

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Left or GameAction.Right:
                var next = Math.Clamp(_index + (action == GameAction.Right ? 1 : -1), 0, _borders.Count - 1);
                sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
                _index = next;
                Paint();
                break;
            case GameAction.A: Apply(); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
        }
    }
}
