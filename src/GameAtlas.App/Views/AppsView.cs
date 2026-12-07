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
/// Apps (#73, #74): programs that aren't games, on the shared tile grid (#61): 224 × 224 square tiles, 32 px gaps,
/// 7 columns, 80 px margins. Each tile shows the app's own icon centred on a colour sampled from it, and its name.
/// Steam apps keep the store's logo. The last tile, Add app, opens a list of the apps in the Start menu.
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
    private readonly HintsBar _hints = new();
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
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(80, 6, 80, 0) };
        header.Children.Add(title);
        header.Children.Add(subtitle);

        _scroller = new ScrollViewer
        {
            Content = _grid,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Disabled,
        };
        // Room inside the scroller for the focus ring, scale and shadow (#61, #72).
        _grid.Margin = new Thickness(80, 24, 80, 40);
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
        var width = Math.Max(400, ActualWidth - 160);
        (_cell, _gap) = TileGrid.Fit(width, Columns, XamlRoot.RasterizationScale);
        Build();
        Select(_index);
    }

    private void Build()
    {
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.ColumnSpacing = _grid.RowSpacing = _gap;
        for (var c = 0; c < Columns; c++) _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_cell) });
        _tiles.Clear();
        for (var i = 0; i <= _apps.Count; i++)
        {
            var tile = i < _apps.Count ? AppTile(_apps[i]) : AddTile();
            var index = i;
            tile.Tapped += (_, _) => { Select(index); Activate(); };
            if (i / Columns >= _grid.RowDefinitions.Count) _grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_cell) });
            Grid.SetRow(tile, i / Columns);
            Grid.SetColumn(tile, i % Columns);
            _grid.Children.Add(tile);
            _tiles.Add(tile);
        }
    }

    private Border AppTile(AppEntry app)
    {
        var k = _cell / TileGrid.Column;
        var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        var accent = FallbackColor(app.Name);
        fill.GradientStops.Add(new GradientStop { Color = accent, Offset = 0 });
        fill.GradientStops.Add(new GradientStop { Color = Shade(accent, 0.55), Offset = 1 });
        var content = new Grid();

        var iconSize = Math.Round(96 * k);
        var iconBox = new Border
        {
            Width = iconSize, Height = iconSize, CornerRadius = new CornerRadius(Math.Round(22 * k)),
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, Math.Round(44 * k), 0, 0),
        };
        var glyph = new FontIcon { Glyph = app.Launch is UriLaunch { Uri: "ms-windows-store:" } ? "" : "", FontSize = Math.Round(40 * k), Foreground = new SolidColorBrush(Colors.White) };
        iconBox.Child = glyph;
        content.Children.Add(iconBox);
        if (app.Icon is { } icon)
            _ = LoadIconAsync(icon, iconBox, fill, (int)Math.Round(iconSize * 1.5));

        var name = TypeScale.Text(app.Name, TypeScale.HintToken);
        name.FontWeight = FontWeights.SemiBold;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextAlignment = TextAlignment.Center;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.VerticalAlignment = VerticalAlignment.Bottom;
        name.Margin = new Thickness(12, 0, 12, Math.Round(18 * k));
        content.Children.Add(name);

        var badge = app.AddedForYou ? "Added for you" : app.Store is { } s ? $"From {s.Display()}" : null;
        if (badge is not null)
        {
            var b = TypeScale.Text(badge, TypeScale.SecondaryToken);
            b.FontSize = TypeScale.Scaled(13);
            b.FontWeight = FontWeights.SemiBold;
            content.Children.Add(new Border
            {
                Child = b, Padding = new Thickness(8, 3, 8, 4), CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x0B, 0x0E, 0x13)),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10),
            });
        }
        // Storefronts are shown by logo, never by name (design rule): the badge says where it's from, the logo which store.
        if (app.Store is { } store)
        {
            var logo = StoreIcons.Logo(store, 20);
            content.Children.Add(new Border
            {
                Child = logo, Padding = new Thickness(5), CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x0B, 0x0E, 0x13)),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10),
            });
        }

        var tile = Frame(content, fill);
        AutomationProperties.SetName(tile, badge is null ? app.Name : $"{app.Name}, {badge}");
        return tile;
    }

    private Border AddTile()
    {
        var content = new Grid();
        content.Children.Add(new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromArgb(0x80, 0x9A, 0xA6, 0xB5)), StrokeThickness = 2,
            StrokeDashArray = [4, 3], RadiusX = 14, RadiusY = 14,
        });
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 10 };
        stack.Children.Add(new FontIcon { Glyph = "", FontSize = 34, Foreground = new SolidColorBrush(TypeScale.Primary) });
        var label = TypeScale.Text("Add app", TypeScale.HintToken);
        label.FontWeight = FontWeights.SemiBold;
        stack.Children.Add(label);
        content.Children.Add(stack);
        var tile = Frame(content, new SolidColorBrush(Colors.Transparent));
        AutomationProperties.SetName(tile, "Add app");
        return tile;
    }

    private Border Frame(UIElement content, Brush background)
    {
        var tile = new Border
        {
            Width = _cell, Height = _cell, CornerRadius = new CornerRadius(14), Background = background,
            BorderBrush = new SolidColorBrush(Colors.White), Child = content,
            ScaleTransition = new Vector3Transition { Duration = Motion.Focus },
        };
        tile.SizeChanged += (_, e) => tile.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        return tile;
    }

    private static async Task LoadIconAsync(string icon, Border box, LinearGradientBrush fill, int decode)
    {
        var bitmap = await ImageLoader.LoadAsync(icon, decode);
        if (bitmap is not null)
        {
            box.Background = new SolidColorBrush(Colors.Transparent);
            box.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform };
        }
        // Centred on a colour sampled from the icon (#73).
        if (await ArtSampler.AccentAsync(icon) is { } c)
        {
            fill.GradientStops[0].Color = c;
            fill.GradientStops[1].Color = Shade(c, 0.55);
        }
    }

    private static Color Shade(Color c, double f) => Color.FromArgb(255, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    /// <summary>A steady colour per name, for apps whose icon has none to sample.</summary>
    private static Color FallbackColor(string name)
    {
        Color[] palette =
        [
            Color.FromArgb(255, 0x2F, 0x6F, 0xD6), Color.FromArgb(255, 0x2A, 0x8C, 0x9A), Color.FromArgb(255, 0xC2, 0x8A, 0x1F),
            Color.FromArgb(255, 0x2E, 0x9E, 0x5B), Color.FromArgb(255, 0x6B, 0x4E, 0xD8), Color.FromArgb(255, 0x3A, 0x86, 0xB8),
        ];
        var h = 0;
        foreach (var ch in name) h = h * 31 + ch;
        return palette[Math.Abs(h % palette.Length)];
    }

    private void Select(int index)
    {
        if (_tiles.Count == 0) return;
        _index = Math.Clamp(index, 0, _tiles.Count - 1);
        for (var i = 0; i < _tiles.Count; i++)
        {
            var on = i == _index;
            _tiles[i].BorderThickness = new Thickness(on ? 3 : 0);
            if (_tiles[i].ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
            _tiles[i].Scale = on && Motion.Allowed ? new Vector3(TileGrid.FocusScale, TileGrid.FocusScale, 1) : Vector3.One;
        }
        _tiles[_index].StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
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
        _optionsSubtitle.Text = app.AddedForYou ? "Added for you" : app.Store is { } s ? $"From {s.Display()}" : "Added by you";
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
