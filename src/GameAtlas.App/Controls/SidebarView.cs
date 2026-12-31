using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #382: the sidebar on every main page, always 128 px of icons: Home, Library, Apps and For You at
/// the top (LB and RB switch between them), then Wi-Fi, battery and the time (#473, to read only), Settings and the profile picture at the bottom, the current page on the accent. With the focus in it, one
/// icon has the white ring. No input is taken here but taps and clicks: MainWindow passes the rest on. Built in code.
/// </summary>
public sealed partial class SidebarView : UserControl
{
    private static readonly Color RestFill = Color.FromArgb(0xDB, 0x0E, 0x11, 0x19), FocusFill = Color.FromArgb(255, 0x22, 0x28, 0x36),
        Idle = Color.FromArgb(255, 0xAE, 0xB8, 0xC4);

    private readonly Border _panel = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _body = new();
    private readonly List<(Border Glow, Border Frame)> _frames = [];
    private readonly List<Button> _buttons = [];
    private double _scale = 1;
    private SidebarItem _current = SidebarItem.Home;
    private string _profileName = "Profile";
    private ImageSource? _picture;
    private int _unread;
    private IReadOnlyList<SidebarItem> _items = AppSidebar.Items([], []);

    /// <summary>#473: what the status shows. Battery is null without one; the names are what Narrator says.</summary>
    internal readonly record struct StatusFacts(string? Network, double NetworkOpacity, string NetworkName, string? Battery, string BatteryText, Brush? BatteryBrush,
        string BatteryName, string Time, string? Half);
    private StatusFacts? _status;
    private readonly Grid _middle = new();
    private static readonly Color StatusInk = Color.FromArgb(255, 0xE3, 0xE8, 0xEE);

    /// <summary>An item was tapped or clicked.</summary>
    public event Action<SidebarItem>? Chosen;
    /// <summary>The focus is in the sidebar.</summary>
    public bool IsOpen { get; private set; }
    /// <summary>The focused item while the focus is in the sidebar.</summary>
    public SidebarItem Focused { get; private set; }

    public SidebarView()
    {
        IsTabStop = false;
        _panel.Child = _body;
        Content = _panel;
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _body.RowDefinitions.Add(new RowDefinition());
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_middle, 1);
        _middle.SizeChanged += (_, _) => PlaceStatus();
        TypeScale.Changed += Build;
        Build();
    }

    public void SetScale(double scale)
    {
        if (Math.Abs(scale - _scale) < 0.001) return;
        _scale = scale;
        Build();
    }

    /// <summary>#457: the pages in the player's order, without the hidden ones.</summary>
    internal IReadOnlyList<SidebarItem> Items => _items;

    public void SetItems(IReadOnlyList<SidebarItem> items)
    {
        if (items.SequenceEqual(_items)) return;
        _items = items;
        if (!items.Contains(Focused)) Focused = SidebarItem.Home;
        Build();
    }

    public void SetCurrent(SidebarItem page)
    {
        if (page == _current) return;
        _current = page;
        Build();
    }

    public void SetProfile(string name, ImageSource? picture)
    {
        if (name == _profileName && ReferenceEquals(picture, _picture)) return;
        (_profileName, _picture) = (name, picture);
        Build();
    }

    /// <summary>#355: unread notifications, as a number on the picture; none at zero.</summary>
    public void SetUnread(int unread)
    {
        if (unread == _unread) return;
        _unread = unread;
        Build();
    }

    /// <summary>Takes the focus, on the current page's icon, or gives it back.</summary>
    public void Open(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        Focused = _items.Contains(_current) ? _current : SidebarItem.Home;
        Paint();
        if (open) Announce();
    }

    /// <summary>▲▼: false at either end.</summary>
    public bool Move(int by)
    {
        var next = AppSidebar.Move(_items, Focused, by);
        if (next == Focused) return false;
        Focused = next;
        Paint();
        Announce();
        return true;
    }

    private double K(double px) => Math.Round(px * _scale);

    private string Spoken(SidebarItem item) => item != SidebarItem.Profile ? AppSidebar.Name(item)
        : _unread > 0 ? $"{_profileName}, {GameAtlas.Core.Notifications.NoticeBadge.Spoken(_unread)}" : _profileName;

    /// <summary>The focus here isn't a XAML focus, so Narrator is told the item's name as it moves.</summary>
    private void Announce() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        try
        {
            if (!IsOpen || !IsLoaded) return;
            var button = _buttons[_items.ToList().IndexOf(Focused)];
            var peer = FrameworkElementAutomationPeer.FromElement(button) ?? FrameworkElementAutomationPeer.CreatePeerForElement(button);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, Spoken(Focused), "GameAtlasSidebar");
        }
        catch (Exception ex) { CrashLog.Write("Sidebar", ex); }
    });

    private void Build()
    {
        _body.Children.Clear();
        _frames.Clear();
        _buttons.Clear();
        _panel.Width = K(AppSidebar.Width);
        _panel.CornerRadius = new CornerRadius(K(22));
        _panel.Background = new SolidColorBrush(RestFill);
        _panel.Padding = new Thickness(0, K(AppSidebar.Padding), 0, K(AppSidebar.Padding));
        var top = new StackPanel { Spacing = K(AppSidebar.Gap) };
        var bottom = new StackPanel { Spacing = K(AppSidebar.Gap) };
        Grid.SetRow(bottom, 2);
        var pages = _items.Count - AppSidebar.BottomItems;
        for (var i = 0; i < _items.Count; i++)
        {
            (i < pages ? top : bottom).Children.Add(Entry(_items[i]));
        }
        _body.Children.Add(top);
        _body.Children.Add(_middle);
        _body.Children.Add(bottom);
        PlaceStatus();
        Paint();
    }

    internal void SetStatus(StatusFacts status)
    {
        if (status == _status) return;
        _status = status;
        PlaceStatus();
    }

    /// <summary>
    /// #473: above Settings, in the room between the pages and it. Too tall: the percentage goes, then AM or PM, and if that isn't enough all of it, so it
    /// never covers an icon.
    /// </summary>
    private void PlaceStatus()
    {
        _middle.Children.Clear();
        if (_status is not { } s || _middle.ActualHeight <= 0) return;
        foreach (var (percent, half) in new[] { (true, true), (false, true), (false, false) })
        {
            var block = Status(s, percent, half);
            block.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            if (block.DesiredSize.Height > _middle.ActualHeight) continue;
            _middle.Children.Add(block);
            return;
        }
    }

    private StackPanel Status(StatusFacts s, bool percent, bool half)
    {
        var block = new StackPanel { Spacing = K(28), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, K(12), 0, K(20)), IsHitTestVisible = false };
        void Add(string id, string name, params FrameworkElement[] parts)
        {
            var group = new StackPanel { Spacing = K(12) };
            foreach (var p in parts) group.Children.Add(p);
            AutomationProperties.SetAutomationId(group, id);
            AutomationProperties.SetName(group, name);
            block.Children.Add(group);
        }
        if (s.Network is { } network) Add("SidebarNetwork", s.NetworkName, StatusIcon(network, 40, 0, new SolidColorBrush(StatusInk), s.NetworkOpacity));
        if (s.Battery is { } battery)
        {
            var ink = s.BatteryBrush ?? new SolidColorBrush(StatusInk);
            var icon = StatusIcon(battery, 52, 12, ink, 1); // the battery is half as high as its square
            if (percent) Add("SidebarBattery", s.BatteryName, icon, StatusWords(s.BatteryText, 28, ink));
            else Add("SidebarBattery", s.BatteryName, icon);
        }
        var time = StatusWords(s.Time, 32, new SolidColorBrush(StatusInk));
        var spoken = $"{s.Time} {s.Half}".TrimEnd();
        if (half && s.Half is { } h) Add("SidebarClock", spoken, time, StatusWords(h, 28, new SolidColorBrush(StatusInk)));
        else Add("SidebarClock", spoken, time);
        return block;
    }

    private FontIcon StatusIcon(string glyph, double size, double trim, Brush ink, double opacity)
    {
        var icon = new FontIcon
        {
            Glyph = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = K(size), Foreground = ink, Opacity = opacity,
            Margin = new Thickness(0, -K(trim), 0, -K(trim)), HorizontalAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    /// <summary>One line, smaller only if it's wider than the sidebar ("12:45" with 150 % text).</summary>
    private Viewbox StatusWords(string text, double size, Brush ink)
    {
        var words = new TextBlock
        {
            Text = text, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(size * PageLayout.Scale), Foreground = ink, TextLineBounds = TextLineBounds.Tight,
        };
        TypeScale.Tabular(words);
        AutomationProperties.SetAccessibilityView(words, AccessibilityView.Raw);
        return new Viewbox { Child = words, StretchDirection = StretchDirection.DownOnly, MaxWidth = K(AppSidebar.Width - 12), HorizontalAlignment = HorizontalAlignment.Center };
    }

    private FrameworkElement Entry(SidebarItem item)
    {
        var size = K(AppSidebar.Item);
        var on = item == _current;
        var ink = new SolidColorBrush(on ? Accent.Ink : Idle);
        FrameworkElement icon = item == SidebarItem.Profile ? Picture() : new FontIcon
        {
            Glyph = item switch
            {
                SidebarItem.Home => "\uE80F",
                SidebarItem.Library => "\uE8F1",
                SidebarItem.Apps => "\uE71D",
                SidebarItem.ForYou => "\uE734",
                _ => "\uE713",
            },
            FontSize = K(AppSidebar.Icon), Foreground = ink,
        };
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        // The white ring with the accent's glow round it, clear until the row has the focus; its room is in the 96 px.
        var frame = new Border { Child = icon, CornerRadius = new CornerRadius(K(18)), BorderThickness = new Thickness(3) };
        var glow = new Border { Child = frame, CornerRadius = new CornerRadius(K(18) + 4), BorderThickness = new Thickness(4), Width = size, Height = size };
        _frames.Add((glow, frame));

        // A real button, so Narrator finds it by name and touch or a click presses it; it never takes the keyboard focus.
        var button = new Button
        {
            Content = glow, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent), CornerRadius = new CornerRadius(K(18)),
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetAutomationId(button, "Sidebar" + item);
        AutomationProperties.SetName(button, on ? $"{Spoken(item)}, current page" : Spoken(item));
        ToolTipService.SetToolTip(button, item == SidebarItem.Profile ? _profileName : AppSidebar.Name(item));
        _buttons.Add(button);
        button.Click += (_, _) => Chosen?.Invoke(item);
        return button;
    }

    /// <summary>The profile picture (#84), or the blank user, with the unread number at its top right (#355).</summary>
    private Grid Picture()
    {
        var size = K(56);
        var face = new Grid();
        face.Children.Add(BlankUser.Create(size));
        if (_picture is not null) face.Children.Add(new Image { Source = _picture, Stretch = Stretch.UniformToFill });
        var box = new Grid { Width = size, Height = size };
        box.Children.Add(new Border { Child = face, Width = size, Height = size, CornerRadius = new CornerRadius(size / 2) });
        if (_unread > 0)
            box.Children.Add(new Border
            {
                MinWidth = K(34), Height = K(34), Padding = new Thickness(K(7), 0, K(7), 0), CornerRadius = new CornerRadius(K(17)),
                BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)),
                Background = new SolidColorBrush(Accent.Fill), Margin = new Thickness(0, -K(4), -K(6), 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Child = PadGlyph.Centre(new TextBlock
                {
                    Text = GameAtlas.Core.Notifications.NoticeBadge.Text(_unread), FontFamily = TypeScale.UiFont, FontSize = TypeScale.Smallest,
                    Foreground = new SolidColorBrush(Accent.Ink),
                }),
            });
        return box;
    }

    private void Paint()
    {
        for (var i = 0; i < _frames.Count; i++)
        {
            var (glow, frame) = _frames[i];
            var item = _items[i];
            var focused = IsOpen && item == Focused;
            var on = item == _current;
            frame.BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent);
            glow.BorderBrush = new SolidColorBrush(focused ? Accent.FillAt(0x73) : Colors.Transparent);
            frame.Background = new SolidColorBrush(on ? Accent.Fill : focused ? FocusFill : Colors.Transparent);
        }
    }
}
