using System.Runtime.InteropServices;
using GameAtlas.App.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace GameAtlas.App.Controls;

/// <summary>
/// #367/#369: a window of Game Atlas's own on top of the running game, that takes the controller while it's there and hands
/// it back to the game when it goes. The Game Atlas window is never brought forward. Hidden, it draws nothing and has no
/// timer running.
/// </summary>
public sealed partial class OverGameWindow : IDisposable
{
    private readonly Window _window;
    private readonly Grid _root = new() { Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x14, 0x17, 0x1E)) };
    private readonly UserControl _focus = new() { IsTabStop = true, UseSystemFocusVisuals = false };
    private EventHandler<object>? _slide;
    private nint _dim;

    public nint Hwnd { get; }
    public bool IsOpen { get; private set; }

    /// <summary>Another window came to the front while this was open (Alt+Tab, Game Bar).</summary>
    public event Action? LostFront;
    /// <summary>A key pressed while it's in front; true from the handler when it was used.</summary>
    public event Func<Windows.System.VirtualKey, bool, bool>? Key;

    public OverGameWindow(string title)
    {
        _focus.Content = _root;
        _focus.KeyDown += (_, e) => { if (Key?.Invoke(e.Key, e.KeyStatus.WasKeyDown) == true) e.Handled = true; };
        _window = new Window { Content = _focus, Title = title };
        var app = _window.AppWindow;
        app.IsShownInSwitchers = false;
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        app.SetPresenter(presenter);
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);
        SetWindowLongPtr(Hwnd, GwlExStyle, GetWindowLongPtr(Hwnd, GwlExStyle) | WsExToolWindow | WsExTopmost);
        // No frame at all: without a title bar Windows still drew its old light frame round the window.
        unsafe { SetWindowSubclass(Hwnd, &NoFrame, 1, 0); }
        SetWindowLongPtr(Hwnd, GwlStyle, GetWindowLongPtr(Hwnd, GwlStyle) & ~(WsCaption | WsThickFrame));
        SetWindowPos(Hwnd, 0, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
        var none = DwmColorNone;
        DwmSetWindowAttribute(Hwnd, DwmBorderColor, ref none, sizeof(uint)); // Windows 11 only; refused without harm on 10
        var square = DwmCornerSquare;
        DwmSetWindowAttribute(Hwnd, DwmCornerPreference, ref square, sizeof(uint));
        // Alt+F4 only hides it: the window is used again.
        app.Closing += (_, e) => { if (IsOpen) { e.Cancel = true; LostFront?.Invoke(); } };
        _window.Activated += (_, e) => { if (IsOpen && e.WindowActivationState == WindowActivationState.Deactivated) LostFront?.Invoke(); };
    }

    /// <summary>The whole window is content: there is no frame to size or to draw.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static nint NoFrame(nint hwnd, uint message, nint w, nint l, nuint id, nuint data) => message switch
    {
        WmNcCalcSize when w != 0 => 0,
        WmNcPaint => 0,
        WmNcActivate => DefSubclassProc(hwnd, message, w, -1), // -1: don't draw the frame again
        _ => DefSubclassProc(hwnd, message, w, l),
    };

    public double Scale => GetDpiForWindow(Hwnd) / 96.0;
    public XamlRoot? XamlRoot => _focus.XamlRoot;

    /// <summary>The whole screen the game is on, in physical pixels.</summary>
    public static RectInt32 ScreenOf(nint game) =>
        DisplayArea.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(game), DisplayAreaFallback.Primary).OuterBounds;

    public static double ScaleOf(nint window) => GetDpiForWindow(window) is var dpi and > 0 ? dpi / 96.0 : 1;

    /// <summary>
    /// Puts <paramref name="content"/> on top at <paramref name="rect"/>. <paramref name="slide"/>: in from the right edge
    /// over 180 ms, at once with Reduce motion. <paramref name="dim"/>: darkens the game to half behind it.
    /// <paramref name="cover"/>: hides everything behind it instead, for a game that isn't borderless.
    /// </summary>
    public void Show(FrameworkElement content, RectInt32 rect, bool slide, float radius = 0, RectInt32? dim = null, RectInt32? cover = null)
    {
        StopSlide();
        RemoveDim();
        _root.Children.Clear();
        _root.Children.Add(content);
        // Before the front is taken, so the game's screen change happens behind it.
        if (cover is { } c) ShowDim(c, solid: true);
        else if (dim is { } d) ShowDim(d, solid: false);
        var animate = slide && Motion.Allowed && cover is null;
        var right = rect.X + rect.Width;
        _window.AppWindow.MoveAndResize(animate ? new RectInt32(right - 1, rect.Y, rect.Width, rect.Height) : rect);
        // Only the part that has slid in is shown, so nothing appears on a second screen to the right.
        SetWindowRgn(Hwnd, animate ? CreateRectRgn(0, 0, 1, rect.Height)
            : radius > 0 ? CreateRoundRectRgn(0, 0, rect.Width + 1, rect.Height + 1, (int)(radius * 2), (int)(radius * 2)) : 0, true);
        IsOpen = true;
        _window.AppWindow.Show(activateWindow: true);
        SetWindowPos(Hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
        TakeFront();
        if (!animate) return;
        var started = System.Diagnostics.Stopwatch.StartNew();
        _slide = (_, _) =>
        {
            var t = Math.Min(1, started.Elapsed.TotalMilliseconds / SlideMs);
            var shown = Math.Max(1, (int)Math.Round(rect.Width * (1 - Math.Pow(1 - t, 3)))); // ease-out
            SetWindowPos(Hwnd, 0, right - shown, rect.Y, 0, 0, SwpNoSize | SwpNoActivate | SwpNoZOrder);
            SetWindowRgn(Hwnd, t < 1 ? CreateRectRgn(0, 0, shown, rect.Height) : 0, true);
            if (t >= 1) StopSlide();
        };
        CompositionTarget.Rendering += _slide;
    }

    /// <summary>Another size for what's shown (the message, once its height is known).</summary>
    public void Place(RectInt32 rect, float radius)
    {
        if (!IsOpen) return;
        _window.AppWindow.MoveAndResize(rect);
        SetWindowRgn(Hwnd, radius > 0 ? CreateRoundRectRgn(0, 0, rect.Width + 1, rect.Height + 1, (int)(radius * 2), (int)(radius * 2)) : 0, true);
    }

    private const double SlideMs = 180;

    private void StopSlide()
    {
        if (_slide is null) return;
        CompositionTarget.Rendering -= _slide;
        _slide = null;
    }

    /// <summary>
    /// In front, so Windows gives the controller to Game Atlas and not to the game. Windows only lets the program in front
    /// hand that over, so its input state is borrowed for the one call when a plain request is refused.
    /// </summary>
    public bool TakeFront()
    {
        ForceFront(Hwnd);
        _focus.Focus(FocusState.Programmatic);
        return HasFront;
    }

    /// <summary>The same for any window, the game's too. True when it has the front.</summary>
    public static bool ForceFront(nint window)
    {
        if (GetForegroundWindow() != window && !SetForegroundWindow(window))
        {
            var theirs = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            var ours = GetCurrentThreadId();
            if (theirs != 0 && theirs != ours && AttachThreadInput(ours, theirs, true))
            {
                try { BringWindowToTop(window); SetForegroundWindow(window); }
                finally { AttachThreadInput(ours, theirs, false); }
            }
        }
        return GetForegroundWindow() == window;
    }

    public bool HasFront => GetForegroundWindow() == Hwnd;

    /// <summary>The game minimised itself after all: everything behind the drawer is hidden from now on.</summary>
    public void Cover(RectInt32 rect)
    {
        if (!IsOpen || _dimSolid && _dim != 0) return;
        RemoveDim();
        ShowDim(rect, solid: true, after: Hwnd); // right behind the drawer
    }

    /// <summary>
    /// Goes at once. <paramref name="to"/>: the game's window, which gets the front back first, out of the taskbar if it
    /// minimised itself (0: whoever has the front keeps it). A cover stays until the game is on the screen again.
    /// </summary>
    public void Hide(nint to)
    {
        if (!IsOpen) return;
        IsOpen = false;
        StopSlide();
        var minimised = to != 0 && IsIconic(to);
        if (minimised) ShowWindowAsync(to, SwRestore); // never waits for a game that's busy
        if (to != 0 && (minimised || HasFront)) SetForegroundWindow(to);
        _window.AppWindow.Hide();
        if (to != 0 && _dimSolid && _dim != 0) _ = UncoverAsync(_dim, to);
        else RemoveDim();
        _root.Children.Clear(); // nothing left to draw while a game runs
    }

    private async Task UncoverAsync(nint cover, nint game)
    {
        for (var i = 0; i < 20 && _dim == cover && IsWindow(game) && (IsIconic(game) || GetForegroundWindow() != game); i++) await Task.Delay(50);
        await Task.Delay(150); // its first frame
        if (_dim == cover) RemoveDim(); // else the drawer opened again and took care of it
    }

    private bool _dimSolid;

    private void RemoveDim()
    {
        if (_dim != 0) DestroyWindow(_dim);
        _dim = 0;
    }

    /// <summary>A plain black window that never has the focus: at half strength clicks go through, solid it keeps them.</summary>
    private void ShowDim(RectInt32 r, bool solid, nint after = -1 /* on top */)
    {
        RemoveDim();
        _dimSolid = solid;
        _dim = CreateWindowExW((uint)(WsExTopmost | WsExToolWindow | WsExNoActivate | (solid ? 0 : WsExTransparent) | WsExLayered), DimClass.Value, null, WsPopup,
            r.X, r.Y, r.Width, r.Height, 0, 0, 0, 0);
        if (_dim == 0) return;
        SetLayeredWindowAttributes(_dim, 0, (byte)(solid ? 255 : 128), LwaAlpha);
        SetWindowPos(_dim, after, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
    }

    /// <summary>A window class that's only a black background (a STATIC's "black" is the theme's grey).</summary>
    private static readonly Lazy<string> DimClass = new(() =>
    {
        const string name = "GameAtlasDim";
        var c = new WndClass
        {
            Proc = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW"),
            Instance = GetModuleHandleW(null),
            Background = GetStockObject(BlackBrush),
            ClassName = Marshal.StringToHGlobalUni(name), // kept for as long as the class is
        };
        return RegisterClassW(ref c) != 0 ? name : "STATIC";
    });

    public void Dispose()
    {
        Hide(0);
        RemoveDim();
        try { _window.Close(); }
        catch (Exception ex) { CrashLog.Write("In-game window", ex); }
    }

    private const int SwRestore = 9;
    private const int GwlExStyle = -20, GwlStyle = -16, BlackBrush = 4;
    private const uint WmNcCalcSize = 0x83, WmNcPaint = 0x85, WmNcActivate = 0x86;
    private const long WsCaption = 0xC00000, WsThickFrame = 0x40000;
    private const uint DwmCornerPreference = 33, DwmBorderColor = 34, DwmCornerSquare = 1, DwmColorNone = 0xFFFFFFFE;
    private const long WsExToolWindow = 0x80, WsExTopmost = 0x8, WsExNoActivate = 0x08000000, WsExTransparent = 0x20, WsExLayered = 0x80000;
    private const uint WsPopup = 0x80000000, LwaAlpha = 2;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoZOrder = 0x4, SwpNoActivate = 0x10, SwpFrameChanged = 0x20, SwpShowWindow = 0x40;
    private static readonly nint HwndTopmost = -1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClass
    {
        public uint Style;
        public nint Proc;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background, MenuName, ClassName;
    }

    [DllImport("comctl32.dll")]
    private static extern unsafe bool SetWindowSubclass(nint hwnd, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hwnd, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern ushort RegisterClassW(ref WndClass c);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("gdi32.dll")] private static extern nint GetStockObject(int index);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, uint attribute, ref uint value, int size);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern long SetWindowLongPtr(nint hwnd, int index, long value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint exStyle, string cls, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
}
