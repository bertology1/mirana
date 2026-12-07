using System.Numerics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;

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
    private static readonly Windows.UI.Color Background14 = Windows.UI.Color.FromArgb(0xFF, 0x14, 0x17, 0x1E);
    private readonly StackPanel _header;
    private readonly GameArtHeader _art;
    private readonly bool _left;
    private readonly TextBlock _title;
    private readonly TextBlock _subtitle;
    private readonly StackPanel _subtitleRow;
    private readonly ContentControl _storeLogo = new() { IsTabStop = false, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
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
        _overline = TypeScale.Text("", TypeScale.OverlineToken);
        _overline.Visibility = Visibility.Collapsed;
        _footer = TypeScale.Text("", TypeScale.SecondaryToken);
        _footer.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        _footer.Margin = new Thickness(28, 4, 28, 8);
        _footer.Visibility = Visibility.Collapsed;
        TypeScale.Changed += () => { TypeScale.Style(_overline, TypeScale.OverlineToken); TypeScale.Style(_footer, TypeScale.SecondaryToken); };
        var header = new StackPanel { Spacing = 6, Margin = new Thickness(28, 28, 28, 8) };
        header.Children.Add(_overline);
        header.Children.Add(_logo);
        header.Children.Add(titleRow);
        _subtitleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _subtitleRow.Children.Add(_storeLogo);
        _subtitleRow.Children.Add(_subtitle);
        header.Children.Add(_subtitleRow);

        _header = header;
        _art = new GameArtHeader(Background14) { Visibility = Visibility.Collapsed };
        var top = new Grid();
        top.Children.Add(header);
        top.Children.Add(_art);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(top);
        Grid.SetRow(List, 1);
        grid.Children.Add(List);
        // A footer line (the version in the Device drawer), then room for the full-width hint bar over the bottom.
        var bottom = new StackPanel();
        bottom.Children.Add(_footer);
        bottom.Children.Add(_footerSpace);
        Grid.SetRow(bottom, 2);
        grid.Children.Add(bottom);

        Content = new Border
        {
            Background = new SolidColorBrush(Background14),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0),
            Child = grid,
        };

        // #25: slides 32 px and fades over 200 ms (instant with Reduce motion).
        Translation = Offscreen();
        Opacity = 0;
        TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(SlideMs) };
        OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(SlideMs) };
        _hideTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(SlideMs + 30);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => { if (!IsOpen) { Visibility = Visibility.Collapsed; SetLogo(null); } };
    }

    public OptionsList List { get; }

    public bool IsOpen { get; private set; }

    private readonly TextBlock _overline;
    private readonly TextBlock _footer;

    /// <summary>A line at the bottom of the drawer (e.g. "Game Atlas v0.4.0 · test build"); null hides it.</summary>
    public void SetFooter(string? text)
    {
        _footer.Text = text ?? "";
        _footer.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// A game drawer page (#118): the game's art header (overline, logo or title, store logo and hours played) in place
    /// of the plain header. Submenus keep the same art, with a back arrow beside the overline.
    /// </summary>
    public void SetGameHeader(Game game, string overline, bool submenu = false)
    {
        _header.Visibility = Visibility.Collapsed;
        _art.Visibility = Visibility.Visible;
        _art.SetOverline(overline, submenu);
        _art.SetMeta(GameArtHeader.Played(game));
        _art.Show(game);
    }

    /// <summary>Sets the page: an overline (e.g. GAME OPTIONS), title (with a back arrow when it's a submenu), subtitle and optional logo.</summary>
    public void SetHeader(string title, string? subtitle = null, string? logo = null, bool submenu = false, string? overline = null, StoreId? store = null)
    {
        _header.Visibility = Visibility.Visible;
        _art.Visibility = Visibility.Collapsed;
        _storeLogo.Content = store is { } s ? StoreIcons.Logo(s, TypeScale.Scaled(24)) : null;
        _storeLogo.Visibility = store is null ? Visibility.Collapsed : Visibility.Visible;
        _overline.Text = overline?.ToUpperInvariant() ?? "";
        _overline.Visibility = string.IsNullOrEmpty(overline) ? Visibility.Collapsed : Visibility.Visible;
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
        Timing();
        Translation = Vector3.Zero; // slides from where Close left it
        Opacity = 1;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Timing();
        Translation = Offscreen();
        Opacity = 0;
        _hideTimer.Start();
    }

    private Vector3 Offscreen() => new((_left ? -1 : 1) * 32, 0, 0);

    private void Timing()
    {
        var d = Motion.Allowed ? TimeSpan.FromMilliseconds(SlideMs) : TimeSpan.FromMilliseconds(1);
        if (TranslationTransition is { } t) t.Duration = d;
        if (OpacityTransition is { } o) o.Duration = d;
    }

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
