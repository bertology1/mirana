using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;
using GameAtlas.Core.Share;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI;
using Colors = Microsoft.UI.Colors;

namespace GameAtlas.App.Controls;

/// <summary>What a share card shows (#81).</summary>
public sealed record ShareCard(Game? Game, string Kicker, string Title, string Big, string Line, double? Progress, string? PlayTime, string? Chapter)
{
    public static ShareCard ForGame(Game game, GameProgress p)
    {
        var played = p.Minutes > 0 ? $"{AnalyticsView.Hours(p.Minutes / 60.0)} played" : null;
        var chapter = p.Chapter is { } c && p.Chapters is { } n ? $"Chapter {c} of {n}" : null;
        // After beating it: "N of M endings"; before: "% to the first ending" (#81).
        if (p.EndingsFound > 0)
            return p.EndingsTotal > 1
                ? new ShareCard(game, "Beaten", game.Title, $"{p.EndingsFound} of {p.EndingsTotal}", "endings found", (double)p.EndingsFound / p.EndingsTotal, played, null)
                : new ShareCard(game, "Beaten", game.Title, "Beaten", "reached the ending", 1, played, null);
        if (p.ToFirstEnding is { } f)
            return new ShareCard(game, "Now playing", game.Title, $"{Math.Round(f * 100):0}%",
                p.Estimated ? "of the way to the first ending (estimated)" : "of the way to the first ending", f, played, chapter);
        if (p.Completion is { } comp)
            return new ShareCard(game, "Now playing", game.Title, $"{Math.Round(comp * 100):0}%", "of the achievements", comp, played, null);
        return new ShareCard(game, "Now playing", game.Title, played ?? "Just started", "in Game Atlas", null, null, null);
    }

    public static ShareCard ForSlide(Expedition ex, ExpeditionSlide s) =>
        new(s.Game, ex.Title, s.Kicker == ex.Title ? "My time on the map" : s.Kicker, s.Big, s.Line, null, null, null);

    public string Text(bool playTime, bool chapter)
    {
        var extra = string.Join(" · ", new[] { playTime ? PlayTime : null, chapter ? Chapter : null }.Where(x => x is not null));
        return extra.Length > 0 ? $"{Line} · {extra}" : Line;
    }

    public string PostText(bool playTime, bool chapter) =>
        Game is null ? $"{Kicker}: {Big} {Text(playTime, chapter)} #GameAtlas" : $"{Title}: {Big} {Text(playTime, chapter)} #GameAtlas";
}

/// <summary>
/// Share your progress (#81). The card is rendered to an image and saved locally first; nothing is posted for you.
/// Send to my phone shows a QR code of a link this PC serves on your network while the sheet is open. The others:
/// Windows' share menu, an X post that opens in the browser (no X or Facebook API), and Save to Screenshots.
/// </summary>
public sealed partial class ShareSheet : UserControl
{
    private static readonly Color Dialog = Color.FromArgb(255, 0x16, 0x1B, 0x24);
    private static readonly Color Button = Color.FromArgb(255, 0x22, 0x29, 0x34);
    private static readonly Color FocusBlue = Color.FromArgb(255, 0x5A, 0xC8, 0xFA);

    private readonly Grid _left = new();
    private readonly StackPanel _actions = new() { Spacing = 14 };
    private readonly HintsBar _hints = new();
    private Border? _card;
    private ShareCard? _data;
    private int _focus;
    private bool _playTime = true;
    private bool _chapter;
    private bool _showingQr;
    private LocalShareServer? _server;

    public nint WindowHandle { get; set; }
    public string DataDir { get; set; } = "";
    public event Action? Closed;
    public event Action<string>? Toast;

    private static readonly string[] Actions = ["Send to my phone (QR code)", "Share with Windows…", "Post to X (opens browser)", "Save image to Screenshots"];

    public ShareSheet()
    {
        var title = TypeScale.Text("Share your progress", TypeScale.TitleToken);
        var note = AnalyticsView.Muted("Image is saved locally first. Nothing is posted for you.", 17);
        note.HorizontalAlignment = HorizontalAlignment.Right;
        note.VerticalAlignment = VerticalAlignment.Center;
        var head = new Grid();
        head.Children.Add(title);
        head.Children.Add(note);

        var body = new Grid { ColumnSpacing = 48 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(768) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(_left);
        Grid.SetColumn(_actions, 1);
        body.Children.Add(_actions);

        var stack = new StackPanel { Spacing = 32 };
        stack.Children.Add(head);
        stack.Children.Add(body);
        stack.Children.Add(_hints);
        _hints.HorizontalAlignment = HorizontalAlignment.Right;

        var dialog = new Border
        {
            Child = stack, Width = 1440, Padding = new Thickness(48, 48, 48, 24), CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Dialog), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var layer = new Grid { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x05, 0x07, 0x0A)) };
        layer.Children.Add(new Viewbox { Child = dialog, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(40) });
        Content = layer;
    }

    public void Show(ShareCard data)
    {
        App.Services.Sounds.Play(UiSound.Open);
        _data = data;
        _focus = 0;
        _showingQr = false;
        Visibility = Visibility.Visible;
        Render();
    }

    private void Close()
    {
        App.Services.Sounds.Play(UiSound.Back);
        _server?.Dispose();
        _server = null;
        Visibility = Visibility.Collapsed;
        Closed?.Invoke();
    }

    private void Render()
    {
        if (_data is not { } d) return;
        _left.Children.Clear();
        if (!_showingQr) _left.Children.Add(_card = BuildCard(d));
        _actions.Children.Clear();
        for (var i = 0; i < Actions.Length; i++) _actions.Children.Add(ActionRow(i));
        _actions.Children.Add(new Border { Height = 10 });
        _actions.Children.Add(Toggle(4, "Show play time", _playTime));
        if (d.Chapter is not null) _actions.Children.Add(Toggle(5, "Show chapter name (may spoil)", _chapter));
        _hints.SetHints(("A", "Select"), ("B", _showingQr ? "Back" : "Close"));
    }

    private Border BuildCard(ShareCard d)
    {
        var grid = new Grid { ColumnSpacing = 36 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cover = AnalyticsView.Cover(d.Game, 200, 300, 10);
        cover.VerticalAlignment = VerticalAlignment.Center;
        if (d.Game is not null) grid.Children.Add(cover);
        var text = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var kicker = TypeScale.Text(d.Kicker, TypeScale.OverlineToken);
        kicker.Foreground = new SolidColorBrush(TypeScale.SecondaryColor);
        text.Children.Add(kicker);
        var title = TypeScale.Text(d.Title, TypeScale.TitleToken);
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.MaxLines = 2;
        text.Children.Add(title);
        text.Children.Add(AnalyticsView.Big(d.Big, 64, AnalyticsView.Amber));
        text.Children.Add(AnalyticsView.Plain(d.Text(_playTime, _chapter), 19));
        if (d.Progress is { } p) text.Children.Add(AnalyticsView.Bar(p, AnalyticsView.Amber, 10));
        Grid.SetColumn(text, d.Game is null ? 0 : 1);
        if (d.Game is null) Grid.SetColumnSpan(text, 2);
        grid.Children.Add(text);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -16) };
        brand.Children.Add(new Image { Source = new BitmapImage(new Uri("ms-appx:///Assets/Square44x44Logo.png")), Width = 26, Height = 26 });
        brand.Children.Add(AnalyticsView.Plain("Game Atlas", 16));
        var all = new Grid();
        all.Children.Add(grid);
        all.Children.Add(brand);
        var fill = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1) };
        fill.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, 0x2A, 0x1A, 0x1A), Offset = 0 });
        fill.GradientStops.Add(new GradientStop { Color = Color.FromArgb(255, 0x12, 0x14, 0x1A), Offset = 0.6 });
        return new Border { Child = all, Height = 432, Padding = new Thickness(40, 40, 40, 32), CornerRadius = new CornerRadius(16), Background = fill };
    }

    private Border ActionRow(int i)
    {
        var on = i == _focus;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        if (on) row.Children.Add(AnalyticsView.ButtonDot("A"));
        var t = AnalyticsView.Plain(Actions[i], 22, semibold: true);
        t.Foreground = new SolidColorBrush(on ? Color.FromArgb(255, 0x10, 0x12, 0x18) : TypeScale.Primary);
        t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        var b = new Border
        {
            Child = row, Padding = new Thickness(24, 16, 24, 16), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(on ? Color.FromArgb(255, 0xF4, 0xF7, 0xFA) : Button),
            BorderBrush = new SolidColorBrush(FocusBlue), BorderThickness = new Thickness(on ? 4 : 0),
        };
        var index = i;
        b.Tapped += (_, _) => { _focus = index; _ = RunAsync(); };
        AutomationProperties.SetName(b, Actions[i]);
        return b;
    }

    private Border Toggle(int index, string label, bool value)
    {
        var on = index == _focus;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        var box = new Border
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(value ? Color.FromArgb(255, 0x1F, 0x6F, 0xEB) : Colors.White),
            Child = value ? new FontIcon { Glyph = "", FontSize = 16, Foreground = new SolidColorBrush(Colors.White) } : null,
        };
        row.Children.Add(box);
        var t = AnalyticsView.Plain(label, 19);
        t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        var b = new Border
        {
            Child = row, Padding = new Thickness(6), CornerRadius = new CornerRadius(8),
            BorderBrush = new SolidColorBrush(Colors.White), BorderThickness = new Thickness(on ? 3 : 0),
        };
        b.Tapped += (_, _) => { _focus = index; _ = RunAsync(); };
        AutomationProperties.SetName(b, $"{label}, {(value ? "on" : "off")}");
        return b;
    }

    private int Last => _data?.Chapter is null ? 4 : 5;

    public void OnAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_focus + (action == GameAction.Down ? 1 : -1), 0, Last);
                sounds.Play(next == _focus ? UiSound.Bump : UiSound.Move);
                _focus = next;
                Render();
                break;
            case GameAction.A: _ = RunAsync(); break;
            case GameAction.B:
                if (_showingQr) { sounds.Play(UiSound.Back); _showingQr = false; _server?.Dispose(); _server = null; Render(); }
                else Close();
                break;
        }
    }

    private async Task RunAsync()
    {
        var sounds = App.Services.Sounds;
        if (_focus >= 4)
        {
            sounds.Play(UiSound.Confirm);
            if (_focus == 4) _playTime = !_playTime; else _chapter = !_chapter;
            _showingQr = false;
            Render();
            return;
        }
        sounds.Play(UiSound.Confirm);
        if (_showingQr) { _showingQr = false; Render(); }
        _card?.UpdateLayout();
        await Task.Delay(150); // let the card's cover finish drawing before it's captured
        var png = await SaveLocalAsync();
        if (png is null) { Toast?.Invoke("Couldn't make the image."); return; }
        try
        {
            switch (_focus)
            {
                case 0: ShowQr(await File.ReadAllBytesAsync(png)); break;
                case 1: await ShareWithWindowsAsync(png); break;
                case 2:
                    var text = _data!.PostText(_playTime, _chapter);
                    await Windows.System.Launcher.LaunchUriAsync(new Uri("https://x.com/intent/post?text=" + Uri.EscapeDataString(text)));
                    Toast?.Invoke("X opened in your browser. Attach the image from Pictures › Screenshots if you like.");
                    File.Copy(png, ScreenshotPath(), overwrite: true);
                    break;
                default:
                    var to = ScreenshotPath();
                    File.Copy(png, to, overwrite: true);
                    Toast?.Invoke($"Saved to Pictures › Screenshots › {System.IO.Path.GetFileName(to)}");
                    break;
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("Share", ex);
            Toast?.Invoke("Couldn't share the image. It's saved in Game Atlas's share folder.");
        }
    }

    private static string ScreenshotPath()
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, $"Game Atlas {DateTime.Now:yyyy-MM-dd HHmmss}.png");
    }

    /// <summary>Renders the card to a PNG in the data folder's share folder (saved locally first, #81).</summary>
    private async Task<string?> SaveLocalAsync()
    {
        if (_card is null) return null;
        try
        {
            var rtb = new RenderTargetBitmap();
            await rtb.RenderAsync(_card);
            var pixels = await rtb.GetPixelsAsync();
            var dir = System.IO.Path.Combine(DataDir, "share");
            Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, $"game-atlas-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            using (var stream = new InMemoryRandomAccessStream())
            {
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                var scale = XamlRoot?.RasterizationScale ?? 1;
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96 * scale, 96 * scale, pixels.ToArray());
                await encoder.FlushAsync();
                var bytes = new byte[stream.Size];
                stream.Seek(0);
                await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
                await File.WriteAllBytesAsync(path, bytes);
            }
            return path;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Share image", ex);
            return null;
        }
    }

    private void ShowQr(byte[] png)
    {
        _server?.Dispose();
        _server = LocalShareServer.Start(png);
        if (_server is null) { Toast?.Invoke("This PC isn't on a network, so the phone can't reach it. Try Save image to Screenshots."); return; }
        var qr = QrCode.Encode(_server.Link.ToString());
        const double module = 8;
        var quiet = 4;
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
        var panel = new Grid { ColumnSpacing = 36, Height = 432 };
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.Children.Add(new Viewbox { Child = canvas, Width = 360, Height = 360, VerticalAlignment = VerticalAlignment.Center });
        var steps = new StackPanel { Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        steps.Children.Add(AnalyticsView.Plain("Scan with your phone's camera", 26, semibold: true));
        steps.Children.Add(AnalyticsView.Muted("Your phone needs to be on the same Wi-Fi as this PC. The image opens in its browser; save it from there.", 18));
        steps.Children.Add(AnalyticsView.Muted("The link only works while this is open. If Windows asks, allow Game Atlas on private networks.", 18));
        var link = AnalyticsView.Muted(_server.Link.ToString(), 15);
        link.Foreground = new SolidColorBrush(TypeScale.OverlineColor);
        steps.Children.Add(link);
        Grid.SetColumn(steps, 1);
        panel.Children.Add(steps);
        _showingQr = true;
        Render();
        _left.Children.Add(panel);
    }

    private async Task ShareWithWindowsAsync(string png)
    {
        var file = await StorageFile.GetFileFromPathAsync(png);
        var text = _data!.PostText(_playTime, _chapter);
        var dtm = DataTransferManagerInterop.GetForWindow(WindowHandle);
        void OnRequested(DataTransferManager sender, DataRequestedEventArgs args)
        {
            sender.DataRequested -= OnRequested;
            args.Request.Data.Properties.Title = "Game Atlas";
            args.Request.Data.Properties.Description = text;
            args.Request.Data.SetText(text);
            args.Request.Data.SetStorageItems([file]);
            args.Request.Data.SetBitmap(RandomAccessStreamReference.CreateFromFile(file));
        }
        dtm.DataRequested += OnRequested;
        DataTransferManagerInterop.ShowShareUIForWindow(WindowHandle);
    }
}
