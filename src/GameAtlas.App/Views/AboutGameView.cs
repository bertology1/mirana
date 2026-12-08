using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// About this game (#62): its own page, opened from Game options, so the menu never holds long text. Genres,
/// release, developer, publisher and average play time on the left; the description on the right, scrolled with
/// Up/Down (LT/RT a page at a time). B goes back.
/// </summary>
public sealed partial class AboutGameView : UserControl, IInputView
{
    private readonly TextBlock _overline = TypeScale.Text("About this game", TypeScale.OverlineToken);
    private readonly TextBlock _title = TypeScale.Text("", TypeScale.TitleToken);
    private readonly StackPanel _facts = new() { Spacing = 18 };
    private readonly TextBlock _description = TypeScale.Text("", TypeScale.BodyToken);
    private readonly TextBlock _source = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly ScrollViewer _scroller;
    private readonly HintsBar _hints = new();
    private Game? _game;

    public event Action? BackRequested;

    public AboutGameView()
    {
        _title.TextWrapping = TextWrapping.WrapWholeWords;
        _description.TextWrapping = TextWrapping.WrapWholeWords;
        _description.LineHeight = Math.Round(_description.FontSize * 1.5);
        _description.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _source.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _source.Margin = new Thickness(0, 24, 0, 0);

        var text = new StackPanel();
        text.Children.Add(_description);
        text.Children.Add(_source);
        _scroller = new ScrollViewer
        {
            Content = text,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
            Padding = new Thickness(0, 0, 24, 24),
        };
        EdgeFade.Attach(_scroller); // soft edges instead of hard cuts (#108)

        var header = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 28) };
        header.Children.Add(_overline);
        header.Children.Add(_title);

        var body = new Grid { ColumnSpacing = 56 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(new Border
        {
            Child = _facts,
            Padding = new Thickness(28, 24, 28, 24),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x10, 0x16, 0x1E)),
            VerticalAlignment = VerticalAlignment.Top,
        });
        Grid.SetColumn(_scroller, 1);
        body.Children.Add(_scroller);

        var page = new Grid { Padding = new Thickness(80, 24, 80, 16) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(header);
        Grid.SetRow(body, 1);
        page.Children.Add(body);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(page);
        Grid.SetRow(_hints, 1);
        root.Children.Add(_hints);
        Content = root;
        _hints.SetHints(("↕", "Scroll"), ("B", "Back"));
    }

    public async void SetGame(Game game)
    {
        _game = game;
        _title.Text = game.Title;
        Show(game, null, loading: true);
        var details = await App.Services.Details.GetCachedAsync(game.Id);
        if (ReferenceEquals(game, _game)) Show(game, details is { Found: true } ? details : null, loading: false);
    }

    private void Show(Game game, GameDetails? d, bool loading)
    {
        _facts.Children.Clear();
        Fact("Store", game.Store.Display(), StoreIcons.Logo(game.Store, 22));
        if (game.PlaytimeMinutes is int m and > 0) Fact("Your play time", m >= 60 ? $"{m / 60} h" : $"{m} min");
        if (d is not null)
        {
            if (d.Genres.Count > 0) Fact("Genres", string.Join(", ", d.Genres));
            // #148: Home shows the main genre only; every genre and the top tags are here.
            if (d.Tags.Count > 0) Fact("Tags", string.Join(", ", d.Tags.Take(8)));
            if (d.Released is { } r) Fact("Release", r);
            if (d.Developers.Count > 0) Fact("Developer", string.Join(", ", d.Developers));
            if (d.Publishers.Count > 0) Fact("Publisher", string.Join(", ", d.Publishers));
            if (d.AveragePlaytimeHours is int h and > 0) Fact("Average play time", $"{h} h");
            if (d.Metacritic is int score) Fact("Critic score", $"{score}");
        }
        _description.Text = d?.Description?.Trim() is { Length: > 0 } text ? text
            : loading ? "" : "No description yet. Details come from RAWG.io when the library syncs; Wrong game? in Game options picks the right entry.";
        _source.Text = d is null ? "" : "Data from RAWG.io";
        _scroller.ChangeView(null, 0, null, true);
    }

    private void Fact(string label, string value, FrameworkElement? mark = null)
    {
        var item = new StackPanel { Spacing = 4 };
        var name = TypeScale.Text(label, TypeScale.OverlineToken);
        item.Children.Add(name);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (mark is not null) { mark.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(mark); }
        var text = TypeScale.Text(value, TypeScale.BodyToken);
        text.FontWeight = FontWeights.SemiBold;
        text.TextWrapping = TextWrapping.WrapWholeWords;
        line.Children.Add(text);
        item.Children.Add(line);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, $"{label}: {value}");
        _facts.Children.Add(item);
    }

    public void OnShown() { }

    public void OnAction(GameAction action)
    {
        var step = action switch
        {
            GameAction.Down => 120,
            GameAction.Up => -120,
            GameAction.RT => _scroller.ViewportHeight * 0.85,
            GameAction.LT => -_scroller.ViewportHeight * 0.85,
            _ => 0,
        };
        if (step != 0)
        {
            _scroller.ChangeView(null, Math.Clamp(_scroller.VerticalOffset + step, 0, _scroller.ScrollableHeight), null, !Motion.Allowed);
            return;
        }
        if (action is GameAction.B)
        {
            App.Services.Sounds.Play(UiSound.Back);
            BackRequested?.Invoke();
        }
    }
}
