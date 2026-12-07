using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

public enum DockAction { Library }

/// <summary>What a game's action buttons on the home screen do.</summary>
public enum HomeAction { Play, Options }

/// <summary>
/// Home: the recent-games row at the top and the highlighted game's details below it (#22): logo or title, a line of
/// play facts, a line of genre and year, three lines of description, Play and Game options. Focus moves between the
/// profile picture (up), the row and the buttons; exactly one thing shows focus (#18). The Library is the next section
/// (RB), the drawers hold device and game settings, and Y searches.
/// Everything is sized from the window on resize only. Details come from the on-disk cache only, read after the
/// selection has been still for 150 ms.
/// </summary>
public sealed partial class HomeView : UserControl, IInputView
{
    private enum Zone { Profile, Row, Actions }

    private const int RecentCount = 16;
    /// <summary>The focused tile's scale (#94): the grid's 1.04, down from 1.08.</summary>
    private const float FocusScale = TileGrid.FocusScale;
    /// <summary>Extra room either side of the focused tile at 1080p (#94), animated with the focus move.</summary>
    private const double FocusRoom = 16;

    private readonly List<GameTile> _tiles = [];
    private readonly List<(HomeAction Action, FrameworkElement Element)> _actions = [];
    private readonly DispatcherQueueTimer _detailsTimer;
    private readonly DispatcherQueue _dispatcher;
    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _recent = [];
    private GameDetails? _details;
    private int _index;
    private int _actionIndex;
    private Zone _zone = Zone.Row;
    private bool _syncing;
    private bool _covered;
    private double _tile = 300;
    private double _left = 80;
    private double _scale = 1; // viewport factor for display sizes (logo box, title): 1 at 1080p
    private string? _logoSource;
    private Windows.Foundation.Size _logoBox = new(640, 170);
    private (double X0, double Y0, double X1, double Y1)? _logoBounds;
    private string? _detailsFor;
    private string? _staggeredFor;

    public event Action<Game>? LaunchRequested;
    public event Action<DockAction>? DockRequested;
    /// <summary>Game options (launch options, artwork, Lossless Scaling, details match, the full description).</summary>
    public event Action<Game>? OptionsRequested;
    public event Action<Game>? LosslessRequested;
    public event Action<Game>? ArtworkRequested;
    /// <summary>Y: search the library.</summary>
    public event Action? SearchRequested;
    /// <summary>The highlighted game changed (null when there are no games).</summary>
    public event Action<Game?>? SelectionChanged;
    /// <summary>The profile picture in the top bar gained (true) or lost focus.</summary>
    public event Action<bool>? ProfileFocusChanged;
    public event Action? ProfileRequested;

    public HomeView()
    {
        InitializeComponent();
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Track.TranslationTransition = new Vector3Transition { Duration = Motion.Section };
        _detailsTimer = _dispatcher.CreateTimer();
        _detailsTimer.Interval = TimeSpan.FromMilliseconds(150);
        _detailsTimer.IsRepeating = false;
        _detailsTimer.Tick += async (_, _) => await LoadDetailsAsync();
        App.Services.Details.Updated += id => _dispatcher.TryEnqueue(() =>
        {
            if (id == Selected?.Id) { _detailsFor = null; _ = LoadDetailsAsync(); }
        });
        SizeChanged += (_, _) => Layout();
        DetailsPanel.SizeChanged += (_, _) => { AnchorDetails(); PlaceScrim(); };
        // ~90 % near-black under the text, ~45 % at the panel's edge, clear well beyond it (times the 0.55–0.85 opacity).
        DetailsScrim.SetGradient(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            (0f, Color.FromArgb(0xE6, 0x0A, 0x0C, 0x10)),
            (0.55f, Color.FromArgb(0xD9, 0x0A, 0x0C, 0x10)),
            (0.8f, Color.FromArgb(0x73, 0x0A, 0x0C, 0x10)),
            (1f, Color.FromArgb(0x00, 0x0A, 0x0C, 0x10)));
        DetailsScrim.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(250) };
        Loaded += (_, _) => { AttachTextShadow(); AttachLogoShadow(); };
        LogoImage.SizeChanged += (_, e) => { if (_logoShadowSprite is not null) _logoShadowSprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height); };
        ApplyType();
        TypeScale.Changed += () => { ApplyType(); Layout(); RenderFacts(); BuildActions(); UpdateFocus(); };
        ControllerGlyphs.Changed += () => { BuildActions(); UpdateFocus(); };
        UpdateHints();
    }

    /// <summary>The highlighted game.</summary>
    internal Game? Selected => _index < _recent.Count ? _recent[_index] : null;

    /// <summary>The tile a launch flies out of (#32).</summary>
    internal GameTile? TileFor(Game game) => _tiles.FirstOrDefault(t => t.Game?.Id == game.Id);

    public void SetGames(IReadOnlyList<Game> games)
    {
        var selectedId = Selected?.Id;
        _games = games;
        // Home is for playing: games you own but haven't installed live in the Library (#27). Favourites lead and
        // games hidden from Home are left out (#62).
        var s = App.Services.CurrentSettings;
        _recent = GameAtlas.Core.Navigation.HomeRow.Pick(games, s.Favourites, s.HiddenFromHome, RecentCount);

        Track.Children.Clear();
        _tiles.Clear();
        foreach (var g in _recent) AddTile(g);

        // Keep the same game selected after a sync, unless it moved off the row.
        var found = selectedId is null ? -1 : _recent.ToList().FindIndex(g => g.Id == selectedId);
        _index = Math.Clamp(found >= 0 ? found : _index, 0, Math.Max(0, _tiles.Count - 1));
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

    /// <summary>
    /// A drawer is open over Home: the remembered tile shows a faint outline and nothing else looks focused,
    /// so only the drawer's row does (#18).
    /// </summary>
    public void SetCovered(bool covered)
    {
        if (_covered == covered) return;
        _covered = covered;
        UpdateFocus();
    }

    /// <summary>The backdrop's brightness behind the details: brighter art gets a darker scrim (0.55–0.85).</summary>
    public void SetBackdropBrightness(double? luminance) =>
        DetailsScrim.Opacity = GameAtlas.Core.Art.Readability.ScrimOpacity(luminance);

    private void ApplyType()
    {
        TypeScale.Style(TitleText, TypeScale.DisplayToken);
        TitleText.FontSize = Math.Round(TypeScale.Display * _scale);
        TitleText.LineHeight = Math.Round(TitleText.FontSize * 1.05);
        TypeScale.Style(DescriptionText, TypeScale.BodyToken);
        DescriptionText.Foreground = new SolidColorBrush(TypeScale.Primary);
        InfoLine.FontFamily = TypeScale.UiFont;
        InfoLine.FontSize = TypeScale.Scaled(18);
        InfoLine.FontWeight = new Windows.UI.Text.FontWeight { Weight = 500 };
        InfoLine.Foreground = new SolidColorBrush(InfoColor);
        TypeScale.Style(EmptyText, TypeScale.BodyToken);
        EmptyText.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
    }

    private static readonly Color StatsColor = Color.FromArgb(255, 0xE3, 0xE8, 0xEE);
    private static readonly Color InfoColor = Color.FromArgb(255, 0xAE, 0xB8, 0xC4);

    /// <summary>
    /// Centres the scrim ellipse on the whole details panel, padded so it fades out well beyond the text with no
    /// visible edge. Runs on resize and when the panel's size changes (a new game's description), never per frame.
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
            var compositor = ElementCompositionPreview.GetElementVisual(DescriptionShadow).Compositor;
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = 8;
            shadow.Offset = new Vector3(0, 1, 0);
            shadow.Color = Color.FromArgb(0x99, 0, 0, 0);
            shadow.Mask = DescriptionText.GetAlphaMask();
            var sprite = compositor.CreateSpriteVisual();
            sprite.Shadow = shadow;
            sprite.Size = new Vector2((float)DescriptionText.ActualWidth, (float)DescriptionText.ActualHeight);
            DescriptionText.SizeChanged += (_, e) => sprite.Size = new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height);
            ElementCompositionPreview.SetElementChildVisual(DescriptionShadow, sprite);
        }
        catch (Exception ex) { CrashLog.Write("Text shadow", ex); } // cosmetic only
    }

    private Microsoft.UI.Composition.SpriteVisual? _logoShadowSprite;

    /// <summary>A static shadow under the logo (#22), from the logo's own alpha, so light logos read on light art.</summary>
    private void AttachLogoShadow()
    {
        if (_logoShadowSprite is not null) return;
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(LogoShadow).Compositor;
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = 18;
            shadow.Offset = new Vector3(0, 3, 0);
            shadow.Color = Color.FromArgb(0xB3, 0, 0, 0);
            shadow.Mask = LogoImage.GetAlphaMask();
            _logoShadowSprite = compositor.CreateSpriteVisual();
            _logoShadowSprite.Shadow = shadow;
            _logoShadowSprite.Size = new Vector2((float)LogoImage.ActualWidth, (float)LogoImage.ActualHeight);
            ElementCompositionPreview.SetElementChildVisual(LogoShadow, _logoShadowSprite);
        }
        catch (Exception ex) { CrashLog.Write("Logo shadow", ex); } // cosmetic only
    }

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (action == GameAction.Y && _games.Count > 0)
        {
            sounds.Play(UiSound.Open);
            SearchRequested?.Invoke();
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
                    case GameAction.Down when _actions.Count > 0: sounds.Play(UiSound.Move); SetZone(Zone.Actions); break;
                    case GameAction.Down: sounds.Play(UiSound.Bump); break;
                    case GameAction.Up: sounds.Play(UiSound.Move); SetZone(Zone.Profile); break;
                    case GameAction.A when Selected is { } game: Motion.PressFeedback(_tiles[_index]); LaunchRequested?.Invoke(game); break;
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
                        if (_actionIndex < Actions.Children.Count) Motion.PressFeedback(Actions.Children[_actionIndex]);
                        RunAction(_actions[_actionIndex].Action); break;
                    case GameAction.X when Selected is { } g: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(g); break;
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
        switch (action)
        {
            case HomeAction.Play: LaunchRequested?.Invoke(game); break; // MainWindow plays the launch sound
            case HomeAction.Options: App.Services.Sounds.Play(UiSound.Open); OptionsRequested?.Invoke(game); break;
        }
    }

    private void AddTile(Game game)
    {
        var index = _tiles.Count;
        var tile = new GameTile { FocusScale = FocusScale, Width = _tile, Height = _tile, DecodeWidth = (int)_tile };
        tile.TranslationTransition = new Vector3Transition { Duration = Motion.Focus };
        tile.SetGame(game);
        tile.Tapped += (_, _) =>
        {
            App.Services.Sounds.Play(UiSound.Move);
            if (index == _index && _zone == Zone.Row) LaunchRequested?.Invoke(game);
            else { _index = index; _zone = Zone.Row; ProfileFocusChanged?.Invoke(false); UpdateSelection(); }
        };
        _tiles.Add(tile);
        Track.Children.Add(tile);
    }

    private void Move(int delta)
    {
        var next = Math.Clamp(_index + delta, 0, Math.Max(0, _tiles.Count - 1));
        if (next == _index) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Move);
        _index = next;
        UpdateSelection();
    }

    /// <summary>
    /// Sizes from the window (#29): tile = min(28 % of the height, 16 % of the width), 140–340 (~300 at 1080p),
    /// 24 px apart at 1080p; the focused tile grows to 1.08 into room left for it. Details start ~46 px below the
    /// tile; the logo box is 640×170 at 1080p. Runs on resize only, never on selection changes.
    /// </summary>
    /// <summary>Home's left and right content margin for a window width; the top bar lines up with it (#44).</summary>
    internal static double Inset(double width) => Math.Round(Math.Clamp(width * 0.042, 40, 112));

    private void Layout()
    {
        if (ActualWidth <= 0 || XamlRoot is null) return;
        var vw = XamlRoot.Size.Width;
        var vh = XamlRoot.Size.Height;
        _scale = Math.Clamp(vh / 1080, 0.7, 1.4);
        _tile = Math.Round(Math.Clamp(Math.Min(vh * 0.28, vw * 0.16), 140, 380));
        _left = Inset(vw);
        // Room round the tile for the focus scale, the ring and the soft glow (28 px blur + 2 px spread, #94), so the
        // row and the top bar never cut the glow off.
        var grow = Math.Ceiling(_tile * (FocusScale - 1) / 2) + Math.Round((TileGrid.Glow + TileGrid.GlowSpread) * _scale);
        // Room below the row for the tiles' shadows (offset 8 + blur up to 28, #72), so nothing under the row covers them.
        var shadow = Math.Round(32 * _scale);
        CarouselHost.Height = _tile + 2 * grow + shadow;
        CarouselHost.Margin = new Thickness(0, Math.Round(vh * 0.008), 0, 0);
        Canvas.SetTop(Track, grow);
        Track.Spacing = Math.Round(32 * _scale); // 32 px at 1080p (#94)
        foreach (var t in _tiles)
        {
            t.Width = t.Height = _tile;
            t.SetDecodeWidth((int)Math.Round(_tile * FocusScale));
        }

        _topGap = Math.Max(8, Math.Round(46 * _scale) - grow - shadow);
        _bottomGap = Math.Round(Math.Clamp(vh * 0.053, 32, 72)); // 64 px above the hint bar at 1200p (#40)
        AnchorDetails();
        DetailsPanel.Spacing = Math.Round(Math.Clamp(vh * 0.017, 10, 24));
        _logoBox = new Windows.Foundation.Size(Math.Round(Math.Min(640 * _scale, vw * 0.42)), Math.Round(170 * _scale));
        LogoHost.MinHeight = _logoBox.Height;
        PlaceLogo();
        TitleText.FontSize = Math.Round(TypeScale.Display * _scale);
        TitleText.LineHeight = Math.Round(TitleText.FontSize * 1.05);
        TitleText.MaxWidth = Math.Round(vw * 0.6);
        DescriptionText.MaxWidth = Math.Min(760 * Math.Max(1, TypeScale.Factor * 0.9), vw - 2 * _left);
        Position();
        PlaceScrim();
    }

    private double _topGap = 26, _bottomGap = 64;

    /// <summary>
    /// The details sit at the bottom, a little above the hint bar, so the room between them and the row is a stage for
    /// the hero art that grows on taller screens (#40). With less than 24 px left between the row (its focus growth
    /// included) and the details, they go back under the row instead.
    /// </summary>
    private void AnchorDetails()
    {
        if (DetailsPanel.Parent is not Grid root || root.RowDefinitions.Count < 2) return;
        var room = root.RowDefinitions[1].ActualHeight;
        var fits = room > 0 && DetailsPanel.ActualHeight > 0 && room - DetailsPanel.ActualHeight - _bottomGap >= 24;
        DetailsPanel.VerticalAlignment = fits ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        DetailsPanel.Margin = fits ? new Thickness(_left, 0, _left, _bottomGap) : new Thickness(_left, _topGap, _left, 0);
    }

    /// <summary>
    /// The focused tile sits at the left inset while there are tiles beyond the right edge; near the end the row
    /// stops when the last tile reaches the right inset, and focus moves along it instead (#30).
    /// </summary>
    private void Position()
    {
        // #94: the focused tile gets 16 px of extra room on each side. The tiles after it move right by 32, the focused
        // tile by 16; each tile animates its own shift with the focus move (150 ms ease-out), so the row never jumps.
        var room = Math.Round(FocusRoom * _scale);
        var duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
        for (var i = 0; i < _tiles.Count; i++)
        {
            if (_tiles[i].TranslationTransition is { } tt) tt.Duration = duration;
            var shift = i < _index ? 0 : i == _index ? room : 2 * room;
            _tiles[i].Translation = new Vector3((float)shift, 0, 0);
        }
        var step = _tile + Track.Spacing;
        var visible = ActualWidth - 2 * _left;
        var content = _tiles.Count * step - Track.Spacing + 2 * room;
        var maxShift = Math.Max(0, content - visible);
        // The focused tile's own edge (not its extra room) lines up with the left inset.
        var x = _left - room - Math.Min(_index * step, maxShift - room);
        if (_index == 0 || maxShift <= room) x = _left - room;
        if (Track.TranslationTransition is { } t) t.Duration = Motion.Allowed ? Motion.Section : TimeSpan.FromMilliseconds(1);
        Track.Translation = new Vector3((float)x, 0, 0);
    }

    private void UpdateSelection()
    {
        Position();
        var game = Selected;
        SelectionChanged?.Invoke(game);
        _ = UpdateLogoAsync(game);
        TitleText.Text = game?.Title ?? "";
        AutomationProperties.SetName(LogoImage, game?.Title ?? "");
        DescriptionText.Text = "";
        if (game is null)
        {
            _details = null;
            _detailsFor = null;
        }
        else
        {
            if (_detailsFor == game.Id) RenderDescription();
            _detailsTimer.Stop();
            _detailsTimer.Start();
        }
        RenderFacts();
        BuildActions();
        UpdateFocus();
        Stagger(game?.Id);
    }

    private void UpdateFocus()
    {
        for (var i = 0; i < _tiles.Count; i++)
        {
            var mine = i == _index;
            _tiles[i].FocusLevel = !mine ? TileFocus.None
                : _zone == Zone.Row && !_covered ? TileFocus.Focused
                : TileFocus.Current;
        }
        for (var i = 0; i < _actions.Count; i++)
            SetButtonFocus(_actions[i].Element, _zone == Zone.Actions && !_covered && i == _actionIndex);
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
        RenderFacts();
        RenderDescription();
    }

    private void RenderDescription() =>
        DescriptionText.Text = _details?.Description is { Length: > 0 } d ? d.Trim() : "";

    /// <summary>
    /// Line 1 (Inter 20/500): ⏱ 64 h played · Played today · Steam · [93 Critic score].
    /// Line 2 (Inter 18/500): Action · Roguelike · 2021 — only once the details are known.
    /// </summary>
    private void RenderFacts()
    {
        StatsLine.Children.Clear();
        InfoLine.Text = "";
        if (Selected is not { } game) return;
        var details = _detailsFor == game.Id ? _details : null;

        var parts = new List<UIElement>();
        if (game.PlaytimeMinutes is int minutes and > 0)
            parts.Add(Fact(minutes >= 60 ? $"{minutes / 60} h played" : $"{minutes} min played", ""));
        if (game.LastPlayed is { } last) parts.Add(Fact(LastPlayedText(last)));
        parts.Add(StoreIcons.Logo(game.Store, TypeScale.Scaled(26)));
        if (details?.Metacritic is { } score) parts.Add(CriticScore(score));
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0) StatsLine.Children.Add(Dot());
            StatsLine.Children.Add(parts[i]);
        }

        var info = new List<string>();
        if (details is not null)
        {
            info.AddRange(details.Genres.Take(2));
            if (details.ReleaseYear is { } year) info.Add(year.ToString());
        }
        InfoLine.Text = string.Join("  ·  ", info);
        InfoLine.Visibility = info.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static TextBlock StatsText(string text)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = TypeScale.UiFont,
            FontSize = TypeScale.Scaled(20),
            FontWeight = new Windows.UI.Text.FontWeight { Weight = 500 },
            Foreground = new SolidColorBrush(StatsColor),
            VerticalAlignment = VerticalAlignment.Center,
        };
        TypeScale.Tabular(t);
        return t;
    }

    private static UIElement Fact(string text, string? glyph = null)
    {
        if (glyph is null) return StatsText(text);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = TypeScale.Scaled(18), Foreground = new SolidColorBrush(StatsColor), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(StatsText(text));
        return row;
    }

    private static TextBlock Dot()
    {
        var t = StatsText("·");
        t.Foreground = new SolidColorBrush(InfoColor);
        return t;
    }

    /// <summary>The Metacritic score in its colour band, labelled in words so it never relies on colour.</summary>
    private static UIElement CriticScore(int score)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var badge = new Border
        {
            MinWidth = Math.Round(TypeScale.Scaled(20) * 1.6),
            Padding = new Thickness(6, 1, 6, 2),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(MetacriticColor(score)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = score.ToString(),
                FontFamily = TypeScale.UiFont,
                FontSize = TypeScale.Scaled(18),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0E, 0x13)),
                HorizontalAlignment = HorizontalAlignment.Center,
            },
        };
        row.Children.Add(badge);
        row.Children.Add(StatsText("Critic score"));
        AutomationProperties.SetName(row, $"Critic score {score} out of 100, from Metacritic");
        ToolTipService.SetToolTip(row, "Metacritic score");
        return row;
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
        _ => Color.FromArgb(255, 0xFF, 0x5A, 0x4E),
    };

    /// <summary>
    /// Play (filled teal, A) and Game options (dark, 1 px border, X), 64 px tall (#22). Each sits in a holder with a
    /// focus ring outside it, shown only when focused; the holder scales to 1.04 (#18).
    /// </summary>
    private void BuildActions()
    {
        Actions.Children.Clear();
        _actions.Clear();
        if (Selected is null) { if (_zone == Zone.Actions) _zone = Zone.Row; return; }
        Add(HomeAction.Play, "Play", "A", primary: true);
        Add(HomeAction.Options, "Game options", "X");
        _actionIndex = Math.Clamp(_actionIndex, 0, _actions.Count - 1);

        void Add(HomeAction action, string label, string button, bool primary = false)
        {
            var height = Math.Round(64 * Math.Max(1, TypeScale.Factor * 0.9));
            var dark = Color.FromArgb(255, 0x0B, 0x0E, 0x13);
            var accent = (SolidColorBrush)Application.Current.Resources["AccentBrush"];
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(ButtonGlyph(button, primary));
            content.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = TypeScale.UiFont,
                FontSize = TypeScale.Scaled(20),
                FontWeight = FontWeights.SemiBold,
                Foreground = primary ? new SolidColorBrush(dark) : new SolidColorBrush(TypeScale.Primary),
                VerticalAlignment = VerticalAlignment.Center,
            });
            var face = new Border
            {
                Height = height,
                MinWidth = primary ? 220 : 0,
                Padding = new Thickness(26, 0, 30, 0),
                CornerRadius = new CornerRadius(12),
                Background = primary ? accent : new SolidColorBrush(Color.FromArgb(0xB3, 0x0B, 0x0E, 0x13)),
                BorderBrush = primary ? null : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(primary ? 0 : 1),
                Child = content,
            };
            var ring = new Border
            {
                Margin = new Thickness(-5),
                CornerRadius = new CornerRadius(17),
                BorderThickness = new Thickness(3),
                BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            var halo = new Border
            {
                Margin = new Thickness(-7),
                CornerRadius = new CornerRadius(19),
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            var holder = new Grid { Tag = (ring, halo) };
            holder.Children.Add(face);
            holder.Children.Add(halo);
            holder.Children.Add(ring);
            holder.ScaleTransition = new Vector3Transition { Duration = Motion.Focus };
            holder.SizeChanged += (_, e) => holder.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            AutomationProperties.SetName(holder, label);
            var index = _actions.Count;
            holder.Tapped += (_, _) => { _zone = Zone.Actions; _actionIndex = index; UpdateFocus(); RunAction(action); };
            _actions.Add((action, holder));
            Actions.Children.Add(holder);
        }
    }

    /// <summary>The controller button that also does this, inside the button (#22).</summary>
    private static Border ButtonGlyph(string button, bool onAccent)
    {
        var size = Math.Round(30 * Math.Max(1, TypeScale.Factor * 0.9));
        var ps = ControllerGlyphs.Kind == ControllerKind.PlayStation;
        var (fill, ink) = onAccent
            ? (Color.FromArgb(255, 0x0B, 0x0E, 0x13), Color.FromArgb(255, 0x5E, 0xE6, 0xD0))
            : ps ? (Color.FromArgb(255, 0x1E, 0x23, 0x2C), Color.FromArgb(255, 0xE9, 0x9B, 0xD6))
            : (Color.FromArgb(255, 0x3A, 0x8D, 0xDE), Color.FromArgb(255, 0x0B, 0x0E, 0x13));
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(fill),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = ControllerGlyphs.Label(button),
                FontFamily = TypeScale.UiFont,
                FontSize = Math.Round(size * 0.56),
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ink),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1),
            },
        };
    }

    private static void SetButtonFocus(FrameworkElement holder, bool focused)
    {
        if (holder.Tag is (Border ring, Border halo))
            ring.Visibility = halo.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
        if (holder.ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
        holder.Scale = focused ? new Vector3(1.04f, 1.04f, 1) : Vector3.One;
    }

    /// <summary>Logo or title, never both (#22). The title shows until a logo has loaded.</summary>
    private async Task UpdateLogoAsync(Game? game)
    {
        var source = game?.Art.Logo;
        if (source == _logoSource && game is not null) return;
        _logoSource = source;
        LogoFrame.Visibility = Visibility.Collapsed;
        TitleText.Visibility = Visibility.Visible;
        var image = await ImageLoader.LoadAsync(source, 1024);
        if (source != _logoSource || image is null) return; // selection moved on while loading
        var bounds = await ArtSampler.VisibleBoundsAsync(source);
        if (source != _logoSource) return;
        _logoBounds = bounds;
        LogoImage.Source = image;
        void Show()
        {
            if (source != _logoSource || image.PixelHeight == 0) return;
            PlaceLogo();
            LogoFrame.Visibility = Visibility.Visible;
            TitleText.Visibility = Visibility.Collapsed;
        }
        if (image.PixelHeight > 0) Show();
        else image.ImageOpened += (_, _) => Show();
        image.ImageFailed += (_, _) =>
        {
            if (source != _logoSource) return;
            LogoFrame.Visibility = Visibility.Collapsed;
            TitleText.Visibility = Visibility.Visible;
        };
    }

    /// <summary>
    /// Fits the logo's visible part (transparent margins trimmed) to the box, bottom-left: the whole image is drawn
    /// bigger and shifted so the visible part lands exactly in the Canvas. Runs on load and resize only.
    /// </summary>
    private void PlaceLogo()
    {
        if (LogoImage.Source is not Microsoft.UI.Xaml.Media.Imaging.BitmapImage image || image.PixelHeight == 0) return;
        var (x0, y0, x1, y1) = _logoBounds ?? (0, 0, 1, 1);
        var aspect = image.PixelWidth / (double)image.PixelHeight * (x1 - x0) / Math.Max(0.01, y1 - y0);
        double tw = _logoBox.Width, th = _logoBox.Width / aspect;
        if (th > _logoBox.Height) { th = _logoBox.Height; tw = th * aspect; }
        var fw = tw / (x1 - x0);
        var fh = th / Math.Max(0.01, y1 - y0);
        LogoFrame.Width = Math.Round(tw);
        LogoFrame.Height = Math.Round(th);
        foreach (var e in new FrameworkElement[] { LogoImage, LogoShadow })
        {
            e.Width = fw;
            e.Height = fh;
            Canvas.SetLeft(e, -x0 * fw);
            Canvas.SetTop(e, -y0 * fh);
        }
    }

    /// <summary>
    /// The details fade in and rise 12 px in turn, 220 ms each, 40 ms apart (#25), once per game. Compositor
    /// animations, so nothing runs on the UI thread; skipped with Reduce motion.
    /// </summary>
    private void Stagger(string? gameId)
    {
        if (gameId is null || gameId == _staggeredFor) return;
        _staggeredFor = gameId;
        if (!Motion.Allowed) return;
        try
        {
            UIElement[] parts = [LogoHost, FactsBlock, DescriptionBlock, Actions];
            for (var i = 0; i < parts.Length; i++)
            {
                ElementCompositionPreview.SetIsTranslationEnabled(parts[i], true);
                var visual = ElementCompositionPreview.GetElementVisual(parts[i]);
                var c = visual.Compositor;
                var ease = Motion.Ease(c);
                var delay = TimeSpan.FromTicks(Motion.DetailsStagger.Ticks * i);
                var rise = c.CreateVector3KeyFrameAnimation();
                rise.InsertKeyFrame(0, new Vector3(0, 12, 0));
                rise.InsertKeyFrame(1, Vector3.Zero, ease);
                rise.Duration = Motion.Details;
                rise.DelayTime = delay;
                rise.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
                var fade = c.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0, 0);
                fade.InsertKeyFrame(1, 1, ease);
                fade.Duration = Motion.Details;
                fade.DelayTime = delay;
                fade.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
                visual.StartAnimation("Translation", rise);
                visual.StartAnimation("Opacity", fade);
            }
        }
        catch (Exception ex) { CrashLog.Write("Details stagger", ex); }
    }

    /// <summary>#19: ⧉ Device · ≡ Menu · Y Search · X Game options · A Play.</summary>
    private void UpdateHints()
    {
        if (_games.Count == 0) { Hints.SetHints(("⧉", "Device"), ("☰", "Menu")); return; }
        switch (_zone)
        {
            case Zone.Profile: Hints.SetHints(("B", "Back"), ("A", "Profile")); break;
            case Zone.Actions: Hints.SetHints(("⧉", "Device"), ("☰", "Menu"), ("Y", "Search"), ("B", "Back"), ("A", "Select")); break;
            default: Hints.SetHints(("⧉", "Device"), ("☰", "Menu"), ("Y", "Search"), ("X", "Game options"), ("A", "Play")); break;
        }
    }

    private void UpdateEmpty()
    {
        EmptyText.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsPanel.Visibility = _games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PlaceScrim();
        EmptyText.Text = _syncing ? "Looking for your games…" : "No games found yet. Press View (⧉) › Device Settings › Sync library to look again.";
        UpdateHints();
    }
}
