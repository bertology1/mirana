using System.Diagnostics;
using System.Runtime.InteropServices;
using GameAtlas.Core.InGame;
using Microsoft.UI.Dispatching;
using Microsoft.Win32.SafeHandles;
using Windows.Gaming.Input;

namespace GameAtlas.App.Services;

/// <summary>
/// #366/#379/#381: sees View + Menu (Create + Options) held while a game is in front, for the pause screen, and the shortcuts' View + RB and View + LB. Windows.Gaming.Input and XInput only
/// report to the program in front (on an Ally X neither saw the hold), so Xbox-class controllers are read with raw input
/// (<see cref="XboxPadListener"/>) and PlayStation ones from their input reports, both of which reach a program in the
/// background. Ten looks a second, and only while a game started from Game Atlas is running; stopped, it holds nothing
/// open. On a ROG Xbox Ally one press of the Library button opens the pause screen instead, and View + Menu, which games use for their
/// own shortcuts, does nothing (only if ASUS's device isn't there); the controllers are then read for the shortcuts alone. Which way saw the hold, and what each way saw at all, goes in the log.
/// </summary>
public sealed partial class HoldWatcher : IDisposable
{
    private const int PollMs = 100;
    private readonly DispatcherQueueTimer _timer;
    private readonly MenuHold _hold = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly bool[] _connected = new bool[4];
    private readonly List<SonyPad> _sony = [];
    private long _lookedAt = -10_000;
    private readonly ShortcutHold _shortcuts = new();
    private readonly List<PadButtons> _pads = [];
    private string? _source;
    private XboxPadListener? _xbox;
    private string _xboxIds = "";
    private readonly uint[] _packets = new uint[4];
    private int _xinputChanges;
    private long _bothSince = -1, _longest;

    /// <summary>Held for half a second, or the Library button pressed. UI thread.</summary>
    public event Action<string>? Held;
    /// <summary>#381: a shortcut's two buttons held for half a second. UI thread.</summary>
    public event Action<InGameShortcut>? Shortcut;
    /// <summary>Every look, about ten a second, for what else has to be checked while a game runs.</summary>
    public event Action? Looked;

    private readonly DispatcherQueue _dispatcher;
    private readonly Func<bool> _isXboxAlly, _shortcutsOn;
    private bool _hasLibrary;
    private LibraryButtonListener? _library;
    private string _libraryAt = "?";

    /// <param name="isXboxAlly">Whether this handheld has the Library button; asked when a game runs, not at startup.</param>
    /// <param name="shortcutsOn">Whether the shortcuts are wanted: with the Library button, the controllers are only read for them.</param>
    public HoldWatcher(DispatcherQueue dispatcher, Func<bool> isXboxAlly, Func<bool> shortcutsOn)
    {
        (_dispatcher, _isXboxAlly, _shortcutsOn) = (dispatcher, isXboxAlly, shortcutsOn);
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(PollMs);
        _timer.Tick += (_, _) => Look();
    }

    public bool Running => _timer.IsRunning;
    public bool UsesLibrary => _library is not null;
    /// <summary>One of the watched buttons is still down on a controller, as of the last look.</summary>
    public bool AnyDown => _pads.Any(p => p != PadButtons.None);

    public void Start()
    {
        if (_timer.IsRunning) return;
        _lookedAt = -10_000;
        (_xinputChanges, _bothSince, _longest, _xboxIds) = (0, -1, 0, "?"); // "?": the first look always notes what is there
        _libraryAt = "?";
        try { _hasLibrary = _isXboxAlly(); }
        catch (Exception ex) { _hasLibrary = false; CrashLog.Write("Hold watcher", ex); }
        _timer.Start();
        CrashLog.Note("In-game drawer", _hasLibrary ? "Watching for the Library button" : "Watching for View + Menu");
    }

    public void Stop()
    {
        if (!_timer.IsRunning) return;
        _timer.Stop();
        _pads.Clear();
        if (_library is { } library)
        {
            _library = null;
            library.Dispose();
            CrashLog.Note("In-game drawer", $"Stopped watching for the Library button (code 147). Codes seen from the handheld's own buttons: {library.Summary}");
        }
        CloseSony();
        var raw = _xbox?.Summary ?? "no Xbox-class controller";
        _xbox?.Dispose();
        _xbox = null;
        CrashLog.Note("In-game drawer", $"Stopped watching. Raw input: {raw}. XInput: {_connected.Count(c => c)} connected, {_xinputChanges} changes. View + Menu together: {(_longest == 0 ? "never" : $"{_longest} ms at most")}");
    }

    private void Look()
    {
        try
        {
            // An empty XInput slot is slow to ask, and a controller can connect mid-game: those every 3 seconds.
            var refresh = _clock.ElapsedMilliseconds - _lookedAt >= 3000;
            if (refresh)
            {
                _lookedAt = _clock.ElapsedMilliseconds;
                if (_hasLibrary) FindLibrary();
                if (_library is null || _shortcutsOn()) FindControllers();
                else CloseControllers();
            }
            _pads.Clear();
            _source = null;
            for (var i = 0; i < _connected.Length; i++)
            {
                if (!_connected[i] && !refresh) continue;
                _connected[i] = XInputGetState((uint)i, out var state) == 0;
                if (_connected[i] && state.Packet != _packets[i]) { _packets[i] = state.Packet; _xinputChanges++; }
                if (_connected[i]) See(Buttons(state.Buttons), "XInput");
            }
            foreach (var down in _xbox?.Down ?? []) See(down, "raw input");
            foreach (var pad in _sony) See(pad.Down, "PlayStation input report");
            foreach (var pad in Gamepad.Gamepads)
            {
                try { See(Buttons(pad.GetCurrentReading().Buttons), "Windows.Gaming.Input"); }
                catch (Exception) { } // unplugged meanwhile
            }
            var now = _clock.ElapsedMilliseconds;
            if (_source is null) _bothSince = -1;
            else
            {
                if (_bothSince < 0) _bothSince = now;
                _longest = Math.Max(_longest, Math.Max(1, now - _bothSince));
            }
            // With the Library button View + Menu is the game's own.
            if (_hold.Update(_source is not null && _library is null, DateTimeOffset.Now)) Held?.Invoke(_source!);
            if (_shortcuts.Update(_pads, DateTimeOffset.Now) is { } shortcut && _shortcutsOn()) Shortcut?.Invoke(shortcut);
        }
        catch (Exception ex) { CrashLog.Write("Hold watcher", ex); }
        Looked?.Invoke();
    }

    private void See(PadButtons down, string source)
    {
        _pads.Add(down);
        if (down.HasFlag(PadButtons.View | PadButtons.Menu)) _source ??= source;
    }

    public void Dispose() => Stop();

    // ---- XInput -----------------------------------------------------------------------------------------------------------

    private static PadButtons Buttons(ushort x) => ((x & 0x0020) != 0 ? PadButtons.View : 0) | ((x & 0x0010) != 0 ? PadButtons.Menu : 0)
        | ((x & 0x0100) != 0 ? PadButtons.LB : 0) | ((x & 0x0200) != 0 ? PadButtons.RB : 0);

    private static PadButtons Buttons(GamepadButtons b) => (b.HasFlag(GamepadButtons.View) ? PadButtons.View : 0) | (b.HasFlag(GamepadButtons.Menu) ? PadButtons.Menu : 0)
        | (b.HasFlag(GamepadButtons.LeftShoulder) ? PadButtons.LB : 0) | (b.HasFlag(GamepadButtons.RightShoulder) ? PadButtons.RB : 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY; }

    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint user, out XInputState state);

    // ---- The Library button -------------------------------------------------------------------------------------------------

    /// <summary>ASUS's device goes and comes back with sleep; listened to for as long as it's there.</summary>
    private void FindLibrary()
    {
        var found = Hid().Where(d => LibraryButton.IsButtonDevice(d.Vendor, d.Page)).Select(d => (d.Page, d.Usage)).Distinct().Order().ToList();
        var at = string.Join(", ", found.Select(f => $"{f.Page:X4}:{f.Usage:X4}"));
        if (at == _libraryAt) return;
        CrashLog.Note("In-game drawer", $"Library button: {(at.Length == 0 ? "ASUS's device isn't there, so View + Menu is used" : $"listening at {at}")}");
        _libraryAt = at;
        _library?.Dispose();
        _library = null;
        if (found.Count == 0) return;
        _library = new LibraryButtonListener(found, () => _dispatcher.TryEnqueue(() => { if (_timer.IsRunning) Held?.Invoke("Library button"); }));
    }

    // ---- PlayStation controllers --------------------------------------------------------------------------------------------

    private void FindControllers()
    {
        var all = Controllers();
        var xbox = all.Where(d => XboxReport.IsXbox(d.Path)).ToList();
        var ids = string.Join(", ", xbox.Select(d => XboxReport.Id(d.Path)));
        if (ids != _xboxIds) CrashLog.Note("In-game drawer", $"Raw input, Xbox-class controllers: {(ids.Length == 0 ? "none" : ids)}");
        _xboxIds = ids;
        if (xbox.Count > 0) (_xbox ??= new XboxPadListener()).SetDevices(xbox.Select(d => d.Handle).ToList());
        else { _xbox?.Dispose(); _xbox = null; }

        var found = all.Where(d => d.Vendor == SonyReport.Vendor && !XboxReport.IsXbox(d.Path)).ToList();
        foreach (var gone in _sony.Where(s => s.Ended || !found.Any(f => f.Path == s.Path)).ToList()) { gone.Dispose(); _sony.Remove(gone); }
        foreach (var (_, path, _, product) in found)
            if (!_sony.Any(s => s.Path == path) && SonyPad.Open(path, SonyReport.IsDualSense(product)) is { } pad) _sony.Add(pad);
    }

    private void CloseControllers()
    {
        CloseSony();
        _xbox?.Dispose();
        _xbox = null;
        _xboxIds = "?";
    }

    private void CloseSony()
    {
        foreach (var s in _sony) s.Dispose();
        _sony.Clear();
    }

    /// <summary>The game controllers Windows lists as raw input devices.</summary>
    private static List<(nint Handle, string Path, int Vendor, int Product)> Controllers()
    {
        var result = new List<(nint, string, int, int)>();
        foreach (var d in Hid())
        {
            if (d.Page != 1 || d.Usage is not (4 or 5)) continue;
            var name = new byte[1024];
            var size = (uint)name.Length / 2;
            if (GetRawInputDeviceInfoW(d.Handle, RidiDeviceName, name, ref size) is 0 or uint.MaxValue) continue;
            result.Add((d.Handle, System.Text.Encoding.Unicode.GetString(name).Split('\0')[0], d.Vendor, d.Product));
        }
        return result;
    }

    /// <summary>Every HID device Windows lists for raw input, keyboards and mice apart.</summary>
    private static List<(nint Handle, int Vendor, int Product, ushort Page, ushort Usage)> Hid()
    {
        var result = new List<(nint, int, int, ushort, ushort)>();
        var each = (uint)Marshal.SizeOf<RawDevice>();
        uint count = 0;
        if (GetRawInputDeviceList(null, ref count, each) != 0 || count == 0) return result;
        var devices = new RawDevice[count];
        var got = GetRawInputDeviceList(devices, ref count, each);
        if (got is 0 or uint.MaxValue) return result;
        for (var i = 0; i < got; i++)
        {
            if (devices[i].Type != RimTypeHid) continue;
            var info = new byte[32]; // RID_DEVICE_INFO: size, type, then vendor, product, version, usage page and usage
            BitConverter.GetBytes(info.Length).CopyTo(info, 0);
            var size = (uint)info.Length;
            if (GetRawInputDeviceInfoW(devices[i].Handle, RidiDeviceInfo, info, ref size) is 0 or uint.MaxValue) continue;
            result.Add((devices[i].Handle, BitConverter.ToInt32(info, 8), BitConverter.ToInt32(info, 12), BitConverter.ToUInt16(info, 20), BitConverter.ToUInt16(info, 22)));
        }
        return result;
    }

    /// <summary>
    /// One controller, read on its own thread: one fresh report every 90 ms, not the hundreds a second it sends, so this
    /// costs next to nothing while a game runs. The game keeps reading it as before (the device is shared).
    /// </summary>
    private sealed class SonyPad : IDisposable
    {
        private readonly SafeFileHandle _file;
        private readonly bool _dualSense;
        private readonly int _length;
        private volatile bool _stop, _ended;
        private volatile PadButtons _down;

        public string Path { get; }
        public PadButtons Down => _ended ? PadButtons.None : _down;
        public bool Ended => _ended;

        private SonyPad(string path, SafeFileHandle file, int length, bool dualSense)
        {
            (Path, _file, _length, _dualSense) = (path, file, length, dualSense);
            new Thread(Read) { IsBackground = true, Name = "PlayStation controller", Priority = ThreadPriority.BelowNormal }.Start();
        }

        public static SonyPad? Open(string path, bool dualSense)
        {
            var file = CreateFileW(path, GenericRead, ShareReadWrite, 0, OpenExisting, 0, 0);
            if (file.IsInvalid)
            {
                CrashLog.Note("In-game drawer", $"A PlayStation controller can't be read in the background (error {Marshal.GetLastWin32Error()})");
                file.Dispose();
                return null;
            }
            var length = 78;
            if (HidD_GetPreparsedData(file, out var data))
            {
                var caps = new byte[64]; // HIDP_CAPS: usage, usage page, then the input report's length
                if (HidP_GetCaps(data, caps) >= 0) length = BitConverter.ToUInt16(caps, 4);
                HidD_FreePreparsedData(data);
            }
            CrashLog.Note("In-game drawer", $"Reading a {(dualSense ? "DualSense" : "DualShock 4")} in the background ({length}-byte reports)");
            return new SonyPad(path, file, Math.Clamp(length, 10, 1024), dualSense);
        }

        private void Read()
        {
            var buffer = new byte[_length];
            try
            {
                while (!_stop)
                {
                    HidD_FlushQueue(_file);
                    if (!ReadFile(_file, buffer, buffer.Length, out var read, 0)) break; // unplugged, asleep or stopping
                    if (SonyReport.Buttons(buffer.AsSpan(0, read), _dualSense) is { } down) _down = down;
                    Thread.Sleep(90);
                }
            }
            catch (Exception ex) { if (!_stop) CrashLog.Write("PlayStation controller", ex); }
            finally { _ended = true; _file.Dispose(); }
        }

        public void Dispose()
        {
            _stop = true;
            try { if (!_file.IsClosed) CancelIoEx(_file, 0); }
            catch (Exception) { } // closed meanwhile
        }
    }

    private const uint RimTypeHid = 2, RidiDeviceName = 0x20000007, RidiDeviceInfo = 0x2000000B;
    private const uint GenericRead = 0x80000000, ShareReadWrite = 3, OpenExisting = 3;

    [StructLayout(LayoutKind.Sequential)] private struct RawDevice { public nint Handle; public uint Type; }

    [DllImport("user32.dll")] private static extern uint GetRawInputDeviceList([Out] RawDevice[]? list, ref uint count, uint size);
    [DllImport("user32.dll")] private static extern uint GetRawInputDeviceInfoW(nint device, uint command, byte[] data, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadFile(SafeFileHandle file, byte[] buffer, int length, out int read, nint overlapped);
    [DllImport("kernel32.dll")] private static extern bool CancelIoEx(SafeFileHandle file, nint overlapped);
    [DllImport("hid.dll")] private static extern bool HidD_FlushQueue(SafeFileHandle file);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle file, out nint data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(nint data, byte[] caps);
}
