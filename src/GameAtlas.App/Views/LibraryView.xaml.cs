using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

public sealed partial class LibraryView : UserControl, IInputView
{
    private const int Columns = 6;

    private IReadOnlyList<Game> _games = [];
    private List<Game> _shown = [];
    private List<StoreId?> _filters = [null];
    private int _filter;
    private bool _byTitle;
    private int _index;

    public event Action<Game>? LaunchRequested;
    public event Action? BackRequested;
    public event Action<Game>? OptionsRequested;

    public LibraryView()
    {
        InitializeComponent();
        Scroller.SizeChanged += (_, e) => SizeTiles(e.NewSize.Width);
        Hints.SetHints(("X", "Sort"), ("Y", "Game options"), ("B", "Home"), ("A", "Play"));
    }

    /// <summary>Text size changed: the hints and meta text follow it.</summary>
    public void ApplyStyle()
    {
        MetaText.FontSize = CurrentText.FontSize = GameAtlas.App.Services.UiStyle.Size(GameAtlas.Core.Ui.TextRole.Secondary);
        Hints.Refresh();
    }

    public void SetGames(IReadOnlyList<Game> games)
    {
        var current = _filters.ElementAtOrDefault(_filter);
        _games = games;
        StoreId[] order = [StoreId.Steam, StoreId.Xbox, StoreId.Epic, StoreId.Gog];
        _filters = [null, .. order.Where(s => games.Any(g => g.Store == s)).Select(s => (StoreId?)s)];
        _filter = Math.Max(0, _filters.IndexOf(current));
        Apply(keepSelection: true);
    }

    public void OnShown() => Select(_index);

    /// <summary>The highlighted game (the Game drawer applies to it).</summary>
    internal Game? Selected => _index >= 0 && _index < _shown.Count ? _shown[_index] : null;

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var last = _shown.Count - 1;
        switch (action)
        {
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up: if (_index - Columns >= 0) Move(_index - Columns); else sounds.Play(UiSound.Bump); break;
            case GameAction.Down: if (_index < last) Move(Math.Min(last, _index + Columns)); else sounds.Play(UiSound.Bump); break;
            // LB/RB switch sections (MainWindow); the triggers switch the store filter.
            case GameAction.LT: sounds.Play(UiSound.Page); _filter = (_filter - 1 + _filters.Count) % _filters.Count; Apply(false); break;
            case GameAction.RT: sounds.Play(UiSound.Page); _filter = (_filter + 1) % _filters.Count; Apply(false); break;
            case GameAction.X: sounds.Play(UiSound.Page); _byTitle = !_byTitle; Apply(false); break;
            case GameAction.Y when _index <= last && last >= 0: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(_shown[_index]); break;
            case GameAction.A when _index <= last && last >= 0: LaunchRequested?.Invoke(_shown[_index]); break;
            case GameAction.B: sounds.Play(UiSound.Back); BackRequested?.Invoke(); break;
        }
    }

    private void Move(int index)
    {
        var next = Math.Clamp(index, 0, Math.Max(0, _shown.Count - 1));
        App.Services.Sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
        if (next != _index) Select(next);
    }

    /// <summary>Re-renders visible tiles (e.g. the LS badge after a settings change).</summary>
    public void RefreshTiles()
    {
        for (var i = 0; i < _shown.Count; i++)
            if (Repeater.TryGetElement(i) is GameTile tile) tile.RefreshBadges();
    }

    private void Apply(bool keepSelection)
    {
        var selectedId = keepSelection ? _shown.ElementAtOrDefault(_index)?.Id : null;
        var store = _filters[_filter];
        IEnumerable<Game> list = store is null ? _games : _games.Where(g => g.Store == store);
        if (_byTitle) list = list.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase);
        _shown = list.ToList();

        Repeater.ItemsSource = _shown;
        EmptyText.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MetaText.Text = $"{_shown.Count} games · sorted by {(_byTitle ? "title" : "last played")}";
        BuildTabs();

        var keep = selectedId is null ? -1 : _shown.FindIndex(g => g.Id == selectedId);
        _index = Math.Max(0, keep);
        Scroller.ChangeView(null, 0, null, true);
        Select(_index);
    }

    private void Select(int index)
    {
        if (_shown.Count == 0) { CurrentText.Text = ""; return; }
        SetTileSelected(_index, false);
        _index = Math.Clamp(index, 0, _shown.Count - 1);
        SetTileSelected(_index, true);
        CurrentText.Text = _shown[_index].Title;

        var element = Repeater.GetOrCreateElement(_index);
        element.UpdateLayout();
        element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = true });
    }

    private void SetTileSelected(int index, bool selected)
    {
        if (Repeater.TryGetElement(index) is GameTile tile) tile.IsSelected = selected;
    }

    private void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not GameTile tile) return;
        var index = args.Index;
        tile.SetGame(_shown[index]);
        tile.DimWhenUnselected = true;
        tile.IsSelected = index == _index;
        tile.Tapped -= OnTileTapped;
        tile.Tapped += OnTileTapped;
    }

    private void OnTileTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        if (index == _index) LaunchRequested?.Invoke(_shown[index]);
        else Select(index);
    }

    /// <summary>Exactly six square columns at any window size.</summary>
    private void SizeTiles(double width)
    {
        var inner = width - Scroller.Padding.Left - Scroller.Padding.Right;
        var size = Math.Floor((inner - (Columns - 1) * GridLayout.MinColumnSpacing) / Columns);
        if (size <= 0) return;
        GridLayout.MinItemWidth = size;
        GridLayout.MinItemHeight = size;
    }

    private void BuildTabs()
    {
        Tabs.Children.Clear();
        for (var i = 0; i < _filters.Count; i++)
        {
            var active = i == _filter;
            var index = i;
            var tab = new Border
            {
                Padding = new Thickness(20, 8, 20, 9),
                CornerRadius = new CornerRadius(999),
                Background = active ? (Brush)Application.Current.Resources["AccentBrush"] : null,
                Child = new TextBlock
                {
                    Text = _filters[i]?.Display() ?? "All",
                    FontSize = 17,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = active
                        ? (Brush)Application.Current.Resources["BgBrush"]
                        : (Brush)Application.Current.Resources["MutedBrush"],
                },
            };
            tab.Tapped += (_, _) => { _filter = index; Apply(false); };
            Tabs.Children.Add(tab);
        }
    }
}
