using System.Diagnostics;
using System.Runtime.InteropServices;
using GameAtlas.Core.LosslessScaling;

namespace GameAtlas.App.Services;

/// <summary>What happened when Game Atlas pressed Lossless Scaling's shortcut for you (#112).</summary>
public enum LsToggleResult { TurnedOn, TurnedOff, NoChange, ExclusiveFullscreen, GameIsAdmin, NoGameWindow, NotRunning }

/// <summary>
/// The Windows side of Lossless Scaling while you play (#111, #112): hides LS's own window whenever it shows (the
/// watchdog) and puts the game back in front, and presses LS's Scale shortcut with SendInput to turn scaling on or off,
/// checking that LS's full-screen window appeared or went away (one retry).
/// </summary>
public static class LosslessLive
{
    /// <summary>
    /// The watchdog: hides LS's settings window if it's showing (never its full-screen scaling window) and, when it
    /// took the foreground from <paramref name="game"/>, puts the game back in front. Returns true when it hid one.
    /// </summary>
    public static bool HideLsWindow(IntPtr game = default)
    {
        var hid = false;
        foreach (var w in LsWindows())
        {
            if (IsFullScreen(w)) continue; // the scaling output: leave it alone
            ShowWindow(w, SwHide);
            hid = true;
        }
        if (hid && game != IntPtr.Zero && IsWindow(game)) SetForegroundWindow(game);
        return hid;
    }

    /// <summary>
    /// Hides LS's window a few times while it starts or a game starts (about 8 s), as it may show it more than once,
    /// and puts the game that was in front back in front.
    /// </summary>
    public static async Task WatchStartAsync(IntPtr gameAtlas)
    {
        var game = IntPtr.Zero;
        for (var i = 0; i < 32; i++)
        {
            await Task.Delay(250);
            if (GameWindow(gameAtlas) is var g && g != IntPtr.Zero) game = g;
            HideLsWindow(game);
        }
    }

    /// <summary>Puts a window (the running game) back in front, restoring it if it was minimised.</summary>
    public static void BringToFront(IntPtr w)
    {
        if (!IsWindow(w)) return;
        if (IsIconic(w)) ShowWindow(w, SwRestore);
        SetForegroundWindow(w);
    }

    /// <summary>LS is scaling: its full-screen output window is showing.</summary>
    public static bool IsScaling() => LsWindows().Any(IsFullScreen);

    /// <summary>The game in front: the foreground window, unless that's LS or Game Atlas itself.</summary>
    public static IntPtr GameWindow(IntPtr gameAtlas)
    {
        var w = GetForegroundWindow();
        if (w == IntPtr.Zero || w == gameAtlas) return IntPtr.Zero;
        GetWindowThreadProcessId(w, out var pid);
        if (LsProcessIds().Contains(pid) || pid == Environment.ProcessId) return IntPtr.Zero;
        return w;
    }

    /// <summary>Presses LS's shortcut for the game in front and checks it took; one retry. Runs off the UI thread.</summary>
    public static async Task<LsToggleResult> ToggleAsync(IntPtr game, LsHotkey hotkey)
    {
        if (!LosslessScalingService.IsRunning()) return LsToggleResult.NotRunning;
        if (game == IntPtr.Zero || !IsWindow(game)) return LsToggleResult.NoGameWindow;
        if (IsElevated(game)) return LsToggleResult.GameIsAdmin;
        if (SHQueryUserNotificationState(out var state) == 0 && state == QunsRunningD3DFullScreen)
            return LsToggleResult.ExclusiveFullscreen;

        var before = IsScaling();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            SetForegroundWindow(game);
            await Task.Delay(120);
            Press(hotkey);
            for (var waited = 0; waited < 1500; waited += 100)
            {
                await Task.Delay(100);
                var now = IsScaling();
                if (now != before) return now ? LsToggleResult.TurnedOn : LsToggleResult.TurnedOff;
            }
        }
        return LsToggleResult.NoChange;
    }

    /// <summary>Modifiers down, key down, key up, modifiers up.</summary>
    private static void Press(LsHotkey hotkey)
    {
        var inputs = new List<Input>();
        foreach (var m in hotkey.Modifiers) inputs.Add(Key(m, up: false));
        inputs.Add(Key(hotkey.Key, up: false));
        inputs.Add(Key(hotkey.Key, up: true));
        foreach (var m in hotkey.Modifiers.Reverse()) inputs.Add(Key(m, up: true));
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Input>());
    }

    private static Input Key(ushort vk, bool up) => new()
    {
        Type = InputKeyboard,
        Ki = new KeybdInput { Vk = vk, Scan = (ushort)MapVirtualKey(vk, 0), Flags = up ? KeyeventfKeyup : 0 },
    };

    private static HashSet<uint> LsProcessIds()
    {
        var ids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(LosslessScalingService.ProcessName))
            using (p) ids.Add((uint)p.Id);
        return ids;
    }

    private static List<IntPtr> LsWindows()
    {
        var ids = LsProcessIds();
        var found = new List<IntPtr>();
        if (ids.Count == 0) return found;
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var pid);
            if (ids.Contains(pid) && IsWindowVisible(w)) found.Add(w);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool IsFullScreen(IntPtr w)
    {
        if (!GetWindowRect(w, out var r)) return false;
        var monitor = MonitorFromWindow(w, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        var m = info.Monitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    /// <summary>
    /// The game runs as administrator: Windows doesn't let a normal app send it keys. A process we can't even read
    /// the token of counts as elevated.
    /// </summary>
    private static bool IsElevated(IntPtr w)
    {
        GetWindowThreadProcessId(w, out var pid);
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero) return false;
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token)) return Marshal.GetLastWin32Error() == 5; // access denied
            try
            {
                return GetTokenInformation(token, TokenElevation, out var elevated, sizeof(int), out _) && elevated != 0
                    && !Environment.IsPrivilegedProcess;
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    private const int SwHide = 0, SwRestore = 9, InputKeyboard = 1, MonitorDefaultToNearest = 2, QunsRunningD3DFullScreen = 3, TokenElevation = 20;
    private const uint KeyeventfKeyup = 0x0002, ProcessQueryLimitedInformation = 0x1000, TokenQuery = 0x0008;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor; public Rect Work; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput { public ushort Vk; public ushort Scan; public uint Flags; public uint Time; public IntPtr ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int Dx, Dy; public uint MouseData, Flags, Time; public IntPtr ExtraInfo; }

    // The union is as large as its largest member (MOUSEINPUT), so the struct size matches what SendInput expects.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MouseInput Mi; [FieldOffset(0)] public KeybdInput Ki; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public int Type;
        public InputUnion U;
        public KeybdInput Ki { readonly get => U.Ki; set => U.Ki = value; }
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int cls, out int info, int length, out int returned);
}
