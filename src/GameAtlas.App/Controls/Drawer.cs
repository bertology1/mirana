using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Ui;

namespace GameAtlas.App.Controls;

/// <summary>
/// A side drawer (SteamOS-style): a header (overline, title in Outfit 36, subtitle), a list of entries, an
/// optional footer and its own hints bar. It slides 32 px from its edge while fading (200 ms, #25); once closed
/// it is collapsed, so nothing renders or runs while it's shut.
/// </summary>
public sealed partial class Drawer : UserControl
{
    private static readonly Windows.UI.Color Surface = Windows.UI.Color.FromArgb(0xFA, 0x10, 0x16, 0x1E);
    private readonly bool _left;
    private readonly TextBlock _overline;
    private readonly TextBlock _title;
    private readonly TextBlock _subtitle;
    private readonly TextBlock _footer;
    private readonly FontIcon _backIcon;
    private readonly HintsBar _hints;
    private readonly DispatcherQueueTimer _hideTimer;

    public Drawer(bool left)
    {
        _left = left;
        HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Stretch;
        Width = 480;
        Visibility = Visibility.Collapsed;

        List = new OptionsList();
        List.UseCompactLayout();
        List.SetFadeColor(Surface);

        _overline = new TextBlock
        {
            CharacterSpacing = 140,
            FontWeight = FontWeights.SemiBold,
            Foreground = UiStyle.Brush("OverlineBrush"),
            Visibility = Visibility.Collapsed,
        };
        _title = new TextBlock
        {
            FontFamily = UiStyle.DisplayFont,
            FontWeight = FontWeights.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
            TextWrapping = TextWrapping.Wrap,
        };
        _subtitle = new TextBlock
        {
            Foreground = UiStyle.Brush("TextSecondaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = Visibility.Collapsed,
        };
        _backIcon = new FontIcon { Glyph = "", FontSize = 20, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        titleRow.Children.Add(_backIcon);
        titleRow.Children.Add(_title);
        var header = new StackPanel { Spacing = 4, Margin = new Thickness(28, 32, 28, 12) };
        header.Children.Add(_overline);
        header.Children.Add(titleRow);
        header.Children.Add(_subtitle);

        _footer = new TextBlock
        {
            Foreground = UiStyle.Brush("OverlineBrush"),
            Margin = new Thickness(28, 4, 28, 12),
            Visibility = Visibility.Collapsed,
        };

        _hints = new HintsBar();
        _hints.SetHints(("B", "Back"), ("A", "Select"));

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(header);
        Grid.SetRow(List, 1);
        grid.Children.Add(List);
        Grid.SetRow(_footer, 2);
        grid.Children.Add(_footer);
        Grid.SetRow(_hints, 3);
        grid.Children.Add(_hints);

        Content = new Border
        {
            Background = new SolidColorBrush(Surface),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0),
            Child = grid,
        };
        ApplyStyle();

        _hideTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => { if (!IsOpen) Visibility = Visibility.Collapsed; };
    }

    public OptionsList List { get; }

    public bool IsOpen { get; private set; }

    /// <summary>Text size changed.</summary>
    public void ApplyStyle()
    {
        _overline.FontSize = UiStyle.Size(TextRole.Overline);
        _title.FontSize = UiStyle.Size(TextRole.Title);
        _subtitle.FontSize = UiStyle.Size(TextRole.Secondary);
        _footer.FontSize = UiStyle.Size(TextRole.Overline);
        _hints.Refresh();
    }

    /// <summary>Sets the page: overline, title (with a back arrow when it's a submenu) and subtitle.</summary>
    public void SetHeader(string title, string? subtitle = null, string? overline = null, bool submenu = false)
    {
        _title.Text = title;
        Set(_subtitle, subtitle);
        Set(_overline, overline?.ToUpperInvariant());
        _backIcon.Visibility = submenu ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Small text at the bottom (the app version in the Device drawer).</summary>
    public void SetFooter(string? text) => Set(_footer, text);

    private static void Set(TextBlock block, string? text)
    {
        block.Text = text ?? "";
        block.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetHints(params (string Button, string Label)[] hints) => _hints.SetHints(hints);

    public void Open(double width)
    {
        _hideTimer.Stop();
        Width = width;
        if (IsOpen) return;
        IsOpen = true;
        Visibility = Visibility.Visible;
        Anim.SlideIn(this, Offset(), Motion.Drawer);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Anim.SlideOut(this, Offset(), Motion.Drawer);
        _hideTimer.Interval = TimeSpan.FromMilliseconds(Motion.Drawer + 30);
        _hideTimer.Start();
    }

    private Vector3 Offset() => new((_left ? -1 : 1) * Motion.DrawerSlide, 0, 0);
}
