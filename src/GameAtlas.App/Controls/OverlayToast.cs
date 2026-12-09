using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Notifications;
using Windows.Graphics;
using Windows.UI;

namespace GameAtlas.App.Controls;

/// <summary>
/// The one toast that shows over a game (#110): a small always-on-top window that never takes focus or input (WS_EX_NOACTIVATE | WS_EX_TRANSPARENT), shown without
/// activating, shaped like the toast pill, gone after 2.5 s. Over a game it only fades: no pop or stretch.
/// </summary>
public sealed class OverlayToast
{
    private const int Height = 64;
    private Window? _window;
    private Grid? _root;
    private Border? _icon;
    private FontIcon? _glyph;
    private TextBlock? _text;
    private DispatcherTimer? _hide;

    public void Show(string message, ToastKind kind, ToastPosition position, TimeSpan? duration = null)
    {
        try
        {
            Build();
            // #226: the font style in use, also over the game (on the pixel grid, never synthetic bold).
            _text!.FontFamily = TypeScale.UiFont;
            _text.FontSize = TypeScale.Fit(19);
            _text.FontWeight = TypeScale.Current.SingleWeight ? FontWeights.Normal : FontWeights.Bold;
            _text.Text = message;
            _icon!.Background = new SolidColorBrush(kind switch
            {
                ToastKind.Done => Color.FromArgb(255, 0x3F, 0xBF, 0x5A),
                ToastKind.Error => Color.FromArgb(255, 0xE5, 0x48, 0x4D),
                ToastKind.Attention => Color.FromArgb(255, 0xF5, 0xB0, 0x41),
                _ => Color.FromArgb(255, 0x5A, 0xC8, 0xFA),
            });
            _glyph!.Glyph = kind switch { ToastKind.Error => "", ToastKind.Attention => "", _ => "" };

            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
            var scale = GetDpiForWindow(hwnd) / 96.0;
            _text.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var widthDip = Math.Clamp(72 + _text.DesiredSize.Width + 28, Height, 640);
            var w = (int)Math.Ceiling(widthDip * scale);
            var h = (int)Math.Ceiling(Height * scale);

            var area = DisplayArea.Primary.WorkArea;
            var bottom = position is ToastPosition.BottomCentre or ToastPosition.BottomLeft or ToastPosition.BottomRight;
            var side = (int)(48 * scale);
            var x = position switch
            {
                ToastPosition.BottomLeft or ToastPosition.TopLeft => area.X + side,
                ToastPosition.BottomRight or ToastPosition.TopRight => area.X + area.Width - w - side,
                _ => area.X + (area.Width - w) / 2,
            };
            var y = bottom ? area.Y + area.Height - h - (int)(88 * scale) : area.Y + (int)(96 * scale);
            _window!.AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
            SetWindowRgn(hwnd, CreateRoundRectRgn(0, 0, w + 1, h + 1, h, h), true);

            _root!.Opacity = 0;
            _window.AppWindow.Show(activateWindow: false);
            SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
            _root.Opacity = 1;
            _hide!.Stop();
            _hide.Interval = duration ?? TimeSpan.FromMilliseconds(2500);
            _hide.Start();
        }
        catch (Exception ex) { CrashLog.Write("OverlayToast", ex); }
    }

    private void Build()
    {
        if (_window is not null) return;
        _glyph = new FontIcon { FontSize = 22, Foreground = new SolidColorBrush(Color.FromArgb(255, 0x0B, 0x0F, 0x14)) };
        _icon = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Margin = new Thickness(8, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = _glyph,
        };
        _text = new TextBlock
        {
            FontSize = 19, FontWeight = FontWeights.Bold, FontFamily = TypeScale.UiFont, Foreground = new SolidColorBrush(TypeScale.Primary),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(72, 0, 28, 0), TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _root = new Grid
        {
            Background = new SolidColorBrush(Color.FromArgb(255, 0x14, 0x1A, 0x22)), IsHitTestVisible = false,
            OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(Motion.Allowed ? 200 : 1) },
        };
        _root.Children.Add(_icon);
        _root.Children.Add(_text);

        _window = new Window { Content = _root, Title = "Game Atlas notification" };
        var app = _window.AppWindow;
        app.IsShownInSwitchers = false;
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        app.SetPresenter(presenter);

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        var ex = GetWindowLongPtr(hwnd, GwlExStyle);
        SetWindowLongPtr(hwnd, GwlExStyle, ex | WsExNoActivate | WsExTransparent | WsExToolWindow | WsExTopmost);

        _hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
        _hide.Tick += async (_, _) =>
        {
            _hide.Stop();
            _root.Opacity = 0;
            await Task.Delay(220);
            _window.AppWindow.Hide();
        };
    }

    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000, WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExTopmost = 0x8;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10, SwpShowWindow = 0x40;
    private static readonly IntPtr HwndTopmost = new(-1);

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern long SetWindowLongPtr(IntPtr hwnd, int index, long value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
}
