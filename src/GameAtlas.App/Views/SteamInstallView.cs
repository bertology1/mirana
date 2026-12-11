using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Stores;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #281: Game Atlas's own install screen for a Steam game, over a dimmed screen: the game's art, "INSTALL", its name,
/// the download size and the store's logo; then "Install to", one row per Steam library with a usage bar (used, plus
/// this game in the accent) and the space left after. A drive without room is greyed with the reason in amber. A
/// installs, B cancels; focus never leaves the screen. After A it shows "Starting the download…" until the window
/// closes it (B hides it and the install carries on). Built in code.
/// </summary>
public sealed partial class SteamInstallView : UserControl
{
    private static readonly Color Card = C(0x161A25), Text = C(0xF2F4F7), Text2 = C(0xC4CAD6), Text3 = C(0x8C94A6), RowFill = C(0x1F2432),
        Dark = C(0x10131C), GreenA = C(0x5DC21E), RedB = C(0xE5534B), Amber = C(0xE8B931), BlueX = C(0x3D8BFF), Track = C(0x323849), Used = C(0x6B7387);

    private readonly DialogChrome _chrome; // #290: dim layer and shadow, shared with every dialog over a page
    private SteamInstallModel? _model;
    private Game? _game;
    private ImageSource? _art;
    private TaskCompletionSource<SteamLibrary?>? _answer;

    /// <summary>A sound for a move or an answer (the window plays it).</summary>
    public event Action<UiSound>? Sound;

    /// <summary>B while starting: the screen hides, the install carries on.</summary>
    public event Action? Hidden;

    /// <summary>#291: A on "Steam didn't start the download": write the manifest again.</summary>
    public event Action<Game, SteamInstallModel>? RetryRequested;

    /// <summary>#291: X on that message: the player chose Steam's own install window.</summary>
    public event Action<Game>? OpenInSteamRequested;

    public SteamInstallView()
    {
        _chrome = new DialogChrome(this, 16, () => OnAction(GameAction.B));
        ControllerGlyphs.Changed += () => { if (IsOpen) Render(); }; // #293: keycaps with keyboard and mouse
    }

    public bool IsOpen => _chrome.IsOpen;

    /// <summary>Shows the screen; the task ends with the chosen library, or null when cancelled.</summary>
    public Task<SteamLibrary?> AskAsync(Game game, SteamInstallModel model)
    {
        _answer?.TrySetResult(null);
        _game = game;
        _model = model;
        _art = null;
        _answer = new TaskCompletionSource<SteamLibrary?>();
        _chrome.Show();
        Render();
        TypeScale.Sync(this, force: true);
        _ = LoadArtAsync(game);
        return _answer.Task;
    }

    /// <summary>
    /// #291: Steam didn't start the download. The screen shows the message (opening again if it was hidden), with
    /// A Try again, X Open in Steam and B Close. Steam's window never opens unless the player presses X.
    /// </summary>
    public void ShowFailed(Game game, SteamInstallModel model)
    {
        _answer?.TrySetResult(null);
        _answer = null;
        if (_game != game) { _art = null; _ = LoadArtAsync(game); }
        _game = game;
        _model = model;
        model.Fail();
        _chrome.Show();
        Render();
        TypeScale.Sync(this, force: true);
    }

    /// <summary>Closes it (the download started, or the player closed it).</summary>
    public void Close()
    {
        _answer?.TrySetResult(null);
        _answer = null;
        _model = null;
        _chrome.Hide();
    }

    public void OnAction(GameAction action)
    {
        if (_model is not { } m) return;
        if (m.Failed)
        {
            switch (action)
            {
                case GameAction.A when _game is { } g:
                    Sound?.Invoke(UiSound.Confirm);
                    m.Retry();
                    Render();
                    RetryRequested?.Invoke(g, m);
                    break;
                case GameAction.X when _game is { } g:
                    Sound?.Invoke(UiSound.Confirm);
                    Close();
                    Hidden?.Invoke();
                    OpenInSteamRequested?.Invoke(g);
                    break;
                case GameAction.B:
                    Sound?.Invoke(UiSound.Back);
                    Close();
                    Hidden?.Invoke();
                    break;
                default:
                    Sound?.Invoke(UiSound.Bump); // focus stays on the screen
                    break;
            }
            return;
        }
        if (m.Starting)
        {
            if (action == GameAction.B) { Sound?.Invoke(UiSound.Back); Close(); Hidden?.Invoke(); }
            return;
        }
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                if (m.Move(action == GameAction.Up ? -1 : 1)) { Sound?.Invoke(UiSound.Move); Render(); }
                else Sound?.Invoke(UiSound.Bump); // focus stays on the screen
                break;
            case GameAction.A:
                if (m.PressA() is { } library)
                {
                    Sound?.Invoke(UiSound.Confirm);
                    Render();
                    _answer?.TrySetResult(library);
                    _answer = null;
                }
                else Sound?.Invoke(UiSound.Bump);
                break;
            case GameAction.B:
                Sound?.Invoke(UiSound.Back);
                Close();
                break;
        }
    }

    private async Task LoadArtAsync(Game game)
    {
        var source = game.Art.Hero ?? game.Art.Cover ?? game.Art.Tile;
        if (source is null) return;
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var image = await ImageLoader.LoadAsync(source, (int)Math.Ceiling(860 * scale));
        if (_game != game || image is null) return;
        _art = image;
        Render();
    }

    private void Render()
    {
        _chrome.SetCard(null);
        if (_model is not { } m || _game is not { } game) return;

        var card = new StackPanel();
        // The art header: the game's wide art, fading into the card.
        var header = new Grid { Height = 200 };
        if (_art is not null) header.Children.Add(new Image { Source = _art, Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center });
        var fade = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0, 1) };
        fade.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x20, Card.R, Card.G, Card.B), Offset = 0 });
        fade.GradientStops.Add(new GradientStop { Color = Card, Offset = 1 });
        header.Children.Add(new Border { Background = fade });
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 4), Spacing = 6 };
        var label = Words("INSTALL", 14, Accent.Line, FontWeights.Bold);
        label.CharacterSpacing = 120;
        heading.Children.Add(label);
        var title = Words(game.Title, 32, Text, FontWeights.SemiBold);
        title.FontFamily = TypeScale.TitleFont;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.Children.Add(title);
        header.Children.Add(heading);
        card.Children.Add(header);

        var body = new StackPanel { Spacing = 16, Padding = new Thickness(40, 12, 40, 32) };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (m.SizeChip is { } size) chips.Children.Add(Chip(Words(size, 16, Text2, FontWeights.Medium)));
        chips.Children.Add(Chip(StoreIcons.Logo(game.Store, 20)));
        body.Children.Add(chips);

        if (m.Failed)
        {
            var failed = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Margin = new Thickness(0, 12, 0, 8) };
            failed.Children.Add(new FontIcon { Glyph = "\uE7BA", FontSize = 32, Foreground = new SolidColorBrush(Amber), VerticalAlignment = VerticalAlignment.Center });
            var lines = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(Words("Steam didn’t start the download", 22, Text, FontWeights.SemiBold));
            lines.Children.Add(Words("Nothing was installed. Try again, or open the game in Steam.", 18, Text2, FontWeights.Normal));
            failed.Children.Add(lines);
            AutomationProperties.SetName(failed, "Steam didn't start the download. Nothing was installed. Try again, or open the game in Steam.");
            AutomationProperties.SetLiveSetting(failed, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
            body.Children.Add(failed);
            body.Children.Add(Hints(("A", GreenA, "Try again"), ("X", BlueX, "Open in Steam"), ("B", RedB, "Close")));
        }
        else if (m.Starting)
        {
            var starting = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Margin = new Thickness(0, 12, 0, 8) };
            starting.Children.Add(new ProgressRing { IsActive = true, Width = 36, Height = 36, Foreground = new SolidColorBrush(Accent.Line) });
            var lines = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(Words("Starting the download…", 22, Text, FontWeights.SemiBold));
            lines.Children.Add(Words("Steam is running in the background.", 18, Text2, FontWeights.Normal));
            starting.Children.Add(lines);
            AutomationProperties.SetName(starting, "Starting the download. Steam is running in the background.");
            AutomationProperties.SetLiveSetting(starting, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            body.Children.Add(starting);
            body.Children.Add(Hints(("B", RedB, "Hide"))); // the install carries on
        }
        else
        {
            body.Children.Add(Words("Install to", 18, Text3, FontWeights.SemiBold));
            var rows = new StackPanel { Spacing = 10 };
            for (var i = 0; i < m.Libraries.Count; i++) rows.Children.Add(Row(m, i));
            body.Children.Add(rows);
            body.Children.Add(Hints(("A", GreenA, "Install"), ("B", RedB, "Cancel")));
        }
        card.Children.Add(body);

        _chrome.SetCard(new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(16), Width = 860, MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = card,
        });
    }

    /// <summary>A library: drive and letter, "Steam library · default", the usage bar and the space after.</summary>
    private FrameworkElement Row(SteamInstallModel m, int index)
    {
        var library = m.Libraries[index];
        var fit = m.FitOf(library);
        var focused = index == m.Focus;
        var grid = new Grid { ColumnSpacing = 20, Padding = new Thickness(20, 14, 20, 14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new FontIcon { Glyph = "", FontSize = 26, Foreground = new SolidColorBrush(fit.Fits ? Text2 : Text3), VerticalAlignment = VerticalAlignment.Center });

        var lines = new StackPanel { Spacing = 6 };
        Grid.SetColumn(lines, 1);
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(Words(library.Drive, 20, fit.Fits ? Text : Text3, FontWeights.SemiBold));
        var free = Words(fit.Line, 16, fit.Fits ? Text2 : Text3, FontWeights.Medium);
        Grid.SetColumn(free, 1);
        top.Children.Add(free);
        lines.Children.Add(top);
        lines.Children.Add(Words(library.IsDefault ? "Steam library · default" : "Steam library", 15, Text3, FontWeights.Normal));
        lines.Children.Add(Usage(library, fit.Fits ? m.NeedBytes : null));
        if (fit.Problem is { } problem) lines.Children.Add(Words(problem, 16, Amber, FontWeights.SemiBold));
        grid.Children.Add(lines);

        var frame = new Border
        {
            Child = new Border { Background = new SolidColorBrush(RowFill), CornerRadius = new CornerRadius(10), Child = grid, Opacity = fit.Fits ? 1 : 0.6 },
            CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(3),
            BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent),
        };
        AutomationProperties.SetName(frame, $"{library.Drive}. {(library.IsDefault ? "Default Steam library. " : "")}{fit.Line}{(fit.Problem is { } p ? ". " + p : "")}");
        frame.Tapped += (_, _) =>
        {
            if (_model != m || m.Starting) return;
            if (index != m.Focus) { m.Move(index - m.Focus); Sound?.Invoke(UiSound.Move); Render(); return; }
            OnAction(GameAction.A);
        };
        return frame;
    }

    /// <summary>The drive's bar: what's used, then this game in the accent, then the free space.</summary>
    private static FrameworkElement Usage(SteamLibrary library, long? need)
    {
        var total = Math.Max(1, library.TotalBytes);
        var used = Math.Clamp((total - library.FreeBytes) / (double)total, 0, 1);
        var game = need is { } n && n > 0 ? Math.Clamp(n / (double)total, 0, 1 - used) : 0;
        var bar = new Grid { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Track) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(used, 0.0001), GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(game, 0.0001), GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - used - game, 0.0001), GridUnitType.Star) });
        bar.Children.Add(new Border { Background = new SolidColorBrush(Used) });
        var mine = new Border { Background = new SolidColorBrush(Accent.Fill) };
        Grid.SetColumn(mine, 1);
        bar.Children.Add(mine);
        return bar;
    }

    private static Border Chip(UIElement content) => new()
    {
        Height = 34, Padding = new Thickness(14, 0, 14, 0), CornerRadius = new CornerRadius(17),
        Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), Child = content,
    };

    private static FrameworkElement Hints(params (string Glyph, Color Colour, string Label)[] hints)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (glyph, colour, label) in hints)
        {
            var hint = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            if (ControllerGlyphs.Keyboard) hint.Children.Add(HintsBar.ButtonGlyph(glyph)); // #293
            else hint.Children.Add(new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(colour),
                Child = Words(ControllerGlyphs.Label(glyph), 15, Dark, FontWeights.Bold, center: true),
            });
            hint.Children.Add(Words(label, 18, Text2, FontWeights.Medium));
            row.Children.Add(hint);
        }
        return row;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight, bool center = false) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont,
        Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
