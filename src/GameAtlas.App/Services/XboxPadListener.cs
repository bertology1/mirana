using System.Runtime.InteropServices;
using GameAtlas.Core.InGame;

namespace GameAtlas.App.Services;

/// <summary>
/// #366: Xbox-class controllers (a handheld's own controls included) while a game is in front. Windows turns XInput and
/// Windows.Gaming.Input off for a program that isn't in front; raw input with RIDEV_INPUTSINK is the documented way to get
/// reports in the background. A thread of its own with a message-only window; it only wakes when a report arrives.
/// The game keeps getting everything as before.
/// </summary>
public sealed unsafe partial class XboxPadListener : IDisposable
{
    private readonly ManualResetEventSlim _ready = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<nint, Device> _devices = [];
    private readonly Thread _worker;
    private uint _thread;
    private int _reports;
    private uint _seen; // the buttons seen so far, bit 0 is button 1

    private sealed class Device { public byte[]? Parser; public PadButtons Down; }

    public XboxPadListener()
    {
        _worker = new Thread(Run) { IsBackground = true, Name = "Xbox controller (raw input)" };
        _worker.Start();
    }

    /// <summary>What's down on each controller.</summary>
    public IReadOnlyList<PadButtons> Down { get { lock (_gate) return _devices.Values.Select(d => d.Down).ToList(); } }

    /// <summary>For the log: what arrived while the game was in front.</summary>
    public string Summary
    {
        get
        {
            var seen = Enumerable.Range(1, 32).Where(b => (Volatile.Read(ref _seen) & (1u << (b - 1))) != 0);
            return $"{Volatile.Read(ref _reports)} reports, buttons seen: {(_seen == 0 ? "none" : string.Join(", ", seen))}";
        }
    }

    /// <summary>The Xbox-class devices there now. Others are ignored, and one that went away no longer counts as held.</summary>
    public void SetDevices(IReadOnlyCollection<nint> handles)
    {
        lock (_gate)
        {
            foreach (var gone in _devices.Keys.Where(k => !handles.Contains(k)).ToList()) _devices.Remove(gone);
            foreach (var h in handles) _devices.TryAdd(h, new Device());
        }
    }

    private void Run()
    {
        nint window = 0;
        try
        {
            _thread = GetCurrentThreadId();
            window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
            var on = new RawInputDevice { Page = 1, Usage = 5, Flags = RidevInputSink, Target = window };
            if (window == 0 || !RegisterRawInputDevices(ref on, 1, (uint)sizeof(RawInputDevice)))
                CrashLog.Note("In-game drawer", $"Raw input for controllers was refused (error {Marshal.GetLastWin32Error()})");
            _ready.Set();
            while (GetMessageW(out var m, 0, 0, 0) > 0)
            {
                if (m.Message == WmInput) OnInput(m.LParam);
                DispatchMessageW(ref m); // Windows frees the report
            }
        }
        catch (Exception ex) { CrashLog.Write("Xbox controller (raw input)", ex); }
        finally
        {
            _ready.Set();
            var off = new RawInputDevice { Page = 1, Usage = 5, Flags = RidevRemove };
            RegisterRawInputDevices(ref off, 1, (uint)sizeof(RawInputDevice));
            if (window != 0) DestroyWindow(window);
        }
    }

    private void OnInput(nint input)
    {
        const int header = 24, data = header + 8; // RAWINPUTHEADER, then RAWHID's size and count (64-bit)
        uint size = 0;
        if (GetRawInputData(input, RidInput, null, ref size, header) != 0 || size is <= data or > 64 * 1024) return;
        var buffer = new byte[size];
        fixed (byte* p = buffer)
        {
            if (GetRawInputData(input, RidInput, p, ref size, header) != size || *(uint*)p != RimTypeHid) return;
            var handle = *(nint*)(p + 8);
            var (each, count) = (*(uint*)(p + header), *(uint*)(p + header + 4));
            if (each == 0 || count == 0 || data + (long)each * count > size) return;
            lock (_gate)
            {
                if (!_devices.TryGetValue(handle, out var device)) return;
                device.Parser ??= Parser(handle);
                if (device.Parser.Length == 0) return;
                var usages = stackalloc ushort[64];
                for (var i = 0; i < count; i++)
                {
                    uint pressed = 64;
                    fixed (byte* parser = device.Parser)
                        if (HidP_GetUsages(0 /* input */, 9 /* buttons */, 0, usages, ref pressed, parser, p + data + i * each, each) != HidpSuccess) continue;
                    var now = new ReadOnlySpan<ushort>(usages, (int)pressed);
                    device.Down = XboxReport.Buttons(now);
                    foreach (var b in now) if (b is >= 1 and <= 32) _seen |= 1u << (b - 1);
                    _reports++;
                }
            }
        }
    }

    private static byte[] Parser(nint device)
    {
        uint size = 0;
        if (GetRawInputDeviceInfoW(device, RidiPreparsedData, null, ref size) != 0 || size == 0) return [];
        var parser = new byte[size];
        fixed (byte* p = parser) return GetRawInputDeviceInfoW(device, RidiPreparsedData, p, ref size) is 0 or uint.MaxValue ? [] : parser;
    }

    public void Dispose()
    {
        _ready.Wait(1000);
        if (_thread != 0) PostThreadMessageW(_thread, WmQuit, 0, 0);
        // The registration is one per program: gone before the next listener makes its own, or this one would undo it.
        _worker.Join(1000);
    }

    private const uint WmInput = 0x00FF, WmQuit = 0x0012, RidInput = 0x10000003, RidiPreparsedData = 0x20000005, RimTypeHid = 2;
    private const uint RidevInputSink = 0x100, RidevRemove = 0x1;
    private const int HidpSuccess = 0x00110000;
    private static readonly nint HwndMessage = -3;

    [StructLayout(LayoutKind.Sequential)] private struct RawInputDevice { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public nint Window; public uint Message; public nint WParam, LParam; public uint Time; public int X, Y; public uint Private; }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(ref RawInputDevice device, uint count, uint size);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Msg message, nint window, uint min, uint max);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref Msg message);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(nint input, uint command, byte* data, ref uint size, uint headerSize);
    [DllImport("user32.dll")] private static extern uint GetRawInputDeviceInfoW(nint device, uint command, byte* data, ref uint size);
    [DllImport("hid.dll")] private static extern int HidP_GetUsages(int reportType, ushort page, ushort link, ushort* usages, ref uint count, byte* parser, byte* report, uint reportLength);
}
