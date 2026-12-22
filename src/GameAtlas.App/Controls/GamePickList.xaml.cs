using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>#372: Add or remove games: the whole library with a tick beside each game in the collection.</summary>
public sealed partial class GamePickList : UserControl
{
    private List<Game> _games = [];
    private readonly HashSet<string> _chosen;

    /// <summary>A game was ticked or unticked (its id).</summary>
    public event Action<string>? Toggled;

    public int Index { get; private set; }

    public GamePickList(IEnumerable<Game> games, IEnumerable<string> chosen)
    {
        InitializeComponent();
        _chosen = [.. chosen];
        // What's in it first, then the rest by name. The order stays while it's open, so a tick never moves a row.
        _games = [.. games.OrderBy(g => _chosen.Contains(g.Id) ? 0 : 1).ThenBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)];
        Repeater.ItemsSource = _games;
        EdgeFade.Attach(Scroller, top: 40, bottom: 72, eased: true);
    }

    public bool Move(int by)
    {
        var next = Math.Clamp(Index + by, 0, Math.Max(0, _games.Count - 1));
        if (next == Index) return false;
        Focus(next);
        return true;
    }

    private void Focus(int index)
    {
        (Repeater.TryGetElement(Index) as GamePickRow)?.Paint(false, _chosen.Contains(_games[Index].Id));
        Index = index;
        var element = Repeater.GetOrCreateElement(index);
        (element as GamePickRow)?.Paint(true, _chosen.Contains(_games[index].Id));
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (IsLoaded && Index == index)
                element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
        });
    }

    public void Toggle()
    {
        if (_games.Count == 0) return;
        var id = _games[Index].Id;
        if (!_chosen.Remove(id)) _chosen.Add(id);
        (Repeater.TryGetElement(Index) as GamePickRow)?.Paint(true, _chosen.Contains(id));
        Toggled?.Invoke(id);
    }

    private void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not GamePickRow row || args.Index >= _games.Count) return;
        var game = _games[args.Index];
        row.Show(game);
        row.Paint(args.Index == Index, _chosen.Contains(game.Id));
        row.Tapped -= OnTapped;
        row.Tapped += OnTapped;
    }

    private void OnTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        e.Handled = true;
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        if (index != Index) Focus(index);
        Toggle();
    }
}

/// <summary>One game in the list: the tick, a small poster and the title.</summary>
public sealed partial class GamePickRow : UserControl
{
    private readonly Border _frame = new() { BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 6, 18, 6) };
    private readonly FontIcon _tick = new() { FontSize = 24, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image _poster = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.Medium };
    private string? _id;

    public GamePickRow()
    {
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        var row = new Grid { ColumnSpacing = 18 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var art = new Grid { Width = 40, Height = 60, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(255, 0x2A, 0x31, 0x42)) };
        art.Children.Add(_poster);
        Grid.SetColumn(art, 1);
        Grid.SetColumn(_title, 2);
        row.Children.Add(_tick);
        row.Children.Add(art);
        row.Children.Add(_title);
        _frame.Child = row;
        Content = _frame;
    }

    public async void Show(Game game)
    {
        _id = game.Id;
        _title.Text = game.Title;
        _title.FontFamily = TypeScale.UiFont;
        _title.FontSize = TypeScale.Scaled(21);
        _title.Foreground = new SolidColorBrush(TypeScale.Primary);
        _poster.Source = null;
        try
        {
            var art = await ImageLoader.LoadAsync(game.Art.Cover, 60);
            if (_id == game.Id) _poster.Source = art;
        }
        catch (Exception ex) { CrashLog.Write("Pick list", ex); } // the plain square stays
    }

    public void Paint(bool focused, bool chosen)
    {
        _tick.Glyph = chosen ? "\uE73E" : "\uEA3A";
        _tick.Foreground = new SolidColorBrush(chosen ? Accent.Line : TypeScale.Disabled);
        _frame.BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent);
        _frame.Background = new SolidColorBrush(focused ? Color.FromArgb(255, 0x22, 0x28, 0x36) : Colors.Transparent);
        AutomationProperties.SetName(this, $"{_title.Text}, {(chosen ? "in the collection" : "not in the collection")}");
    }
}
