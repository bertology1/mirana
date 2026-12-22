using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Library;
using GameAtlas.Core.Models;
using Windows.UI;
using VirtualKey = Windows.System.VirtualKey;

namespace GameAtlas.App.Views;

public enum CollectionChoice { None, Rename, Games, Delete }

/// <summary>
/// #372: the dialogs for the player's own collections, over the dimmed Library: the name with a controller keyboard,
/// Edit (Rename, Add or remove games, Delete) and the tick list of games. One at a time; focus stays inside and B steps
/// back. A real keyboard types the name directly. Built in code.
/// </summary>
public sealed partial class CollectionsView : UserControl
{
    private enum Page { None, Name, Edit, Games }

    private static readonly Color Card = C(0x171D29), KeyFill = C(0x222836), Red = C(0xFF8A8A), Text2 = C(0xC4CAD6);
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);

    private readonly DialogChrome _chrome;
    private Page _page;

    // Name
    private NameKeyboard _keys = new();
    private string _title = "", _ok = "";
    private string? _problem;
    private Func<string, string?> _check = _ => null;
    private TaskCompletionSource<string?>? _name;

    // Edit
    private int _row, _count;
    private TaskCompletionSource<CollectionChoice>? _choice;
    private DispatcherTimer? _hold;
    private DateTime _holdStarted;
    private double? _progress;
    private Border? _holdFill;

    // Games
    private GamePickList? _list;
    private TaskCompletionSource? _picked;

    public event Action<UiSound>? Sound;

    public CollectionsView()
    {
        _chrome = new DialogChrome(this, 22, () => OnAction(GameAction.B));
        ControllerGlyphs.Changed += () => { if (IsOpen && _page != Page.Games) Render(); };
    }

    public bool IsOpen => _chrome.IsOpen;
    /// <summary>The name is being typed: letters from a real keyboard belong to it.</summary>
    public bool IsTyping => IsOpen && _page == Page.Name;

    /// <summary>Asks for a name; null when cancelled. The name is checked, so what comes back can be used.</summary>
    public Task<string?> AskNameAsync(string title, string ok, string start, Func<string, string?> check)
    {
        (_title, _ok, _check, _problem) = (title, ok, check, null);
        _keys = new NameKeyboard(start);
        _name = new TaskCompletionSource<string?>();
        Open(Page.Name);
        return _name.Task;
    }

    public Task<CollectionChoice> EditAsync(string name, int games, int row = 0)
    {
        (_title, _count, _row) = (name, games, row);
        _choice = new TaskCompletionSource<CollectionChoice>();
        Open(Page.Edit);
        return _choice.Task;
    }

    /// <summary>Every tick is passed on at once; the task ends when the list closes.</summary>
    public Task PickAsync(string name, IEnumerable<Game> games, IEnumerable<string> chosen, Action<string> toggled)
    {
        _title = name;
        _list = new GamePickList(games, chosen);
        _list.Toggled += id => { Sound?.Invoke(UiSound.Confirm); toggled(id); };
        _picked = new TaskCompletionSource();
        Open(Page.Games);
        return _picked.Task;
    }

    private void Open(Page page)
    {
        _page = page;
        _chrome.Show();
        Render();
        TypeScale.Sync(this, force: true);
    }

    private void Close()
    {
        StopHold();
        _page = Page.None;
        _list = null;
        _chrome.Hide();
    }

    // ---- Input ----------------------------------------------------------------------------------------------------------

    public void OnAction(GameAction action)
    {
        switch (_page)
        {
            case Page.Name: OnName(action); break;
            case Page.Edit: OnEdit(action); break;
            case Page.Games: OnGames(action); break;
        }
    }

    private void OnName(GameAction action)
    {
        var (dx, dy) = action switch { GameAction.Left => (-1, 0), GameAction.Right => (1, 0), GameAction.Up => (0, -1), GameAction.Down => (0, 1), _ => (0, 0) };
        if ((dx, dy) != (0, 0)) { Used(_keys.Move(dx, dy), UiSound.Move, typed: false); return; }
        switch (action)
        {
            case GameAction.A: Used(_keys.Press(), UiSound.Confirm); break;
            case GameAction.X: Used(_keys.Delete(), UiSound.Back); break;
            case GameAction.Y: Used(_keys.Type(' '), UiSound.Confirm); break;
            case GameAction.B: Sound?.Invoke(UiSound.Back); Done(null); break;
        }
    }

    private void Used(bool ok, UiSound sound, bool typed = true)
    {
        Sound?.Invoke(ok ? sound : UiSound.Bump);
        if (typed && ok) _problem = null;
        Render();
    }

    /// <summary>☰ (or Enter): creates it, or says why it can't.</summary>
    public void OnMenu()
    {
        if (!IsTyping) return;
        if (_check(_keys.Text) is { } problem) { _problem = problem; Sound?.Invoke(UiSound.Bump); Render(); return; }
        Sound?.Invoke(UiSound.Confirm);
        Done(GameCollections.Clean(_keys.Text));
    }

    /// <summary>The keys that aren't text; the rest arrive as characters. True when used.</summary>
    public bool OnKey(VirtualKey key)
    {
        switch (key)
        {
            case VirtualKey.Enter: OnMenu(); return true;
            case VirtualKey.Escape: OnName(GameAction.B); return true;
            case VirtualKey.Back: OnName(GameAction.X); return true;
            case VirtualKey.Left: OnName(GameAction.Left); return true;
            case VirtualKey.Right: OnName(GameAction.Right); return true;
            case VirtualKey.Up: OnName(GameAction.Up); return true;
            case VirtualKey.Down: OnName(GameAction.Down); return true;
            default: return false;
        }
    }

    public void OnCharacter(char c)
    {
        if (IsTyping && !char.IsControl(c)) Used(_keys.Type(c), UiSound.Move);
    }

    private void Done(string? name)
    {
        var answer = _name;
        _name = null;
        Close();
        answer?.TrySetResult(name);
    }

    private const int DeleteRow = 2;

    private void OnEdit(GameAction action)
    {
        if (_hold is not null) { if (action != GameAction.A) { StopHold(); Render(); } return; }
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_row + (action == GameAction.Up ? -1 : 1), 0, DeleteRow);
                Sound?.Invoke(next == _row ? UiSound.Bump : UiSound.Move);
                _row = next;
                Render();
                break;
            case GameAction.A when _row == DeleteRow: StartHold(() => InputRouter.Current?.IsDown(GameAction.A) ?? false); break;
            case GameAction.A: Sound?.Invoke(UiSound.Open); Chose(_row == 0 ? CollectionChoice.Rename : CollectionChoice.Games); break;
            case GameAction.B: Sound?.Invoke(UiSound.Back); Chose(CollectionChoice.None); break;
        }
    }

    /// <summary>Delete: held for a second, with a bar that fills. Letting go empties it.</summary>
    private void StartHold(Func<bool> down)
    {
        StopHold();
        _holdStarted = DateTime.UtcNow;
        _progress = 0;
        _hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _hold.Tick += (_, _) =>
        {
            if (!down()) { StopHold(); Render(); return; }
            _progress = Math.Min(1, (DateTime.UtcNow - _holdStarted) / HoldFor);
            if (_holdFill is { } fill) fill.Width = 150 * _progress.Value;
            if (_progress < 1) return;
            Sound?.Invoke(UiSound.Confirm);
            Chose(CollectionChoice.Delete);
        };
        _hold.Start();
        Render();
    }

    private void StopHold()
    {
        _hold?.Stop();
        _hold = null;
        _progress = null;
    }

    private void Chose(CollectionChoice choice)
    {
        var answer = _choice;
        _choice = null;
        Close();
        answer?.TrySetResult(choice);
    }

    private void OnGames(GameAction action)
    {
        if (_list is not { } list) return;
        switch (action)
        {
            case GameAction.Up or GameAction.Down: Sound?.Invoke(list.Move(action == GameAction.Up ? -1 : 1) ? UiSound.Move : UiSound.Bump); break;
            case GameAction.LT or GameAction.RT: Sound?.Invoke(list.Move(action == GameAction.LT ? -8 : 8) ? UiSound.Move : UiSound.Bump); break;
            case GameAction.A: list.Toggle(); break;
            case GameAction.B:
                Sound?.Invoke(UiSound.Back);
                var answer = _picked;
                _picked = null;
                Close();
                answer?.TrySetResult();
                break;
        }
    }

    // ---- Drawing --------------------------------------------------------------------------------------------------------

    private void Render()
    {
        if (_page == Page.None) return;
        _holdFill = null;
        var panel = new StackPanel { Spacing = 18 };
        FrameworkElement card = panel;
        switch (_page)
        {
            case Page.Name: RenderName(panel); break;
            case Page.Edit: RenderEdit(panel); break;
            case Page.Games: card = RenderGames(); break;
        }
        _chrome.SetCard(new Border
        {
            Background = new SolidColorBrush(Card), CornerRadius = new CornerRadius(22), Padding = new Thickness(36, 30, 36, 28),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = card,
        });
    }

    private void RenderName(StackPanel panel)
    {
        panel.Children.Add(Heading(_title));
        var field = new Border
        {
            Background = new SolidColorBrush(C(0x0F131C)), CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 12, 18, 12),
            BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(_problem is null ? Accent.Line : Red), Width = 732,
            Child = Words(_keys.Text.Length == 0 ? "Name" : _keys.Text + "▏", 26, _keys.Text.Length == 0 ? TypeScale.Disabled : TypeScale.Primary, FontWeights.Medium),
        };
        AutomationProperties.SetName(field, $"Name: {_keys.Text}");
        panel.Children.Add(field);
        panel.Children.Add(Words(_problem ?? _keys.Count, 18, _problem is null ? C(0x9AA3B2) : Red, FontWeights.Medium));
        var rows = new StackPanel { Spacing = 8 };
        for (var r = 0; r < NameKeyboard.Rows.Count; r++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
            for (var c = 0; c < NameKeyboard.Rows[r].Length; c++) row.Children.Add(Key(r, c));
            rows.Children.Add(row);
        }
        panel.Children.Add(rows);
        // The prompts are buttons too, so touch and the mouse can do everything here.
        panel.Children.Add(Prompts(
            ControllerGlyphs.Keyboard ? null : ("A", "Type", null),
            (ControllerGlyphs.Keyboard ? "" : "X", "Delete", () => OnName(GameAction.X)),
            (ControllerGlyphs.Keyboard ? "" : "Y", "Space", () => OnName(GameAction.Y)),
            ("B", "Cancel", () => OnName(GameAction.B)),
            ("☰", _ok, OnMenu)));
    }

    private Border Key(int row, int column)
    {
        var letter = NameKeyboard.Rows[row][column];
        var shown = _keys.Capital ? letter : char.ToLowerInvariant(letter);
        var focused = row == _keys.Row && column == _keys.Column;
        var key = new Border
        {
            Width = 66, Height = 54, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(3),
            Background = new SolidColorBrush(focused ? C(0x3A4258) : KeyFill), BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent),
            Child = new TextBlock
            {
                Text = shown.ToString(), FontFamily = TypeScale.UiFont, FontSize = Math.Min(30, TypeScale.Scaled(24)), FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(TypeScale.Primary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        AutomationProperties.SetName(key, shown.ToString());
        key.Tapped += (_, e) => { e.Handled = true; _keys.Focus(row, column); OnName(GameAction.A); };
        return key;
    }

    private void RenderEdit(StackPanel panel)
    {
        var title = Heading(_title);
        title.MaxWidth = 620;
        panel.Children.Add(title);
        panel.Children.Add(EditRow(0, "\uE70F", "Rename", null, TypeScale.Primary));
        panel.Children.Add(EditRow(1, "\uE710", "Add or remove games", _count == 1 ? "1 game" : $"{_count:N0} games", TypeScale.Primary));
        panel.Children.Add(EditRow(DeleteRow, "\uE74D", "Delete collection", $"Hold {ControllerGlyphs.Label("A")}. Your games stay in the Library.", Red));
        panel.Children.Add(Prompts(("A", _row == DeleteRow ? "Hold to delete" : "Select", null), ("B", "Close", () => OnEdit(GameAction.B))));
    }

    private FrameworkElement EditRow(int index, string glyph, string label, string? detail, Color color)
    {
        var focused = index == _row;
        var row = new Grid { ColumnSpacing = 18, MinHeight = 64 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 24, Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(label, 22, color, FontWeights.SemiBold));
        if (detail is not null) { var d = Words(detail, 17, Text2, FontWeights.Normal); d.TextWrapping = TextWrapping.WrapWholeWords; words.Children.Add(d); }
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (index == DeleteRow && _progress is { } p)
        {
            var bar = new Grid { Width = 150, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(C(0x3A2A33)), VerticalAlignment = VerticalAlignment.Center };
            _holdFill = new Border { Width = 150 * p, Background = new SolidColorBrush(Red), HorizontalAlignment = HorizontalAlignment.Left };
            bar.Children.Add(_holdFill);
            Grid.SetColumn(bar, 2);
            row.Children.Add(bar);
        }
        var frame = new Border
        {
            Child = row, Width = 660, Padding = new Thickness(18, 8, 18, 8), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(3),
            Background = new SolidColorBrush(focused ? KeyFill : Colors.Transparent), BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent),
        };
        AutomationProperties.SetName(frame, detail is null ? label : $"{label}. {detail}");
        frame.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (_hold is not null) return;
            _row = index;
            if (index == DeleteRow) Render(); else OnEdit(GameAction.A);
        };
        if (index != DeleteRow) return frame;
        // Touch: a long press. The mouse: the left button held down.
        frame.Holding += (_, e) => { if (e.HoldingState == Microsoft.UI.Input.HoldingState.Completed && _choice is not null) { Sound?.Invoke(UiSound.Confirm); Chose(CollectionChoice.Delete); } };
        frame.PointerPressed += (_, e) =>
        {
            if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse || _hold is not null || !e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            _row = index;
            StartHold(MouseDown);
        };
        return frame;
    }

    private FrameworkElement RenderGames()
    {
        var size = XamlRoot?.Size ?? new Windows.Foundation.Size(1920, 1080);
        var card = new Grid { RowSpacing = 16, Width = Math.Min(720, size.Width - 160), Height = Math.Min(800, size.Height * 0.8) };
        card.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.RowDefinitions.Add(new RowDefinition());
        card.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.Children.Add(Heading($"Games in {_title}"));
        Grid.SetRow(_list!, 1);
        card.Children.Add(_list!);
        var hints = Prompts(("A", "Add or remove", null), ("B", "Done", () => OnGames(GameAction.B)));
        Grid.SetRow(hints, 2);
        card.Children.Add(hints);
        return card;
    }

    private static StackPanel Prompts(params (string Button, string Label, Action? Tapped)?[] prompts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var prompt in prompts)
        {
            if (prompt is not { } p) continue;
            var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            if (p.Button.Length > 0) words.Children.Add(PadGlyph.Create(p.Button));
            words.Children.Add(Words(p.Label, 18, Text2, FontWeights.Medium));
            var button = new Border { Child = words, Padding = new Thickness(p.Tapped is null ? 0 : 12, 8, 12, 8), CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(p.Tapped is null ? Colors.Transparent : KeyFill) };
            AutomationProperties.SetName(button, p.Label);
            if (p.Tapped is { } tapped) button.Tapped += (_, e) => { e.Handled = true; tapped(); };
            row.Children.Add(button);
        }
        return row;
    }

    private static TextBlock Heading(string text)
    {
        var t = Words(text, 30, TypeScale.Primary, FontWeights.SemiBold);
        t.FontFamily = TypeScale.TitleFont;
        return t;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetKeyState(int key);
    private static bool MouseDown() => (GetKeyState(0x01) & 0x8000) != 0;

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
