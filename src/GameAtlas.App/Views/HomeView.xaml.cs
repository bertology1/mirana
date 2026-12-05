using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

public enum DockAction { Library, Sync, Updates, Settings, Exit }

/// <summary>What a game's action buttons on the home screen do.</summary>
public enum HomeAction { Play, Options, Lossless, Artwork }

/// <summary>
/// Home: the game row at the top, the highlighted game's details below it (logo, chips, description,
/// actions), and the dock. Focus moves between the profile picture (up), the row, the actions and the dock.
/// Power: details come from the on-disk cache only, read after the selection has been still for 150 ms.
/// </summary>
public sealed partial class HomeView : UserControl, IInputView
{
    private enum Zone { Profile, Row, Actions, Dock }

    private const int RecentCount = 16;
    private const double GapRatio = 0.08;
    private const double LeftMargin = 80;

    private static readonly (DockAction Action, string Label, string Glyph)[] DockItems =
    [
        (DockAction.Library, "All Games", ""),
        (DockAction.Sync, "Sync Library", ""),
        (DockAction.Updates, "Updates", ""),
        (DockAction.Settings, "Settings", ""),
        (DockAction.Exit, "Exit", ""),
    ];

    private readonly List<GameTile> _tiles = [];
    private readonly List<Border> _dockButtons = [];
    private readonly List<(HomeAction Action, Border Element)> _actions = [];
    private readonly DispatcherQueueTimer _detailsTimer;
    private readonly DispatcherQueue _dispatcher;
    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _recent = [];
    private GameDetails? _details;
    private int _index;
    private int _dockIndex;
    private int _actionIndex;
    private Zone _zone = Zone.Row;
    private bool _syncing;
    private bool _moreOpen;
    private bool _updatesBadge;
    private double _tile = 200;
    private string? _logoSource;
    private string? _detailsFor;

    public event Action<Game>? LaunchRequested;
    public event Action<DockAction>? DockRequested;
    /// <summary>Game options (artwork, Lossless Scaling, details match).</summary>
    public event Action<Game>? OptionsRequested;
    public event Action<Game>? LosslessRequested;
    public event Action<Game>? ArtworkRequested;
    /// <summary>The highlighted game changed (null for All Games or the dock).</summary>
    public event Action<Game?>? SelectionChanged;
    /// <summary>The profile picture in the top bar gained (true) or lost focus.</summary>
    public event Action<bool>? ProfileFocusChanged;
    public event Action? ProfileRequested;

    public HomeView()
    {
        InitializeComponent();
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Track.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(220) };
        LogoImage.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(200) };
        DetailsPanel.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) };
        _detailsTimer = _dispatcher.CreateTimer();
        _detailsTimer.Interval = TimeSpan.FromMilliseconds(150);
        _detailsTimer.IsRepeating = false;
        _detailsTimer.Tick += async (_, _) => await LoadDetailsAsync();
        App.Services.Details.Updated += id => _dispatcher.TryEnqueue(() =>
        {
            if (id == Selected?.Id) { _detailsFor = null; _ = LoadDetailsAsync(); }
        });
        BuildDock();
        SizeChanged += (_, _) => Layout();
        MoreHints.SetHints(("B", "Close"));
        UpdateHints();
    }

    /// <summary>The highlighted game, or null on All Games / the dock.</summary>
    internal Game? Selected => _zone != Zone.Dock && _index < _recent.Count ? _recent[_index] : null;

    public void SetGames(IReadOnlyList<Game> games)
    {
        var selectedId = _index < _recent.Count ? _recent[_index].Id : null;
        _games = games;
        _recent = games.Take(RecentCount).ToList();

        Track.Children.Clear();
        _tiles.Clear();
        foreach (var g in _recent) AddTile(t => t.SetGame(g));
        AddTile(t => t.ShowAllGames(games.Count));

        // Keep the same game selected after a sync, unless it moved off the row.
        var found = selectedId is null ? -1 : _recent.ToList().FindIndex(g => g.Id == selectedId);
        _index = Math.Clamp(found >= 0 ? found : _index, 0, _tiles.Count - 1);
        _detailsFor = null;
        UpdateEmpty();
        Layout();
        UpdateSelection();
    }

    /// <summary>Re-renders tiles and actions (e.g. the LS badge after a settings change).</summary>
    public void RefreshTiles()
    {
        foreach (var t in _tiles) t.RefreshBadges();
        BuildActions();
        UpdateFocus();
    }

    public void SetSyncing(bool syncing)
    {
        _syncing = syncing;
        Hints.Status = syncing ? "Syncing stores…" : "";
        UpdateEmpty();
    }

    /// <summary>A dot on the Updates button when updates are waiting.</summary>
    public void SetUpdatesBadge(bool show)
    {
        _updatesBadge = show;
        var i = Array.FindIndex(DockItems, d => d.Action == DockAction.Updates);
        if (_dockButtons.ElementAtOrDefault(i) is { Child: Grid g } && g.Children.Count > 1)
            g.Children[1].Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    public void OnShown() => UpdateSelection();

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (_moreOpen)
        {
            switch (action)
            {
                case GameAction.Up: MoreScroller.ChangeView(null, MoreScroller.VerticalOffset - 120, null); break;
                case GameAction.Down: MoreScroller.ChangeView(null, MoreScroller.VerticalOffset + 120, null); break;
                case GameAction.B or GameAction.Y or GameAction.A: sounds.Play(UiSound.Back); CloseMore(); break;
            }
            return;
        }

        switch (_zone)
        {
            case Zone.Profile:
                switch (action)
                {
                    case GameAction.A: sounds.Play(UiSound.Open); ProfileRequested?.Invoke(); break;
                    case GameAction.Down or GameAction.B: sounds.Play(UiSound.Move); SetZone(Zone.Row); break;
                    default: sounds.Play(UiSound.Bump); break;
                }
                break;

            case Zone.Row:
                switch (action)
                {
                    case GameAction.Left: Move(-1); break;
                    case GameAction.Right: Move(1); break;
                    case GameAction.LB: Move(-5); break;
                    case GameAction.RB: Move(5); break;
                    case GameAction.Down: sounds.Play(UiSound.Move); SetZone(_actions.Count > 0 ? Zone.Actions : Zone.Dock); break;
                    case GameAction.Up: sounds.Play(UiSound.Move); SetZone(Zone.Profile); break;
                    case GameAction.A: Activate(_index); break;
                    case GameAction.Y when Selected is not null && !string.IsNullOrWhiteSpace(_details?.Description): sounds.Play(UiSound.Open); OpenMore(); break;
                    case GameAction.Y: sounds.Play(UiSound.Bump); break;
                    case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
                    case GameAction.Menu: sounds.Play(UiSound.Open); DockRequested?.Invoke(DockAction.Settings); break;
                    case GameAction.B:
                        sounds.Play(_index == 0 ? UiSound.Bump : UiSound.Back);
                        _index = 0;
                        UpdateSelection();
                        break;
                }
                break;

            case Zone.Actions:
                switch (action)
                {
                    case GameAction.Left or GameAction.Right:
                        var next = Math.Clamp(_actionIndex + (action == GameAction.Left ? -1 : 1), 0, _actions.Count - 1);
                        sounds.Play(next == _actionIndex ? UiSound.Bump : UiSound.Move);
                        _actionIndex = next;
                        UpdateFocus();
                        break;
                    case GameAction.Up or GameAction.B: sounds.Play(UiSound.Move); SetZone(Zone.Row); break;
                    case GameAction.Down: sounds.Play(UiSound.Move); SetZone(Zone.Dock); break;
                    case GameAction.A: RunAction(_actions[_actionIndex].Action); break;
                    case GameAction.Y when !string.IsNullOrWhiteSpace(_details?.Description): sounds.Play(UiSound.Open); OpenMore(); break;
                    default: break;
                }
                break;

            case Zone.Dock:
                switch (action)
                {
                    case GameAction.Left or GameAction.Right:
                        var next = Math.Clamp(_dockIndex + (action == GameAction.Left ? -1 : 1), 0, DockItems.Length - 1);
                        sounds.Play(next == _dockIndex ? UiSound.Bump : UiSound.Move);
                        _dockIndex = next;
                        UpdateFocus();
                        break;
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.Up: sounds.Play(UiSound.Move); SetZone(_actions.Count > 0 ? Zone.Actions : Zone.Row); break;
                    case GameAction.B: sounds.Play(UiSound.Back); SetZone(Zone.Row); break;
                    case GameAction.A:
                        sounds.Play(DockItems[_dockIndex].Action is DockAction.Sync or DockAction.Exit ? UiSound.Confirm : UiSound.Open);
                        DockRequested?.Invoke(DockItems[_dockIndex].Action);
                        break;
                }
                break;
        }
    }

    private void SetZone(Zone zone)
    {
        var wasDock = _zone == Zone.Dock;
        _zone = zone;
        if (zone == Zone.Actions) _actionIndex = Math.Clamp(_actionIndex, 0, Math.Max(0, _actions.Count - 1));
        ProfileFocusChanged?.Invoke(zone == Zone.Profile);
        if (wasDock != (zone == Zone.Dock)) UpdateSelection(); // the backdrop and details follow the row, not the dock
        else UpdateFocus();
    }

    private void RunAction(HomeAction action)
    {
        if (Selected is not { } game) return;
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case HomeAction.Play: LaunchRequested?.Invoke(game); break; // MainWindow plays the launch sound
            case HomeAction.Options: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(game); break;
            case HomeAction.Lossless: sounds.Play(UiSound.Open); LosslessRequested?.Invoke(game); break;
            case HomeAction.Artwork: sounds.Play(UiSound.Open); ArtworkRequested?.Invoke(game); break;
        }
    }

    private void AddTile(Action<GameTile> init)
    {
        var index = _tiles.Count;
        var tile = new GameTile { DimWhenUnselected = true, Width = _tile, Height = _tile, DecodeWidth = 300 };
        init(tile);
        tile.Tapped += (_, _) =>
        {
            App.Services.Sounds.Play(UiSound.Move);
            if (index == _index && _zone == Zone.Row) Activate(index);
            else { _index = index; _zone = Zone.Row; ProfileFocusChanged?.Invoke(false); UpdateSelection(); }
        };
        _tiles.Add(tile);
        Track.Children.Add(tile);
    }

    private void Activate(int index)
    {
        if (index < _recent.Count) LaunchRequested?.Invoke(_recent[index]);
        else { App.Services.Sounds.Play(UiSound.Open); DockRequested?.Invoke(DockAction.Library); }
    }

    private void Move(int delta)
    {
        var next = Math.Clamp(_index + delta, 0, _tiles.Count - 1);
        if (next == _index) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(Math.Abs(delta) > 1 ? UiSound.Page : UiSound.Move);
        _index = next;
        UpdateSelection();
    }

    private void Layout()
    {
        if (ActualWidth <= 0) return;
        _tile = Math.Round(Math.Clamp(Math.Min(ActualHeight * 0.24, ActualWidth * 0.12), 120, 260));
        CarouselHost.Height = Math.Round(_tile * 1.12);
        Track.Spacing = Math.Round(_tile * GapRatio);
        foreach (var t in _tiles) { t.Width = _tile; t.Height = _tile; }
        Canvas.SetTop(Track, Math.Round(_tile * 0.06));
        var dock = Math.Round(Math.Clamp(_tile * 0.3, 48, 72));
        foreach (var b in _dockButtons) b.Width = b.Height = dock;
        Position();
    }

    /// <summary>Keeps the selected tile at the left margin, like a console home row.</summary>
    private void Position()
    {
        var x = LeftMargin - _index * (_tile + Track.Spacing);
        Track.Translation = new Vector3((float)x, 0, 0);
    }

    private void UpdateSelection()
    {
        Position();
        var game = Selected;
        SelectionChanged?.Invoke(game);
        _ = UpdateLogoAsync(game?.Art.Logo);
        TitleText.Text = game?.Title ?? (_index < _tiles.Count && _games.Count > 0 ? "All Games" : "");
        DescriptionText.Text = "";
        Chips.Children.Clear();
        if (game is null)
        {
            _details = null;
            _detailsFor = null;
            if (_index >= _recent.Count && _games.Count > 0) AddChip(_games.Count == 1 ? "1 game" : $"{_games.Count} games");
        }
        else
        {
            // Local facts right away; RAWG details once the selection settles.
            RenderChips(game, _detailsFor == game.Id ? _details : null);
            if (_detailsFor == game.Id) RenderDescription();
            _detailsTimer.Stop();
            _detailsTimer.Start();
        }
        BuildActions();
        UpdateFocus();
    }

    private void UpdateFocus()
    {
        for (var i = 0; i < _tiles.Count; i++) _tiles[i].IsSelected = _zone is Zone.Row or Zone.Actions && i == _index;
        for (var i = 0; i < _dockButtons.Count; i++) SetSelected(_dockButtons[i], _zone == Zone.Dock && i == _dockIndex, round: true);
        for (var i = 0; i < _actions.Count; i++) SetSelected(_actions[i].Element, _zone == Zone.Actions && i == _actionIndex, round: false);
        if (_zone == Zone.Dock) Hints.Status = DockItems[_dockIndex].Label;
        else Hints.Status = _syncing ? "Syncing stores…" : "";
        UpdateHints();
    }

    private async Task LoadDetailsAsync()
    {
        if (Selected is not { } game || _detailsFor == game.Id) return;
        var details = await App.Services.Details.GetCachedAsync(game.Id);
        if (Selected?.Id != game.Id) return; // moved on while reading
        _detailsFor = game.Id;
        _details = details is { Found: true } ? details : null;
        RenderChips(game, _details);
        RenderDescription();
        UpdateHints();
    }

    private void RenderDescription() =>
        DescriptionText.Text = _details?.Description is { Length: > 0 } d ? d.Trim() : "";

    private void RenderChips(Game game, GameDetails? details)
    {
        Chips.Children.Clear();
        if (game.PlaytimeMinutes is int minutes and > 0)
            AddChip(minutes >= 60 ? $"{minutes / 60} h played" : $"{minutes} min played", "");
        if (game.LastPlayed is { } last) AddChip(LastPlayedText(last), "");
        else AddChip(game.Store.Display());
        if (details is not null)
        {
            foreach (var genre in details.Genres.Take(2)) AddChip(genre);
            if (details.ReleaseYear is { } year) AddChip(year.ToString());
            if (details.Metacritic is { } score) AddChip(score.ToString(), null, MetacriticColor(score));
        }
    }

    internal static string LastPlayedText(DateTimeOffset when)
    {
        var days = (DateTime.Now.Date - when.ToLocalTime().Date).Days;
        return days switch
        {
            <= 0 => "Played today",
            1 => "Played yesterday",
            < 7 => $"Played {days} days ago",
            _ => $"Played {when.ToLocalTime():d MMM yyyy}",
        };
    }

    private static Color MetacriticColor(int score) => score switch
    {
        >= 75 => Color.FromArgb(255, 0x66, 0xCC, 0x33),
        >= 50 => Color.FromArgb(255, 0xFF, 0xCC, 0x33),
        _ => Color.FromArgb(255, 0xFF, 0x00, 0x00),
    };

    private void AddChip(string text, string? glyph = null, Color? score = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (glyph is not null) content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14, Opacity = 0.85 });
        var label = new TextBlock { Text = text, FontSize = 15, FontWeight = score is null ? FontWeights.Normal : FontWeights.Bold };
        if (score is not null) label.Foreground = new SolidColorBrush(Color.FromArgb(255, 0x10, 0x12, 0x18));
        content.Children.Add(label);
        var chip = new Border
        {
            Padding = new Thickness(12, 5, 12, 6),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(score ?? Color.FromArgb(0x59, 0, 0, 0)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)),
            BorderThickness = new Thickness(score is null ? 1 : 0),
            Child = content,
        };
        if (score is not null) ToolTipService.SetToolTip(chip, "Metacritic");
        Chips.Children.Add(chip);
    }

    private void BuildActions()
    {
        Actions.Children.Clear();
        _actions.Clear();
        if (Selected is not { } game) { if (_zone == Zone.Actions) _zone = Zone.Row; return; }
        Add(HomeAction.Play, "Play", "", primary: true);
        Add(HomeAction.Options, "Game options", "");
        if (App.Services.LosslessExe is not null)
            Add(HomeAction.Lossless, App.Services.IsLosslessEnabled(game.Id) ? "Lossless Scaling · On" : "Lossless Scaling", "");
        Add(HomeAction.Artwork, "Change artwork", "");
        _actionIndex = Math.Clamp(_actionIndex, 0, _actions.Count - 1);

        void Add(HomeAction action, string label, string glyph, bool primary = false)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 18 });
            content.Children.Add(new TextBlock { Text = label, FontSize = 17, FontWeight = FontWeights.SemiBold });
            var button = new Border
            {
                Padding = new Thickness(22, 11, 22, 12),
                CornerRadius = new CornerRadius(8),
                Background = primary ? (Brush)Application.Current.Resources["AccentBrush"] : new SolidColorBrush(Color.FromArgb(0x8C, 0x1F, 0x23, 0x2D)),
                BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
                Child = content,
                Tag = primary,
            };
            if (primary) foreach (var child in content.Children) SetForeground(child, (Brush)Application.Current.Resources["BgBrush"]);
            var index = _actions.Count;
            button.Tapped += (_, _) => { _zone = Zone.Actions; _actionIndex = index; UpdateFocus(); RunAction(action); };
            _actions.Add((action, button));
            Actions.Children.Add(button);
        }
    }

    private static void SetForeground(UIElement e, Brush brush)
    {
        if (e is TextBlock t) t.Foreground = brush;
        else if (e is FontIcon f) f.Foreground = brush;
    }

    private void OpenMore()
    {
        if (Selected is not { } game || _details is null) return;
        _moreOpen = true;
        MoreTitle.Text = _details.Name.Length > 0 ? _details.Name : game.Title;
        var facts = new List<string>();
        if (_details.Genres.Count > 0) facts.Add(string.Join(", ", _details.Genres));
        if (_details.Released is { } r) facts.Add($"Released {r}");
        if (_details.Developers.Count > 0) facts.Add($"Developer: {string.Join(", ", _details.Developers)}");
        if (_details.Publishers.Count > 0) facts.Add($"Publisher: {string.Join(", ", _details.Publishers)}");
        if (_details.Metacritic is { } m) facts.Add($"Metacritic {m}");
        if (_details.AveragePlaytimeHours is int h and > 0) facts.Add($"Average play time {h} h");
        MoreFacts.Text = string.Join("  ·  ", facts);
        MoreText.Text = _details.Description ?? "";
        MoreScroller.ChangeView(null, 0, null, disableAnimation: true);
        MorePanel.Visibility = Visibility.Visible;
    }

    private void CloseMore()
    {
        _moreOpen = false;
        MorePanel.Visibility = Visibility.Collapsed;
    }

    private async Task UpdateLogoAsync(string? source)
    {
        if (source == _logoSource) return;
        _logoSource = source;
        LogoImage.Opacity = 0;
        TitleText.Opacity = 1;
        var image = await ImageLoader.LoadAsync(source, 460);
        if (source != _logoSource) return; // selection moved on while loading
        LogoImage.Source = image;
        LogoImage.Opacity = image is null ? 0 : 1;
        TitleText.Opacity = image is null ? 1 : 0;
        if (image is not null)
            image.ImageFailed += (_, _) => { if (source == _logoSource) { LogoImage.Opacity = 0; TitleText.Opacity = 1; } };
    }

    private void UpdateHints()
    {
        var more = Selected is not null && !string.IsNullOrWhiteSpace(_details?.Description);
        switch (_zone)
        {
            case Zone.Profile: Hints.SetHints(("B", "Back"), ("A", "Profile")); break;
            case Zone.Dock: Hints.SetHints(("B", "Back"), ("A", "OK")); break;
            case Zone.Actions when more: Hints.SetHints(("Y", "More"), ("B", "Back"), ("A", "Select")); break;
            case Zone.Actions: Hints.SetHints(("B", "Back"), ("A", "Select")); break;
            default:
                if (Selected is null) Hints.SetHints(("☰", "Settings"), ("A", "Open"));
                else if (more) Hints.SetHints(("Y", "More"), ("X", "Options"), ("☰", "Settings"), ("A", "Play"));
                else Hints.SetHints(("X", "Options"), ("☰", "Settings"), ("A", "Play"));
                break;
        }
    }

    private void UpdateEmpty()
    {
        EmptyText.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = _games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Text = _syncing ? "Looking for your games…" : "No games found yet. Choose Sync Library below to look again.";
    }

    private void BuildDock()
    {
        for (var i = 0; i < DockItems.Length; i++)
        {
            var (action, label, glyph) = DockItems[i];
            var index = i;
            var content = new Grid();
            content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 22 });
            content.Children.Add(new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = (Brush)Application.Current.Resources["AccentBrush"],
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 6, 0),
                Visibility = Visibility.Collapsed,
            });
            var button = new Border
            {
                Width = 60,
                Height = 60,
                CornerRadius = new CornerRadius(999),
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x1F, 0x23, 0x2D)),
                BorderBrush = (Brush)Application.Current.Resources["AccentBrush"],
                Child = content,
            };
            ToolTipService.SetToolTip(button, label);
            button.ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(150) };
            button.SizeChanged += (_, e) => button.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            button.Tapped += (_, _) => { App.Services.Sounds.Play(UiSound.Confirm); _dockIndex = index; SetZone(Zone.Dock); DockRequested?.Invoke(action); };
            _dockButtons.Add(button);
            Dock.Children.Add(button);
        }
        SetUpdatesBadge(_updatesBadge);
    }

    private static void SetSelected(Border b, bool selected, bool round)
    {
        b.BorderThickness = new Thickness(selected ? 3 : 0);
        if (round)
        {
            b.Scale = selected ? new Vector3(1.08f, 1.08f, 1) : Vector3.One;
            if (b.Child is Grid g && g.Children.Count > 0 && g.Children[0] is FontIcon icon)
            {
                if (selected) icon.Foreground = (Brush)Application.Current.Resources["AccentBrush"];
                else icon.ClearValue(IconElement.ForegroundProperty);
            }
        }
    }
}
