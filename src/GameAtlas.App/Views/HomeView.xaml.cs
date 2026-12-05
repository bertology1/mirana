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

public enum DockAction { Library }

/// <summary>What a game's action buttons on the home screen do.</summary>
public enum HomeAction { Play, Options, Lossless, Artwork }

/// <summary>
/// Home: the game row at the top and the highlighted game's details below it (logo, chips, description,
/// actions). Focus moves between the profile picture (up), the row and the actions. Device and game menus
/// live in the drawers (View / Menu), which MainWindow opens. Everything is sized from the window, on resize only.
/// Power: details come from the on-disk cache only, read after the selection has been still for 150 ms.
/// </summary>
public sealed partial class HomeView : UserControl, IInputView
{
    private enum Zone { Profile, Row, Actions }

    private const int RecentCount = 16;
    /// <summary>Unselected tiles are this fraction of the selected size (24 % vs 28 % of the window height).</summary>
    private const float UnselectedScale = 0.86f;
    private double _left = 80;

    private readonly List<GameTile> _tiles = [];
    private readonly List<(HomeAction Action, Border Element)> _actions = [];
    private readonly DispatcherQueueTimer _detailsTimer;
    private readonly DispatcherQueue _dispatcher;
    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _recent = [];
    private GameDetails? _details;
    private int _index;
    private int _actionIndex;
    private Zone _zone = Zone.Row;
    private bool _syncing;
    private bool _moreOpen;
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
        SizeChanged += (_, _) => Layout();
        DetailsPanel.SizeChanged += (_, _) => PlaceScrim();
        // ~90 % near-black under the text, ~45 % at the panel's edge, clear well beyond it (times the 0.55–0.85 opacity).
        DetailsScrim.SetGradient(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            (0f, Color.FromArgb(0xE6, 0x0A, 0x0C, 0x10)),
            (0.55f, Color.FromArgb(0xD9, 0x0A, 0x0C, 0x10)),
            (0.8f, Color.FromArgb(0x73, 0x0A, 0x0C, 0x10)),
            (1f, Color.FromArgb(0x00, 0x0A, 0x0C, 0x10)));
        DetailsScrim.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(250) };
        Loaded += (_, _) => AttachTextShadow();
        MoreHints.SetHints(("B", "Close"));
        UpdateHints();
    }

    /// <summary>The highlighted game, or null on All Games / the dock.</summary>
    internal Game? Selected => _index < _recent.Count ? _recent[_index] : null;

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

    public void OnShown() => UpdateSelection();

    /// <summary>The backdrop's brightness behind the details: brighter art gets a darker scrim (0.55–0.85).</summary>
    public void SetBackdropBrightness(double? luminance) =>
        DetailsScrim.Opacity = GameAtlas.Core.Art.Readability.ScrimOpacity(luminance);

    /// <summary>
    /// Centres the scrim ellipse on the details panel, padded so it fades out well beyond the text with no visible
    /// edge. Runs on resize and when the panel's size changes (a new game's description), never per frame.
    /// </summary>
    private void PlaceScrim()
    {
        if (XamlRoot is null || DetailsPanel.ActualWidth <= 0 || DetailsPanel.Visibility != Visibility.Visible)
        {
            DetailsScrim.Visibility = Visibility.Collapsed;
            return;
        }
        var vw = XamlRoot.Size.Width;
        var vh = XamlRoot.Size.Height;
        var origin = DetailsPanel.TransformToVisual(ScrimLayer).TransformPoint(new Windows.Foundation.Point(0, 0));
        var padX = Math.Clamp(vw * 0.17, 220, 360);
        var padY = Math.Clamp(vh * 0.16, 110, 240);
        DetailsScrim.Width = DetailsPanel.ActualWidth + 2 * padX;
        DetailsScrim.Height = DetailsPanel.ActualHeight + 2 * padY;
        Canvas.SetLeft(DetailsScrim, origin.X - padX);
        Canvas.SetTop(DetailsScrim, origin.Y - padY * 0.6); // less above the logo, so the game row stays clear
        DetailsScrim.Visibility = Visibility.Visible;
    }

    /// <summary>A static soft shadow under the description text, from the text's own alpha mask.</summary>
    private void AttachTextShadow()
    {
        try
        {
            var compositor = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(DescriptionShadow).Compositor;
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = 8;
            shadow.Offset = new Vector3(0, 1, 0);
            shadow.Color = Color.FromArgb(0x99, 0, 0, 0);
            shadow.Mask = DescriptionText.GetAlphaMask();
            var sprite = compositor.CreateSpriteVisual();
            sprite.Shadow = shadow;
            sprite.Size = new Vector2((float)DescriptionText.ActualWidth, (float)DescriptionText.ActualHeight);
            DescriptionText.SizeChanged += (_, e) => sprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height);
            Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.SetElementChildVisual(DescriptionShadow, sprite);
        }
        catch (Exception ex) { CrashLog.Write("Text shadow", ex); } // cosmetic only
    }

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
                    case GameAction.Down when _actions.Count > 0: sounds.Play(UiSound.Move); SetZone(Zone.Actions); break;
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.Up: sounds.Play(UiSound.Move); SetZone(Zone.Profile); break;
                    case GameAction.A: Activate(_index); break;
                    case GameAction.Y when Selected is not null && !string.IsNullOrWhiteSpace(_details?.Description): sounds.Play(UiSound.Open); OpenMore(); break;
                    case GameAction.Y: sounds.Play(UiSound.Bump); break;
                    case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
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
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.A: RunAction(_actions[_actionIndex].Action); break;
                    case GameAction.Y when !string.IsNullOrWhiteSpace(_details?.Description): sounds.Play(UiSound.Open); OpenMore(); break;
                    default: break;
                }
                break;

        }
    }

    private void SetZone(Zone zone)
    {
        _zone = zone;
        if (zone == Zone.Actions) _actionIndex = Math.Clamp(_actionIndex, 0, Math.Max(0, _actions.Count - 1));
        ProfileFocusChanged?.Invoke(zone == Zone.Profile);
        UpdateFocus();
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
        var tile = new GameTile
        {
            DimWhenUnselected = true, UnselectedScale = UnselectedScale, Width = _tile, Height = _tile, DecodeWidth = (int)_tile,
        };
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

    /// <summary>
    /// Sizes from the window: selected tile ~28 % of the height (unselected ~24 %), logo up to 20 % of the height
    /// and 40 % of the width, text and buttons to match. Runs on resize only, never on selection changes.
    /// </summary>
    private void Layout()
    {
        if (ActualWidth <= 0 || XamlRoot is null) return;
        var vw = XamlRoot.Size.Width;
        var vh = XamlRoot.Size.Height;
        _tile = Math.Round(Math.Clamp(vh * 0.28, 150, 420));
        _left = Math.Round(Math.Clamp(vw * 0.045, 40, 112));
        CarouselHost.Height = Math.Round(_tile * 1.04);
        CarouselHost.Margin = new Thickness(0, Math.Round(vh * 0.015), 0, 0);
        // Tiles are laid out at full size and scaled down when unselected, so the visible gap is the spacing
        // plus the shrink; aim for ~1.5 % of the width between what you see.
        Track.Spacing = Math.Max(0, Math.Round(Math.Clamp(vw * 0.015, 12, 40) - _tile * (1 - UnselectedScale)));
        Canvas.SetTop(Track, Math.Round(_tile * 0.02));
        foreach (var t in _tiles)
        {
            t.Width = t.Height = _tile;
            t.SetDecodeWidth((int)_tile);
        }

        DetailsPanel.Margin = new Thickness(_left, Math.Round(vh * 0.03), _left, 0);
        DetailsPanel.Spacing = Math.Round(Math.Clamp(vh * 0.022, 12, 32));
        LogoImage.MaxHeight = Math.Round(vh * 0.20);
        LogoImage.MaxWidth = Math.Round(vw * 0.40);
        LogoHost.MinHeight = Math.Round(vh * 0.12);
        TitleText.FontSize = Math.Round(Math.Clamp(vh * 0.06, 28, 72));
        TitleText.MaxWidth = Math.Round(vw * 0.55);
        DescriptionText.MaxWidth = Math.Round(Math.Clamp(vw * 0.45, 420, 1100));
        DescriptionText.FontSize = vh >= 900 ? 20 : 18;
        DescriptionText.LineHeight = DescriptionText.FontSize * 1.5;
        Position();
        PlaceScrim();
    }

    /// <summary>Keeps the selected tile at the left inset, like a console home row; later tiles run off the right edge.</summary>
    private void Position()
    {
        var x = _left - _index * (_tile + Track.Spacing);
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
        for (var i = 0; i < _actions.Count; i++) SetSelected(_actions[i].Element, _zone == Zone.Actions && i == _actionIndex, round: false);
        Hints.Status = _syncing ? "Syncing stores…" : "";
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
        if (glyph is not null) content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16, Opacity = 0.85 });
        var label = new TextBlock { Text = text, FontSize = 17, VerticalAlignment = VerticalAlignment.Center, FontWeight = score is null ? FontWeights.Normal : FontWeights.Bold };
        if (score is not null) label.Foreground = new SolidColorBrush(Color.FromArgb(255, 0x10, 0x12, 0x18));
        content.Children.Add(label);
        var chip = new Border
        {
            Padding = new Thickness(14, 0, 14, 0),
            MinHeight = 36,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(score ?? Color.FromArgb(0x94, 0, 0, 0)), // ~58 % black: reads on any art (#16)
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
            content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 20 });
            content.Children.Add(new TextBlock { Text = label, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            content.HorizontalAlignment = HorizontalAlignment.Center;
            content.VerticalAlignment = VerticalAlignment.Center;
            var button = new Border
            {
                Height = 52,
                MinWidth = primary ? 200 : 0,
                Padding = new Thickness(24, 0, 24, 0),
                CornerRadius = new CornerRadius(8),
                Background = primary ? (Brush)Application.Current.Resources["AccentBrush"] : new SolidColorBrush(Color.FromArgb(0x99, 0x0A, 0x0C, 0x10)),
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
            case Zone.Actions when more: Hints.SetHints(("Y", "More"), ("B", "Back"), ("A", "Select")); break;
            case Zone.Actions: Hints.SetHints(("B", "Back"), ("A", "Select")); break;
            default:
                if (Selected is null) Hints.SetHints(("⧉", "Device"), ("☰", "Game"), ("A", "Open"));
                else if (more) Hints.SetHints(("Y", "More"), ("X", "Options"), ("⧉", "Device"), ("☰", "Game"), ("A", "Play"));
                else Hints.SetHints(("X", "Options"), ("⧉", "Device"), ("☰", "Game"), ("A", "Play"));
                break;
        }
    }

    private void UpdateEmpty()
    {
        EmptyText.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = _games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PlaceScrim();
        EmptyText.Text = _syncing ? "Looking for your games…" : "No games found yet. Press View (⧉) › Device Settings › Sync Library to look again.";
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
