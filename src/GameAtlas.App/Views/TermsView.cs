using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.Core.Share;
using GameAtlas.Core.Terms;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #261: the first-run screen. The Beta Terms in four cards, an "I agree" box (unticked, focused first) and Let's go,
/// which works only once the box is ticked. Y reads the full terms (with a QR code for a phone), B quits without
/// agreeing. Full screen, over everything; shown once.
/// </summary>
public sealed partial class TermsView : UserControl, IInputView
{
    private static readonly Color Page = C(0x10131C), CardFill = C(0x161A25), BarFill = C(0x0A0C12), Text = C(0xF2F4F7),
        Text2 = C(0xC4CAD6), IconGrey = C(0x9AA3B2), OffFill = C(0x2A3142), OffText = C(0x8A93A3), OffGlyph = C(0x5A6375),
        Dark = C(0x10131C), YellowY = C(0xE0B23B), RedB = C(0xE5534B), GreenA = C(0x5DC21E);
    private const double Scroll = 120;

    private readonly Grid _root = new();
    private readonly TermsConsentModel _model = new(offerCrashReports: CrashReporter.CanSend);
    private ScrollViewer? _scroll;
    private bool _wide = true;

    /// <summary>The player agreed: save it and go on to Home.</summary>
    public event Action? Accepted;
    /// <summary>B: close Game Atlas without agreeing; the screen shows again next time.</summary>
    public event Action? QuitRequested;
    /// <summary>A sound for a move or a change (the window plays it).</summary>
    public event Action<UiSound>? Sound;

    public TermsView()
    {
        Content = _root;
        _root.Background = new SolidColorBrush(Page);
        TypeScale.Changed += Render;
        SizeChanged += (_, e) =>
        {
            var wide = e.NewSize.Width >= 1600 && e.NewSize.Height >= 960;
            if (wide == _wide) return;
            _wide = wide;
            Render();
        };
    }

    public void OnShown() => Render();

    /// <summary>The first-run answer to "Send crash reports automatically"; null when this build can't send them.</summary>
    public bool? CrashReportsAnswer => _model.CrashReportsAnswer;

    public void OnAction(GameAction action)
    {
        if (_model.Reading)
        {
            switch (action)
            {
                case GameAction.Up: ScrollBy(-Scroll); break;
                case GameAction.Down: ScrollBy(Scroll); break;
                case GameAction.LB or GameAction.LT: ScrollBy(-(_scroll?.ViewportHeight ?? 600) * 0.9); break;
                case GameAction.RB or GameAction.RT: ScrollBy((_scroll?.ViewportHeight ?? 600) * 0.9); break;
                case GameAction.B: _model.B(); Sound?.Invoke(UiSound.Back); Render(); break;
            }
            return;
        }
        switch (action)
        {
            case GameAction.A: Act(_model.A()); break;
            case GameAction.B: Act(_model.B()); break;
            case GameAction.Y: _model.Y(); Sound?.Invoke(UiSound.Open); Render(); break;
            case GameAction.Left: Move(_model.Left); break;
            case GameAction.Right: Move(_model.Right); break;
            // Up/Down move between the two boxes; otherwise the cards scroll if the screen is too small for them.
            case GameAction.Up: if (_model.Up()) Moved(); else ScrollBy(-Scroll); break;
            case GameAction.Down: if (_model.Down()) Moved(); else ScrollBy(Scroll); break;
        }
    }

    private void Move(Action move)
    {
        var before = _model.Focus;
        move();
        Sound?.Invoke(before == _model.Focus ? UiSound.Bump : UiSound.Move);
        Render();
    }

    private void Moved()
    {
        Sound?.Invoke(UiSound.Move);
        Render();
    }

    private void Act(TermsOutcome outcome)
    {
        switch (outcome)
        {
            case TermsOutcome.Accept: Accepted?.Invoke(); return;
            case TermsOutcome.Quit: QuitRequested?.Invoke(); return;
            default: Sound?.Invoke(UiSound.Confirm); Render(); return;
        }
    }

    private void ScrollBy(double dy)
    {
        if (_scroll is null) return;
        _scroll.ChangeView(null, Math.Clamp(_scroll.VerticalOffset + dy, 0, _scroll.ScrollableHeight), null);
    }

    private void Render()
    {
        var offset = _scroll?.VerticalOffset ?? 0;
        _root.Children.Clear();
        _root.RowDefinitions.Clear();
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var body = _model.Reading ? Reader() : Welcome();
        _root.Children.Add(body);
        var bar = _model.Reading ? ReaderBar() : AgreeBar();
        Grid.SetRow(bar, 1);
        _root.Children.Add(bar);
        if (_model.Reading) return;
        // Keep the cards where they were when the bar changes (ticking the box).
        _scroll?.ChangeView(null, offset, null, disableAnimation: true);
    }

    private Thickness Edge => _wide ? new Thickness(96, 56, 96, 0) : new Thickness(56, 32, 56, 0);

    // ---- The welcome: title, intro and the four cards --------------------------------------------------------------

    private FrameworkElement Welcome()
    {
        var grid = new Grid { Padding = Edge };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid();
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
        title.Children.Add(LogoTile());
        title.Children.Add(Heading(BetaTerms.Title, _wide ? 56 : 44));
        header.Children.Add(title);
        var beta = new Border
        {
            Padding = new Thickness(16, 8, 16, 8), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Accent.FillAt(46)),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Child = Words("Beta", 18, Accent.Line, FontWeights.SemiBold),
        };
        header.Children.Add(beta);
        grid.Children.Add(header);

        var intro = Paragraph(BetaTerms.Intro, 24, Text2);
        intro.Margin = new Thickness(0, 14, 0, 0);
        Grid.SetRow(intro, 1);
        grid.Children.Add(intro);

        var gap = _wide ? 28 : 20;
        var cards = new Grid { ColumnSpacing = gap, RowSpacing = gap, Margin = new Thickness(0, _wide ? 40 : 24, 0, _wide ? 36 : 24) };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        cards.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < BetaTerms.Cards.Count; i++)
        {
            var card = Card(BetaTerms.Cards[i]);
            Grid.SetColumn(card, i % 2);
            Grid.SetRow(card, i / 2);
            cards.Children.Add(card);
        }
        // On a small screen the cards keep their text size and scroll (Up/Down) instead of being cut off.
        _scroll = new ScrollViewer
        {
            Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Disabled,
            IsTabStop = false,
        };
        _scroll.SizeChanged += (_, e) => cards.MinHeight = e.NewSize.Height;
        Grid.SetRow(_scroll, 2);
        grid.Children.Add(_scroll);
        return grid;
    }

    private FrameworkElement Card(TermsCard card)
    {
        var pad = _wide ? new Thickness(36, 32, 36, 32) : new Thickness(28, 24, 28, 24);
        var grid = new Grid { Background = new SolidColorBrush(CardFill), CornerRadius = new CornerRadius(14) };
        grid.SizeChanged += (_, e) => grid.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        grid.Children.Add(Icon(card.Icon));
        var words = new StackPanel { Spacing = 12, Padding = pad };
        words.Children.Add(Heading(card.Title, 32));
        var text = Paragraph(card.Text, 22, Text2);
        text.FontWeight = FontWeights.Medium;
        words.Children.Add(text);
        // The text keeps to about 78 % of the card, so it never runs under the icon.
        grid.SizeChanged += (_, e) => text.MaxWidth = Math.Max(0, e.NewSize.Width * 0.78 - pad.Left);
        grid.Children.Add(words);
        return grid;
    }

    private static readonly Dictionary<TermsIcon, string[]> IconPaths = new()
    {
        [TermsIcon.Flask] = ["M9 3h6", "M10 3v6L4.5 18.5A1.7 1.7 0 0 0 6 21h12a1.7 1.7 0 0 0 1.5-2.5L14 9V3", "M7.5 15h9"],
        [TermsIcon.Puzzle] = ["M10 4a2 2 0 1 1 4 0v2h4v4h-2a2 2 0 1 0 0 4h2v4h-4v-2a2 2 0 1 0-4 0v2H6v-4h2a2 2 0 1 0 0-4H6V6h4z"],
        [TermsIcon.Scale] = ["M12 3v18", "M7 21h10", "M5 7h14", "M5 7l-3 7a3 3 0 0 0 6 0z", "M19 7l-3 7a3 3 0 0 0 6 0z"],
        [TermsIcon.Shield] = ["M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z", "M8.5 12l2.5 2.5L16 9.5"],
    };

    /// <summary>The large outlined icon in a card's corner: grey at 14 %, turned -12°, cut off by the card. Decorative.</summary>
    private static FrameworkElement Icon(TermsIcon icon)
    {
        var paths = string.Concat(IconPaths[icon].Select(d =>
            $"<Path Data='{Regex.Replace(d, @"(?<=[0-9.])-", " -")}' Stroke='#9AA3B2' StrokeThickness='1.4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' />"));
        UIElement canvas;
        try
        {
            canvas = (UIElement)XamlReader.Load(
                $"<Canvas xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='24' Height='24'>{paths}</Canvas>");
        }
        catch (Exception ex)
        {
            CrashLog.Note("Terms", $"Icon {icon}: {ex.GetType().Name}");
            canvas = new Canvas();
        }
        var box = new Viewbox
        {
            Width = 280, Height = 280, Child = canvas, Opacity = 0.14, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -36, -48), RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5),
            RenderTransform = new RotateTransform { Angle = -12 },
        };
        AutomationProperties.SetAccessibilityView(box, AccessibilityView.Raw);
        return box;
    }

    private static FrameworkElement LogoTile()
    {
        var tile = new Border
        {
            Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Accent.Fill),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Image
            {
                Source = new BitmapImage(new Uri("ms-appx:///Assets/Square44x44Logo.targetsize-256_altform-unplated.png")) { DecodePixelWidth = 80 },
                Width = 40, Height = 40, Stretch = Stretch.Uniform,
            },
        };
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
        return tile;
    }

    // ---- The bar: I agree, Read the terms, Let's go, Quit ---------------------------------------------------------

    private FrameworkElement AgreeBar()
    {
        var bar = new Grid { Background = new SolidColorBrush(BarFill), Padding = _wide ? new Thickness(96, 24, 96, 24) : new Thickness(56, 16, 56, 16), ColumnSpacing = 24 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var focused = _model.Focus == TermsFocus.Agree;
        var box = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(_model.Agreed ? Accent.Fill : Colors.Transparent),
            BorderBrush = new SolidColorBrush(_model.Agreed ? Accent.Fill : Text2), BorderThickness = new Thickness(2),
            Child = _model.Agreed ? Words("✓", 20, Colors.White, FontWeights.Bold, center: true) : null,
        };
        // Separate pieces, so a tap on a link opens it without ticking the box.
        var label = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        label.Children.Add(Words("I agree to the ", 22, Text, FontWeights.Medium));
        label.Children.Add(LinkText("Beta Terms", BetaTerms.TermsUrl));
        label.Children.Add(Words(" and ", 22, Text, FontWeights.Medium));
        label.Children.Add(LinkText("Privacy Policy", BetaTerms.PrivacyUrl));
        var row = new Grid { ColumnSpacing = 18 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(box);
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        var agree = new Border
        {
            Padding = new Thickness(20, 16, 20, 16), CornerRadius = new CornerRadius(10), Child = row, Background = new SolidColorBrush(Colors.Transparent),
            BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent), BorderThickness = new Thickness(4),
        };
        AutomationProperties.SetName(agree, BetaTerms.AgreeText);
        agree.Tapped += (_, _) => { _model.ToggleAgree(); Sound?.Invoke(UiSound.Confirm); Render(); };
        if (_model.OffersCrashReports)
        {
            // Below "I agree": crash reports, off until ticked (Down to reach it).
            var boxes = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            agree.Padding = new Thickness(20, 10, 20, 10);
            boxes.Children.Add(agree);
            boxes.Children.Add(CrashReportsBox());
            bar.Children.Add(boxes);
        }
        else bar.Children.Add(agree);

        var read = Hint("Y", YellowY, "Read the terms", () => { _model.Y(); Sound?.Invoke(UiSound.Open); Render(); });
        Grid.SetColumn(read, 1);
        bar.Children.Add(read);

        var go = GoButton(_model.Focus == TermsFocus.Go);
        Grid.SetColumn(go, 2);
        bar.Children.Add(go);

        var quit = Hint("B", RedB, "Quit", () => QuitRequested?.Invoke());
        Grid.SetColumn(quit, 3);
        bar.Children.Add(quit);
        return bar;
    }

    private FrameworkElement CrashReportsBox()
    {
        var on = _model.SendCrashReports;
        var box = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(on ? Accent.Fill : Colors.Transparent),
            BorderBrush = new SolidColorBrush(on ? Accent.Fill : Text2), BorderThickness = new Thickness(2),
            Child = on ? Words("✓", 20, Colors.White, FontWeights.Bold, center: true) : null,
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Words(BetaTerms.CrashReportsText, 22, Text, FontWeights.Medium));
        var detail = Words(BetaTerms.CrashReportsDetail, 17, Text2, FontWeights.Normal);
        detail.TextWrapping = TextWrapping.WrapWholeWords;
        text.Children.Add(detail);
        var row = new Grid { ColumnSpacing = 18 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(box);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        var frame = new Border
        {
            Padding = new Thickness(20, 10, 20, 10), CornerRadius = new CornerRadius(10), Child = row, Background = new SolidColorBrush(Colors.Transparent),
            BorderBrush = new SolidColorBrush(_model.Focus == TermsFocus.CrashReports ? Colors.White : Colors.Transparent), BorderThickness = new Thickness(4),
        };
        AutomationProperties.SetName(frame, $"{BetaTerms.CrashReportsText}, {(on ? "on" : "off")}. {BetaTerms.CrashReportsDetail}");
        frame.Tapped += (_, _) => { _model.ToggleCrashReports(); Sound?.Invoke(UiSound.Confirm); Render(); };
        return frame;
    }

    private FrameworkElement GoButton(bool focused)
    {
        var on = _model.CanGo;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(Glyph("A", on ? GreenA : OffGlyph));
        content.Children.Add(Words("Let’s go", 22, on ? Colors.White : OffText, FontWeights.SemiBold));
        var button = new Border
        {
            Height = 72, Padding = new Thickness(32, 0, 32, 0), CornerRadius = new CornerRadius(10), Child = content,
            Background = new SolidColorBrush(on ? Accent.Fill : OffFill),
            BorderBrush = new SolidColorBrush(focused ? Colors.White : Colors.Transparent), BorderThickness = new Thickness(4),
        };
        AutomationProperties.SetName(button, on ? "Let's go" : "Let's go (tick I agree first)");
        button.Tapped += (_, _) => Act(_model.TapGo());
        return button;
    }

    // ---- Read the terms ---------------------------------------------------------------------------------------------

    private FrameworkElement Reader()
    {
        var grid = new Grid { Padding = Edge, ColumnSpacing = 64 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_wide ? 360 : 280) });

        var text = new StackPanel { Spacing = 14, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(0, 0, 0, 48) };
        text.Children.Add(Heading("Game Atlas Beta Terms", _wide ? 48 : 40));
        text.Children.Add(Paragraph($"Version {BetaTerms.Version} · Last updated {BetaTerms.LastUpdated}", 20, Text2));
        foreach (var section in BetaTerms.Sections)
        {
            var h = Heading(section.Heading, 28);
            h.Margin = new Thickness(0, 18, 0, 0);
            text.Children.Add(h);
            foreach (var para in section.Body.Split("\n\n"))
                text.Children.Add(Paragraph(para, 22, Text2));
        }
        _scroll = new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled, IsTabStop = false };
        grid.Children.Add(_scroll);

        var side = new StackPanel { Spacing = 16, VerticalAlignment = VerticalAlignment.Top };
        side.Children.Add(Qr(BetaTerms.TermsUrl, _wide ? 320 : 240));
        side.Children.Add(Heading("Read them on your phone", 24));
        side.Children.Add(Paragraph("Scan with your phone's camera to open the Beta Terms.", 20, Text2));
        var privacy = new TextBlock { TextWrapping = TextWrapping.WrapWholeWords, FontFamily = TypeScale.UiFont, FontSize = TypeScale.Scaled(20), Foreground = new SolidColorBrush(Text2) };
        privacy.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "The " });
        privacy.Inlines.Add(Link("Privacy Policy", BetaTerms.PrivacyUrl));
        privacy.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " explains what Game Atlas keeps and why." });
        side.Children.Add(privacy);
        Grid.SetColumn(side, 1);
        grid.Children.Add(side);
        return grid;
    }

    private FrameworkElement ReaderBar()
    {
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 40, HorizontalAlignment = HorizontalAlignment.Right,
            Padding = _wide ? new Thickness(96, 24, 96, 24) : new Thickness(56, 16, 56, 16),
        };
        bar.Children.Add(Hint("↕", C(0x3A4254), "Scroll", null));
        bar.Children.Add(Hint("B", RedB, "Back", () => { _model.B(); Sound?.Invoke(UiSound.Back); Render(); }));
        return new Border { Background = new SolidColorBrush(BarFill), Child = bar, MinHeight = 72 };
    }

    private static FrameworkElement Qr(string link, double size)
    {
        var qr = QrCode.Encode(link);
        const double module = 8;
        const int quiet = 4;
        var canvas = new Canvas { Width = (qr.Size + quiet * 2) * module, Height = (qr.Size + quiet * 2) * module, Background = new SolidColorBrush(Colors.White) };
        for (var y = 0; y < qr.Size; y++)
            for (var x = 0; x < qr.Size; x++)
                if (qr[x, y])
                {
                    var r = new Rectangle { Width = module, Height = module, Fill = new SolidColorBrush(Colors.Black) };
                    Canvas.SetLeft(r, (x + quiet) * module);
                    Canvas.SetTop(r, (y + quiet) * module);
                    canvas.Children.Add(r);
                }
        var box = new Viewbox { Child = canvas, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(box, "QR code for the Beta Terms");
        return new Border { CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Left, Child = box };
    }

    // ---- Pieces ----------------------------------------------------------------------------------------------------

    /// <summary>A link in Ultraviolet's light shade; opens in the browser (touch).</summary>
    private static Microsoft.UI.Xaml.Documents.Hyperlink Link(string text, string url)
    {
        var link = new Microsoft.UI.Xaml.Documents.Hyperlink { Foreground = new SolidColorBrush(Accent.Line), UnderlineStyle = Microsoft.UI.Xaml.Documents.UnderlineStyle.Single };
        link.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = text });
        link.Click += (_, _) => _ = Windows.System.Launcher.LaunchUriAsync(new Uri(url));
        return link;
    }

    private static TextBlock LinkText(string text, string url)
    {
        var t = Words(text, 22, Accent.Line, FontWeights.Medium);
        t.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
        t.Tapped += (_, e) => { e.Handled = true; _ = Windows.System.Launcher.LaunchUriAsync(new Uri(url)); };
        return t;
    }

    private static FrameworkElement Hint(string glyph, Color colour, string label, Action? tapped)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Colors.Transparent) };
        row.Children.Add(Glyph(glyph, colour));
        row.Children.Add(Words(label, 19, Text2, FontWeights.Medium));
        if (tapped is not null) row.Tapped += (_, e) => { e.Handled = true; tapped(); };
        return row;
    }

    private static Border Glyph(string glyph, Color colour) => new()
    {
        Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(colour), VerticalAlignment = VerticalAlignment.Center,
        Child = Words(glyph, 16, glyph == "↕" ? Text : Dark, FontWeights.Bold, center: true),
    };

    private static TextBlock Heading(string text, double size)
    {
        var t = Words(text, size, Text, FontWeights.SemiBold);
        t.FontFamily = TypeScale.TitleFont;
        t.TextWrapping = TextWrapping.WrapWholeWords;
        return t;
    }

    private static TextBlock Paragraph(string text, double size, Color color)
    {
        var t = Words(text, size, color, FontWeights.Normal);
        t.TextWrapping = TextWrapping.WrapWholeWords;
        t.LineHeight = TypeScale.Scaled(size) * 1.45;
        return t;
    }

    private static TextBlock Words(string text, double size, Color color, Windows.UI.Text.FontWeight weight, bool center = false) => new()
    {
        Text = text, FontSize = TypeScale.Scaled(size), FontWeight = weight, FontFamily = TypeScale.UiFont,
        Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
    };

    private static Color C(int rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
