using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;

namespace GameAtlas.App.Controls;

/// <summary>
/// A side drawer (SteamOS-style): a header and a list of entries, sliding in from the left or right edge. Its button
/// hints are shown by MainWindow in a full-width bar that replaces the screen's own while the drawer is open (#19).
/// The slide is an implicit compositor animation on Translation (200 ms); once it has slid out the drawer is
/// collapsed, so nothing renders or runs while it's closed.
/// </summary>
public sealed partial class Drawer : UserControl
{
    private const double SlideMs = 200;
    private readonly bool _left;
    private readonly TextBlock _title;
    private readonly TextBlock _subtitle;
    private readonly Image _logo;
    private readonly FontIcon _backIcon;
    private readonly DispatcherQueueTimer _hideTimer;
    private string? _logoSource;

    public Drawer(bool left)
    {
        _left = left;
        HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Stretch;
        Width = 360;
        Visibility = Visibility.Collapsed;

        List = new OptionsList();
        List.UseCompactLayout();

        _title = TypeScale.Text("", TypeScale.TitleToken);
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _subtitle = TypeScale.Text("", TypeScale.SecondaryToken);
        _subtitle.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        _subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _subtitle.Visibility = Visibility.Collapsed;
        TypeScale.Tabular(_subtitle);
        TypeScale.Changed += () => { TypeScale.Style(_title, TypeScale.TitleToken); TypeScale.Style(_subtitle, TypeScale.SecondaryToken); };
        _logo = new Image { MaxHeight = 72, MaxWidth = 300, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        _backIcon = new FontIcon { Glyph = "", FontSize = 20, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        titleRow.Children.Add(_backIcon);
        titleRow.Children.Add(_title);
        var header = new StackPanel { Spacing = 6, Margin = new Thickness(24, 28, 24, 8) };
        header.Children.Add(_logo);
        header.Children.Add(titleRow);
        header.Children.Add(_subtitle);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(header);
        Grid.SetRow(List, 1);
        grid.Children.Add(List);
        // The full-width hint bar sits over the bottom of the drawer.
        Grid.SetRow(_footerSpace, 2);
        grid.Children.Add(_footerSpace);

        Content = new Border
        {
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xF5, 0x16, 0x19, 0x21)),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0),
            Child = grid,
        };

        Translation = Offscreen();
        TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(SlideMs) };
        _hideTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(SlideMs + 30);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => { if (!IsOpen) { Visibility = Visibility.Collapsed; SetLogo(null); } };
    }

    public OptionsList List { get; }

    public bool IsOpen { get; private set; }

    /// <summary>Sets the page: title (with a back arrow when it's a submenu), subtitle and optional logo.</summary>
    public void SetHeader(string title, string? subtitle = null, string? logo = null, bool submenu = false)
    {
        _title.Text = title;
        _subtitle.Text = subtitle ?? "";
        _subtitle.Visibility = string.IsNullOrEmpty(subtitle) ? Visibility.Collapsed : Visibility.Visible;
        _backIcon.Visibility = submenu ? Visibility.Visible : Visibility.Collapsed;
        if (logo != _logoSource || logo is null) _title.Visibility = Visibility.Visible;
        SetLogo(logo);
    }

    private readonly Border _footerSpace = new() { Height = 72 };

    /// <summary>What the buttons do in this drawer; shown in MainWindow's full-width bar.</summary>
    public (string Button, string Label)[] Hints { get; private set; } = [("B", "Back"), ("A", "Select")];

    public event Action? HintsChanged;

    public void SetHints(params (string Button, string Label)[] hints)
    {
        Hints = hints;
        HintsChanged?.Invoke();
    }

    public void Open(double width)
    {
        _hideTimer.Stop();
        Width = width;
        IsOpen = true;
        Visibility = Visibility.Visible;
        Translation = Vector3.Zero; // slides from where Close left it
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Translation = Offscreen();
        _hideTimer.Start();
    }

    private Vector3 Offscreen() => new((float)((_left ? -1 : 1) * (Width + 24)), 0, 0);

    private async void SetLogo(string? source)
    {
        if (source == _logoSource) return;
        _logoSource = source;
        _logo.Source = null;
        _logo.Visibility = Visibility.Collapsed;
        if (source is null) return;
        var image = await ImageLoader.LoadAsync(source, 300);
        if (image is null || _logoSource != source) return;
        _logo.Source = image;
        _logo.Visibility = Visibility.Visible;
        _title.Visibility = Visibility.Collapsed; // the logo is the title
        image.ImageFailed += (_, _) =>
        {
            if (_logoSource != source) return;
            _logo.Visibility = Visibility.Collapsed;
            _title.Visibility = Visibility.Visible;
        };
    }
}
