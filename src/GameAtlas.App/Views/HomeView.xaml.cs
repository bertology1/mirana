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
using GameAtlas.Core.Ui;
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
    /// <summary>Unfocused tiles are this fraction of the focused size, so focus reads as a 1.1x lift (#18).</summary>
    private const float UnselectedScale = 1f / GameAtlas.Core.Ui.Motion.FocusScale;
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
    private bool _backgroundFocus = true; // false while a drawer has focus
    private Color _glow = Color.FromArgb(255, 0x5E, 0xE6, 0xD0);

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
        Track.TranslationTransition = new Vector3Transition { Duration = UiStyle.Move(GameAtlas.Core.Ui.Motion.ShelfScroll) };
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
        Loaded += (_, _) => { AttachTextShadow(); AttachLogoShadow(); };
        MoreHints.SetHints(("◀▶", "Scroll"), ("B", "Close"));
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
                    // LB/RB switch sections (MainWindow); the triggers jump five games.
                    case GameAction.LT: Move(-5); break;
                    case GameAction.RT: Move(5); break;
                    case GameAction.Down when _actions.Count > 0: sounds.Play(UiSound.Move); SetZone(Zone.Actions); break;
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.Up: sounds.Play(UiSound.Move); SetZone(Zone.Profile); break;
                    case GameAction.A:
                        if (_index < _tiles.Count) Anim.Press(_tiles[_index], 1f);
                        Activate(_index);
                        break;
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
                    case GameAction.A:
                        Anim.Press(_actions[_actionIndex].Element, GameAtlas.Core.Ui.Motion.FocusScaleSmall);
                        RunAction(_actions[_actionIndex].Action);
                        break;
                    case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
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
            GlowColor = _glow,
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
    /// Sizes from the window (1080p base): tiles 240 px with 28 px gaps (264 px when focused, 1.1x), the logo in a
    /// 640 × 180 box, text from the type scale. Runs on resize and when the Text size changes, never per selection.
    /// </summary>
    private void Layout()
    {
        if (ActualWidth <= 0 || XamlRoot is null) return;
        var vw = XamlRoot.Size.Width;
        var vh = XamlRoot.Size.Height;
        var k = vh / 1080.0;
        _tile = Math.Round(Math.Clamp(264 * k, 150, 440)); // laid out at the focused size, scaled down when not
        _left = Math.Round(Math.Clamp(vw * 0.045, 40, 112));
        CarouselHost.Height = Math.Round(_tile * 1.08);
        CarouselHost.Margin = new Thickness(0, Math.Round(vh * 0.012), 0, 0);
        // The visible gap is the spacing plus what scaling down takes off: aim for 28 px at 1080p.
        Track.Spacing = Math.Max(0, Math.Round(28 * k - _tile * (1 - UnselectedScale)));
        Canvas.SetTop(Track, Math.Round(_tile * 0.04));
        foreach (var t in _tiles)
        {
            t.Width = t.Height = _tile;
            t.SetDecodeWidth((int)_tile);
        }

        var scale = UiStyle.TextScale / 100.0;
        DetailsPanel.Margin = new Thickness(_left, Math.Round(vh * 0.028), _left, 0);
        DetailsPanel.Spacing = Math.Round(Math.Clamp(vh * 0.02, 12, 30));
        LogoImage.MaxHeight = Math.Round(180 * k);
        LogoImage.MaxWidth = Math.Round(Math.Min(640 * k, vw * 0.45));
        LogoHost.MinHeight = Math.Round(120 * k);
        TitleText.FontSize = UiStyle.Size(TextRole.Display, vh, 44, 110);
        TitleText.LineHeight = Math.Round(TitleText.FontSize * 1.05);
        TitleText.MaxWidth = Math.Round(vw * 0.55);
        StatsText.FontSize = Math.Round(Math.Max(15, 20 * k) * scale);
        StatsIcon.FontSize = StatsText.FontSize;
        ScoreText.FontSize = Math.Round(StatsText.FontSize * 0.85);
        FactsText.FontSize = Math.Round(Math.Max(15, 18 * k) * scale);
        DescriptionText.FontSize = Math.Round(Math.Max(16, 20 * k) * scale);
        DescriptionText.LineHeight = Math.Round(DescriptionText.FontSize * GameAtlas.Core.Ui.TypeRamp.BodyLineHeight);
        DescriptionText.MaxWidth = Math.Round(Math.Clamp(760 * k * scale, 420, vw * 0.6));
        MoreText.FontSize = UiStyle.Size(TextRole.Body);
        MoreText.LineHeight = Math.Round(MoreText.FontSize * GameAtlas.Core.Ui.TypeRamp.BodyLineHeight);
        MoreFacts.FontSize = UiStyle.Size(TextRole.Secondary);
        MoreTitle.FontSize = UiStyle.Size(TextRole.Title);
        Position();
        PlaceScrim();
    }

    /// <summary>The Text size or Reduce motion changed: lay out again and redraw the buttons and hints.</summary>
    public void ApplyStyle()
    {
        Track.TranslationTransition = new Vector3Transition { Duration = UiStyle.Move(GameAtlas.Core.Ui.Motion.ShelfScroll) };
        foreach (var t in _tiles) t.ApplyMotion();
        Layout();
        BuildActions();
        UpdateFocus();
        MoreHints.Refresh();
    }

    /// <summary>A drawer took focus (false) or gave it back (true): only one thing on screen looks focused.</summary>
    public void SetBackgroundFocus(bool focused)
    {
        _backgroundFocus = focused;
        UpdateFocus();
    }

    /// <summary>The focus glow colour, sampled from the highlighted game's art.</summary>
    public void SetGlowColor(Color color)
    {
        _glow = color;
        foreach (var t in _tiles) t.GlowColor = color;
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
        if (game is null)
        {
            _details = null;
            _detailsFor = null;
            RenderStats(null, null);
        }
        else
        {
            // Local facts right away; RAWG details once the selection settles.
            RenderStats(game, _detailsFor == game.Id ? _details : null);
            if (_detailsFor == game.Id) RenderDescription();
            _detailsTimer.Stop();
            _detailsTimer.Start();
        }
        BuildActions();
        UpdateFocus();
        StaggerDetails();
    }

    /// <summary>The details fade and rise into place, 40 ms apart: title, stats, description, buttons (#25).</summary>
    private void StaggerDetails()
    {
        UIElement[] parts = [LogoHost, StatsLine.Parent as UIElement ?? StatsLine, DescriptionHost, Actions];
        for (var i = 0; i < parts.Length; i++)
            Anim.FadeRise(parts[i], i * GameAtlas.Core.Ui.Motion.DetailsStaggerStep);
    }

    /// <summary>
    /// Exactly one thing looks focused (#18): the tile (ring + glow + 1.1x) while the row has focus; on the buttons
    /// or behind a drawer the tile keeps its size with a faint outline as a focus-memory hint.
    /// </summary>
    private void UpdateFocus()
    {
        var rowFocused = _zone == Zone.Row && _backgroundFocus;
        for (var i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].IsFocusMemory = !rowFocused;
            _tiles[i].IsSelected = _zone is Zone.Row or Zone.Actions && i == _index;
        }
        for (var i = 0; i < _actions.Count; i++) SetSelected(_actions[i].Element, _backgroundFocus && _zone == Zone.Actions && i == _actionIndex, round: false);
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
        RenderStats(game, _details);
        RenderDescription();
        UpdateHints();
    }

    private void RenderDescription() =>
        DescriptionText.Text = _details?.Description is { Length: > 0 } d ? d.Trim() : "";

    /// <summary>
    /// Line 1: "⏱ 64 h played · Played today · Steam" and a labelled critic score. Line 2: "Action · Roguelike · 2021".
    /// </summary>
    private void RenderStats(Game? game, GameDetails? details)
    {
        if (game is null)
        {
            StatsIcon.Visibility = Visibility.Collapsed;
            StatsText.Text = _index >= _recent.Count && _games.Count > 0 ? (_games.Count == 1 ? "1 game" : $"{_games.Count} games") : "";
            ScoreBadge.Visibility = Visibility.Collapsed;
            FactsText.Text = "";
            FactsText.Visibility = Visibility.Collapsed;
            return;
        }
        var stats = DetailsText.Stats(game, details, DateTime.Now);
        StatsIcon.Visibility = game.PlaytimeMinutes is > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatsText.Text = string.Join("  ·  ", stats.Parts);
        if (stats.CriticScore is { } score)
        {
            ScoreText.Text = DetailsText.ScoreLabel(score);
            ScoreBadge.Background = new SolidColorBrush(MetacriticColor(score));
            ScoreBadge.Visibility = Visibility.Visible;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ScoreBadge, $"Critic score {score} out of 100");
        }
        else ScoreBadge.Visibility = Visibility.Collapsed;
        var facts = DetailsText.Facts(details);
        FactsText.Text = facts ?? "";
        FactsText.Visibility = facts is null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal static string LastPlayedText(DateTimeOffset when) => DetailsText.LastPlayed(when, DateTime.Now);

    private static Color MetacriticColor(int score) => score switch
    {
        >= 75 => Color.FromArgb(255, 0x66, 0xCC, 0x33),
        >= 50 => Color.FromArgb(255, 0xFF, 0xCC, 0x33),
        _ => Color.FromArgb(255, 0xFF, 0x6B, 0x5B),
    };

    /// <summary>
    /// Buttons (#22), 64 px: Play filled teal with the A glyph inside; the others a dark translucent fill with a
    /// 1 px border, "Game options" with the X glyph. Only the focused button has the white ring.
    /// </summary>
    private void BuildActions()
    {
        Actions.Children.Clear();
        _actions.Clear();
        if (Selected is not { } game) { if (_zone == Zone.Actions) _zone = Zone.Row; return; }
        var k = (XamlRoot?.Size.Height ?? 1080) / 1080.0;
        Add(HomeAction.Play, "Play", "A", primary: true);
        Add(HomeAction.Options, "Game options", "X");
        if (App.Services.LosslessExe is not null)
            Add(HomeAction.Lossless, App.Services.IsLosslessEnabled(game.Id) ? "Lossless Scaling · On" : "Lossless Scaling", null);
        Add(HomeAction.Artwork, "Change artwork", null);
        _actionIndex = Math.Clamp(_actionIndex, 0, _actions.Count - 1);

        void Add(HomeAction action, string label, string? glyph, bool primary = false)
        {
            var height = Math.Round(Math.Max(52, 64 * k));
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (glyph is not null) content.Children.Add(ButtonGlyph(glyph, primary, Math.Round(height * 0.45)));
            content.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = Math.Round(Math.Max(17, 20 * k) * UiStyle.TextScale / 100.0),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = primary ? UiStyle.Brush("BgBrush") : UiStyle.Brush("TextPrimaryBrush"),
            });
            var button = new Border
            {
                MinHeight = height,
                MinWidth = primary ? Math.Round(220 * k) : 0,
                Padding = new Thickness(Math.Round(26 * k), 6, Math.Round(28 * k), 6),
                CornerRadius = new CornerRadius(10),
                Background = primary ? UiStyle.Brush("AccentBrush") : new SolidColorBrush(Color.FromArgb(0xA6, 0x0A, 0x0C, 0x10)),
                BorderBrush = primary ? null : new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)),
                BorderThickness = new Thickness(primary ? 0 : 1),
                Child = content,
                Tag = primary,
                ScaleTransition = new Vector3Transition { Duration = UiStyle.Move(GameAtlas.Core.Ui.Motion.FocusMove) },
            };
            button.SizeChanged += (_, e) => button.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
            var index = _actions.Count;
            button.Tapped += (_, _) => { _zone = Zone.Actions; _actionIndex = index; UpdateFocus(); RunAction(action); };
            _actions.Add((action, button));
            Actions.Children.Add(button);
        }
    }

    /// <summary>The controller button inside an action button (A on Play, X on Game options).</summary>
    private static Border ButtonGlyph(string button, bool onAccent, double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = onAccent ? UiStyle.Brush("BgBrush") : new SolidColorBrush(button == "X" ? Color.FromArgb(255, 0x3A, 0x8D, 0xDE) : Color.FromArgb(255, 0x3F, 0xBF, 0x5A)),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = HintsBar.Style == ControllerStyle.PlayStation ? (button == "X" ? "□" : "✕") : button,
            FontSize = Math.Round(size * 0.56),
            FontWeight = FontWeights.Bold,
            Foreground = onAccent ? UiStyle.Brush("AccentBrush") : new SolidColorBrush(Color.FromArgb(255, 17, 17, 17)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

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

    /// <summary>The logo art when there is one, otherwise the title in Outfit: never both (#22).</summary>
    private async Task UpdateLogoAsync(string? source)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(LogoImage, TitleText.Text);
        if (source == _logoSource) return;
        _logoSource = source;
        ShowLogo(false);
        var image = await ImageLoader.LoadAsync(source, (int)Math.Max(320, LogoImage.MaxWidth));
        if (source != _logoSource) return; // selection moved on while loading
        LogoImage.Source = image;
        ShowLogo(image is not null);
        if (image is not null)
            image.ImageFailed += (_, _) => { if (source == _logoSource) ShowLogo(false); };
    }

    private void ShowLogo(bool logo)
    {
        LogoImage.Visibility = logo ? Visibility.Visible : Visibility.Collapsed;
        LogoShadow.Visibility = logo ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Visibility = logo ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>A static soft shadow under the logo, from the logo image's own alpha (sized with it).</summary>
    private void AttachLogoShadow()
    {
        try
        {
            var compositor = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(LogoShadow).Compositor;
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = 18;
            shadow.Offset = new Vector3(0, 3, 0);
            shadow.Color = Color.FromArgb(0xB3, 0, 0, 0);
            shadow.Mask = LogoImage.GetAlphaMask();
            var sprite = compositor.CreateSpriteVisual();
            sprite.Shadow = shadow;
            LogoImage.SizeChanged += (_, e) =>
            {
                sprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height);
                LogoShadow.Width = e.NewSize.Width;
                LogoShadow.Height = e.NewSize.Height;
            };
            Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.SetElementChildVisual(LogoShadow, sprite);
        }
        catch (Exception ex) { CrashLog.Write("Logo shadow", ex); } // cosmetic only
    }

    /// <summary>
    /// Hints (#19): every name means one thing. ⧉ Device drawer, X Game options (the right drawer; ☰ opens it
    /// too), Y About this game (the full description), A Play. A is always rightmost.
    /// </summary>
    private void UpdateHints()
    {
        var about = Selected is not null && !string.IsNullOrWhiteSpace(_details?.Description);
        var hints = new List<(string, string)>();
        switch (_zone)
        {
            case Zone.Profile:
                hints.Add(("B", "Back"));
                hints.Add(("A", "Profile"));
                break;
            case Zone.Actions:
                if (about) hints.Add(("Y", "About"));
                hints.Add(("X", "Game options"));
                hints.Add(("B", "Back"));
                hints.Add(("A", "Select"));
                break;
            default:
                hints.Add(("⧉", "Device"));
                if (Selected is null) { hints.Add(("A", "Open")); break; }
                if (about) hints.Add(("Y", "About"));
                hints.Add(("X", "Game options"));
                hints.Add(("A", "Play"));
                break;
        }
        Hints.SetHints([.. hints]);
    }

    private void UpdateEmpty()
    {
        EmptyText.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = _games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PlaceScrim();
        EmptyText.Text = _syncing ? "Looking for your games…" : "No games found yet. Press View (⧉) › Device Settings › Sync Library to look again.";
    }

    /// <summary>A focused button: 3 px white ring and 1.04x (ring only with Reduce motion).</summary>
    private static void SetSelected(Border b, bool selected, bool round)
    {
        var primary = b.Tag is true;
        b.BorderBrush = selected ? UiStyle.Brush("FocusRingBrush") : primary ? null : new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255));
        b.BorderThickness = new Thickness(selected ? 3 : primary ? 0 : 1);
        if (!round)
        {
            var scale = selected && !UiStyle.ReduceMotion ? GameAtlas.Core.Ui.Motion.FocusScaleSmall : 1f;
            b.Scale = new Vector3(scale, scale, 1);
        }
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
