using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Navigation;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// #382: the sidebar on every main page. At rest it's 128 px of icons: Home, Library, Apps and For You between the
/// LB and RB glyphs, then Settings and the profile picture at the bottom, the current page on the accent. Open it's
/// 360 px over the dimmed page, with names. No input is taken here but taps and clicks: MainWindow passes the rest on.
/// Built in code.
/// </summary>
public sealed partial class SidebarView : UserControl
{
    public static readonly TimeSpan OpenTime = TimeSpan.FromMilliseconds(240);
    private static readonly Color RestFill = Color.FromArgb(0xDB, 0x0E, 0x11, 0x19), OpenFill = Color.FromArgb(255, 0x15, 0x1A, 0x25),
        FocusFill = Color.FromArgb(255, 0x22, 0x28, 0x36), Idle = Color.FromArgb(255, 0xAE, 0xB8, 0xC4), Bright = Color.FromArgb(255, 0xF4, 0xF7, 0xFA);

    private readonly Border _panel = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _body = new();
    private readonly List<(Border Glow, Border Frame)> _frames = [];
    private readonly List<Button> _buttons = [];
    private double _scale = 1;
    private SidebarItem _current = SidebarItem.Home;
    private string _profileName = "Profile";
    private ImageSource? _picture;
    private int _unread;

    /// <summary>An item was tapped or clicked.</summary>
    public event Action<SidebarItem>? Chosen;
    /// <summary>The LB (−1) or RB (+1) glyph was tapped.</summary>
    public event Action<int>? StepRequested;

    public bool IsOpen { get; private set; }
    /// <summary>The focused item while the sidebar is open.</summary>
    public SidebarItem Focused { get; private set; }

    public SidebarView()
    {
        IsTabStop = false;
        _panel.Child = _body;
        Content = _panel;
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _body.RowDefinitions.Add(new RowDefinition());
        _body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TypeScale.Changed += Build;
        ControllerGlyphs.Changed += Build;
        Build();
    }

    public void SetScale(double scale)
    {
        if (Math.Abs(scale - _scale) < 0.001) return;
        _scale = scale;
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

    /// <summary>Opens on the current page, or goes back to icons.</summary>
    public void Open(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        Focused = _current;
        Build();
        if (!open)
        {
            ElementCompositionPreview.GetElementVisual(_panel).Clip = null; // closed while still opening
            return;
        }
        Reveal();
        Announce();
    }

    /// <summary>▲▼: false at either end.</summary>
    public bool Move(int by)
    {
        var next = AppSidebar.Items[AppSidebar.Move((int)Focused, by)];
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
            var button = _buttons[(int)Focused];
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
        _panel.Width = K(IsOpen ? AppSidebar.OpenWidthFor(TypeScale.Factor) : AppSidebar.Width);
        _panel.CornerRadius = new CornerRadius(K(22));
        _panel.Background = new SolidColorBrush(IsOpen ? OpenFill : RestFill);
        // The icons keep their places as it opens: the same rows, and the room of the glyphs above and below the pages.
        _panel.Padding = new Thickness(IsOpen ? K(16) : 0, K(AppSidebar.Padding), IsOpen ? K(16) : 0, K(AppSidebar.Padding));
        var top = new StackPanel { Spacing = K(AppSidebar.Gap) };
        var bottom = new StackPanel { Spacing = K(AppSidebar.Gap) };
        Grid.SetRow(bottom, 2);
        top.Children.Add(StepGlyph("LB", -1));
        for (var i = 0; i < AppSidebar.Items.Count; i++)
        {
            var item = AppSidebar.Items[i];
            if (i == AppSidebar.TopItems) top.Children.Add(StepGlyph("RB", +1));
            (i < AppSidebar.TopItems ? top : bottom).Children.Add(Entry(item));
        }
        _body.Children.Add(top);
        _body.Children.Add(bottom);
        Paint();
    }

    private FrameworkElement StepGlyph(string button, int by)
    {
        var glyph = PadGlyph.Create(button);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        // Shrinks with the sidebar on a small window; big text never pushes the icons down.
        var box = new Viewbox { Child = glyph, Height = K(AppSidebar.Glyph), HorizontalAlignment = HorizontalAlignment.Center };
        if (IsOpen) { box.Opacity = 0; box.IsHitTestVisible = false; }
        box.Tapped += (_, e) => { e.Handled = true; StepRequested?.Invoke(by); };
        return box;
    }

    private FrameworkElement Entry(SidebarItem item)
    {
        var size = K(AppSidebar.Item);
        var on = item == _current;
        var ink = new SolidColorBrush(on ? Colors.White : Idle);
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
        FrameworkElement content;
        if (IsOpen)
        {
            var row = new Grid { ColumnSpacing = K(22), Padding = new Thickness(K(14), 0, K(14), 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(K(68)) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon);
            var name = new TextBlock
            {
                Text = AppSidebar.Name(item), FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(28 * Math.Clamp(_scale, 0.8, 1)),
                FontWeight = TypeScale.Weight(FontWeights.SemiBold), Foreground = new SolidColorBrush(on ? Colors.White : Bright),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            content = row;
        }
        else
        {
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            content = icon;
        }
        // The white ring with the accent's glow round it, clear until the row has the focus; its room is in the 96 px.
        var frame = new Border { Child = content, CornerRadius = new CornerRadius(K(18)), BorderThickness = new Thickness(3) };
        var glow = new Border { Child = frame, CornerRadius = new CornerRadius(K(18) + 4), BorderThickness = new Thickness(IsOpen ? 4 : 0), Height = size };
        if (!IsOpen) glow.Width = size;
        _frames.Add((glow, frame));

        // A real button, so Narrator finds it by name and touch or a click presses it; it never takes the keyboard focus.
        var button = new Button
        {
            Content = glow, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent), CornerRadius = new CornerRadius(K(18)),
            HorizontalAlignment = IsOpen ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            IsTabStop = false, AllowFocusOnInteraction = false,
        };
        AutomationProperties.SetAutomationId(button, "Sidebar" + item);
        AutomationProperties.SetName(button, on ? $"{Spoken(item)}, current page" : Spoken(item));
        if (!IsOpen) ToolTipService.SetToolTip(button, item == SidebarItem.Profile ? _profileName : AppSidebar.Name(item));
        _buttons.Add(button);
        button.Click += (_, _) => Chosen?.Invoke(item);
        return button;
    }

    /// <summary>The profile picture (#84), or the blank user, with the unread number at its top right (#355).</summary>
    private Grid Picture()
    {
        var size = K(IsOpen ? 52 : 64);
        var face = new Grid();
        face.Children.Add(BlankUser.Create(size));
        if (_picture is not null) face.Children.Add(new Image { Source = _picture, Stretch = Stretch.UniformToFill });
        var box = new Grid { Width = size, Height = size };
        box.Children.Add(new Border { Child = face, Width = size, Height = size, CornerRadius = new CornerRadius(size / 2) });
        if (_unread > 0)
            box.Children.Add(new Border
            {
                MinWidth = K(26), Height = K(26), Padding = new Thickness(K(6), 0, K(6), 0), CornerRadius = new CornerRadius(K(13)),
                BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)),
                Background = new SolidColorBrush(Accent.Fill), Margin = new Thickness(0, -K(4), -K(6), 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = GameAtlas.Core.Notifications.NoticeBadge.Text(_unread), FontFamily = TypeScale.UiFont, FontSize = Math.Max(11, K(15)),
                    FontWeight = TypeScale.Weight(FontWeights.Bold), Foreground = new SolidColorBrush(Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            });
        return box;
    }

    private void Paint()
    {
        for (var i = 0; i < _frames.Count; i++)
        {
            var (glow, frame) = _frames[i];
            var item = AppSidebar.Items[i];
            var focused = IsOpen && item == Focused;
            var on = item == _current;
            frame.BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent);
            glow.BorderBrush = new SolidColorBrush(focused ? Accent.FillAt(0x73) : Colors.Transparent);
            frame.Background = new SolidColorBrush(on ? Accent.Fill : focused ? FocusFill : Colors.Transparent);
        }
    }

    /// <summary>240 ms ease-out: the open sidebar is uncovered from the resting width; at once with Reduce motion.</summary>
    private void Reveal()
    {
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(_panel);
            visual.Clip = null;
            if (!Motion.Allowed) return;
            var c = visual.Compositor;
            var clip = c.CreateInsetClip();
            visual.Clip = clip;
            var wipe = c.CreateScalarKeyFrameAnimation();
            wipe.InsertKeyFrame(0f, (float)(_panel.Width - K(AppSidebar.Width)));
            wipe.InsertKeyFrame(1f, 0f, Motion.Ease(c));
            wipe.Duration = OpenTime;
            clip.StartAnimation("RightInset", wipe);
        }
        catch (Exception ex) { CrashLog.Write("Sidebar", ex); } // cosmetic only
    }
}
