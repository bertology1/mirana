using GameAtlas.Core.FrameGen;
using Windows.Foundation;
using Windows.Gaming.Input;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Shapes;

namespace GameAtlas.Widget;

/// <summary>
/// The widget's one page (#163, #168, #169), drawn in code from the broker's <see cref="WidgetView"/>: a header (art,
/// title, store logo, status in Ultraviolet (#232), profile chip), one flat list of Lossless Scaling rows, the Save button and the
/// tuning link. A state from #169 replaces the list with a message and one action; with no game running, "Jump back
/// in" lists recent games (#220). B, LB and RB are left to Game Bar.
/// #220: it looks like Microsoft's own Game Bar widgets: no fill of its own (Game Bar paints the panel), 24 px padding,
/// 16 px gaps, 52 px buttons with 8 px corners and a 2 px white focus outline, and no hints bar of its own.
/// </summary>
public sealed partial class WidgetPage : UserControl
{
    // #220: Game Bar's own colours (dark theme, sampled on the Ally X): the panel #25282C is Game Bar's, so the page
    // paints none; buttons #3E434B with a #45484B outline. Game Atlas colours are kept for content (status, accents).
    private static readonly Color Panel = C(0x25282C), Row = C(0x3E434B), RowFocus = C(0x474D56),
        /// <summary>A well inside a row (toggle track, unselected pill), darker than the row.</summary>
        Raised = C(0x2A2E33),
        Outline = C(0x45484B),
        Text = C(0xF4F7FA), Text2 = C(0xC9D2DC), Text3 = C(0xAEB8C4), Violet = C(0xA893FF), Green = C(0x3FBF5A),
        Amber = C(0xE0A93A), Muted = C(0x8A8F99), Error = C(0xF07167);

    // #216/#220: Windows' own fonts, as in Game Bar's built-in widgets.
    private static readonly FontFamily Inter = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily Outfit = new("Segoe UI Variable Display, Segoe UI");

    /// <summary>How long A is held to turn frame generation on in an anti-cheat game (#135).</summary>
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(1);

    private readonly App _app;
    /// <summary>Transparent: Game Bar paints its own panel behind the widget, in its theme and opacity (#220).</summary>
    private readonly Grid _root = new() { Background = new SolidColorBrush(Colors.Transparent) };
    private readonly StackPanel _body = new() { Spacing = Gap };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    /// <summary>Elements with a 1 px outline when they don't have focus (buttons, #220).</summary>
    private readonly HashSet<FrameworkElement> _outlined = [];
    private const double Pad = 24, Gap = 16, ButtonHeight = 52;
    private readonly Border _toast = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };

    private WidgetView? _view;
    private bool _compact;
    private int _focus;
    private string? _focusId;
    private DateTime _holdStart;
    private Ellipse? _holdRing;
    /// <summary>A is down: it presses once per press, whichever of the two key events saw it first.</summary>
    private bool _aDown;
    private bool _keysHooked;
    /// <summary>#215: the controller read directly while the widget is in front, as well as the keys Game Bar sends.</summary>
    private readonly DispatcherTimer _padTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private GamepadButtons _padLast;
    private bool _windowActive = true, _windowVisible = true;
    /// <summary>Which way each button was last acted on, and when: a press seen both ways acts once (#215).</summary>
    private readonly Dictionary<string, (string Source, DateTime At)> _claims = [];
    private static readonly TimeSpan SamePress = TimeSpan.FromMilliseconds(180);
    private readonly List<(string Id, FrameworkElement Element)> _targets = [];

    public WidgetPage(App app)
    {
        _app = app;
        _scroll.Content = _body;
        // #220: 24 px on every side; the scroller sits inside it, so nothing reaches past the content edge.
        _root.Padding = new Thickness(Pad);
        _root.Children.Add(_scroll);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 12);
        _root.Children.Add(_toast);
        Content = _root;

        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.Visibility = Visibility.Collapsed; };
        _holdTimer.Tick += (_, _) => HoldTick();
        _padTimer.Tick += (_, _) => PadTick();
        _scroll.IsTabStop = false; // the page takes the keys, not the scroller
        IsTabStop = true;
        UseSystemFocusVisuals = false;
        Loaded += (_, _) =>
        {
            var window = Window.Current.CoreWindow;
            if (_keysHooked) return; // Loaded can come more than once
            _keysHooked = true;
            window.KeyDown += OnKeyDown;
            window.KeyUp += OnKeyUp;
            WidgetLog.Write("Keys: KeyDown and KeyUp hooked");
            // #215: keep keyboard focus on the page, and read the controller itself while the widget is in front.
            Focus(FocusState.Programmatic);
            window.Activated += (_, e) =>
            {
                _windowActive = e.WindowActivationState != CoreWindowActivationState.Deactivated;
                if (_windowActive) Focus(FocusState.Programmatic);
                UpdatePad();
            };
            window.VisibilityChanged += (_, e) => { _windowVisible = e.Visible; UpdatePad(); };
            try
            {
                Gamepad.GamepadAdded += (_, _) => _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, UpdatePad);
                Gamepad.GamepadRemoved += (_, _) => _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, UpdatePad);
            }
            catch (Exception ex) { WidgetLog.Write($"Pad: not available: {ex.Message}"); }
            UpdatePad();
            // A didn't reach KeyDown on the device (Left/Right did): Game Bar's focus handling can take it first.
            // Accelerator keys are seen before any of that, so A is read here too (#195). #203: they're never marked
            // handled, and a failure here can't stop the keys above.
            try
            {
                window.Dispatcher.AcceleratorKeyActivated += OnAcceleratorKey;
                // A key-up lost while Game Bar closed mustn't leave A stuck down.
                window.VisibilityChanged += (_, _) => AUp();
                WidgetLog.Write("Keys: accelerator keys hooked");
            }
            catch (Exception ex) { WidgetLog.Write($"Keys: accelerator keys not hooked: {ex.Message}"); }
        };
    }

    /// <summary>Game Bar's compact mode: rows a little taller (#216); the type is the same (#220).</summary>
    public bool Compact
    {
        get => _compact;
        set { _compact = value; Render(); }
    }

    /// <summary>#220: as Game Bar's built-in widgets: titles 20 semibold, body 15, captions 13.</summary>
    private double BodySize => 15;
    private double LabelSize => 15;
    private double CaptionSize => 13;
    private double TitleSize => 20;
    private double RowHeight => _compact ? ButtonHeight : 44;

    public void ShowStarting() => Show(new WidgetView
    {
        State = "Starting", MessageTitle = "Starting Game Atlas…", MessageText = "This takes a moment the first time.",
        ShowsControls = false, Progress = true,
    });

    public void ShowCouldNotStart() => Show(new WidgetView
    {
        State = "CouldNotStart", MessageTitle = "Game Atlas didn't start",
        MessageText = "The widget couldn't reach Game Atlas's background helper.", ShowsControls = false,
        Action = "Retry", ActionLabel = "Try again",
    });

    public void Show(WidgetView view)
    {
        var stateChanged = _view?.State != view.State || _view?.GameTitle != view.GameTitle;
        _view = view;
        if (stateChanged) { _focusId = null; _focus = 0; }
        Render();
        if (!string.IsNullOrEmpty(view.Toast)) ShowToast(view.Toast!);
    }

    // ---- Drawing ----

    private void Render()
    {
        _body.Children.Clear();
        _targets.Clear();
        _outlined.Clear();
        _holdRing = null;
        if (_view is not { } view) return;

        if (view.GameTitle is not null) _body.Children.Add(Header(view));
        if (view.MessageTitle is not null) _body.Children.Add(Message(view));
        if (view.Recent is { Count: > 0 } recent) AddRecent(recent);
        if (view.ShowsControls)
        {
            _body.Children.Add(new TextBlock
            {
                Text = "Lossless Scaling · this game", FontFamily = Inter, FontSize = CaptionSize, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Text3), Margin = new Thickness(0, 4, 0, 0),
            });
            if (view.FirstTimeNote is { } first) _body.Children.Add(Note(first));
            foreach (var row in view.Rows) AddTarget(row.Id, RowElement(row));
        }
        if (view.Note is { } note) _body.Children.Add(Note(note));

        // Keep focus on the same row across updates; a new state starts at the first target.
        if (_focusId is not null)
        {
            var i = _targets.FindIndex(t => t.Id == _focusId);
            _focus = i >= 0 ? i : Math.Min(_focus, _targets.Count - 1);
        }
        _focus = Math.Clamp(_focus, 0, Math.Max(0, _targets.Count - 1));
        _focusId = _targets.Count > 0 ? _targets[_focus].Id : null;
        RenderFocus();
    }

    private UIElement Header(WidgetView view)
    {
        var art = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(6),
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop { Color = C(0xB8573A), Offset = 0 }, new GradientStop { Color = C(0x3B2A5C), Offset = 1 },
            }, 45),
        };
        if (view.ArtPath is { } path)
        {
            var uri = new Uri("ms-appdata:///local/" + path.Replace('\\', '/').TrimStart('/'));
            art.Child = new Image { Source = new BitmapImage(uri) { DecodePixelWidth = 96 }, Stretch = Stretch.UniformToFill };
        }

        var status = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (StoreLogo(view.GameStore, 14) is { } logo) status.Children.Add(logo);
        if (view.Status is { } s)
        {
            status.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(Violet), VerticalAlignment = VerticalAlignment.Center });
            status.Children.Add(Label(s, CaptionSize, Violet, FontWeights.Normal));
        }
        var titles = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock
        {
            Text = view.GameTitle, FontFamily = Outfit, FontSize = TitleSize, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Text), TextTrimming = TextTrimming.CharacterEllipsis,
        });
        titles.Children.Add(status);
        // #239: a grid, so the title takes the width left and trims at any widget width.
        var top = new Grid { ColumnSpacing = 12 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.Children.Add(art);
        Grid.SetColumn(titles, 1);
        top.Children.Add(titles);

        var header = new StackPanel { Spacing = 8 };
        header.Children.Add(top);
        if (view.Chip is { } chip && view.ChipText is { } chipText)
        {
            var dot = chip switch { "Saved" => Green, "Unsaved" => Amber, _ => Muted };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(dot), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(Label(chipText, CaptionSize, Text, FontWeights.Normal));
            header.Children.Add(new Border
            {
                Height = 24, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Row), HorizontalAlignment = HorizontalAlignment.Left, Child = row,
            });
        }
        return header;
    }

    /// <summary>A #169 state: title, text, and its one action, which has focus (A, or X for "Try again").</summary>
    private UIElement Message(WidgetView view)
    {
        var panel = new StackPanel { Spacing = 8 };
        if (view.Progress)
            panel.Children.Add(new ProgressRing { IsActive = true, Width = 28, Height = 28, Foreground = new SolidColorBrush(Violet), HorizontalAlignment = HorizontalAlignment.Left });
        var error = view.State is "CouldNotSave" or "SettingsDamaged" or "CouldNotStart";
        panel.Children.Add(new TextBlock
        {
            Text = view.MessageTitle, FontFamily = Outfit, FontSize = TitleSize, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(error ? Error : Text), TextWrapping = TextWrapping.WrapWholeWords,
        });
        if (view.MessageText is { } text)
            panel.Children.Add(new TextBlock
            {
                Text = text, FontFamily = Inter, FontSize = BodySize, LineHeight = BodySize * 1.4,
                Foreground = new SolidColorBrush(Text2), TextWrapping = TextWrapping.WrapWholeWords,
            });
        var card = new Border
        {
            Padding = new Thickness(view.ShowsControls ? 12 : 0, view.ShowsControls ? 10 : 0, view.ShowsControls ? 12 : 0, view.ShowsControls ? 10 : 0),
            CornerRadius = new CornerRadius(8),
            Background = view.ShowsControls ? new SolidColorBrush(Row) : null,
            Child = panel,
        };
        if (view.Action is { } action && view.ActionLabel is { } label)
        {
            // #220: a Game Bar button (no button glyph: Game Bar's own widgets show none). "Open Game Atlas" and
            // other actions that leave the game carry the external-link symbol.
            var leaves = action is "OpenGameAtlas" or "SetUpInGameAtlas" or "LetGameAtlasManage" or "GetLosslessScaling";
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(Label(label, LabelSize, Text, FontWeights.SemiBold));
            if (StoreLogo(view.ActionStoreLogo, 16) is { } logo) content.Children.Add(logo);
            if (leaves) content.Children.Add(Symbol("\uE8A7"));
            var button = GameBarButton(content);
            button.Margin = new Thickness(0, 8, 0, 0);
            button.Tapped += (_, _) => RunAction(action);
            if (view.ActionButton == "A") { panel.Children.Add(button); AddTarget("action:" + action, button, addToBody: false); }
            else panel.Children.Add(button);
        }
        return card;
    }

    private FrameworkElement RowElement(WidgetRowView row)
    {
        var dim = row.Dimmed || row.ReadOnly;
        switch (row.Kind)
        {
            case "Save":
            {
                var bright = _view?.HasChanges == true;
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
                content.Children.Add(Label(row.Label, LabelSize, bright ? Text : Text3, FontWeights.SemiBold));
                var save = GameBarButton(content);
                save.Opacity = bright ? 1 : 0.6;
                save.Tapped += (_, _) => _ = _app.SendAsync(WidgetProtocol.Save);
                return save;
            }
            case "Link":
            {
                var link = new Grid { Height = RowHeight, Padding = new Thickness(12, 0, 12, 0), Background = new SolidColorBrush(Colors.Transparent), CornerRadius = new CornerRadius(8) };
                link.Children.Add(Label(row.Label, LabelSize, Text2, FontWeights.Normal));
                var arrow = Label(row.Value, LabelSize, Text3, FontWeights.Normal);
                arrow.HorizontalAlignment = HorizontalAlignment.Right;
                link.Children.Add(arrow);
                link.Tapped += (_, _) => _ = _app.SendAsync(WidgetProtocol.Press, row.Id);
                return link;
            }
        }

        var line = new Grid { ColumnSpacing = 12 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = Label(row.Label, LabelSize, dim ? Muted : Text, FontWeights.Normal);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        line.Children.Add(name);
        var value = ValueElement(row, dim);
        Grid.SetColumn(value, 1);
        line.Children.Add(value);

        var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(line);
        stack.Tag = row.Help; // shown under the row while it has focus
        var element = new Border
        {
            MinHeight = RowHeight, Padding = new Thickness(12, 6, 12, 6), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Row), Child = stack,
        };
        element.Tapped += (_, _) => { FocusOn(row.Id); Press(row); };
        return element;
    }

    private FrameworkElement ValueElement(WidgetRowView row, bool dim)
    {
        switch (row.Kind)
        {
            case "Toggle":
            {
                var on = row.Value == "On";
                var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
                if (row.HoldToTurnOn)
                {
                    // Anti-cheat game: a ring fills while A is held (#135).
                    var ring = new Ellipse { Width = 28, Height = 28, StrokeThickness = 3, Stroke = new SolidColorBrush(Violet), StrokeDashArray = Dash(0) };
                    _holdRing = ring;
                    panel.Children.Add(Label("Hold", BodySize, Text2, FontWeights.Normal));
                    panel.Children.Add(new Grid { Children = { new Ellipse { Width = 28, Height = 28, StrokeThickness = 3, Stroke = new SolidColorBrush(Raised) }, Glyph("A", small: true), ring } });
                    return panel;
                }
                panel.Children.Add(Label(row.Value, BodySize, Text2, FontWeights.Normal));
                var knob = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(on ? Panel : Text3), HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(4) };
                panel.Children.Add(new Border
                {
                    Width = 40, Height = 20, CornerRadius = new CornerRadius(10), Opacity = dim ? 0.5 : 1,
                    Background = new SolidColorBrush(on ? Green : Raised), Child = knob,
                });
                return panel;
            }
            case "Choice" when row.Choices is { Count: > 0 } choices:
            {
                var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Opacity = dim ? 0.5 : 1 };
                foreach (var choice in choices)
                {
                    var selected = choice == row.Value;
                    pills.Children.Add(new Border
                    {
                        Height = _compact ? 32 : 28, MinWidth = _compact ? 44 : 36, Padding = new Thickness(10, 0, 10, 0),
                        CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(selected ? Text : Raised),
                        Child = new TextBlock
                        {
                            Text = choice, FontFamily = Inter, FontSize = BodySize, HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                            Foreground = new SolidColorBrush(selected ? Panel : Text2),
                        },
                    });
                }
                return pills;
            }
            default:
            {
                var stepper = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Opacity = dim ? 0.5 : 1 };
                if (!row.ReadOnly) stepper.Children.Add(Label("◀", CaptionSize, Text3, FontWeights.Normal));
                stepper.Children.Add(new TextBlock
                {
                    Text = row.Value, MinWidth = 36, TextAlignment = TextAlignment.Center, FontFamily = Inter,
                    FontSize = BodySize, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Text),
                    VerticalAlignment = VerticalAlignment.Center,
                });
                if (!row.ReadOnly) stepper.Children.Add(Label("▶", CaptionSize, Text3, FontWeights.Normal));
                return stepper;
            }
        }
    }

    private UIElement Note(string text) => new TextBlock
    {
        Text = text, FontFamily = Inter, FontSize = CaptionSize, LineHeight = CaptionSize * 1.35,
        Foreground = new SolidColorBrush(Text3), TextWrapping = TextWrapping.WrapWholeWords,
    };

    private void AddTarget(string id, FrameworkElement element, bool addToBody = true)
    {
        _targets.Add((id, element));
        if (addToBody) _body.Children.Add(element);
    }

    private void RenderFocus()
    {
        for (var i = 0; i < _targets.Count; i++)
        {
            var (_, element) = _targets[i];
            var focused = i == _focus;
            var outlined = _outlined.Contains(element);
            if (element is Border border)
            {
                // #220: focus is a 2 px white outline, as in Game Bar's own widgets; buttons keep a 1 px outline otherwise.
                border.BorderBrush = new SolidColorBrush(focused ? Colors.White : outlined ? Outline : Colors.Transparent);
                border.BorderThickness = new Thickness(focused ? 2 : outlined ? 1 : 0);
                if (border.Child is StackPanel { Tag: string help } stack)
                {
                    if (stack.Children.Count > 1) stack.Children.RemoveAt(1);
                    if (focused && !string.IsNullOrEmpty(help))
                        stack.Children.Add(new TextBlock
                        {
                            Text = help, FontFamily = Inter, FontSize = CaptionSize, LineHeight = CaptionSize * 1.35,
                            Foreground = new SolidColorBrush(Text3), TextWrapping = TextWrapping.WrapWholeWords,
                        });
                    border.Background = new SolidColorBrush(focused ? RowFocus : Row);
                }
            }
            else if (element is Grid grid)
            {
                grid.BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent);
                grid.BorderThickness = new Thickness(focused ? 2 : 0);
            }
            // #220: no scale or glow (they reached past the content edge); the outline alone shows focus.
            if (focused) element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true });
        }
    }

    /// <summary>A button as in Game Bar's own widgets (#220): 52 px tall, 8 px corners, #3E434B with a 1 px #45484B
    /// outline, never wider than the content.</summary>
    private Border GameBarButton(UIElement content)
    {
        var button = new Border
        {
            Height = ButtonHeight, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Row),
            BorderBrush = new SolidColorBrush(Outline), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(16, 0, 16, 0), Child = content,
        };
        _outlined.Add(button);
        return button;
    }

    /// <summary>A Segoe Fluent / MDL2 symbol, e.g. the external-link arrow.</summary>
    private static TextBlock Symbol(string glyph) => new()
    {
        Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14,
        Foreground = new SolidColorBrush(Text2), VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>#220: "Jump back in": recent games, each a target; A starts it through Game Atlas.</summary>
    private void AddRecent(IReadOnlyList<WidgetRecentGame> recent)
    {
        _body.Children.Add(new TextBlock
        {
            Text = "JUMP BACK IN", FontFamily = Inter, FontSize = CaptionSize, FontWeight = FontWeights.SemiBold,
            CharacterSpacing = 60, Foreground = new SolidColorBrush(Text3), Margin = new Thickness(0, 8, 0, -8),
        });
        foreach (var game in recent)
        {
            var art = new Border
            {
                Width = 72, Height = 72, CornerRadius = new CornerRadius(8),
                Background = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop { Color = C(0xB8573A), Offset = 0 }, new GradientStop { Color = C(0x3B2A5C), Offset = 1 },
                }, 45),
            };
            if (game.ArtPath is { } path)
                art.Child = new Image
                {
                    Source = new BitmapImage(new Uri("ms-appdata:///local/" + path.Replace('\\', '/').TrimStart('/'))) { DecodePixelWidth = 144 },
                    Stretch = Stretch.UniformToFill,
                };
            var on = game.Status.StartsWith("Frame gen on", StringComparison.Ordinal);
            var titles = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock
            {
                Text = game.Title, FontFamily = Outfit, FontSize = 17, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Text), TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1,
            });
            titles.Children.Add(Label(game.Status, 14, on ? Violet : Text3, FontWeights.Normal));
            var line = new Grid { ColumnSpacing = 12 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.Children.Add(art);
            Grid.SetColumn(titles, 1);
            line.Children.Add(titles);
            var item = new Border
            {
                Padding = new Thickness(6), CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Colors.Transparent),
                Child = line, HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var id = game.Id;
            item.Tapped += (_, _) => { FocusOn("play:" + id); Play(id); };
            AddTarget("play:" + id, item);
        }
    }

    private void Play(string gameId)
    {
        WidgetLog.Write($"Play {gameId}");
        _ = _app.SendAsync(WidgetProtocol.Play, action: gameId);
    }

    private static FrameworkElement Glyph(string button, bool small = false)
    {
        var size = small ? 18 : 22;
        if (button is "◀▶")
            return new Border
            {
                Height = size, Padding = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Raised),
                Child = new TextBlock { Text = "◀▶", FontFamily = Outfit, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Text), VerticalAlignment = VerticalAlignment.Center },
            };
        var fill = button switch { "A" => C(0x5DC21E), "B" => C(0xE5534B), "X" => C(0x3B8EEA), "Y" => C(0xE8B518), _ => Raised };
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2.0), Background = new SolidColorBrush(fill),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = button, FontFamily = Outfit, FontSize = small ? 10 : 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Panel),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    /// <summary>A store's logo (never its name).</summary>
    private static FrameworkElement? StoreLogo(string? store, double size, bool dark = false)
    {
        if (string.IsNullOrWhiteSpace(store)) return null;
        var image = new Image
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
            Source = new BitmapImage(new Uri($"ms-appx:///Assets/Stores/{store}.png")) { DecodePixelWidth = (int)(size * 2) },
        };
        return dark ? new Border { CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(C(0x17181B)), Padding = new Thickness(3), Child = image } : image;
    }

    private static TextBlock Label(string text, double size, Color color, FontWeight weight) => new()
    {
        Text = text, FontFamily = Inter, FontSize = size, FontWeight = weight, Foreground = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private void ShowToast(string text)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(new TextBlock { Text = "✓", FontSize = BodySize, Foreground = new SolidColorBrush(Green), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(Label(text, BodySize, Text, FontWeights.Normal));
        _toast.Child = content;
        _toast.Padding = new Thickness(12, 6, 12, 6);
        _toast.CornerRadius = new CornerRadius(16);
        _toast.Background = new SolidColorBrush(Panel);
        _toast.BorderBrush = new SolidColorBrush(C(0x2A3240));
        _toast.BorderThickness = new Thickness(1);
        _toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // ---- Input: D-pad, A, X, Y. B, LB and RB stay with Game Bar. ----

    private WidgetRowView? FocusedRow() =>
        _focusId is { } id ? _view?.Rows.FirstOrDefault(r => r.Id == id) : null;

    private void FocusOn(string id)
    {
        var i = _targets.FindIndex(t => t.Id == id);
        if (i < 0) return;
        _focus = i;
        _focusId = id;
        CancelHold();
        RenderFocus();
    }

    private void Move(int delta)
    {
        if (_targets.Count == 0) return;
        var next = Math.Clamp(_focus + delta, 0, _targets.Count - 1);
        if (next != _focus) FocusOn(_targets[next].Id);
    }

    private void OnKeyDown(CoreWindow sender, KeyEventArgs e)
    {
        // #203: every key (not repeats), so a widget that doesn't respond says whether the key arrived at all.
        if (!e.KeyStatus.WasKeyDown) WidgetLog.Write($"Key {e.VirtualKey} on {_focusId ?? "nothing"} ({_view?.State ?? "no view"})");
        // #215: a first press the controller reading already acted on is the same press: don't act twice.
        if (!e.KeyStatus.WasKeyDown && ButtonOf(e.VirtualKey) is { } button && !Claim(button, "key"))
        {
            e.Handled = true;
            return;
        }
        switch (e.VirtualKey)
        {
            case VirtualKey.GamepadDPadUp or VirtualKey.GamepadLeftThumbstickUp or VirtualKey.Up:
                Move(-1); break;
            case VirtualKey.GamepadDPadDown or VirtualKey.GamepadLeftThumbstickDown or VirtualKey.Down:
                Move(1); break;
            case VirtualKey.GamepadDPadLeft or VirtualKey.GamepadLeftThumbstickLeft or VirtualKey.Left:
                Adjust(-1); break;
            case VirtualKey.GamepadDPadRight or VirtualKey.GamepadLeftThumbstickRight or VirtualKey.Right:
                Adjust(1); break;
            case VirtualKey.GamepadA or VirtualKey.Enter or VirtualKey.Space:
                if (!e.KeyStatus.WasKeyDown) ADown("KeyDown");
                break;
            case VirtualKey.GamepadX or VirtualKey.X:
                if (e.KeyStatus.WasKeyDown) break;
                if (_view is { Action: { } a, ActionButton: "X" }) RunAction(a);
                else if (_view is { ShowsControls: true, ReadOnly: false }) _ = _app.SendAsync(WidgetProtocol.Save);
                break;
            case VirtualKey.GamepadY or VirtualKey.Y:
                if (e.KeyStatus.WasKeyDown) break;
                if (_view is { ShowsControls: true, HasChanges: true }) _ = _app.SendAsync(WidgetProtocol.Undo);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnKeyUp(CoreWindow sender, KeyEventArgs e)
    {
        if (IsA(e.VirtualKey)) AUp();
    }

    private void OnAcceleratorKey(CoreDispatcher sender, AcceleratorKeyEventArgs e)
    {
        if (!IsA(e.VirtualKey)) return;
        switch (e.EventType)
        {
            case CoreAcceleratorKeyEventType.KeyDown or CoreAcceleratorKeyEventType.SystemKeyDown:
                if (!e.KeyStatus.WasKeyDown && Claim("A", "key")) ADown("accelerator");
                break;
            case CoreAcceleratorKeyEventType.KeyUp or CoreAcceleratorKeyEventType.SystemKeyUp:
                AUp();
                break;
        }
    }

    /// <summary>The button a key stands for, for telling one press seen two ways apart (#215).</summary>
    private static string? ButtonOf(VirtualKey key) => key switch
    {
        VirtualKey.GamepadDPadUp or VirtualKey.GamepadLeftThumbstickUp => "Up",
        VirtualKey.GamepadDPadDown or VirtualKey.GamepadLeftThumbstickDown => "Down",
        VirtualKey.GamepadDPadLeft or VirtualKey.GamepadLeftThumbstickLeft => "Left",
        VirtualKey.GamepadDPadRight or VirtualKey.GamepadLeftThumbstickRight => "Right",
        VirtualKey.GamepadA => "A",
        VirtualKey.GamepadX => "X",
        VirtualKey.GamepadY => "Y",
        _ => null,
    };

    /// <summary>
    /// True if this press is new: the other way (key events or the controller reading) didn't act on the same button
    /// in the last moment. The same way may always act again (a second press, or a held key's repeat).
    /// </summary>
    private bool Claim(string button, string source)
    {
        var now = DateTime.UtcNow;
        if (_claims.TryGetValue(button, out var last) && last.Source != source && now - last.At < SamePress) return false;
        _claims[button] = (source, now);
        return true;
    }

    // ---- #215: the controller, read directly while the widget is in front ----

    private bool _gameBarOpen;

    /// <summary>Game Bar is open with the widget showing (not pinned over a game being played). Set by App.</summary>
    public bool GameBarOpen
    {
        get => _gameBarOpen;
        set { _gameBarOpen = value; UpdatePad(); }
    }

    private void UpdatePad()
    {
        bool run;
        try { run = _gameBarOpen && _windowActive && _windowVisible && Gamepad.Gamepads.Count > 0; }
        catch (Exception) { run = false; }
        if (run == _padTimer.IsEnabled) return;
        _padLast = Reading(); // buttons already down when the widget came forward aren't presses
        if (run) _padTimer.Start(); else _padTimer.Stop();
        WidgetLog.Write(run ? $"Pad: reading the controller ({Gamepad.Gamepads.Count})" : "Pad: stopped (widget not in front)");
    }

    private static GamepadButtons Reading()
    {
        var buttons = GamepadButtons.None;
        try
        {
            foreach (var pad in Gamepad.Gamepads)
            {
                var r = pad.GetCurrentReading();
                buttons |= r.Buttons;
                // The left stick counts as the D-pad once pushed most of the way.
                if (r.LeftThumbstickY > 0.7) buttons |= GamepadButtons.DPadUp;
                if (r.LeftThumbstickY < -0.7) buttons |= GamepadButtons.DPadDown;
                if (r.LeftThumbstickX < -0.7) buttons |= GamepadButtons.DPadLeft;
                if (r.LeftThumbstickX > 0.7) buttons |= GamepadButtons.DPadRight;
            }
        }
        catch (Exception) { }
        return buttons;
    }

    private void PadTick()
    {
        var now = Reading();
        var pressed = now & ~_padLast;
        var released = _padLast & ~now;
        _padLast = now;
        if (pressed == GamepadButtons.None && released == GamepadButtons.None) return;
        if (released.HasFlag(GamepadButtons.A)) AUp();
        if (Down(GamepadButtons.DPadUp, "Up")) Move(-1);
        if (Down(GamepadButtons.DPadDown, "Down")) Move(1);
        if (Down(GamepadButtons.DPadLeft, "Left")) Adjust(-1);
        if (Down(GamepadButtons.DPadRight, "Right")) Adjust(1);
        if (Down(GamepadButtons.A, "A")) ADown("controller");
        if (Down(GamepadButtons.X, "X"))
        {
            if (_view is { Action: { } a, ActionButton: "X" }) RunAction(a);
            else if (_view is { ShowsControls: true, ReadOnly: false }) _ = _app.SendAsync(WidgetProtocol.Save);
        }
        if (Down(GamepadButtons.Y, "Y") && _view is { ShowsControls: true, HasChanges: true }) _ = _app.SendAsync(WidgetProtocol.Undo);

        bool Down(GamepadButtons b, string name)
        {
            if (!pressed.HasFlag(b)) return false;
            var mine = Claim(name, "controller");
            WidgetLog.Write($"Pad {name} on {_focusId ?? "nothing"}{(mine ? "" : " (already seen as a key)")}");
            return mine;
        }
    }

    private static bool IsA(VirtualKey key) => key is VirtualKey.GamepadA or VirtualKey.Enter or VirtualKey.Space;

    /// <summary>A pressed: the focused row's action (Frame generation's on/off toggles), once per press.</summary>
    private void ADown(string seenBy)
    {
        if (_aDown) return;
        _aDown = true;
        var row = FocusedRow();
        WidgetLog.Write($"A ({seenBy}) on {row?.Id ?? _focusId ?? "nothing"}");
        if (row is not null) Press(row);
        else if (_focusId is { } id && id.StartsWith("action:", StringComparison.Ordinal)) RunAction(id["action:".Length..]);
        else if (_focusId is { } game && game.StartsWith("play:", StringComparison.Ordinal)) Play(game["play:".Length..]);
    }

    private void AUp()
    {
        _aDown = false;
        CancelHold();
    }

    private void Adjust(int direction)
    {
        if (FocusedRow() is not { ReadOnly: false, HoldToTurnOn: false } row)
        {
            WidgetLog.Write($"Left/Right: nothing to change on {_focusId ?? "nothing"} ({(FocusedRow() is { ReadOnly: true } ? "read-only" : "not a value row")})");
            return;
        }
        if (row.Kind is "Choice" or "Stepper" or "Toggle") _ = _app.SendAsync(WidgetProtocol.Adjust, row.Id, direction);
    }

    private void Press(WidgetRowView row)
    {
        if (row.ReadOnly) { WidgetLog.Write($"A: {row.Id} is read-only"); return; }
        if (row.HoldToTurnOn) { StartHold(); return; }
        if (row.Kind == "Save") { _ = _app.SendAsync(WidgetProtocol.Save); return; }
        _ = _app.SendAsync(WidgetProtocol.Press, row.Id);
    }

    private void RunAction(string action)
    {
        if (action == "Retry") { _app.RetryStart(); return; }
        _ = _app.SendAsync(WidgetProtocol.RunAction, action: action);
    }

    private void StartHold()
    {
        _holdStart = DateTime.UtcNow;
        _holdTimer.Start();
    }

    private void CancelHold()
    {
        _holdTimer.Stop();
        if (_holdRing is { } ring) ring.StrokeDashArray = Dash(0);
    }

    private void HoldTick()
    {
        var progress = Math.Min(1, (DateTime.UtcNow - _holdStart) / HoldTime);
        // The ring's circumference in stroke widths: π × (28 − 3) / 3 ≈ 26.
        if (_holdRing is { } ring) ring.StrokeDashArray = Dash(26 * progress);
        if (progress < 1) return;
        _holdTimer.Stop();
        _ = _app.SendAsync(WidgetProtocol.Hold, FocusedRow()?.Id);
    }

    private static DoubleCollection Dash(double length) => new() { length, 100 };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
