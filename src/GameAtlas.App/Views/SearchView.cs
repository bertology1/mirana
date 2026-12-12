using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using Windows.UI;
using VirtualKey = Windows.System.VirtualKey;

namespace GameAtlas.App.Views;

/// <summary>A view that takes typed text from a physical keyboard before keys become controller actions.</summary>
public interface ITextInputView
{
    /// <summary>True when the key was used as text (letters, digits, space, backspace).</summary>
    bool OnKey(VirtualKey key);
}

/// <summary>
/// Library search (Y on Home). An on-screen keyboard on the left for controllers (A types, X deletes, Y adds a space)
/// and the results on the right, best match first, updated as you type. A physical keyboard types directly.
/// Right from the keyboard's last column moves to the results; A plays, X opens the game's options, B goes back.
/// </summary>
public sealed partial class SearchView : UserControl, IInputView, ITextInputView
{
    private const int KeyColumns = 7;
    private static readonly string[] Keys =
    [
        "a", "b", "c", "d", "e", "f", "g",
        "h", "i", "j", "k", "l", "m", "n",
        "o", "p", "q", "r", "s", "t", "u",
        "v", "w", "x", "y", "z", "1", "2",
        "3", "4", "5", "6", "7", "8", "9",
        "0", "space", "space", "delete", "delete", "clear", "clear",
    ];

    private readonly TextBlock _overline = TypeScale.Text("Search", TypeScale.OverlineToken);
    private readonly TextBlock _query = TypeScale.Text("", TypeScale.TitleToken);
    private readonly TextBlock _count = TypeScale.Text("", TypeScale.SecondaryToken);
    private readonly Grid _keyGrid = new() { RowSpacing = 8, ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel _results = new() { Spacing = 8 };
    private readonly ScrollViewer _scroller;
    private readonly HintsBar _hints = new();
    private readonly List<Border> _keyElements = [];
    private readonly List<Border> _resultElements = [];
    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _found = [];
    private string _text = "";
    private int _key;
    private int _result;
    private bool _inResults;

    public event Action<Game>? LaunchRequested;
    public event Action<Game>? OptionsRequested;
    public event Action? BackRequested;

    public SearchView()
    {
        _query.TextTrimming = TextTrimming.CharacterEllipsis;
        _count.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        TypeScale.Tabular(_count);
        BuildKeys();

        _scroller = new ScrollViewer
        {
            Content = _results,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Disabled,
            Padding = new Thickness(8),
        };
        EdgeFade.Attach(_scroller); // soft edges instead of hard cuts (#108)

        var header = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 24) };
        header.Children.Add(_overline);
        header.Children.Add(_query);
        header.Children.Add(_count);

        var body = new Grid { ColumnSpacing = 48 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(_keyGrid);
        Grid.SetColumn(_scroller, 1);
        body.Children.Add(_scroller);

        var page = new Grid { Padding = new Thickness(80, 16, 80, 16) };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(header);
        Grid.SetRow(body, 1);
        page.Children.Add(body);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(page);
        Grid.SetRow(_hints, 1);
        root.Children.Add(_hints);
        Content = root;

        TypeScale.Changed += () =>
        {
            TypeScale.Style(_overline, TypeScale.OverlineToken);
            TypeScale.Style(_query, TypeScale.TitleToken);
            TypeScale.Style(_count, TypeScale.SecondaryToken);
            BuildKeys();
            Render();
        };
        Render();
    }

    public void SetGames(IReadOnlyList<Game> games)
    {
        _games = games;
        Search();
    }

    /// <summary>Opens with an empty query and focus on the keyboard.</summary>
    public void Start()
    {
        _text = "";
        _key = 0;
        _result = 0;
        _inResults = false;
        Search();
    }

    public void OnShown() => Render();

    public bool OnKey(VirtualKey key)
    {
        if (key is >= VirtualKey.A and <= VirtualKey.Z) { Type(((char)('a' + (key - VirtualKey.A))).ToString()); return true; }
        if (key is >= VirtualKey.Number0 and <= VirtualKey.Number9) { Type(((char)('0' + (key - VirtualKey.Number0))).ToString()); return true; }
        if (key is >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9) { Type(((char)('0' + (key - VirtualKey.NumberPad0))).ToString()); return true; }
        if (key == VirtualKey.Space && !_inResults) { Type(" "); return true; }
        if (key == VirtualKey.Back) { Delete(); return true; }
        if (key == VirtualKey.Enter && !_inResults && _found.Count > 0) { LaunchRequested?.Invoke(_found[0]); return true; }
        return false;
    }

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (action == GameAction.B) { sounds.Play(UiSound.Back); BackRequested?.Invoke(); return; }
        if (action == GameAction.X && !_inResults) { Delete(); return; }
        if (action == GameAction.Y) { Type(" "); return; }

        if (_inResults)
        {
            switch (action)
            {
                case GameAction.Up: MoveResult(-1); break;
                case GameAction.Down: MoveResult(1); break;
                case GameAction.Left: sounds.Play(UiSound.Move); _inResults = false; Render(); break;
                case GameAction.A: LaunchRequested?.Invoke(_found[_result]); break;
                case GameAction.X: sounds.Play(UiSound.Open); OptionsRequested?.Invoke(_found[_result]); break;
                default: sounds.Play(UiSound.Bump); break;
            }
            return;
        }

        switch (action)
        {
            case GameAction.Left: MoveKey(-1, 0); break;
            case GameAction.Right when LastColumnOfKey(_key) && _found.Count > 0:
                sounds.Play(UiSound.Move);
                _inResults = true;
                _result = Math.Clamp(_result, 0, _found.Count - 1);
                Render();
                break;
            case GameAction.Right: MoveKey(1, 0); break;
            case GameAction.Up: MoveKey(0, -1); break;
            case GameAction.Down: MoveKey(0, 1); break;
            case GameAction.A: Press(Keys[_key]); break;
            default: sounds.Play(UiSound.Bump); break;
        }
    }

    /// <summary>The key reaches the grid's right edge (wide keys span two cells).</summary>
    private static bool LastColumnOfKey(int index)
    {
        var end = index;
        while (end + 1 < Keys.Length && (end + 1) % KeyColumns != 0 && Keys[end + 1] == Keys[index]) end++;
        return end % KeyColumns == KeyColumns - 1;
    }

    /// <summary>Moves on the key grid; wide keys (space, delete, clear) span two cells and count as one stop.</summary>
    private void MoveKey(int dx, int dy)
    {
        var next = _key;
        if (dx != 0)
        {
            do { next += dx; }
            while (next >= 0 && next < Keys.Length && next / KeyColumns == _key / KeyColumns && Keys[next] == Keys[_key]);
            if (next < 0 || next >= Keys.Length || next / KeyColumns != _key / KeyColumns) next = _key;
        }
        else
        {
            next = _key + dy * KeyColumns;
            if (next < 0 || next >= Keys.Length) next = _key;
        }
        // Land on the first cell of a wide key.
        while (next > 0 && next % KeyColumns != 0 && Keys[next - 1] == Keys[next]) next--;
        App.Services.Sounds.Play(next == _key ? UiSound.Bump : UiSound.Move);
        _key = next;
        Render();
    }

    private void MoveResult(int delta)
    {
        var next = Math.Clamp(_result + delta, 0, _found.Count - 1);
        App.Services.Sounds.Play(next == _result ? UiSound.Bump : UiSound.Move);
        _result = next;
        Render();
    }

    private void Press(string key)
    {
        switch (key)
        {
            case "space": Type(" "); break;
            case "delete": Delete(); break;
            case "clear":
                App.Services.Sounds.Play(UiSound.Back);
                _text = "";
                Search();
                break;
            default: Type(key); break;
        }
    }

    private void Type(string s)
    {
        if (s == " " && (_text.Length == 0 || _text.EndsWith(' '))) { App.Services.Sounds.Play(UiSound.Bump); return; }
        if (_text.Length >= 40) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Move);
        _text += s;
        Search();
    }

    private void Delete()
    {
        if (_text.Length == 0) { App.Services.Sounds.Play(UiSound.Bump); return; }
        App.Services.Sounds.Play(UiSound.Back);
        _text = _text[..^1];
        Search();
    }

    private void Search()
    {
        _found = LibrarySearch.Find(_games, _text);
        _result = 0;
        if (_found.Count == 0) _inResults = false;
        BuildResults();
        Render();
    }

    private void BuildKeys()
    {
        _keyGrid.Children.Clear();
        _keyGrid.ColumnDefinitions.Clear();
        _keyGrid.RowDefinitions.Clear();
        _keyElements.Clear();
        var size = Math.Round(64 * Math.Max(1, TypeScale.Factor * 0.85));
        for (var c = 0; c < KeyColumns; c++) _keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(size) });
        for (var r = 0; r < Keys.Length / KeyColumns; r++) _keyGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(size) });
        for (var i = 0; i < Keys.Length; i++)
        {
            if (i % KeyColumns != 0 && Keys[i - 1] == Keys[i]) { _keyElements.Add(_keyElements[^1]); continue; }
            var span = 1;
            while (i + span < Keys.Length && (i + span) % KeyColumns != 0 && Keys[i + span] == Keys[i]) span++;
            var key = Keys[i];
            UIElement label = key switch
            {
                "space" => Label("Space"),
                "delete" => new FontIcon { Glyph = "", FontSize = TypeScale.Scaled(22) },
                "clear" => Label("Clear"),
                _ => Label(key.ToUpperInvariant(), big: true),
            };
            var border = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1A, 0x1E, 0x27)),
                BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
                Child = label,
                ScaleTransition = new Vector3Transition { Duration = Motion.Focus },
            };
            AutomationProperties.SetName(border, key);
            var index = i;
            border.Tapped += (_, _) => { _inResults = false; _key = index; Press(Keys[index]); };
            border.SizeChanged += (_, e) => border.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
            Grid.SetRow(border, i / KeyColumns);
            Grid.SetColumn(border, i % KeyColumns);
            Grid.SetColumnSpan(border, span);
            _keyGrid.Children.Add(border);
            _keyElements.Add(border);
        }
    }

    private static TextBlock Label(string text, bool big = false)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = big ? TypeScale.DisplayFont : TypeScale.UiFont,
            FontSize = TypeScale.Scaled(big ? 24 : 17),
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return t;
    }

    private void BuildResults()
    {
        _results.Children.Clear();
        _resultElements.Clear();
        foreach (var game in _found)
        {
            var thumb = new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(255, 0x1F, 0x23, 0x2D)) };
            _ = LoadThumbAsync(thumb, game);
            var title = TypeScale.Text(game.Title, TypeScale.BodyToken);
            title.FontWeight = FontWeights.SemiBold;
            title.LineHeight = 0;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            var facts = new List<string>();
            if (game.LastPlayed is { } last) facts.Add(HomeView.LastPlayedText(last));
            if (game.Install == InstallState.NotInstalled) facts.Add("Not installed");
            var detail = TypeScale.Text(string.Join("  ·  ", facts), TypeScale.SecondaryToken);
            detail.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
            var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(title);
            var detailRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            detailRow.Children.Add(StoreIcons.Logo(game.Store, TypeScale.Scaled(22)));
            if (facts.Count > 0) detailRow.Children.Add(detail);
            text.Children.Add(detailRow);
            var row = new Grid { ColumnSpacing = 18 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(thumb);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var border = new Border
            {
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(0xB3, 0x12, 0x15, 0x1C)),
                BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.White),
                Child = row,
            };
            AutomationProperties.SetName(border, game.Title);
            var g = game;
            border.Tapped += (_, _) => LaunchRequested?.Invoke(g);
            _results.Children.Add(border);
            _resultElements.Add(border);
        }
    }

    private static async Task LoadThumbAsync(Border thumb, Game game)
    {
        var image = await ImageLoader.LoadAsync(game.Art.Tile, 72);
        if (image is not null) thumb.Child = new Image { Source = image, Stretch = Stretch.UniformToFill };
    }

    private void Render()
    {
        _query.Text = _text.Length == 0 ? "Type a game's name" : _text + "_";
        _query.Foreground = new SolidColorBrush(_text.Length == 0 ? TypeScale.OverlineColor : TypeScale.Primary);
        _count.Text = _text.Length == 0
            ? $"{_games.Count} games in your library"
            : _found.Count switch { 0 => "No games match", 1 => "1 game", var n => $"{n} games" };

        // Exactly one thing looks focused (#18).
        for (var i = 0; i < _keyElements.Count; i++)
        {
            if (i % KeyColumns != 0 && ReferenceEquals(_keyElements[i], _keyElements[i - 1])) continue;
            var focused = !_inResults && i == _key;
            _keyElements[i].BorderThickness = new Thickness(focused ? 3 : 0);
            if (_keyElements[i].ScaleTransition is { } t) t.Duration = Motion.Allowed ? Motion.Focus : TimeSpan.FromMilliseconds(1);
            _keyElements[i].Scale = focused ? new Vector3(1.04f, 1.04f, 1) : Vector3.One;
        }
        for (var i = 0; i < _resultElements.Count; i++)
            _resultElements[i].BorderThickness = new Thickness(_inResults && i == _result ? 3 : 0);
        if (_inResults && _result < _resultElements.Count)
            _resultElements[_result].StartBringIntoView(new BringIntoViewOptions { AnimationDesired = Motion.Allowed, VerticalAlignmentRatio = 0.5 });

        if (_inResults) _hints.SetHints(("X", "Game options"), ("B", "Back"), ("A", "Play"));
        else _hints.SetHints(("X", "Delete"), ("Y", "Space"), ("B", "Back"), ("A", "Type"));
        _hints.Status = _found.Count > 0 && !_inResults ? "Right: results" : "";
    }
}
