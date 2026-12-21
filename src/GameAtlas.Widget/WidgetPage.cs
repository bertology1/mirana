using GameAtlas.Core.FrameGen;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Markup;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Shapes;

namespace GameAtlas.Widget;

/// <summary>
/// The widget's one page (#163, #168, #169), drawn in code from the broker's <see cref="WidgetView"/>: a header (art,
/// title, store logo, status in Ultraviolet (#232), profile chip), one flat list of Lossless Scaling rows, the Save button and the
/// tuning link. A state from #169 replaces the list with a message and one action; with no game running, "Jump back
/// in" lists recent games (#220). B, LB and RB are left to Game Bar.
/// #240: every row is a real focusable Button, so Game Bar's controller navigation sees the rows: Up/Down move row by
/// row (Up leaves the widget only from the top row), A presses through the button's Click, Left/Right change the value
/// in the row's own PreviewKeyDown, and X/Y are handled on the page. Each press is handled once, by XAML's own routing.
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
    // #341: planned for Game Bar's narrowest compact width (464 epx): 16 px card padding, 8 px between rows.
    private const double Pad = 16, Gap = 8, ButtonHeight = 52;
    private readonly Border _toast = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };

    private WidgetView? _view;
    private bool _compact;
    private int _focus;
    private string? _focusId;
    private DateTime _holdStart;
    private Ellipse? _holdRing;
    /// <summary>The hold-to-turn-on row is held down (A or a finger), #135.</summary>
    private bool _holding;
    /// <summary>#240: the focusable rows, in order: each a Button around the drawn row (<see cref="Target.Visual"/>).</summary>
    private readonly List<Target> _targets = [];
    private sealed record Target(string Id, Button Button, FrameworkElement Visual, Action Press, WidgetRowView? Row);
    /// <summary>The Frame generation row's id (WidgetModel.FrameGenId in Core, which the widget doesn't link).</summary>
    private const string FrameGenId = "framegen";

    public WidgetPage(App app)
    {
        _app = app;
        _scroll.Content = _body;
        // #220/#341: 16 px on every side; the scroller sits inside it, so nothing reaches past the content edge.
        _root.Padding = new Thickness(Pad);
        _root.Children.Add(_scroll);
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 12);
        _root.Children.Add(_toast);
        Content = _root;

        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.Visibility = Visibility.Collapsed; };
        _holdTimer.Tick += (_, _) => HoldTick();
        // #240: the rows take focus, not the page or the scroller. X and Y reach the page from the focused row.
        _scroll.IsTabStop = false;
        IsTabStop = false;
        KeyDown += OnPageKeyDown;
        Loaded += (_, _) => FocusRow(_focusId);
        StartPads(); // #365
        // A finger lifted or Game Bar closing mid-hold mustn't leave the hold running.
        Window.Current.CoreWindow.VisibilityChanged += (_, _) => CancelHold();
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
        var tabChanged = _view is not null && _view.Tab != view.Tab;
        var stateChanged = _view?.State != view.State || _view?.GameTitle != view.GameTitle;
        _view = view;
        if (tabChanged)
        {
            // #304: LT/RT land on the new tab's first row; Left/Right on the tab row stay on it.
            _focusId = _tabFocus;
            _focus = 0;
        }
        else if (stateChanged && _focusId != TabsId) { _focusId = null; _focus = 0; }
        _tabFocus = null;
        Render();
        if (!string.IsNullOrEmpty(view.Toast)) ShowToast(view.Toast!);
    }

    // ---- Drawing ----

    /// <summary>
    /// #301: draws the view; if drawing fails, a plain message with Try again instead of an empty panel, and the log
    /// says why.
    /// </summary>
    private void Render()
    {
        try { RenderView(); }
        catch (Exception ex)
        {
            WidgetLog.Write($"Render failed ({_view?.State ?? "no view"}): {ex}");
            try
            {
                _body.Children.Clear();
                _targets.Clear();
                _body.Children.Add(new TextBlock
                {
                    Text = "Game Atlas couldn't show this", FontFamily = Outfit, FontSize = TitleSize, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Text), TextWrapping = TextWrapping.WrapWholeWords,
                });
                var retry = new Button { Content = "Try again", HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = ButtonHeight };
                retry.Click += (_, _) => _app.RetryStart();
                _body.Children.Add(retry);
            }
            catch (Exception inner) { WidgetLog.Write($"Fallback failed: {inner.GetType().Name}: {inner.Message}"); }
        }
    }

    private void RenderView()
    {
        // #240: the same row keeps focus across updates, if focus was in the widget (never taken from Game Bar's header).
        var hadFocus = _targets.Count == 0 || _targets.Any(t => t.Button.FocusState != FocusState.Unfocused);
        _body.Children.Clear();
        _targets.Clear();
        _outlined.Clear();
        _holdRing = null;
        if (_view is not { } view) return;

        if (view.Tabs is { Count: > 1 } tabs) AddTabs(tabs, view.Tab);
        if (view.Tab == ImageTab) AddImage(view);
        else if (view.Tab == AmdnrTab) AddAmdnr(view);
        else
        {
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
                foreach (var row in view.Rows) AddTarget(row.Id, RowElement(row), () => Press(row), row);
            }
            if (view.Note is { } note) _body.Children.Add(Note(note));
        }

        // Keep focus on the same row across updates; a new state starts on Frame generation (on the Image tab, its
        // first row), else the first target.
        var start = _focusId ?? FirstRowId(view);
        var i = _targets.FindIndex(t => t.Id == start);
        var firstContent = Math.Max(0, _targets.FindIndex(t => t.Id != TabsId)); // #304: not the tab row
        _focus = i >= 0 ? i : _focusId is null ? firstContent : Math.Min(_focus, _targets.Count - 1);
        _focus = Math.Clamp(_focus, 0, Math.Max(0, _targets.Count - 1));
        _focusId = _targets.Count > 0 ? _targets[_focus].Id : null;
        RenderFocus();
        if (hadFocus) FocusRow(_focusId);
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
            if (view.ActionButton == "A") panel.Children.Add(AddTarget("action:" + action, button, () => RunAction(action), addToBody: false));
            else
            {
                // X runs it (#169); a touch still works.
                button.Tapped += (_, _) => RunAction(action);
                panel.Children.Add(button);
            }
            ((FrameworkElement)panel.Children[panel.Children.Count - 1]).Margin = new Thickness(0, 8, 0, 0);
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
                return save;
            }
            case "Button":
            {
                // #305: Reset to driver defaults: a quiet button (no fill), 44 px.
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
                content.Children.Add(Label(row.Label, LabelSize, Text2, FontWeights.Normal));
                var button = GameBarButton(content);
                button.Height = 44;
                button.Background = new SolidColorBrush(Colors.Transparent);
                button.Margin = new Thickness(0, 8, 0, 0);
                return button;
            }
            case "Link":
            {
                var link = new Grid { Height = RowHeight, Padding = new Thickness(12, 0, 12, 0), Background = new SolidColorBrush(Colors.Transparent), CornerRadius = new CornerRadius(8) };
                link.Children.Add(Label(row.Label, LabelSize, Text2, FontWeights.Normal));
                var arrow = Label(row.Value, LabelSize, Text3, FontWeights.Normal);
                arrow.HorizontalAlignment = HorizontalAlignment.Right;
                link.Children.Add(arrow);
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

    /// <summary>
    /// #240: a row as a real focus target: a Button (no look of its own) around the drawn row. A and a tap press it
    /// through Click; the row's own keys are handled in <see cref="OnRowKeyDown"/>.
    /// </summary>
    private Button AddTarget(string id, FrameworkElement visual, Action press, WidgetRowView? row = null, bool addToBody = true)
    {
        var button = new Button
        {
            Template = PlainButton.Value, Content = visual, IsTabStop = true, UseSystemFocusVisuals = false,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Colors.Transparent),
        };
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(button, row is null ? id : $"{row.Label}: {row.Value}");
        button.Click += (_, _) =>
        {
            if (_holdKeyed) return; // the hold-to-turn-on row acts on the hold, not the click
            WidgetLog.Write($"A on {id}");
            if (row is { HoldToTurnOn: true }) return;
            press();
        };
        button.GotFocus += (_, _) => { _focusId = id; _focus = _targets.FindIndex(t => t.Button == button); RenderFocus(); };
        button.LostFocus += (_, _) => { CancelHold(); RenderFocus(); };
        button.AddHandler(PreviewKeyDownEvent, new KeyEventHandler((_, e) => OnRowKeyDown(id, row, e)), true);
        button.AddHandler(PreviewKeyUpEvent, new KeyEventHandler((_, e) => OnRowKeyUp(row, e)), true);
        if (row is { HoldToTurnOn: true })
        {
            // Touch: held on the row, as A is (#135).
            button.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => StartHold()), true);
            button.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => CancelHold()), true);
            button.AddHandler(PointerExitedEvent, new PointerEventHandler((_, _) => CancelHold()), true);
        }
        _targets.Add(new Target(id, button, visual, press, row));
        if (addToBody) _body.Children.Add(button);
        return button;
    }

    /// <summary>A Button template that draws nothing but its content: the row draws its own fill and outline (#220).</summary>
    private static readonly Lazy<ControlTemplate> PlainButton = new(() => (ControlTemplate)XamlReader.Load(
        "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"Button\">" +
        "<ContentPresenter Content=\"{TemplateBinding Content}\" HorizontalAlignment=\"Stretch\" VerticalAlignment=\"Stretch\" /></ControlTemplate>"));

    private void RenderFocus()
    {
        for (var i = 0; i < _targets.Count; i++)
        {
            var element = _targets[i].Visual;
            var focused = _targets[i].Button.FocusState != FocusState.Unfocused;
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
            if (focused) _targets[i].Button.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = true });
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
            AddTarget("play:" + id, item, () => Play(id));
        }
    }

    // ---- #304: tabs; #305: the Image tab ----

    private const string TabsId = "tabs", ImageTab = "image", AmdnrTab = "amdnr";
    /// <summary>Where focus goes once the broker shows the new tab.</summary>
    private string? _tabFocus;
    /// <summary>The tab a finger went down on, for the tab row's Click.</summary>
    private string? _tabTouched;

    private string? FirstRowId(WidgetView view) =>
        view.Tab == ImageTab ? view.ImageRows.FirstOrDefault()?.Id
        : view.Tab == AmdnrTab ? (view.AmdnrRows.FirstOrDefault(r => !r.ReadOnly) ?? view.AmdnrRows.FirstOrDefault())?.Id
        : FrameGenId;

    /// <summary>The tab row: LT · pills · RT. The active tab is a white pill with dark text.</summary>
    private void AddTabs(IReadOnlyList<WidgetTabView> tabs, string active)
    {
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(TriggerGlyph("LT"));
        var pills = new Grid { ColumnSpacing = 4 };
        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var selected = tab.Id == active;
            // #341: each pill as wide as its name needs (by length), so every name fits on one line at 464 epx.
            pills.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tab.Label.Length + 4, GridUnitType.Star) });
            var pill = new Border
            {
                Height = 36, CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(selected ? Text : Raised),
                Child = new TextBlock
                {
                    Text = tab.Label, FontFamily = Inter, FontSize = BodySize, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = new SolidColorBrush(selected ? Panel : Text2), TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            var id = tab.Id;
            pill.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => _tabTouched = id), true);
            Grid.SetColumn(pill, i);
            pills.Children.Add(pill);
        }
        Grid.SetColumn(pills, 1);
        line.Children.Add(pills);
        var rt = TriggerGlyph("RT");
        Grid.SetColumn(rt, 2);
        line.Children.Add(rt);
        var row = new Border { Padding = new Thickness(4), CornerRadius = new CornerRadius(22), Child = line };
        // A on the tab row (or a tap) opens the tab tapped, else the next one.
        AddTarget(TabsId, row, () =>
        {
            var touched = _tabTouched;
            _tabTouched = null;
            if (touched is not null && touched != _view?.Tab) SendTab(touched, stayOnTabs: true);
            else if (touched is null) SwitchTab(1, stayOnTabs: true, wrap: true);
        });
    }

    private FrameworkElement TriggerGlyph(string trigger) => new Border
    {
        Height = 24, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Raised),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = trigger, FontFamily = Inter, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Text), VerticalAlignment = VerticalAlignment.Center },
    };

    private void SwitchTab(int direction, bool stayOnTabs, bool wrap = false)
    {
        if (_view?.Tabs is not { Count: > 1 } tabs) return;
        var current = _view.Tab;
        var i = Math.Max(0, tabs.ToList().FindIndex(t => t.Id == current));
        var next = wrap ? (i + direction + tabs.Count) % tabs.Count : Math.Clamp(i + direction, 0, tabs.Count - 1);
        if (next == i) return;
        SendTab(tabs[next].Id, stayOnTabs);
    }

    private void SendTab(string tab, bool stayOnTabs)
    {
        WidgetLog.Write($"Tab {tab}");
        _tabFocus = stayOnTabs ? TabsId : null;
        _ = _app.SendAsync(WidgetProtocol.Tab, action: tab);
    }

    /// <summary>#305: the Image tab: one line, Colour and Sharpening groups, the double-sharpening note, Reset.</summary>
    private void AddImage(WidgetView view)
    {
        if (view.ImageTopLine is { } top)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(Symbol("\uE790")); // colour
            line.Children.Add(new TextBlock
            {
                Text = top, FontFamily = Inter, FontSize = CaptionSize, Foreground = new SolidColorBrush(Text3),
                TextWrapping = TextWrapping.WrapWholeWords, VerticalAlignment = VerticalAlignment.Center,
            });
            _body.Children.Add(line);
        }
        string? group = null;
        foreach (var row in view.ImageRows)
        {
            if (row.Group is { } g && g != group)
            {
                group = g;
                _body.Children.Add(new TextBlock
                {
                    Text = g, FontFamily = Inter, FontSize = CaptionSize, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Text3), Margin = new Thickness(0, 8, 0, -8),
                });
            }
            AddTarget(row.Id, RowElement(row), () => Press(row), row);
            if (row.Id == "img:sharpening" && view.ImageNote is { } note) _body.Children.Add(AmberNote(note, Amber));
        }
        if (view.ImageError is { } error) _body.Children.Add(AmberNote(error, Error));
    }

    /// <summary>#340: the AMDNR tab: title and credit, the amber risk note (always, above any action), status, actions.</summary>
    private void AddAmdnr(WidgetView view)
    {
        if (view.AmdnrTitle is { } title)
        {
            var heading = new StackPanel { Spacing = 2 };
            heading.Children.Add(Label(title, LabelSize, Text, FontWeights.SemiBold));
            if (view.AmdnrCredit is { } credit) heading.Children.Add(Label(credit, CaptionSize, Text3, FontWeights.Normal));
            _body.Children.Add(heading);
        }
        foreach (var note in view.AmdnrNotes) _body.Children.Add(AmberNote(note, Amber));
        string? group = null;
        foreach (var row in view.AmdnrRows)
        {
            if (row.Group is { } g && g != group)
            {
                group = g;
                _body.Children.Add(new TextBlock
                {
                    Text = g, FontFamily = Inter, FontSize = CaptionSize, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Text3), Margin = new Thickness(0, 8, 0, -8),
                });
            }
            AddTarget(row.Id, RowElement(row), () => Press(row), row);
            // The actions' help is always shown: where the launcher opens, when the keys are sent.
            if (!row.ReadOnly && row.Help is { Length: > 0 } help)
                _body.Children.Add(new TextBlock
                {
                    Text = help, FontFamily = Inter, FontSize = CaptionSize, Foreground = new SolidColorBrush(Text3),
                    TextWrapping = TextWrapping.WrapWholeWords, Margin = new Thickness(12, -4, 12, 0),
                });
        }
    }

    private UIElement AmberNote(string text, Color accent)
    {
        var line = new Grid { ColumnSpacing = 10 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(accent), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 0, 0) });
        var words = new TextBlock
        {
            Text = text, FontFamily = Inter, FontSize = CaptionSize, LineHeight = CaptionSize * 1.35,
            Foreground = new SolidColorBrush(Text2), TextWrapping = TextWrapping.WrapWholeWords,
        };
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        return new Border
        {
            Padding = new Thickness(12, 10, 12, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(accent), Background = new SolidColorBrush(Row), Child = line,
        };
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

    // ---- Input (#240): rows are Buttons; B, LB and RB stay with Game Bar. ----

    private WidgetRowView? FocusedRow() =>
        _focusId is { } id ? _view?.Rows.Concat(_view.ImageRows).Concat(_view.AmdnrRows).FirstOrDefault(r => r.Id == id) : null;

    /// <summary>Game Bar is open with the widget showing. Set by App: opening puts focus back on the row it was on.</summary>
    public bool GameBarOpen
    {
        get => _gameBarOpen;
        set
        {
            if (value && !_gameBarOpen) FocusRow(_focusId);
            _gameBarOpen = value;
            UpdatePadTimer(); // #365: PlayStation controllers are read only while Game Bar is in front
        }
    }

    private bool _gameBarOpen;

    /// <summary>Gives a row keyboard focus (Frame generation if <paramref name="id"/> isn't there).</summary>
    private void FocusRow(string? id)
    {
        var target = _targets.FirstOrDefault(t => t.Id == id) ?? _targets.FirstOrDefault(t => t.Id == FrameGenId) ?? _targets.FirstOrDefault();
        target?.Button.Focus(FocusState.Keyboard);
    }

    private static bool IsUp(VirtualKey k) => k is VirtualKey.GamepadDPadUp or VirtualKey.GamepadLeftThumbstickUp or VirtualKey.Up;
    private static bool IsDown(VirtualKey k) => k is VirtualKey.GamepadDPadDown or VirtualKey.GamepadLeftThumbstickDown or VirtualKey.Down;
    private static bool IsLeft(VirtualKey k) => k is VirtualKey.GamepadDPadLeft or VirtualKey.GamepadLeftThumbstickLeft or VirtualKey.Left;
    private static bool IsRight(VirtualKey k) => k is VirtualKey.GamepadDPadRight or VirtualKey.GamepadLeftThumbstickRight or VirtualKey.Right;
    private static bool IsA(VirtualKey k) => k is VirtualKey.GamepadA or VirtualKey.Enter or VirtualKey.Space;

    /// <summary>
    /// A row's own keys: Up/Down to the row above or below (Up from the top row is left to Game Bar, Down stops at the
    /// last row), Left/Right change the value and never move focus sideways, A held on the anti-cheat row.
    /// </summary>
    private void OnRowKeyDown(string id, WidgetRowView? row, KeyRoutedEventArgs e)
    {
        var first = !e.KeyStatus.WasKeyDown;
        if (first) WidgetLog.Write($"Key {e.OriginalKey} on {id} ({_view?.State ?? "no view"})"); // #203: did the key arrive at all
        if (RowKey(id, row, e.OriginalKey, first)) e.Handled = true;
    }

    /// <summary>A row's key, from XAML or (#365) a PlayStation controller. True when the widget handled it.</summary>
    private bool RowKey(string id, WidgetRowView? row, VirtualKey key, bool first)
    {
        var index = _targets.FindIndex(t => t.Id == id);
        if (id == TabsId && (IsLeft(key) || IsRight(key)))
        {
            // #304: Left/Right on the tab row switch tabs; focus stays on the tab row.
            if (first) SwitchTab(IsLeft(key) ? -1 : 1, stayOnTabs: true);
            return true;
        }
        if (IsUp(key))
        {
            if (index <= 0) return false; // the top row: Game Bar's header is above
            _targets[index - 1].Button.Focus(FocusState.Keyboard);
            return true;
        }
        if (IsDown(key))
        {
            if (index >= 0 && index < _targets.Count - 1) _targets[index + 1].Button.Focus(FocusState.Keyboard);
            return true; // the last row: stay
        }
        if (IsLeft(key) || IsRight(key))
        {
            Adjust(row, IsLeft(key) ? -1 : 1);
            return true;
        }
        if (IsA(key) && row is { HoldToTurnOn: true, ReadOnly: false })
        {
            if (first) { _holdKeyed = true; StartHold(); }
            return true; // no Click: the hold acts
        }
        return false;
    }

    private void OnRowKeyUp(WidgetRowView? row, KeyRoutedEventArgs e)
    {
        if (RowKeyUp(row, e.OriginalKey)) e.Handled = true;
    }

    private bool RowKeyUp(WidgetRowView? row, VirtualKey key)
    {
        if (!IsA(key) || row is not { HoldToTurnOn: true }) return false;
        CancelHold();
        _holdKeyed = false;
        return true;
    }

    /// <summary>A is down on the hold row: its Click (on release) doesn't act.</summary>
    private bool _holdKeyed;

    /// <summary>X saves (or runs an X action), Y undoes: from whichever row has focus.</summary>
    private void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.KeyStatus.WasKeyDown) return;
        if (PageKey(e.OriginalKey)) e.Handled = true;
    }

    /// <summary>X, Y, LT and RT from any row, from XAML or (#365) a PlayStation controller. True when handled.</summary>
    private bool PageKey(VirtualKey key)
    {
        if (key is VirtualKey.GamepadLeftTrigger or VirtualKey.GamepadRightTrigger)
        {
            // #304: LT/RT switch tabs from any row (LB/RB stay with Game Bar).
            if (_view?.Tabs is not { Count: > 1 }) return false;
            SwitchTab(key == VirtualKey.GamepadLeftTrigger ? -1 : 1, stayOnTabs: false);
            return true;
        }
        // #304: Save (X) and undo (Y) belong to the Lossless Scaling tab only.
        if (_view?.Tab is ImageTab or AmdnrTab) return false;
        switch (key)
        {
            case VirtualKey.GamepadX or VirtualKey.X:
                WidgetLog.Write($"X on {_focusId ?? "nothing"}");
                if (_view is { Action: { } a, ActionButton: "X" }) RunAction(a);
                else if (_view is { ShowsControls: true, ReadOnly: false }) _ = _app.SendAsync(WidgetProtocol.Save);
                else return false;
                return true;
            case VirtualKey.GamepadY or VirtualKey.Y:
                WidgetLog.Write($"Y on {_focusId ?? "nothing"}");
                if (_view is { ShowsControls: true, HasChanges: true }) _ = _app.SendAsync(WidgetProtocol.Undo);
                else return false;
                return true;
            default:
                return false;
        }
    }

    private void Adjust(WidgetRowView? focused, int direction)
    {
        if (focused is not { ReadOnly: false, HoldToTurnOn: false } row)
        {
            WidgetLog.Write($"Left/Right: nothing to change on {_focusId ?? "nothing"} ({(focused is { ReadOnly: true } ? "read-only" : "not a value row")})");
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
        if (_holding) return;
        _holding = true;
        _holdStart = DateTime.UtcNow;
        _holdTimer.Start();
    }

    private void CancelHold()
    {
        _holding = false;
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
        _holding = false;
        _ = _app.SendAsync(WidgetProtocol.Hold, FocusedRow()?.Id);
    }

    private static DoubleCollection Dash(double length) => new() { length, 100 };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
