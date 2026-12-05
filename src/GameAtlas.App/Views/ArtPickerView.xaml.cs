using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Art;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// Controller-navigable SteamGridDB picker. LB/RB switch between grid, hero, logo and icon,
/// X filters by style, A applies the highlighted image, Y resets that slot to the default.
/// </summary>
public sealed partial class ArtPickerView : UserControl, IInputView
{
    private static readonly SgdbCategory[] Categories =
        [SgdbCategory.SquareGrid, SgdbCategory.PortraitGrid, SgdbCategory.Hero, SgdbCategory.Logo, SgdbCategory.Icon];

    private Game? _game;
    private int _category;
    private int _style; // 0 = all styles
    private IReadOnlyList<SgdbImage> _images = [];
    private int _index;
    private int _request;
    private bool _applying;
    private CancellationTokenSource? _cts;

    public event Action? BackRequested;
    /// <summary>The game with its new artwork.</summary>
    public event Action<Game>? GameUpdated;
    public event Action<string>? Toast;

    public ArtPickerView()
    {
        InitializeComponent();
        Scroller.SizeChanged += (_, e) => SizeTiles(e.NewSize.Width);
    }

    private SgdbCategory Category => Categories[_category];

    private int Columns => Category switch
    {
        SgdbCategory.Hero => 3,
        SgdbCategory.Logo => 4,
        SgdbCategory.Icon => 7,
        _ => 5,
    };

    private string? StyleFilter => _style == 0 ? null : Category.Styles()[_style - 1];

    public void SetGame(Game game)
    {
        _game = game;
        _category = 0;
        _style = 0;
        GameText.Text = game.Title;
        _ = LoadAsync();
    }

    public void OnShown()
    {
        UpdateHints();
        Select(_index);
    }

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var last = _images.Count - 1;
        switch (action)
        {
            case GameAction.Left: Move(_index - 1); break;
            case GameAction.Right: Move(_index + 1); break;
            case GameAction.Up: if (_index - Columns >= 0) Move(_index - Columns); else sounds.Play(UiSound.Bump); break;
            case GameAction.Down: if (_index + Columns <= last) Move(_index + Columns); else if (_index < last) Move(last); else sounds.Play(UiSound.Bump); break;
            case GameAction.LB: _category = (_category - 1 + Categories.Length) % Categories.Length; _style = 0; sounds.Play(UiSound.Page); _ = LoadAsync(); break;
            case GameAction.RB: _category = (_category + 1) % Categories.Length; _style = 0; sounds.Play(UiSound.Page); _ = LoadAsync(); break;
            case GameAction.X: _style = (_style + 1) % (Category.Styles().Count + 1); sounds.Play(UiSound.Page); _ = LoadAsync(); break;
            case GameAction.A when _index <= last && last >= 0: sounds.Play(UiSound.Confirm); _ = ApplyAsync(_images[_index]); break;
            case GameAction.Y: sounds.Play(UiSound.Confirm); _ = ResetAsync(); break;
            case GameAction.B:
                sounds.Play(UiSound.Back);
                _cts?.Cancel();
                BackRequested?.Invoke();
                break;
        }
    }

    private void Move(int index)
    {
        if (_images.Count == 0) return;
        var next = Math.Clamp(index, 0, _images.Count - 1);
        App.Services.Sounds.Play(next == _index ? UiSound.Bump : UiSound.Move);
        Select(next);
    }

    private async Task LoadAsync()
    {
        if (_game is not { } game) return;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var request = ++_request;

        BuildTabs();
        UpdateHints();
        _images = [];
        _index = 0;
        Repeater.ItemsSource = null;
        GridLayout.MaximumRowsOrColumns = Columns;
        SizeTiles(Scroller.ActualWidth);
        MetaText.Text = StyleFilter is null ? "All styles" : $"Style: {StyleFilter.Replace('_', ' ')}";

        var client = App.Services.Artwork.Client;
        if (!client.IsAvailable)
        {
            ShowStatus(ServiceMessages.Title(SgdbStatus.NoKey, "SteamGridDB"), busy: false, detail: ServiceMessages.Fix(SgdbStatus.NoKey, "SteamGridDB"));
            return;
        }
        ShowStatus("Looking on SteamGridDB…", busy: true);
        IReadOnlyList<SgdbImage> images;
        try { images = await App.Services.Artwork.ChoicesAsync(game, Category, StyleFilter, ct); }
        catch (OperationCanceledException) { return; }
        if (request != _request) return;

        _images = images;
        if (images.Count == 0)
        {
            if (client.LastStatus != SgdbStatus.Ok)
                ShowStatus(ServiceMessages.Title(client.LastStatus, "SteamGridDB"), busy: false, detail: ServiceMessages.Fix(client.LastStatus, "SteamGridDB"));
            else
                ShowStatus(StyleFilter is null
                    ? $"SteamGridDB has no {Category.Label().ToLowerInvariant()} images for this game yet."
                    : "Nothing in this style.", busy: false,
                    detail: StyleFilter is null ? "Press LB/RB for another kind of image." : "Press X for another style.");
            return;
        }
        ShowStatus(null, busy: false);
        Repeater.ItemsSource = images;
        MetaText.Text = $"{images.Count} images · " + (StyleFilter is null ? "all styles" : StyleFilter.Replace('_', ' '));
        Select(0);
    }

    private async Task ApplyAsync(SgdbImage image)
    {
        if (_game is not { } game || _applying) return;
        _applying = true;
        ShowStatus("Downloading…", busy: true, overlay: true);
        var updated = await App.Services.Artwork.ApplyAsync(game, Category, image);
        _applying = false;
        ShowStatus(null, busy: false);
        if (updated is null)
        {
            Toast?.Invoke("Couldn't download that image. Check your connection and try again.");
            return;
        }
        _game = updated;
        GameUpdated?.Invoke(updated);
        Toast?.Invoke($"{Category.Kind()} updated for {game.Title}");
    }

    private async Task ResetAsync()
    {
        if (_game is not { } game) return;
        var updated = await App.Services.Artwork.ResetAsync(game, Category.Kind());
        _game = updated;
        GameUpdated?.Invoke(updated);
        Toast?.Invoke($"{Category.Kind()} reset to the default for {game.Title}");
    }

    private void ShowStatus(string? text, bool busy, bool overlay = false, string? detail = null)
    {
        StatusPanel.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Text = text ?? "";
        StatusDetail.Text = detail ?? "";
        StatusDetail.Visibility = detail is null ? Visibility.Collapsed : Visibility.Visible;
        Ring.IsActive = busy;
        Ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Opacity = overlay ? 0.3 : 1;
    }

    private void Select(int index)
    {
        if (_images.Count == 0) return;
        SetSelected(_index, false);
        _index = Math.Clamp(index, 0, _images.Count - 1);
        SetSelected(_index, true);
        var image = _images[_index];
        GameText.Text = $"{_game?.Title} · {image.Width}×{image.Height}" + (image.Style is { } s ? $" · {s.Replace('_', ' ')}" : "");
        var element = Repeater.GetOrCreateElement(_index);
        element.UpdateLayout();
        element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.4, AnimationDesired = true });
    }

    private void SetSelected(int index, bool selected)
    {
        if (Repeater.TryGetElement(index) is Border b) b.BorderThickness = new Thickness(selected ? 4 : 0);
    }

    private async void Repeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not Border { Child: Image image } border) return;
        var index = args.Index;
        border.BorderThickness = new Thickness(index == _index ? 4 : 0);
        border.Tapped -= OnTapped;
        border.Tapped += OnTapped;
        image.Source = null;
        var item = _images.ElementAtOrDefault(index);
        if (item is null) return;
        var source = await ImageLoader.LoadAsync(string.IsNullOrEmpty(item.Thumb) ? item.Url : item.Thumb, 320);
        if (sender.GetElementIndex(border) == index && ReferenceEquals(_images.ElementAtOrDefault(index), item)) image.Source = source;
    }

    private void OnTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var index = Repeater.GetElementIndex((UIElement)sender);
        if (index < 0) return;
        if (index == _index) _ = ApplyAsync(_images[index]);
        else Select(index);
    }

    private void SizeTiles(double width)
    {
        var inner = width - Scroller.Padding.Left - Scroller.Padding.Right;
        var size = Math.Floor((inner - (Columns - 1) * GridLayout.MinColumnSpacing) / Columns);
        if (size <= 0) return;
        GridLayout.MinItemWidth = size;
        GridLayout.MinItemHeight = Category switch
        {
            SgdbCategory.PortraitGrid => Math.Round(size * 1.5),
            SgdbCategory.Hero => Math.Round(size * 0.32),
            SgdbCategory.Logo => Math.Round(size * 0.5),
            _ => size,
        };
    }

    private void UpdateHints() =>
        Hints.SetHints(("X", "Style"), ("Y", "Reset to default"), ("B", "Back"), ("A", "Use this"));

    private static string Glyph(SgdbCategory c) => c switch
    {
        SgdbCategory.SquareGrid => "\uF0E2",   // GridView
        SgdbCategory.PortraitGrid => "\uE7C3", // Page (a tall cover)
        SgdbCategory.Hero => "\uEB9F",         // Photo2 (a wide background)
        SgdbCategory.Logo => "\uE8D2",         // Font
        _ => "\uECAA",                         // AppIconDefault
    };

    /// <summary>Icons only, no pill behind them: the active tab is accent-coloured, larger, and named.</summary>
    private void BuildTabs()
    {
        Tabs.Children.Clear();
        var accent = (Brush)Application.Current.Resources["AccentBrush"];
        var muted = (Brush)Application.Current.Resources["MutedBrush"];
        for (var i = 0; i < Categories.Length; i++)
        {
            var active = i == _category;
            var index = i;
            var tab = new StackPanel { Spacing = 4, MinWidth = 96, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            tab.Children.Add(new FontIcon
            {
                Glyph = Glyph(Categories[i]),
                FontSize = active ? 30 : 24,
                Foreground = active ? accent : muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                Height = 34,
            });
            tab.Children.Add(new TextBlock
            {
                Text = Categories[i].Label(),
                FontSize = 15,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = active ? 1 : 0,
            });
            tab.Children.Add(new Border
            {
                Height = 3,
                Width = 28,
                CornerRadius = new CornerRadius(2),
                Background = accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = active ? 1 : 0,
            });
            ToolTipService.SetToolTip(tab, Categories[i].Label());
            tab.Tapped += (_, _) => { _category = index; _style = 0; _ = LoadAsync(); };
            Tabs.Children.Add(tab);
        }
    }
}
