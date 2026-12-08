using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;
using Colors = Microsoft.UI.Colors;
using VirtualKey = Windows.System.VirtualKey;

namespace GameAtlas.App.Views;

/// <summary>
/// Apps (#73, #74, #96): programs that aren't games, on the Library's grid (#93): 224 × 224 square tiles, 40 px
/// between columns and 48 between rows, 7 columns, 56 px margins. Each tile shows the app's own icon centred on a plate,
/// on a colour sampled from it; the name sits below, with the store's logo before it for store apps. The last tile, Add app, opens a list of the apps in the Start menu.
/// A opens the focused app, X its options (Open, Move to Games, Remove from Apps), B goes Home.
/// </summary>
public sealed partial class AppsView : UserControl, IInputView, ITextInputView
{
    private const int Columns = 7;
    private static readonly Color Panel = Color.FromArgb(255, 0x10, 0x15, 0x1C);
    private static readonly Color FocusFill = Color.FromArgb(255, 0x1B, 0x26, 0x33);
    private static readonly Color Teal = Color.FromArgb(255, 0x5E, 0xE6, 0xD0);

    private readonly Grid _grid = new();
    private readonly ScrollViewer _scroller;
    private readonly HintsBar _hints = new() { HidesWhenCovered = true };
    private readonly List<Border> _tiles = [];
    private IReadOnlyList<AppEntry> _apps = [];
    private int _index;
    private double _cell = TileGrid.Column, _gap = TileGrid.Gap;

    // App options (X): a drawer on the right.
    private readonly Grid _options;
    private readonly Border _optionsPanel;
    private readonly TextBlock _optionsTitle = TypeScale.Text("", TypeScale.TitleToken);
    private readonly TextBlock _optionsSubtitle = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly OptionsList _optionsList = new();
    private AppEntry? _optionsApp;

    // Add an app: a full-screen dialog listing the Start menu's apps.
    private readonly Grid _add;
    private readonly StackPanel _addRows = new() { Spacing = 2 };
    private readonly ScrollViewer _addScroller;
    private readonly TextBlock _searchText = TypeScale.Text("", TypeScale.BodyToken);
    private readonly Border _searchBox;
    private readonly TextBlock _addStatus = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly Grid _keys = new() { ColumnSpacing = 4, RowSpacing = 4, Visibility = Visibility.Collapsed };
    private IReadOnlyList<StartApp> _startApps = [];
    private List<StartApp?> _shown = []; // null: Browse for a program
    private int _addIndex;
    private string _query = "";
    private bool _typing;
    private int _key;
    private static readonly string[] Letters = [.. "abcdefghijklmnopqrstuvwxyz0123456789".Select(c => c.ToString()), "space", "delete"];

    public event Action<AppEntry>? LaunchRequested;
    public event Action? BackRequested;
    /// <summary>Asks MainWindow to change and save the settings (add, remove or move an app).</summary>
    public event Action<Func<GameAtlasSettings, GameAtlasSettings>, string>? SettingsChange;
    /// <summary>Opens the Windows file picker for a program; returns its path, or null.</summary>
    public Func<Task<string?>>? BrowseForProgram { get; set; }
    public string DataDir { get; set; } = "";

    public AppsView()
    {
        var title = TypeScale.Text("Apps", TypeScale.TitleToken);
        var subtitle = TypeScale.Text("Programs that aren't games. Open them without leaving Game Atlas.", TypeScale.SecondaryToken);
        subtitle.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        subtitle.VerticalAlignment = VerticalAlignment.Bottom;
        subtitle.Margin = new Thickness(0, 0, 0, 5);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(Margin56, 6, Margin56, 0) };
        header.Children.Add(title);
        header.Children.Add(subtitle);

        _scroller = new ScrollViewer
        {
            Content = _grid,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Disabled,
        };
        EdgeFade.Attach(_scroller); // soft edges instead of hard cuts (#108)
        // Room inside the scroller for the focus ring, scale and shadow (#61, #72).
        _grid.Margin = new Thickness(Margin56, 24, Margin56, 40);
        _grid.HorizontalAlignment = HorizontalAlignment.Left;

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(header);
        Grid.SetRow(_scroller, 1);
        page.Children.Add(_scroller);
        Grid.SetRow(_hints, 2);
        page.Children.Add(_hints);

        (_options, _optionsPanel) = BuildOptions();
        (_add, _addScroller, _searchBox) = BuildAdd();

        var root = new Grid();
        root.Children.Add(page);
        root.Children.Add(_options);
        root.Children.Add(_add);
        Content = root;
        SizeChanged += (_, _) => Layout();
        ShowHints();
    }

    // ------------------------------------------------------------------ Grid

    public void SetApps(IReadOnlyList<AppEntry> apps)
    {
        var focused = _apps.ElementAtOrDefault(_index)?.Id;
        _apps = apps;
        Build();
        var keep = focused is null ? -1 : apps.ToList().FindIndex(a => a.Id == focused);
        Select(keep >= 0 ? keep : Math.Min(_index, _tiles.Count - 1));
        if (_optionsApp is { } open) { _optionsApp = apps.FirstOrDefault(a => a.Id == open.Id); if (_optionsApp is null) CloseOptions(); else RenderOptions(); }
        if (_add.Visibility == Visibility.Visible) RenderAdd();
    }

    private void Layout()
    {
        if (ActualWidth <= 0 || XamlRoot is null) return;
        var width = Math.Max(400, ActualWidth - 2 * Margin56);
        (_cell, _gap) = TileGrid.Fit(width, Columns, XamlRoot.RasterizationScale);
        Build();
        Select(_index);
    }

    /// <summary>Side margins of the grid at 1080p, as in the Library (#93).</summary>
    private const double Margin56 = 56;

    /// <summary>A grid cell: the tile, the glow behind it, and its name below (#96).</summary>
    private sealed record Cell(FrameworkElement Root, Grid Lift, Border Tile, CardGlow? Glow, TextBlock Name);
    private readonly List<Cell> _cells = [];

    private void Build()
    {
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.ColumnSpacing = _gap;
        _grid.RowSpacing = TileGrid.RowGapFor(_gap);
        for (var c = 0; c < Columns; c++) _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_cell) });
        _tiles.Clear();
        _cells.Clear();
        for (var i = 0; i <= _apps.Count; i++)
        {
            var cell = i < _apps.Count ? AppCell(_apps[i]) : AddCell();
            var index = i;
            cell.Root.Tapped += (_, _) => { Select(index); Activate(); };
            if (i / Columns >= _grid.RowDefinitions.Count) _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(cell.Root, i / Columns);
            Grid.SetColumn(cell.Root, i % Columns);
            _grid.Children.Add(cell.Root);
            _tiles.Add(cell.Tile);
            _cells.Add(cell);
        }
    }

    /// <summary>
    /// An app tile (#96): 224 × 224 in the app's colour, with its own icon centred on a 112 px rounded plate (radius 28,
    /// 56 px on every side). No text on the art: the name sits below, with the store's logo before it for store apps.
    /// </summary>
    private Cell AppCell(AppEntry app)
    {
        var k = _cell / TileGrid.Column;
        var fill = new LinearGradientBrush { StartPoint = new(0.2, 0), EndPoint = new(0.8, 1) };
        var accent = FallbackColor(app.Name);
        fill.GradientStops.Add(new GradientStop { Color = accent, Offset = 0 });
        fill.GradientStops.Add(new GradientStop { Color = Shade(accent, 0.5), Offset = 1 });

        var plateSize = Math.Round(_cell / 2);
        var plate = new Border
        {
            Width = plateSize, Height = plateSize, CornerRadius = new CornerRadius(Math.Round(28 * k)),
            Background = new SolidColorBrush(Color.FromArgb(0x52, 0x08, 0x0B, 0x10)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var iconSize = Math.Round(68 * k);
        var iconBox = new Grid { Width = iconSize, Height = iconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        iconBox.Children.Add(new FontIcon
        {
            Glyph = app.Launch is UriLaunch { Uri: "ms-windows-store:" } ? "" : "",
            FontSize = Math.Round(44 * k), Foreground = new SolidColorBrush(Colors.White),
        });
        plate.Child = iconBox;

        var tile = Frame(plate, fill);
        var cell = Wrap(tile, app.Name, app.Store, glow: true);
        if (app.Icon is { } icon)
            _ = LoadIconAsync(icon, iconBox, fill, cell.Glow, (int)Math.Round(iconSize * 2));
        AutomationProperties.SetName(cell.Root, app.Name);
        return cell;
    }

    /// <summary>Add app (#96): the same size, a dashed outline with a + inside, "Add app" below.</summary>
    private Cell AddCell()
    {
        var content = new Grid();
        content.Children.Add(new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0x47, 0xFF, 0xFF, 0xFF)), StrokeThickness = 2,
            StrokeDashArray = [4, 3], RadiusX = 16, RadiusY = 16,
        });
        content.Children.Add(new FontIcon
        {
            Glyph = "", FontSize = Math.Round(40 * _cell / TileGrid.Column), Foreground = new SolidColorBrush(TypeScale.Primary),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        });
        var cell = Wrap(Frame(content, new SolidColorBrush(Colors.Transparent)), "Add app", null, glow: false);
        AutomationProperties.SetName(cell.Root, "Add app");
        return cell;
    }

    /// <summary>The tile with its shadow host behind it, and the name row 14 px below.</summary>
    private Cell Wrap(Border tile, string text, StoreId? store, bool glow)
    {
        var lift = new Grid
        {
            Width = _cell, Height = _cell,
            ScaleTransition = new Vector3Transition { Duration = Motion.Focus },
        };
        lift.SizeChanged += (_, e) => lift.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        CardGlow? cardGlow = null;
        if (glow)
        {
            var host = new Border();
            cardGlow = new CardGlow(host, 16);
            lift.Children.Add(host);
        }
        lift.Children.Add(tile);

        var name = TypeScale.Text(text, TypeScale.BodyToken);
        name.FontSize = TypeScale.Scaled(19);
        name.FontWeight = FontWeights.SemiBold;
        name.Foreground = new SolidColorBrush(NameColor);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = TextWrapping.NoWrap;
        name.MaxLines = 1;
        name.VerticalAlignment = VerticalAlignment.Center;
        // Centred under the tile, never wider than it. Storefronts are shown by logo, never by name (design rule).
        var row = new Grid { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = _cell, ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (store is { } s)
        {
            var logo = StoreIcons.Logo(s, Math.Round(20 * _cell / TileGrid.Column));
            logo.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(logo);
        }
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        var root = new StackPanel { Spacing = 14, Width = _cell };
        root.Children.Add(lift);
        root.Children.Add(row);
        return new Cell(root, lift, tile, cardGlow, name);
    }

    private static readonly Color NameColor = Color.FromArgb(255, 0xC9, 0xD2, 0xDC);
    private static readonly Color NameFocused = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);

    private static Border Frame(UIElement content, Brush background) => new()
    {
        CornerRadius = new CornerRadius(16), Background = background,
        BorderBrush = new SolidColorBrush(Colors.White), Child = content,
    };

    private static async Task LoadIconAsync(string icon, Grid box, LinearGradientBrush fill, CardGlow? glow, int decode)
    {
        // Decoded at twice the drawn size so small (48 px) icons are scaled from the largest one saved (#96).
        var bitmap = await ImageLoader.LoadAsync(icon, decode);
        if (bitmap is not null)
        {
            box.Children.Clear();
            box.Children.Add(new Image { Source = bitmap, Stretch = Stretch.Uniform });
        }
        // The tile takes a colour sampled from the icon (#73); the focus glow uses it too.
        if (await ArtSampler.AccentAsync(icon) is { } c)
        {
            fill.GradientStops[0].Color = c;
            fill.GradientStops[1].Color = Shade(c, 0.5);
            if (glow is not null) glow.Color = c;
        }
    }

    private static Color Shade(Color c, double f) => Color.FromArgb(255, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    /// <summary>A steady colour per name, for apps whose icon has none to sample.</summary>
    private static Color FallbackColor(string name)
    {
        Color[] palette =
        [
            Color.FromArgb(255, 0x3A, 0x7B, 0xD5), Color.FromArgb(255, 0x2F, 0x8F, 0xA8), Color.FromArgb(255, 0xE0, 0xA9, 0x3A),
            Color.FromArgb(255, 0x3F, 0xBF, 0x5A), Color.FromArgb(255, 0x7B, 0x6C, 0xF0), Color.FromArgb(255, 0x4A, 0xA3, 0xC8),
        ];
        var h = 0;
        foreach (var ch in name) h = h * 31 + ch;
        return palette[Math.Abs(h % palette.Length)];
    }

    /// <summary>
    /// Focus (#96, as #93): 1.04×, a 3 px white ring and a soft glow in the icon's colour; the name turns bold and
    /// brighter. Without motion the scale is left out, as on the other grids.
    /// </summary>
    private void Select(int index)
    {
        if (_cells.Count == 0) return;
        _index = Math.Clamp(index, 0, _cells.Count - 1);
        for (var i = 0; i < _cells.Count; i++)
        {
            var on = i == _index;
            var cell = _cells[i];
            var was = cell.Tile.BorderThickness.Left > 0;
            cell.Tile.BorderThickness = new Thickness(on ? TileGrid.Ring : 0);
            if (cell.Lift.ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
            cell.Lift.Scale = on && Motion.Allowed ? new Vector3(TileGrid.FocusScale, TileGrid.FocusScale, 1) : Vector3.One;
            cell.Name.FontWeight = on ? FontWeights.Bold : FontWeights.SemiBold;
            cell.Name.Foreground = new SolidColorBrush(on ? NameFocused : NameColor);
            if (was != on) cell.Glow?.Lift(on);
        }
        _cells[_index].Root.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
        ShowHints();
    }

    private void ShowHints()
    {
        if (_add.Visibility == Visibility.Visible)
            _hints.SetHints(_typing ? [("X", "Delete"), ("B", "Done"), ("A", "Type")] : [("Y", "Search"), ("B", "Close"), ("A", "Add")]);
        else if (_options.Visibility == Visibility.Visible)
            _hints.SetHints(("B", "Close"), ("A", "Select"));
        else if (_index >= _apps.Count)
            _hints.SetHints(("≡", "Menu"), ("B", "Home"), ("A", "Add app"));
        else
            _hints.SetHints(("≡", "Menu"), ("X", "Options"), ("B", "Home"), ("A", "Open"));
    }

    private void Activate()
    {
        if (_index >= _apps.Count) OpenAdd();
        else LaunchRequested?.Invoke(_apps[_index]);
    }

    public void OnShown()
    {
        Layout();
        ShowHints();
        if (Motion.FirstVisit("apps"))
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, PlayEntrance);
    }

    /// <summary>
    /// Apps' entrance (#101): the tiles fade in, then each icon plate settles from 0.88× to full size, 30 ms apart,
    /// Add app last. Only the first screen of tiles (two rows); the rest just appear.
    /// </summary>
    private void PlayEntrance()
    {
        var first = _cells.Take(Columns * 2).ToList();
        Motion.Entrance([.. first.Select(c => (UIElement)c.Root)], EntranceKind.Fade, TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(180));
        var plates = first.Select(c => c.Tile.Child).OfType<UIElement>().ToList();
        Motion.Entrance(plates, EntranceKind.Settle, TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(260),
            delay: i => TimeSpan.FromMilliseconds(60 + 30 * i), fade: false);
    }

    public void OnAction(GameAction action)
    {
        if (_add.Visibility == Visibility.Visible) { AddAction(action); return; }
        if (_options.Visibility == Visibility.Visible)
        {
            if (action == GameAction.B) CloseOptions();
            else _optionsList.HandleAction(action);
            return;
        }
        var count = _tiles.Count;
        switch (action)
        {
            case GameAction.Left: Move(_index % Columns == 0 ? 0 : -1); break;
            case GameAction.Right: Move(_index % Columns == Columns - 1 || _index + 1 >= count ? 0 : 1); break;
            case GameAction.Up: Move(_index >= Columns ? -Columns : 0); break;
            case GameAction.Down: Move(_index + Columns < count ? Columns : _index / Columns < (count - 1) / Columns ? count - 1 - _index : 0); break;
            case GameAction.A: App.Services.Sounds.Play(UiSound.Confirm); Activate(); break;
            case GameAction.X when _index < _apps.Count: OpenOptions(_apps[_index]); break;
            case GameAction.B: BackRequested?.Invoke(); break;
        }
    }

    private void Move(int delta)
    {
        if (delta == 0) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Move);
        Select(_index + delta);
    }

    // ------------------------------------------------------------------ Options

    private (Grid Layer, Border Panel) BuildOptions()
    {
        _optionsList.UseCompactLayout();
        _optionsTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _optionsSubtitle.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        var overline = TypeScale.Text("App options", TypeScale.OverlineToken);
        var header = new StackPanel { Spacing = 6, Margin = new Thickness(28, 32, 28, 16) };
        header.Children.Add(overline);
        header.Children.Add(_optionsTitle);
        header.Children.Add(_optionsSubtitle);
        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(header);
        Grid.SetRow(_optionsList, 1);
        body.Children.Add(_optionsList);
        var panel = new Border
        {
            Width = 520, HorizontalAlignment = HorizontalAlignment.Right, Background = new SolidColorBrush(Panel),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1, 0, 0, 0),
            Child = body, Margin = new Thickness(0, 0, 0, 64),
        };
        var layer = new Grid { Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(0xB8, 0, 0, 0)) };
        layer.Children.Add(panel);
        return (layer, panel);
    }

    private void OpenOptions(AppEntry app)
    {
        App.Services.Sounds.Play(UiSound.Open);
        _optionsApp = app;
        _options.Visibility = Visibility.Visible;
        RenderOptions(resetFocus: true);
        ShowHints();
    }

    private void RenderOptions(bool resetFocus = false)
    {
        if (_optionsApp is not { } app) return;
        _optionsTitle.Text = app.Name;
        // No store names (design rule) and no "Added for you" (#96).
        _optionsSubtitle.Text = app.Store is not null ? "From your store account" : app.AddedForYou ? "Suggested for handhelds" : "Added by you";
        var rows = new List<OptionRow>
        {
            new("open", "Open") { Glyph = "", Activate = () => { CloseOptions(); LaunchRequested?.Invoke(app); } },
        };
        if (app.Game is not null)
            rows.Add(new("games", "Move to Games") { Glyph = "", Detail = "Show it in the Library and on Home instead",
                Activate = () => { CloseOptions(); SettingsChange?.Invoke(s => AppsCatalog.Move(s, app.Id, GameKind.Game), $"{app.Name} moved to Games"); } });
        else
            rows.Add(new("remove", "Remove from Apps") { Glyph = "",
                Activate = () => { CloseOptions(); SettingsChange?.Invoke(s => AppsCatalog.Remove(s, app.Id), $"{app.Name} removed from Apps"); } });
        _optionsList.SetRows(rows, resetFocus);
    }

    private void CloseOptions()
    {
        _options.Visibility = Visibility.Collapsed;
        _optionsApp = null;
        ShowHints();
    }

    // ------------------------------------------------------------------ Add an app

    private (Grid Layer, ScrollViewer Scroller, Border Search) BuildAdd()
    {
        var title = TypeScale.Text("Add an app", TypeScale.TitleToken);
        var subtitle = TypeScale.Text("Apps installed on this PC. Pick one to put it in Apps.", TypeScale.SecondaryToken);
        subtitle.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);

        _searchText.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _searchText.Text = "Search apps";
        var search = new Grid { ColumnSpacing = 14 };
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        search.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        search.Children.Add(new FontIcon { Glyph = "", FontSize = 18, Foreground = new SolidColorBrush(TypeScale.OverlineColor) });
        Grid.SetColumn(_searchText, 1);
        _searchText.VerticalAlignment = VerticalAlignment.Center;
        search.Children.Add(_searchText);
        var yHint = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        yHint.Children.Add(new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(255, 0xE8, 0xB9, 0x31)),
            Child = new TextBlock { Text = "Y", FontWeight = FontWeights.Bold, FontSize = 14, Foreground = new SolidColorBrush(Color.FromArgb(255, 0x11, 0x11, 0x11)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        var type = TypeScale.Text("Type", TypeScale.SecondaryToken);
        type.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        type.VerticalAlignment = VerticalAlignment.Center;
        yHint.Children.Add(type);
        Grid.SetColumn(yHint, 2);
        search.Children.Add(yHint);
        var searchBox = new Border
        {
            Child = search, Padding = new Thickness(18, 14, 18, 14), CornerRadius = new CornerRadius(12),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)),
        };

        var scroller = new ScrollViewer { Content = _addRows, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled, Padding = new Thickness(0, 4, 0, 4) };
        EdgeFade.Attach(scroller); // soft edges instead of hard cuts (#108)
        _addStatus.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _addStatus.TextWrapping = TextWrapping.WrapWholeWords;
        _addStatus.Text = "Lists Start menu apps (desktop and Store apps) with their own icons. Browse is for anything not in the Start menu.";

        var body = new Grid { RowSpacing = 18, Padding = new Thickness(40, 40, 40, 32) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel { Spacing = 6 };
        heading.Children.Add(title);
        heading.Children.Add(subtitle);
        body.Children.Add(heading);
        Grid.SetRow(searchBox, 1);
        body.Children.Add(searchBox);
        Grid.SetRow(_keys, 2);
        body.Children.Add(_keys);
        Grid.SetRow(scroller, 3);
        body.Children.Add(scroller);
        Grid.SetRow(_addStatus, 4);
        body.Children.Add(_addStatus);
        BuildKeys();

        var dialog = new Border
        {
            Child = body, MaxWidth = 1120, Margin = new Thickness(80, 72, 80, 128), CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(Panel), BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
        };
        var layer = new Grid { Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x05, 0x07, 0x0A)) };
        layer.Children.Add(dialog);
        return (layer, scroller, searchBox);
    }

    private async void OpenAdd()
    {
        App.Services.Sounds.Play(UiSound.Open);
        _add.Visibility = Visibility.Visible;
        _query = "";
        _typing = false;
        _keys.Visibility = Visibility.Collapsed;
        _addIndex = 0;
        _shown = [null];
        RenderAdd();
        ShowHints();
        if (_startApps.Count == 0)
        {
            _addRows.Children.Insert(0, Muted("Looking for apps…"));
            try { _startApps = await StartMenuApps.ListAsync(); }
            catch (Exception ex) { CrashLog.Write("Add app", ex); }
            if (_add.Visibility == Visibility.Visible) RenderAdd();
        }
    }

    private void CloseAdd()
    {
        _add.Visibility = Visibility.Collapsed;
        _typing = false;
        Select(_apps.Count); // focus returns to Add app; the new app appears before it
        ShowHints();
    }

    private void RenderAdd()
    {
        var added = new HashSet<string>(_apps.Select(a => a.Id));
        var addedNames = new HashSet<string>(_apps.Select(a => a.Name), StringComparer.OrdinalIgnoreCase);
        _shown = _startApps.Where(a => _query.Length == 0 || a.Name.Contains(_query, StringComparison.CurrentCultureIgnoreCase))
            .Cast<StartApp?>().Append(null).ToList();
        _addIndex = Math.Clamp(_addIndex, 0, _shown.Count - 1);
        _searchText.Text = _query.Length == 0 ? "Search apps" : _query;
        _searchText.Foreground = new SolidColorBrush(_query.Length == 0 ? TypeScale.OverlineColor : TypeScale.Primary);
        _addRows.Children.Clear();
        for (var i = 0; i < _shown.Count; i++)
        {
            var app = _shown[i];
            var isAdded = app is not null && (added.Contains(AppsCatalog.IdFor(app.Launch)) || addedNames.Contains(app.Name));
            _addRows.Children.Add(AddRow(app, isAdded, i == _addIndex && !_typing));
        }
        if (_addRows.Children.ElementAtOrDefault(_addIndex) is FrameworkElement f)
            f.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = false });
    }

    private Border AddRow(StartApp? app, bool added, bool focused)
    {
        var grid = new Grid { ColumnSpacing = 18 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
            Child = new FontIcon { Glyph = app is null ? "" : "", FontSize = 20, Foreground = new SolidColorBrush(TypeScale.Primary) },
        };
        if (app is not null) _ = RowIconAsync(app, icon);
        grid.Children.Add(icon);
        var name = TypeScale.Text(app?.Name ?? "Browse for a program (.exe)…", TypeScale.BodyToken);
        name.FontWeight = focused ? FontWeights.SemiBold : FontWeights.Medium;
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        FrameworkElement right;
        if (added)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = new SolidColorBrush(Teal) });
            var t = TypeScale.Text("Added", TypeScale.SecondaryToken);
            t.Foreground = new SolidColorBrush(Teal);
            sp.Children.Add(t);
            right = sp;
        }
        else
        {
            var t = TypeScale.Text(app?.Kind ?? "Files", TypeScale.SecondaryToken);
            t.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
            t.VerticalAlignment = VerticalAlignment.Center;
            right = t;
        }
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        var row = new Border
        {
            Child = grid, MinHeight = 66, Padding = new Thickness(18, 10, 18, 10), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(focused ? FocusFill : Colors.Transparent),
            BorderBrush = new SolidColorBrush(Colors.White), BorderThickness = new Thickness(focused ? 3 : 0),
        };
        AutomationProperties.SetName(row, (app?.Name ?? "Browse for a program") + (added ? ", added" : ""));
        return row;
    }

    private static readonly Dictionary<string, BitmapImage?> RowIcons = [];

    private static async Task RowIconAsync(StartApp app, Border box)
    {
        var key = AppsCatalog.IdFor(app.Launch);
        if (!RowIcons.TryGetValue(key, out var bitmap))
        {
            try
            {
                using var stream = await app.Icon();
                if (stream is not null)
                {
                    bitmap = new BitmapImage { DecodePixelWidth = 88 };
                    await bitmap.SetSourceAsync(stream);
                }
            }
            catch (Exception) { bitmap = null; }
            RowIcons[key] = bitmap;
        }
        if (bitmap is not null) box.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform, Margin = new Thickness(4) };
    }

    private static TextBlock Muted(string text)
    {
        var t = TypeScale.Text(text, TypeScale.SecondaryToken);
        t.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        t.Margin = new Thickness(18, 8, 0, 8);
        return t;
    }

    private void AddAction(GameAction action)
    {
        if (_typing) { KeyAction(action); return; }
        switch (action)
        {
            case GameAction.Up: StepAdd(-1); break;
            case GameAction.Down: StepAdd(1); break;
            case GameAction.LT: StepAdd(-6); break;
            case GameAction.RT: StepAdd(6); break;
            case GameAction.Y:
                _typing = true;
                _keys.Visibility = Visibility.Visible;
                PaintKeys();
                RenderAdd();
                ShowHints();
                break;
            case GameAction.A: _ = AddFocusedAsync(); break;
            case GameAction.B: App.Services.Sounds.Play(UiSound.Back); CloseAdd(); break;
        }
    }

    private void StepAdd(int delta)
    {
        var next = Math.Clamp(_addIndex + delta, 0, _shown.Count - 1);
        App.Services.Sounds.Play(next == _addIndex ? UiSound.Bump : UiSound.Move);
        _addIndex = next;
        RenderAdd();
    }

    private async Task AddFocusedAsync()
    {
        var app = _shown.ElementAtOrDefault(_addIndex);
        if (app is null)
        {
            var path = BrowseForProgram is null ? null : await BrowseForProgram();
            if (path is null) return;
            app = new StartApp(System.IO.Path.GetFileNameWithoutExtension(path), new ExeLaunch(path, [], null), "Program", () => StartMenuApps.ThumbnailAsync(path));
        }
        var id = AppsCatalog.IdFor(app.Launch);
        if (_apps.Any(a => a.Id == id || a.Name.Equals(app.Name, StringComparison.OrdinalIgnoreCase))) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Confirm);
        var icon = await StartMenuApps.SaveIconAsync(app, DataDir);
        var user = new UserApp { Id = id, Name = app.Name, Launch = app.Launch, Icon = icon };
        SettingsChange?.Invoke(s => AppsCatalog.Add(s, user), $"{app.Name} added to Apps");
    }

    // A compact on-screen keyboard for search (Y): ◀▶▲▼ move, A types, X deletes, B is done.
    private void BuildKeys()
    {
        const int cols = 13;
        for (var c = 0; c < cols; c++) _keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < (Letters.Length + cols - 1) / cols; r++) _keys.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
        for (var i = 0; i < Letters.Length; i++)
        {
            var key = Letters[i];
            var t = new TextBlock { Text = key == "space" ? "␣" : key == "delete" ? "⌫" : key.ToUpperInvariant(), FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Child = t, CornerRadius = new CornerRadius(8), BorderBrush = new SolidColorBrush(Colors.White) };
            Grid.SetRow(b, i / cols);
            Grid.SetColumn(b, i % cols);
            _keys.Children.Add(b);
        }
    }

    private void PaintKeys()
    {
        for (var i = 0; i < _keys.Children.Count; i++)
            if (_keys.Children[i] is Border b)
            {
                var on = i == _key;
                b.Background = new SolidColorBrush(on ? FocusFill : Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
                b.BorderThickness = new Thickness(on ? 3 : 0);
            }
    }

    private void KeyAction(GameAction action)
    {
        const int cols = 13;
        switch (action)
        {
            case GameAction.Left: _key = Math.Max(0, _key - 1); break;
            case GameAction.Right: _key = Math.Min(Letters.Length - 1, _key + 1); break;
            case GameAction.Up: _key = Math.Max(0, _key - cols); break;
            case GameAction.Down: _key = Math.Min(Letters.Length - 1, _key + cols); break;
            case GameAction.A: Type(Letters[_key]); return;
            case GameAction.X: Type("delete"); return;
            case GameAction.B or GameAction.Y:
                _typing = false;
                _keys.Visibility = Visibility.Collapsed;
                _addIndex = 0;
                RenderAdd();
                ShowHints();
                return;
        }
        App.Services.Sounds.Play(UiSound.Move);
        PaintKeys();
    }

    private void Type(string key)
    {
        _query = key switch
        {
            "delete" => _query.Length > 0 ? _query[..^1] : "",
            "space" => _query + " ",
            _ => _query + key,
        };
        App.Services.Sounds.Play(UiSound.Move);
        _addIndex = 0;
        RenderAdd();
    }

    /// <summary>A physical keyboard types into Add app's search directly.</summary>
    public bool OnKey(VirtualKey key)
    {
        if (_add.Visibility != Visibility.Visible) return false;
        if (key is >= VirtualKey.A and <= VirtualKey.Z) { Type(((char)('a' + (key - VirtualKey.A))).ToString()); return true; }
        if (key is >= VirtualKey.Number0 and <= VirtualKey.Number9) { Type(((char)('0' + (key - VirtualKey.Number0))).ToString()); return true; }
        if (key == VirtualKey.Space) { Type("space"); return true; }
        if (key == VirtualKey.Back) { Type("delete"); return true; }
        return false;
    }
}
