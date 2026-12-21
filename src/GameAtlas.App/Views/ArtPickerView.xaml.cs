using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// Change artwork (#56). Type tabs (LB/RB) with counts, a live preview of the focused image where it's used, and
/// the images in each type's real shape. A uses the focused image, X shows it full screen, Y picks another
/// SteamGridDB game, Menu resets the slot to the store's art, B goes back. Up from the top row reaches the style chips.
/// </summary>
public sealed partial class ArtPickerView : UserControl, IInputView
{
    private sealed record PickerType(
        string Label, SgdbCategory Category, ArtKind Slot, int Span, double Ratio, double IconWidth, double IconHeight,
        string Where, string Note, string Empty, (string Label, string Style)[] Styles);

    private static readonly (string, string)[] GridStyles = [("Alternate", "alternate"), ("Blurred", "blurred"), ("No logo", "no_logo")];

    private static readonly PickerType[] Types =
    [
        new("Cover", SgdbCategory.SquareGrid, ArtKind.Square, 1, 1, 18, 18, "Home row and Library tile",
            "The focused image is shown on the selected tile, as it will look on Home.", "covers", GridStyles),
        new("Poster", SgdbCategory.PortraitGrid, ArtKind.Cover, 1, 2.0 / 3, 14, 20, "Library poster view",
            "Portrait covers, used where the layout asks for posters.", "posters", GridStyles),
        new("Background", SgdbCategory.Hero, ArtKind.Hero, 2, 1920.0 / 620, 24, 14, "Home background",
            "Shown behind Home with the dark left fade and the slow pan.", "backgrounds", [("Alternate", "alternate"), ("Blurred", "blurred")]),
        new("Logo", SgdbCategory.Logo, ArtKind.Logo, 2, 2, 24, 12, "Title on Home",
            "Transparent logos, shown on a checkerboard so you can see their edges.", "logos",
            [("Official", "official"), ("White", "white"), ("Black", "black"), ("Custom", "custom")]),
        new("Icon", SgdbCategory.Icon, ArtKind.Icon, 1, 1, 16, 16, "Search and small lists",
            "Small square icons for search results and the taskbar.", "icons", [("Official", "official"), ("Custom", "custom")]),
    ];

    private static readonly Color Ink = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);
    private static readonly Color Dark = Color.FromArgb(255, 0x0B, 0x0F, 0x14);
    private static readonly Color Violet = Accent.Line; // #232: Ultraviolet line accent
    private const string CheckerAsset = "ms-appx:///Assets/Checker.png";

    private enum Zone { Grid, Chips }

    private Game? _game;
    private int _type;
    private int _chip;          // 0 = all styles, then the type's styles, then Animated
    private int _chipFocus;
    private Zone _zone = Zone.Grid;
    private IReadOnlyList<SgdbImage> _images = [];
    private IReadOnlyList<SgdbImage?> _items = [];
    private int _index;
    private int _request;
    private bool _applying;
    private bool _retry;        // A retries after SteamGridDB couldn't be reached
    private string _source = "";
    private int? _sgdbGameId;
    private CancellationTokenSource? _cts;
    private readonly Dictionary<(int Type, int Chip), IReadOnlyList<SgdbImage>> _cache = [];
    private readonly Dictionary<string, Color> _glows = [];
    private IReadOnlyList<SgdbGame> _matches = [];

    public event Action? BackRequested;
    /// <summary>The game with its new artwork.</summary>
    public event Action<Game>? GameUpdated;
    public event Action<string>? Toast;

    /// <summary>The library, for the other tiles in the preview's Home row.</summary>
    public Func<IReadOnlyList<Game>>? Library { get; set; }

    public ArtPickerView()
    {
        InitializeComponent();
        EdgeFade.Attach(Scroller); // soft edges instead of hard cuts (#108)
        Overline.FontFamily = TypeScale.UiFont;
        GameText.FontFamily = TypeScale.DisplayFont;
        MatchTitle.FontFamily = TypeScale.DisplayFont;
        PreviewTitleText.FontFamily = TypeScale.DisplayFont;
        foreach (var t in new[] { SizeValue, ScoreValue }) TypeScale.Tabular(t);
        Glow.SetGradient(new Vector2(0.85f, 0f), new Vector2(0.75f, 1.3f),
            (0f, Color.FromArgb(255, 0x1B, 0x26, 0x30)), (0.55f, Color.FromArgb(255, 0x0B, 0x0F, 0x14)), (1f, Color.FromArgb(255, 0x0B, 0x0F, 0x14)));
        Scroller.SizeChanged += (_, _) => SizeCells();
        SizeChanged += (_, e) => Fit(e.NewSize);
        MatchHints.SetHints(("B", "Back"), ("A", "Show this game"));
    }

    private PickerType Type => Types[_type];
    private int ChipCount => Type.Styles.Length + 2;

    /// <summary>#294: the player changed this tab's art: "Reset to store art" shows after the chips.</summary>
    private bool _changed;
    private bool ResetFocused => _changed && _zone == Zone.Chips && _chipFocus == ChipCount;

    private async Task RefreshChangedAsync()
    {
        if (_game is not { } game) return;
        var slot = Type.Slot == ArtKind.Square ? ArtKind.Cover : Type.Slot;
        var changed = await App.Services.Artwork.HasOverrideAsync(game.Id, slot);
        if (_game != game || changed == _changed) return;
        _changed = changed;
        if (!changed && _chipFocus >= ChipCount) _chipFocus = _chip;
        BuildChips();
        UpdateHints();
    }
    private bool AnimatedChip => _chip == ChipCount - 1;
    private string? StyleFilter => _chip > 0 && !AnimatedChip ? Type.Styles[_chip - 1].Style : null;

    public void SetGame(Game game)
    {
        _game = game;
        _type = 0;
        _changed = false;
        _chip = 0;
        _zone = Zone.Grid;
        _sgdbGameId = null;
        _cache.Clear();
        GameText.Text = game.Title;
        FullView.Visibility = Visibility.Collapsed;
        MatchView.Visibility = Visibility.Collapsed;
        _ = LoadAsync(countOthers: true);
    }

    public void OnShown()
    {
        UpdateHints();
        Select(_index);
    }

    // ---- input ------------------------------------------------------------------------------------------------

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (FullView.Visibility == Visibility.Visible)
        {
            if (action is GameAction.B or GameAction.X or GameAction.A) { sounds.Play(UiSound.Back); FullView.Visibility = Visibility.Collapsed; }
            return;
        }
        if (MatchView.Visibility == Visibility.Visible)
        {
            if (MatchList.HandleAction(action)) return;
            if (action is GameAction.B or GameAction.Y) { sounds.Play(UiSound.Back); MatchView.Visibility = Visibility.Collapsed; }
            return;
        }

        var last = _images.Count - 1;
        var cols = _cols;
        switch (action)
        {
            case GameAction.LB: SwitchType(-1); return;
            case GameAction.RB: SwitchType(+1); return;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                _cts?.Cancel();
                BackRequested?.Invoke();
                return;
            case GameAction.Y: sounds.Play(UiSound.Page); _ = OpenMatchAsync(); return;
        }

        if (_zone == Zone.Chips)
        {
            switch (action)
            {
                case GameAction.Left: MoveChip(_chipFocus - 1); break;
                case GameAction.Right: MoveChip(_chipFocus + 1); break;
                case GameAction.Down: _zone = Zone.Grid; sounds.Play(UiSound.Move); BuildChips(); Select(_index); UpdateHints(); break;
                case GameAction.A when ResetFocused: // #294: Reset to store art
                    sounds.Play(UiSound.Confirm);
                    _ = ResetAsync();
                    break;
                case GameAction.A when _chipFocus != _chip:
                    sounds.Play(UiSound.Confirm);
                    _chip = _chipFocus;
                    _zone = Zone.Grid;
                    _ = LoadAsync();
                    break;
                case GameAction.A: _zone = Zone.Grid; BuildChips(); Select(_index); break;
                case GameAction.Up: sounds.Play(UiSound.Bump); break;
            }
            return;
        }

        switch (action)
        {
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up when last < 0 || _index < cols:
                _zone = Zone.Chips;
                _chipFocus = _chip;
                sounds.Play(UiSound.Move);
                SetFocused(_index, false);
                BuildChips();
                break;
            case GameAction.Up: Move(_index - cols); break;
            case GameAction.Down: if (_index + cols <= last) Move(_index + cols); else if (_index < last) Move(last); else sounds.Play(UiSound.Bump); break;
            case GameAction.A when _retry: sounds.Play(UiSound.Confirm); App.Services.Artwork.Client.ResetBackoff(); _cache.Clear(); _ = LoadAsync(countOthers: true); break;
            case GameAction.A when last >= 0: sounds.Play(UiSound.Confirm); _ = ApplyAsync(_images[_index]); break;
            case GameAction.X when last >= 0: sounds.Play(UiSound.Page); _ = ShowFullAsync(_images[_index]); break;
        }
    }

    private void SwitchType(int delta)
    {
        App.Services.Sounds.Play(UiSound.Page);
        _type = (_type + delta + Types.Length) % Types.Length;
        _chip = 0;
        _zone = Zone.Grid;
        _ = LoadAsync();
    }

    private void Move(int index)
    {
        if (_images.Count == 0) return;
        var next = Math.Clamp(index, 0, _images.Count - 1);
        App.Services.Sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
        Select(next);
    }

    private void MoveChip(int index)
    {
        var next = Math.Clamp(index, 0, ChipCount - (_changed ? 0 : 1)); // past the styles: Reset to store art (#294)
        App.Services.Sounds.Play(next == _chipFocus ? UiSound.Bump : UiSound.Move);
        _chipFocus = next;
        BuildChips();
        UpdateHints();
    }

    // ---- loading ----------------------------------------------------------------------------------------------

    private async Task LoadAsync(bool countOthers = false)
    {
        if (_game is not { } game) return;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var request = ++_request;
        var type = _type;
        var chip = _chip;

        _retry = false;
        _images = [];
        _index = 0;
        BuildTabs();
        BuildChips();
        _ = RefreshChangedAsync(); // #294: this tab's Reset to store art
        UpdatePreviewFrame();
        UpdateHints();
        SizeCells();
        ShowStatus(null);
        _source = await App.Services.Artwork.SourceAsync(game, SlotInUse(game));
        if (request != _request) return;

        var client = App.Services.Artwork.Client;
        if (!client.IsAvailable)
        {
            ShowItems([]);
            ShowStatus(ServiceMessages.Title(SgdbStatus.NoKey, "SteamGridDB"), ServiceMessages.Fix(SgdbStatus.NoKey, "SteamGridDB"));
            return;
        }

        if (!_cache.TryGetValue((type, chip), out var images))
        {
            // Grey placeholders in the right shape while the images load.
            ShowItems(Enumerable.Repeat<SgdbImage?>(null, _cols * 2).ToList());
            MetaText.Text = "Looking on SteamGridDB…";
            try { images = await App.Services.Artwork.ChoicesAsync(game, Type.Category, StyleFilter, ct, AnimatedChip); }
            catch (OperationCanceledException) { return; }
            if (request != _request) return;
            if (images.Count > 0 || client.LastStatus == SgdbStatus.Ok) _cache[(type, chip)] = images;
        }

        _images = images;
        ShowItems(images);
        BuildTabs();
        if (images.Count == 0)
        {
            MetaText.Text = "";
            if (client.LastStatus is SgdbStatus.Offline or SgdbStatus.RateLimited or SgdbStatus.Failed)
            {
                _retry = true;
                ShowStatus("SteamGridDB isn't reachable right now", "Check your connection, then press A to try again.");
            }
            else if (client.LastStatus != SgdbStatus.Ok)
                ShowStatus(ServiceMessages.Title(client.LastStatus, "SteamGridDB"), ServiceMessages.Fix(client.LastStatus, "SteamGridDB"));
            else if (chip == 0)
                ShowStatus($"No {Type.Empty} for this game", "Press Y if this is the wrong game, or LB/RB for another type.");
            else
                ShowStatus("Nothing in this style", "Press up to choose another style.");
            UpdateHints();
            UpdatePreview();
            return;
        }
        MetaText.Text = $"{images.Count} images · from SteamGridDB";
        UpdateHints();
        Select(0);
        if (countOthers) _ = CountOthersAsync(game, request);
    }

    /// <summary>Fills in the other tabs' counts, one request at a time; their images are then ready when switched to.</summary>
    private async Task CountOthersAsync(Game game, int request)
    {
        for (var t = 0; t < Types.Length; t++)
        {
            if (_cache.ContainsKey((t, 0))) continue;
            IReadOnlyList<SgdbImage> images;
            try { images = await App.Services.Artwork.ChoicesAsync(game, Types[t].Category, null); }
            catch (Exception) { return; }
            if (!ReferenceEquals(game, _game) || App.Services.Artwork.Client.LastStatus != SgdbStatus.Ok) return;
            _cache[(t, 0)] = images;
            BuildTabs();
        }
    }

    private void ShowItems(IReadOnlyList<SgdbImage?> items)
    {
        _items = items;
        Repeater.ItemsSource = null;
        List<SgdbImage?> list = [.. items]; // #318: a concrete list, which a Native AOT build can hand to XAML
        Repeater.ItemsSource = list;
    }

    // ---- actions ----------------------------------------------------------------------------------------------

    private async Task ApplyAsync(SgdbImage image)
    {
        if (_game is not { } game || _applying) return;
        _applying = true;
        MetaText.Text = "Downloading…";
        var updated = await App.Services.Artwork.ApplyAsync(game, Type.Category, image);
        _applying = false;
        MetaText.Text = $"{_images.Count} images · from SteamGridDB";
        if (updated is null)
        {
            Toast?.Invoke("Couldn't download that image. Check your connection and try again.");
            return;
        }
        _game = updated;
        _source = await App.Services.Artwork.SourceAsync(updated, SlotInUse(updated));
        GameUpdated?.Invoke(updated);
        Toast?.Invoke($"{Type.Label} updated for {game.Title}");
        RefreshBadges();
        UpdatePreview();
        await RefreshChangedAsync();
    }

    private async Task ResetAsync()
    {
        if (_game is not { } game) return;
        var updated = await App.Services.Artwork.ResetAsync(game, Type.Slot == ArtKind.Square ? ArtKind.Cover : Type.Slot);
        _game = updated;
        _source = await App.Services.Artwork.SourceAsync(updated, SlotInUse(updated));
        GameUpdated?.Invoke(updated);
        Toast?.Invoke($"{Type.Label} reset to the store's art for {game.Title}");
        RefreshBadges();
        UpdatePreview();
        await RefreshChangedAsync();
    }

    private async Task ShowFullAsync(SgdbImage image)
    {
        FullImage.Source = await ImageLoader.LoadAsync(string.IsNullOrEmpty(image.Thumb) ? image.Url : image.Thumb, 960);
        FullView.Visibility = Visibility.Visible;
        var full = await ImageLoader.LoadAsync(image.Url, 1920);
        if (full is not null && FullView.Visibility == Visibility.Visible) FullImage.Source = full;
    }

    /// <summary>#285: Wrong game? opens straight on "Show images for": the SteamGridDB game this one's art comes from.</summary>
    public void ShowMatch() => _ = OpenMatchAsync();

    private async Task OpenMatchAsync()
    {
        if (_game is not { } game) return;
        MatchTitle.Text = game.Title;
        MatchView.Visibility = Visibility.Visible;
        MatchList.SetRows([new OptionRow("loading", "Searching SteamGridDB…") { Section = "Show images for" }], resetFocus: true);
        _sgdbGameId ??= await App.Services.Artwork.SgdbGameIdAsync(game);
        _matches = await App.Services.Artwork.SearchGamesAsync(game.Title);
        if (!ReferenceEquals(game, _game)) return;
        var client = App.Services.Artwork.Client;
        var rows = _matches.Take(20).Select(m => new OptionRow($"g{m.Id}", m.Name)
        {
            Section = "Show images for",
            Value = m.Id == _sgdbGameId ? "Shown now" : null,
            Activate = m.Id == _sgdbGameId ? null : () => _ = ChooseGameAsync(game, m),
        }).ToList();
        if (rows.Count == 0)
            rows.Add(new OptionRow("none", client.LastStatus == SgdbStatus.Ok ? "No other games found" : ServiceMessages.Title(client.LastStatus, "SteamGridDB"))
            {
                Section = "Show images for",
                Detail = client.LastStatus == SgdbStatus.Ok ? null : ServiceMessages.Fix(client.LastStatus, "SteamGridDB"),
            });
        rows.AddRange(DescriptionRows(game)); // #332
        MatchList.SetRows(rows, resetFocus: true);
    }

    /// <summary>#332: a line of text from the keyboard (MainWindow's prompt): title, help, current value.</summary>
    public Func<string, string, string, Task<string?>>? EditText { get; set; }

    /// <summary>#332: the game's own description changed; Home shows it at once.</summary>
    public event Action? SynopsisChanged;

    /// <summary>
    /// #332: Wrong game? › Description: the player's own synopsis replaces the looked-up one on Home (#356: from Steam,
    /// IGDB or Wikipedia); "Use the found description" puts it back.
    /// </summary>
    private IEnumerable<OptionRow> DescriptionRows(Game game)
    {
        var own = App.Services.Synopses.Own(game);
        yield return new OptionRow("own-synopsis", own is null ? "Write your own description" : "Your own description")
        {
            Section = "Description",
            Detail = own ?? "Replaces the short description from Steam, IGDB or Wikipedia on Home",
            Activate = () => _ = EditOwnAsync(game, own),
        };
        if (own is not null)
            yield return new OptionRow("wiki-synopsis", "Use the found description")
            {
                Section = "Description",
                Detail = "Home shows the description from Steam, IGDB or Wikipedia again, when there is one",
                Activate = () => { App.Services.Synopses.SetOwn(game, null); SynopsisChanged?.Invoke(); _ = OpenMatchAsync(); },
            };
    }

    private async Task EditOwnAsync(Game game, string? own)
    {
        if (EditText is null) return;
        var text = await EditText("Description", $"A sentence or two about how {game.Title} starts. Home shows it in place of Wikipedia's.", own ?? "");
        if (text is null) return;
        App.Services.Synopses.SetOwn(game, text);
        SynopsisChanged?.Invoke();
        await OpenMatchAsync();
    }

    private async Task ChooseGameAsync(Game game, SgdbGame choice)
    {
        await App.Services.Artwork.SetSgdbGameAsync(game, choice.Id);
        _sgdbGameId = choice.Id;
        _cache.Clear();
        MatchView.Visibility = Visibility.Collapsed;
        Toast?.Invoke($"Showing SteamGridDB images for {choice.Name}");
        _ = LoadAsync(countOthers: true);
    }

    // ---- focus, cells and preview -----------------------------------------------------------------------------

    private void Select(int index)
    {
        if (_images.Count == 0) { UpdatePreview(); return; }
        SetFocused(_index, false);
        _index = Math.Clamp(index, 0, _images.Count - 1);
        if (_zone == Zone.Grid) SetFocused(_index, true);
        UpdatePreview();
        // The top row keeps the grid at the top, so the first row is never cut off under the style chips.
        if (_index < _cols) { Scroller.ChangeView(null, 0, null, disableAnimation: !Motion.Allowed); return; }
        var element = Repeater.GetOrCreateElement(_index);
        element.UpdateLayout();
        element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = Motion.Allowed });
    }

    private void SetFocused(int index, bool focused)
    {
        if (Repeater.TryGetElement(index) is not Grid cell || cell.Children.Count < 5) return;
        var glow = (Border)cell.Children[0];
        var ring = (Border)cell.Children[2];
        glow.Opacity = ring.Opacity = focused ? 1 : 0;
        cell.CenterPoint = new Vector3((float)cell.ActualWidth / 2, (float)cell.ActualHeight / 2, 0);
        cell.ScaleTransition ??= new Vector3Transition { Duration = Motion.Allowed ? TimeSpan.FromMilliseconds(150) : TimeSpan.FromMilliseconds(1) };
        cell.Scale = focused ? new Vector3(TileGrid.FocusScale, TileGrid.FocusScale, 1) : Vector3.One;
        Canvas.SetZIndex(cell, focused ? 1 : 0);
        if (!focused || _images.ElementAtOrDefault(index) is not { } image) return;
        _ = GlowAsync(glow, image);
    }

    /// <summary>The focus glow takes the image's colour, as on the Home tiles.</summary>
    private async Task GlowAsync(Border glow, SgdbImage image)
    {
        var source = string.IsNullOrEmpty(image.Thumb) ? image.Url : image.Thumb;
        if (!_glows.TryGetValue(source, out var color))
        {
            color = await ArtSampler.AccentAsync(source) ?? Color.FromArgb(255, 0xFF, 0x8A, 0x4C);
            _glows[source] = color;
        }
        glow.BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, color.R, color.G, color.B));
        if (_zone == Zone.Grid && ReferenceEquals(_images.ElementAtOrDefault(_index), image))
            SetTile(PreviewTiles.Children.FirstOrDefault() as Border, null, Color.FromArgb(0x99, color.R, color.G, color.B));
    }

    private async void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not Grid { Children.Count: 5 } cell) return;
        var index = args.Index;
        var item = _items.ElementAtOrDefault(index);
        var card = (Border)cell.Children[1];
        var images = (Grid)card.Child;
        var checker = (Image)images.Children[0];
        var picture = (Image)images.Children[1];
        var isLogo = Type.Category == SgdbCategory.Logo;

        if (_cell.Width > 0) { cell.Width = _cell.Width; cell.Height = _cell.Height; }
        cell.Tapped -= OnTapped;
        cell.Tapped += OnTapped;
        checker.Source = isLogo ? new BitmapImage(new Uri(CheckerAsset)) : null;
        picture.Stretch = isLogo ? Stretch.Uniform : Stretch.UniformToFill;
        picture.Margin = new Thickness(isLogo ? 16 : 0);
        picture.Source = null;
        ((Border)cell.Children[0]).Opacity = ((Border)cell.Children[2]).Opacity = 0;
        cell.Scale = Vector3.One;
        cell.Children[4].Visibility = item?.Animated == true ? Visibility.Visible : Visibility.Collapsed;
        cell.Children[3].Visibility = item is not null && InUse(item) ? Visibility.Visible : Visibility.Collapsed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(cell, item is null ? "Loading"
            : $"{Type.Label} {index + 1}, {StyleName(item)}{(InUse(item) ? ", in use" : "")}");
        if (item is null) return;
        if (index == _index && _zone == Zone.Grid) SetFocused(index, true);

        var source = await ImageLoader.LoadAsync(string.IsNullOrEmpty(item.Thumb) ? item.Url : item.Thumb, 480);
        if (sender.GetElementIndex(cell) == index && ReferenceEquals(_items.ElementAtOrDefault(index), item)) picture.Source = source;
    }

    private void OnTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0 || index >= _images.Count) return;
        _zone = Zone.Grid;
        BuildChips();
        if (index == _index) _ = ApplyAsync(_images[index]);
        else Select(index);
    }

    private void RefreshBadges()
    {
        for (var i = 0; i < _images.Count; i++)
            if (Repeater.TryGetElement(i) is Grid { Children.Count: 5 } cell)
                cell.Children[3].Visibility = InUse(_images[i]) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The slot this tab changes, as the app shows it: tiles show the square art, else the cover.</summary>
    private ArtKind SlotInUse(Game game) =>
        Type.Category is SgdbCategory.SquareGrid or SgdbCategory.PortraitGrid ? game.Art.Square is not null ? ArtKind.Square : ArtKind.Cover : Type.Slot;

    private bool InUse(SgdbImage image) =>
        _game is { } game && game.Art.Get(SlotInUse(game)) is { } path &&
        string.Equals(path, App.Services.Artwork.LocalPathFor(image.Url), StringComparison.OrdinalIgnoreCase);

    private static string StyleName(SgdbImage image) => image.Style switch
    {
        null or "" => "—",
        var s => char.ToUpperInvariant(s[0]) + s[1..].Replace('_', ' '),
    };

    private Windows.Foundation.Size _cell;
    /// <summary>Images per row: 5 covers, posters or icons, 2 backgrounds or logos at 1080p.</summary>
    private int _cols = 5;

    /// <summary>
    /// The shared tile grid (#61, #65): 224 px columns with 32 px gaps at 1080p, scaled with the window. Covers, posters
    /// and icons take one column (224 × 224, 224 × 336), backgrounds and logos span two (480 px wide). The grid gets as
    /// many columns as fit, so tiles never grow past the rule's size on a big screen.
    /// </summary>
    private void SizeCells()
    {
        var inner = Scroller.ActualWidth - Repeater.Margin.Left - Repeater.Margin.Right - 1;
        if (inner <= 0) return;
        var k = Math.Max(0.5, Root.ActualWidth / 1920);
        var column = Math.Round(TileGrid.Column * k);
        var gap = Math.Round(TileGrid.Gap * k);
        var columns = Math.Max(1, (int)Math.Floor((inner + gap) / (column + gap)));
        var span = Math.Min(Type.Span, columns);
        _cols = Math.Max(1, columns / span);
        var width = TileGrid.Span(span, column, gap);
        var height = Type.Ratio < 1 ? TileGrid.PosterHeight(column) : Math.Round(width / Type.Ratio);
        _cell = new Windows.Foundation.Size(width, height);
        GridLayout.MaximumRowsOrColumns = _cols;
        GridLayout.MinColumnSpacing = gap;
        GridLayout.MinRowSpacing = TileGrid.RowGapFor(gap); // 48 px rows, 40 px columns (#93)
        GridLayout.MinItemWidth = _cell.Width;
        GridLayout.MinItemHeight = _cell.Height;
        // Every cell gets the size outright: the layout otherwise measures the first cell, whose picture's own size
        // can win and leave the grid with too few columns and the wrong shape.
        for (var i = 0; i < _items.Count; i++)
            if (Repeater.TryGetElement(i) is FrameworkElement cell) { cell.Width = _cell.Width; cell.Height = _cell.Height; }
    }

    /// <summary>The preview column narrows on small screens so the grid keeps its columns.</summary>
    private void Fit(Windows.Foundation.Size size)
    {
        var preview = Math.Round(Math.Clamp(size.Width * 0.24, 320, 460));
        PreviewColumn.Width = new GridLength(preview);
        PreviewFrame.Height = Math.Round(preview * 259 / 460);
        // The logo scales with the frame so it stays clear of the tile row on small screens.
        var k = preview / 460;
        PreviewLogoBox.MaxWidth = Math.Round(300 * k);
        PreviewLogoBox.MaxHeight = Math.Round(96 * k);
        PreviewLogoBox.Margin = new Thickness(16, 0, 16, Math.Round(48 * k));
        var side = size.Width < 1500 ? 40 : 64;
        Header.Margin = new Thickness(side, Header.Margin.Top, side, 0);
        Body.Margin = new Thickness(side, size.Height < 900 ? 18 : 28, side - TileGrid.FocusPad, 0);
        ((FrameworkElement)Tabs.Parent).Margin = new Thickness(side, 16, side, 0);
    }

    private void UpdatePreviewFrame()
    {
        PreviewTitle.Text = $"PREVIEW: {Type.Where.ToUpperInvariant()}";
        PreviewNote.Text = Type.Note;
    }

    private async void UpdatePreview()
    {
        if (_game is not { } game) return;
        var image = _images.ElementAtOrDefault(_index);
        var focused = image is null ? null : string.IsNullOrEmpty(image.Thumb) ? image.Url : image.Thumb;
        var category = Type.Category;

        StyleValue.Text = image is null ? "—" : StyleName(image);
        SizeValue.Text = image is null ? "—" : $"{image.Width} × {image.Height}";
        KindValue.Text = image is null ? "—" : image.Animated ? "Animated" : "Static";
        ScoreValue.Text = image is null ? "—" : image.Score.ToString();
        SourceValue.Text = _source;

        // The tiles: the focused image on the selected tile for covers, posters and icons; the next games after it.
        var tileArt = category is SgdbCategory.SquareGrid or SgdbCategory.PortraitGrid or SgdbCategory.Icon && focused is not null ? focused : game.Art.Tile;
        var others = (Library?.Invoke() ?? []).Where(g => g.IsInstalled && g.Id != game.Id).OrderByDescending(g => g.LastPlayed).Take(3).ToList();
        PreviewTiles.Children.Clear();
        PreviewTiles.Children.Add(Tile(tileArt, selected: true));
        foreach (var other in others) PreviewTiles.Children.Add(Tile(other.Art.Tile, selected: false));

        var background = category == SgdbCategory.Hero && image is not null ? image.Url : game.Art.Hero ?? game.Art.Cover;
        var logo = category == SgdbCategory.Logo && focused is not null ? focused : game.Art.Logo;
        PreviewTitleText.Text = logo is null ? game.Title.ToUpperInvariant() : "";
        var bg = await ImageLoader.LoadAsync(background, 920);
        var lg = await ImageLoader.LoadAsync(logo, 600);
        if (!ReferenceEquals(image, _images.ElementAtOrDefault(_index)) || !ReferenceEquals(game, _game)) return;
        PreviewBackground.Source = bg;
        PreviewLogo.Source = lg;
        if (image is not null && _glows.TryGetValue(focused!, out var c))
            SetTile(PreviewTiles.Children.FirstOrDefault() as Border, null, Color.FromArgb(0x99, c.R, c.G, c.B));
    }

    private Border Tile(string? art, bool selected)
    {
        var tile = new Border
        {
            Width = 62,
            Height = 62,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x26, 0x31, 0x3E)),
        };
        var image = new Image { Stretch = Stretch.UniformToFill };
        tile.Child = image;
        _ = LoadInto(image, art);
        if (!selected) return tile;
        // White 2 px ring with a 3 px art-coloured glow outside it.
        var outer = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(3), Margin = new Thickness(-5),
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0x8A, 0x4C)) };
        var ring = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Background = new SolidColorBrush(Ink), Child = tile };
        outer.Child = ring;
        return outer;
    }

    private static void SetTile(Border? outer, string? _, Color glow)
    {
        if (outer is not null) outer.Background = new SolidColorBrush(glow);
    }

    private static async Task LoadInto(Image image, string? source)
    {
        if (source is null) return;
        image.Source = await ImageLoader.LoadAsync(source, 124);
    }

    // ---- tabs, chips, status, hints ---------------------------------------------------------------------------

    private void BuildTabs()
    {
        Tabs.Children.Clear();
        for (var i = 0; i < Types.Length; i++)
        {
            var t = Types[i];
            var active = i == _type;
            var fg = new SolidColorBrush(active ? Dark : Color.FromArgb(255, 0xE3, 0xE8, 0xEE));
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new Border
            {
                Width = t.IconWidth, Height = t.IconHeight, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4),
                BorderBrush = fg, VerticalAlignment = VerticalAlignment.Center,
            });
            content.Children.Add(new TextBlock { Text = t.Label, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });
            if (_cache.TryGetValue((i, 0), out var all))
                content.Children.Add(new TextBlock { Text = all.Count.ToString(), FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.Medium, Foreground = fg, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
            var tab = new Border
            {
                Height = 48,
                Padding = new Thickness(18, 0, 18, 0),
                CornerRadius = new CornerRadius(24),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(active ? Ink : Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Background = new SolidColorBrush(active ? Ink : Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)),
                Child = content,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tab, t.Label);
            var index = i;
            tab.Tapped += (_, _) => { if (index != _type) { _type = index; _chip = 0; _zone = Zone.Grid; App.Services.Sounds.Play(UiSound.Page); _ = LoadAsync(); } };
            Tabs.Children.Add(tab);
        }
    }

    private void BuildChips()
    {
        Chips.Children.Clear();
        var labels = new List<string> { "All styles" };
        labels.AddRange(Type.Styles.Select(s => s.Label));
        labels.Add("Animated");
        for (var i = 0; i < labels.Count; i++)
        {
            var selected = i == _chip;
            var focused = _zone == Zone.Chips && i == _chipFocus;
            var chip = new Border
            {
                Height = 38,
                Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(19),
                Background = new SolidColorBrush(selected ? Ink : Color.FromArgb(255, 0x1C, 0x1F, 0x23)),
                BorderBrush = new SolidColorBrush(focused ? Violet : selected ? Ink : Color.FromArgb(255, 0x3C, 0x3F, 0x41)),
                BorderThickness = new Thickness(focused ? 3 : 1),
                Child = new TextBlock
                {
                    Text = labels[i], FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(selected ? Dark : Ink), VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var index = i;
            chip.Tapped += (_, _) => { if (index != _chip) { _chip = _chipFocus = index; _zone = Zone.Grid; App.Services.Sounds.Play(UiSound.Confirm); _ = LoadAsync(); } };
            Chips.Children.Add(chip);
        }
        if (_changed) Chips.Children.Add(ResetChip());
    }

    /// <summary>#294: "↺ Reset to store art", after the style chips; shown only when this art was changed. A resets it.</summary>
    private Border ResetChip()
    {
        var focused = ResetFocused;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(new FontIcon { Glyph = "\uE7A7", FontSize = 16, Foreground = new SolidColorBrush(Ink), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = "Reset to store art", FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Ink), VerticalAlignment = VerticalAlignment.Center,
        });
        var chip = new Border
        {
            Height = 38, Padding = new Thickness(14, 0, 16, 0), Margin = new Thickness(12, 0, 0, 0), CornerRadius = new CornerRadius(19),
            Background = new SolidColorBrush(Color.FromArgb(255, 0x1C, 0x1F, 0x23)),
            BorderBrush = new SolidColorBrush(focused ? Violet : Color.FromArgb(255, 0x3C, 0x3F, 0x41)),
            BorderThickness = new Thickness(focused ? 3 : 1), Child = row,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, "Reset to store art");
        chip.Tapped += (_, _) => { App.Services.Sounds.Play(UiSound.Confirm); _ = ResetAsync(); };
        return chip;
    }

    private void ShowStatus(string? text, string? detail = null)
    {
        StatusPanel.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Text = text ?? "";
        StatusDetail.Text = detail ?? "";
        StatusDetail.Visibility = detail is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateHints()
    {
        if (ResetFocused) Hints.SetHints(("Y", "Wrong game?"), ("B", "Back"), ("A", "Reset to store art"));
        else if (_retry) Hints.SetHints(("Y", "Wrong game?"), ("B", "Back"), ("A", "Retry"));
        else if (_images.Count == 0) Hints.SetHints(("Y", "Wrong game?"), ("B", "Back"));
        else Hints.SetHints(("Y", "Wrong game?"), ("X", "Full screen"), ("B", "Back"), ("A", "Use this"));
    }
}
