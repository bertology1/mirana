using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace GameAtlas.Core.FrameGen;

/// <summary>What happened when Game Atlas tried to start scaling with Lossless Scaling's own hotkey.</summary>
public enum LsHotkeyResult { Started, Stopped, SentNoChange, AlreadyScaling, AlreadyOff, NotInFront, NotRunning, NoHotkey, NotWindows }

/// <summary>
/// Starts Lossless Scaling's scaling (and so its frame generation) by pressing LS's own Scale hotkey, when the game is
/// in front and LS isn't already scaling (the hotkey toggles). LS's auto scale alone didn't start on the device.
/// The hotkey can be changed in LS at any time, so it is read from Settings.xml every time, right before it's pressed:
/// never kept.
/// </summary>
public static class LsHotkey
{
    /// <summary>The chord Settings.xml holds now (`Hotkey` S, `HotkeyModifierKeys` "Alt Control"), as virtual keys:
    /// modifiers first, the key last. Null when the file or the key can't be read.</summary>
    public static IReadOnlyList<ushort>? ReadChord(string settingsPath)
    {
        try
        {
            using var stream = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var root = XDocument.Load(stream).Root;
            return root is null ? null : ParseChord((string?)root.Element("Hotkey"), (string?)root.Element("HotkeyModifierKeys"));
        }
        catch (Exception) { return null; }
    }

    /// <summary>WPF's key and modifier names (what LS saves) as virtual keys. Null for no key or one it doesn't know.</summary>
    public static IReadOnlyList<ushort>? ParseChord(string? key, string? modifiers)
    {
        if (KeyCode(key?.Trim()) is not { } vk) return null;
        var chord = new List<ushort>();
        foreach (var m in (modifiers ?? "").Split([' ', ',', '+'], StringSplitOptions.RemoveEmptyEntries))
        {
            ushort? mod = m.ToLowerInvariant() switch
            {
                "control" or "ctrl" => 0x11,
                "alt" => 0x12,
                "shift" => 0x10,
                "windows" or "win" => 0x5B,
                "none" => null,
                _ => null,
            };
            if (mod is { } code && !chord.Contains(code)) chord.Add(code);
        }
        // Control, Alt, Shift, Windows: the order people press them in.
        chord.Sort((a, b) => Order(a).CompareTo(Order(b)));
        chord.Add(vk);
        return chord;

        static int Order(ushort m) => m switch { 0x11 => 0, 0x12 => 1, 0x10 => 2, _ => 3 };
    }

    /// <summary>How the chord reads to a person, for the log: "Ctrl + Alt + S".</summary>
    public static string Describe(IReadOnlyList<ushort> chord) =>
        string.Join(" + ", chord.Select(k => k switch
        {
            0x11 => "Ctrl", 0x12 => "Alt", 0x10 => "Shift", 0x5B => "Win",
            >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39 => ((char)k).ToString(),
            >= 0x70 and <= 0x87 => $"F{k - 0x6F}",
            _ => $"key 0x{k:X2}",
        }));

    private static ushort? KeyCode(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
        if (name.Length == 1 && char.IsAsciiLetter(name[0])) return char.ToUpperInvariant(name[0]);
        if (name.Length == 2 && name[0] == 'D' && char.IsAsciiDigit(name[1])) return (ushort)(0x30 + name[1] - '0');
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) return (ushort)(0x30 + name[0] - '0');
        if (name.Length is >= 2 and <= 3 && name[0] is 'F' or 'f' && int.TryParse(name[1..], out var f) && f is >= 1 and <= 24) return (ushort)(0x6F + f);
        if (name.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && name.Length == 7 && char.IsAsciiDigit(name[6])) return (ushort)(0x60 + name[6] - '0');
        return name.ToLowerInvariant() switch
        {
            "space" => 0x20, "tab" => 0x09, "enter" or "return" => 0x0D, "escape" => 0x1B, "back" => 0x08,
            "insert" => 0x2D, "delete" => 0x2E, "home" => 0x24, "end" => 0x23,
            "pageup" or "prior" => 0x21, "pagedown" or "next" => 0x22,
            "left" => 0x25, "up" => 0x26, "right" => 0x27, "down" => 0x28,
            "pause" => 0x13, "scroll" => 0x91, "capital" or "capslock" => 0x14, "snapshot" or "printscreen" => 0x2C,
            "multiply" => 0x6A, "add" => 0x6B, "subtract" => 0x6D, "decimal" => 0x6E, "divide" => 0x6F,
            "oemtilde" or "oem3" => 0xC0, "oemminus" => 0xBD, "oemplus" => 0xBB,
            "oemopenbrackets" or "oem4" => 0xDB, "oemclosebrackets" or "oem6" => 0xDD, "oempipe" or "oem5" => 0xDC,
            "oemsemicolon" or "oem1" => 0xBA, "oemquotes" or "oem7" => 0xDE, "oemcomma" => 0xBC, "oemperiod" => 0xBE,
            "oemquestion" or "oem2" => 0xBF, "oembackslash" or "oem102" => 0xE2,
            _ => null,
        };
    }

    /// <summary>
    /// The longest the player is told ahead of the press that frame generation is coming (#196). #251: a shorter wait
    /// gets a shorter notice (<see cref="LeadFor"/>), so the notice never holds frame generation back.
    /// </summary>
    public static readonly TimeSpan NoticeLead = TimeSpan.FromSeconds(5);

    /// <summary>What the player is told with the full <see cref="NoticeLead"/>.</summary>
    public const string NoticeText = "Frame generation starts in 5 seconds";

    /// <summary>
    /// #251: how long after LS's own auto-scale delay the hotkey fallback waits before pressing, so it never presses
    /// while LS is about to scale by itself (the hotkey toggles, so an early press would turn scaling off again).
    /// </summary>
    public static readonly TimeSpan AutoScaleGrace = TimeSpan.FromSeconds(1);

    /// <summary>#251: the same when LS was just restarted with new values (it needs a moment to load them).</summary>
    public static readonly TimeSpan RestartGrace = TimeSpan.FromSeconds(3);

    /// <summary>How long the fallback waits after the game is in front: LS's auto-scale delay plus the grace.</summary>
    public static TimeSpan FallbackWait(int autoScaleDelaySeconds, bool lsRestarted = false) =>
        TimeSpan.FromSeconds(Math.Max(0, autoScaleDelaySeconds)) + (lsRestarted ? RestartGrace : AutoScaleGrace);

    /// <summary>The notice's lead for a press <paramref name="wait"/> away: the whole wait, at most <see cref="NoticeLead"/>.</summary>
    public static TimeSpan LeadFor(TimeSpan wait) => wait < NoticeLead ? (wait < TimeSpan.Zero ? TimeSpan.Zero : wait) : NoticeLead;

    /// <summary>What the player is told for a press <paramref name="wait"/> away (#196, #251).</summary>
    public static string NoticeFor(TimeSpan wait)
    {
        var seconds = (int)Math.Ceiling(LeadFor(wait).TotalSeconds);
        return seconds <= 0 ? "Frame generation is starting" : $"Frame generation starts in {seconds} second{(seconds == 1 ? "" : "s")}";
    }

    /// <summary>
    /// Waits, then presses LS's current hotkey once if the game is in front, LS is running and it isn't scaling yet.
    /// <paramref name="isGame"/> says whether the window in front is the game's. With <paramref name="notice"/> (#196),
    /// the same checks are made <see cref="LeadFor"/> before the press (the wait stays the same in all), and only if
    /// they pass is the player told and the hotkey pressed when the lead is over.
    /// </summary>
    public static async Task<LsHotkeyResult> StartScalingAsync(string settingsPath, Func<nint, bool> isGame, TimeSpan wait,
        Action? notice = null, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return LsHotkeyResult.NotWindows;
        var lead = notice is null ? TimeSpan.Zero : LeadFor(wait);
        await Task.Delay(wait > lead ? wait - lead : TimeSpan.Zero, ct);
        string detail;
        if (notice is not null)
        {
            if (Check(settingsPath, isGame, scale: true, out detail, out _) is { } notReady)
            {
                LosslessService.Note?.Invoke("Lossless Scaling", $"Hotkey: {notReady}{detail}");
                return notReady;
            }
            notice();
            await Task.Delay(lead, ct);
        }
        var result = Press(settingsPath, isGame, scale: true, out detail);
        if (result == LsHotkeyResult.SentNoChange)
        {
            // LS shows its scaling window a moment after the hotkey.
            for (var i = 0; i < 6 && result == LsHotkeyResult.SentNoChange; i++)
            {
                await Task.Delay(500, ct);
                if (IsScaling()) result = LsHotkeyResult.Started;
            }
        }
        LosslessService.Note?.Invoke("Lossless Scaling", $"Hotkey: {result}{detail}");
        return result;
    }

    /// <summary>
    /// #202: LS's Scale hotkey is a toggle, so frame generation is turned off the same way it's turned on. After the
    /// wait, if the game is in front and LS is scaling, presses LS's current hotkey once and checks that scaling ended.
    /// Never presses when LS isn't scaling (that would start it).
    /// </summary>
    public static async Task<LsHotkeyResult> StopScalingAsync(string settingsPath, Func<nint, bool> isGame, TimeSpan wait,
        CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return LsHotkeyResult.NotWindows;
        await Task.Delay(wait, ct);
        var result = Press(settingsPath, isGame, scale: false, out var detail);
        if (result == LsHotkeyResult.SentNoChange)
        {
            for (var i = 0; i < 6 && result == LsHotkeyResult.SentNoChange; i++)
            {
                await Task.Delay(500, ct);
                if (!IsScaling()) result = LsHotkeyResult.Stopped;
            }
        }
        LosslessService.Note?.Invoke("Lossless Scaling", $"Hotkey (off): {result}{detail}");
        return result;
    }

    /// <summary>#202: On or Off with the same toggle, whichever is asked for.</summary>
    public static Task<LsHotkeyResult> SetScalingAsync(bool on, string settingsPath, Func<nint, bool> isGame, TimeSpan wait,
        Action? notice = null, CancellationToken ct = default) =>
        on ? StartScalingAsync(settingsPath, isGame, wait, notice, ct) : StopScalingAsync(settingsPath, isGame, wait, ct);

    private static LsHotkeyResult Press(string settingsPath, Func<nint, bool> isGame, bool scale, out string detail)
    {
        if (Check(settingsPath, isGame, scale, out detail, out var chord) is { } notReady) return notReady;
        Send(chord!);
        return LsHotkeyResult.SentNoChange;
    }

    /// <summary>
    /// Null when the hotkey can be pressed now to get to <paramref name="scale"/> (the chord is given), else why not.
    /// The hotkey toggles, so it's only pressed when LS isn't in that state already.
    /// </summary>
    private static LsHotkeyResult? Check(string settingsPath, Func<nint, bool> isGame, bool scale, out string detail, out IReadOnlyList<ushort>? chord)
    {
        detail = "";
        chord = null;
        var front = GetForegroundWindow();
        if (front == 0 || !isGame(front)) { detail = $" (in front: {ProcessName(front) ?? "nothing"})"; return LsHotkeyResult.NotInFront; }
        if (LsPids().Count == 0) return LsHotkeyResult.NotRunning;
        var scaling = IsScaling();
        if (scale && scaling) return LsHotkeyResult.AlreadyScaling;
        if (!scale && !scaling) return LsHotkeyResult.AlreadyOff;
        if (ReadChord(settingsPath) is not { } read) { detail = " (Settings.xml has no hotkey Game Atlas can press)"; return LsHotkeyResult.NoHotkey; }
        chord = read;
        detail = $" ({Describe(read)})";
        return null;
    }

    /// <summary>
    /// LS is scaling when one of its windows is a borderless window covering most of a screen (its output window over
    /// the game). Its own settings window has a title bar, so it never counts, whatever its size.
    /// </summary>
    public static bool IsScaling()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var pids = LsPids();
        if (pids.Count == 0) return false;
        var scaling = false;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (!pids.Contains(pid) || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            if ((GetWindowLong(hwnd, -16) & 0x00C00000) == 0x00C00000) return true; // WS_CAPTION: LS's own window
            if (!GetWindowRect(hwnd, out var r)) return true;
            var monitor = MonitorFromWindow(hwnd, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) return true;
            var screen = (long)(info.Monitor.Right - info.Monitor.Left) * (info.Monitor.Bottom - info.Monitor.Top);
            var area = (long)Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
            if (screen > 0 && area * 10 >= screen * 6) { scaling = true; return false; }
            return true;
        }, 0);
        return scaling;
    }

    /// <summary>The process that owns a window, by name (no .exe).</summary>
    public static string? ProcessName(nint hwnd)
    {
        if (hwnd == 0) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception) { return null; }
    }

    /// <summary>The id of the process that owns a window.</summary>
    public static int ProcessId(nint hwnd)
    {
        if (hwnd == 0) return 0;
        GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    /// <summary>#340: true when the window in front belongs to the game.</summary>
    public static bool InFront(Func<nint, bool> isGame) => OperatingSystem.IsWindows() && GetForegroundWindow() is var w && w != 0 && isGame(w);

    /// <summary>#340: presses one key (AMDNR's Home or Insert, an arrow, Enter) if the game is in front.</summary>
    public static bool PressIfInFront(ushort vk, Func<nint, bool> isGame)
    {
        if (!InFront(isGame)) return false;
        Send([vk]);
        return true;
    }

    private static HashSet<uint> LsPids()
    {
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(LsLocator.ProcessName)) using (p) pids.Add((uint)p.Id);
        return pids;
    }

    private static void Send(IReadOnlyList<ushort> chord)
    {
        foreach (var k in chord) Key(k, up: false);
        Thread.Sleep(40);
        for (var i = chord.Count - 1; i >= 0; i--) Key(chord[i], up: true);
    }

    private static void Key(ushort vk, bool up)
    {
        var extended = vk is >= 0x21 and <= 0x2E or 0x5B or 0x6F;
        var flags = (up ? 0x0002u : 0) | (extended ? 0x0001u : 0);
        keybd_event((byte)vk, (byte)MapVirtualKey(vk, 0), flags, 0);
        Thread.Sleep(10);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect Monitor; public Rect Work; public uint Flags; }
    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, nint lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, nint extra);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
}
