using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

public enum DockAction { Library, Sync, Settings, Exit }

public sealed partial class HomeView : UserControl, IInputView
{
    private const int RecentCount = 12;
    private const double GapRatio = 0.07;

    private static readonly (DockAction Action, string Label, string Glyph)[] DockItems =
    [
        (DockAction.Library, "All Games", ""),
        (DockAction.Sync, "Sync Library", ""),
        (DockAction.Settings, "Settings", ""),
        (DockAction.Exit, "Exit", ""),
    ];

    private readonly List<GameTile> _tiles = [];
    private readonly List<Border> _dockButtons = [];
    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _recent = [];
    private int _index;
    private int _dockIndex;
    private bool _inDock;
    private bool _syncing;
    private double _tile = 280;
    private string? _logoSource;

    public event Action<Game>? LaunchRequested;
    public event Action<DockAction>? DockRequested;
    /// <summary>Y on a game: its options (artwork, Lossless Scaling).</summary>
    public event Action<Game>? OptionsRequested;
    /// <summary>The highlighted game changed (null for All Games or the dock).</summary>
    public event Action<Game?>? SelectionChanged;

    public HomeView()
    {
        InitializeComponent();
        // The carousel slides on the compositor thread.
        Track.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(260) };
        LogoImage.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(250) };
        BuildDock();
        CarouselHost.SizeChanged += (_, _) => Layout();
        UpdateHints();
    }

    public void SetGames(IReadOnlyList<Game> games)
    {
        var selectedId = _index < _recent.Count ? _recent[_index].Id : null;
        _games = games;
        _recent = games.Take(RecentCount).ToList();

        Track.Children.Clear();
        _tiles.Clear();
        foreach (var g in _recent) AddTile(t => t.SetGame(g));
        AddTile(t => t.ShowAllGames(games.Count));

        // Keep the same game selected after a sync, unless it moved off the carousel.
        var found = selectedId is null ? -1 : _recent.ToList().FindIndex(g => g.Id == selectedId);
        _index = Math.Clamp(found >= 0 ? found : _index, 0, _tiles.Count - 1);
        UpdateEmpty();
        Layout();
        UpdateSelection();
    }

    /// <summary>Re-renders tiles (e.g. the LS badge after a settings change).</summary>
    public void RefreshTiles()
    {
        foreach (var t in _tiles) t.RefreshBadges();
    }

    public void SetSyncing(bool syncing)
    {
        _syncing = syncing;
        Hints.Status = syncing ? "Syncing stores…" : "";
        UpdateEmpty();
    }

    public void OnShown() => UpdateSelection();

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (!_inDock)
        {
            switch (action)
            {
                case GameAction.Left: Move(-1); break;
                case GameAction.Right: Move(1); break;
                case GameAction.Down: sounds.Play(UiSound.Move); _inDock = true; UpdateSelection(); break;
                case GameAction.Up: sounds.Play(UiSound.Bump); break;
                case GameAction.A: Activate(_index); break;
                case GameAction.Y when _index < _recent.Count: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(_recent[_index]); break;
                case GameAction.Y: sounds.Play(UiSound.Bump); break;
                case GameAction.Menu: sounds.Play(UiSound.Open); DockRequested?.Invoke(DockAction.Settings); break;
                case GameAction.B:
                    sounds.Play(_index == 0 ? UiSound.Bump : UiSound.Back);
                    _index = 0;
                    UpdateSelection();
                    break;
            }
        }
        else
        {
            switch (action)
            {
                case GameAction.Left or GameAction.Right:
                    var next = Math.Clamp(_dockIndex + (action == GameAction.Left ? -1 : 1), 0, DockItems.Length - 1);
                    sounds.Play(next == _dockIndex ? UiSound.Bump : UiSound.Move);
                    _dockIndex = next;
                    UpdateSelection();
                    break;
                case GameAction.Down: sounds.Play(UiSound.Bump); break;
                case GameAction.Up: sounds.Play(UiSound.Move); _inDock = false; UpdateSelection(); break;
                case GameAction.B: sounds.Play(UiSound.Back); _inDock = false; UpdateSelection(); break;
                case GameAction.A:
                    sounds.Play(DockItems[_dockIndex].Action is DockAction.Library or DockAction.Settings ? UiSound.Open : UiSound.Confirm);
                    DockRequested?.Invoke(DockItems[_dockIndex].Action);
                    break;
            }
        }
    }

    private void AddTile(Action<GameTile> init)
    {
        var index = _tiles.Count;
        var tile = new GameTile { DimWhenUnselected = true, Width = _tile, Height = _tile, DecodeWidth = 420 };
        init(tile);
        tile.Tapped += (_, _) =>
        {
            App.Services.Sounds.Play(UiSound.Move);
            _inDock = false;
            if (index == _index) Activate(index);
            else { _index = index; UpdateSelection(); }
        };
        _tiles.Add(tile);
        Track.Children.Add(tile);
    }

    private void Activate(int index)
    {
        if (index < _recent.Count) LaunchRequested?.Invoke(_recent[index]); // MainWindow plays the launch sound
        else { App.Services.Sounds.Play(UiSound.Open); DockRequested?.Invoke(DockAction.Library); }
    }

    private void Move(int delta)
    {
        var next = Math.Clamp(_index + delta, 0, _tiles.Count - 1);
        if (next == _index) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Move);
        _index = next;
        UpdateSelection();
    }

    private void Layout()
    {
        if (ActualWidth <= 0) return;
        _tile = Math.Round(Math.Min(ActualHeight * 0.34, ActualWidth * 0.24));
        Track.Spacing = Math.Round(_tile * GapRatio);
        foreach (var t in _tiles) { t.Width = _tile; t.Height = _tile; }
        Canvas.SetTop(Track, Math.Max(0, (CarouselHost.ActualHeight - _tile) / 2));
        foreach (var b in _dockButtons) { b.Width = b.Height = Math.Round(_tile * 0.24); }
        Position();
    }

    /// <summary>Slides the track so the selected tile is centred.</summary>
    private void Position()
    {
        var x = CarouselHost.ActualWidth / 2 - (_index * (_tile + Track.Spacing) + _tile / 2);
        Track.Translation = new Vector3((float)x, 0, 0);
    }

    private void UpdateSelection()
    {
        for (var i = 0; i < _tiles.Count; i++) _tiles[i].IsSelected = !_inDock && i == _index;
        for (var i = 0; i < _dockButtons.Count; i++) SetDockSelected(_dockButtons[i], _inDock && i == _dockIndex);
        Position();

        var game = !_inDock && _index < _recent.Count ? _recent[_index] : null;
        TitleText.Text = _inDock ? DockItems[_dockIndex].Label : game?.Title ?? "All Games";
        SelectionChanged?.Invoke(game);
        _ = UpdateLogoAsync(game?.Art.Logo);
        UpdateHints();
    }

    /// <summary>The highlighted game, or null on All Games / the dock.</summary>
    internal Game? Selected => !_inDock && _index < _recent.Count ? _recent[_index] : null;

    private async Task UpdateLogoAsync(string? source)
    {
        if (source == _logoSource) return;
        _logoSource = source;
        LogoImage.Opacity = 0;
        var image = await ImageLoader.LoadAsync(source, 380);
        if (source != _logoSource) return; // selection moved on while loading
        LogoImage.Source = image;
        LogoImage.Opacity = image is null ? 0 : 1;
        if (image is not null)
            image.ImageFailed += (_, _) => { if (source == _logoSource) LogoImage.Opacity = 0; };
    }

    private void UpdateHints()
    {
        if (_inDock) Hints.SetHints(("B", "Back"), ("A", "OK"));
        else if (_index < _recent.Count) Hints.SetHints(("Y", "Options"), ("☰", "Settings"), ("A", "Start"));
        else Hints.SetHints(("☰", "Settings"), ("A", "Open"));
    }

    private void UpdateEmpty()
    {
        EmptyText.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = _syncing ? "Looking for your games…" : "No games found yet. Choose Sync Library below to look again.";
    }

    private void BuildDock()
    {
        for (var i = 0; i < DockItems.Length; i++)
        {
            var (action, label, glyph) = DockItems[i];
            var index = i;
            var button = new Border
            {
                Width = 68,
                Height = 68,
                CornerRadius = new CornerRadius(999),
                Background = (Brush)Application.Current.Resources["PanelBrush"],
                BorderBrush = (Brush)Application.Current.Resources["AccentBrush"],
                Child = new FontIcon { Glyph = glyph, FontSize = 26 },
            };
            ToolTipService.SetToolTip(button, label);
            button.ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(150) };
            button.SizeChanged += (_, e) => button.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            button.Tapped += (_, _) => { App.Services.Sounds.Play(UiSound.Confirm); _inDock = true; _dockIndex = index; UpdateSelection(); DockRequested?.Invoke(action); };
            _dockButtons.Add(button);
            Dock.Children.Add(button);
        }
    }

    private static void SetDockSelected(Border b, bool selected)
    {
        b.BorderThickness = new Thickness(selected ? 4 : 0);
        b.Scale = selected ? new Vector3(1.08f, 1.08f, 1) : Vector3.One;
        if (b.Child is not FontIcon icon) return;
        if (selected) icon.Foreground = (Brush)Application.Current.Resources["AccentBrush"];
        else icon.ClearValue(IconElement.ForegroundProperty);
    }
}
