using System.Runtime.InteropServices;
using GameAtlas.Core.InGame;

namespace GameAtlas.App.Services;

/// <summary>
/// The Library button (<see cref="LibraryButton"/>) while a game is in front, with raw input like
/// <see cref="XboxPadListener"/>: it only listens, so Armoury Crate SE keeps getting every press too.
/// </summary>
public sealed unsafe partial class LibraryButtonListener : IDisposable
{
    private readonly ManualResetEventSlim _ready = new();
    private readonly LibraryButton _button = new();
    private readonly SortedSet<int> _codes = [];
    private readonly IReadOnlyList<(ushort Page, ushort Usage)> _collections;
    private readonly Action _pressed;
    private readonly Thread _worker;
    private uint _thread;

    /// <param name="pressed">Called on the listener's own thread.</param>
    public LibraryButtonListener(IReadOnlyList<(ushort Page, ushort Usage)> collections, Action pressed)
    {
        (_collections, _pressed) = (collections, pressed);
        _worker = new Thread(Run) { IsBackground = true, Name = "Library button (raw input)" };
        _worker.Start();
    }

    /// <summary>For the log: every code ASUS's device sent, so a button with another code can be recognised.</summary>
    public string Summary { get { lock (_codes) return _codes.Count == 0 ? "none" : string.Join(", ", _codes); } }

    private void Run()
    {
        nint window = 0;
        try
        {
            _thread = GetCurrentThreadId();
            window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
            if (window == 0 || !Register(RidevInputSink, window))
                CrashLog.Note("In-game drawer", $"Raw input for the Library button was refused (error {Marshal.GetLastWin32Error()})");
            _ready.Set();
            while (GetMessageW(out var m, 0, 0, 0) > 0)
            {
                if (m.Message == WmInput) OnInput(m.LParam);
                DispatchMessageW(ref m); // Windows frees the report
            }
        }
        catch (Exception ex) { CrashLog.Write("Library button (raw input)", ex); }
        finally
        {
            _ready.Set();
            Register(RidevRemove, 0);
            if (window != 0) DestroyWindow(window);
        }
    }

    private bool Register(uint flags, nint target)
    {
        var all = _collections.Select(c => new RawInputDevice { Page = c.Page, Usage = c.Usage, Flags = flags, Target = target }).ToArray();
        fixed (RawInputDevice* p = all) return RegisterRawInputDevices(p, (uint)all.Length, (uint)sizeof(RawInputDevice));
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
            var (each, count) = (*(uint*)(p + header), *(uint*)(p + header + 4));
            if (each == 0 || count == 0 || data + (long)each * count > size) return;
            for (var i = 0; i < count; i++)
            {
                var report = new ReadOnlySpan<byte>(p + data + i * each, (int)each);
                if (LibraryButton.Code(report) is { } code) lock (_codes) _codes.Add(code);
                if (_button.Pressed(report, DateTimeOffset.Now)) _pressed();
            }
        }
    }

    public void Dispose()
    {
        _ready.Wait(1000);
        if (_thread != 0) PostThreadMessageW(_thread, WmQuit, 0, 0);
        _worker.Join(1000); // the registration is one per program: gone before the next listener makes its own
    }

    private const uint WmInput = 0x00FF, WmQuit = 0x0012, RidInput = 0x10000003, RimTypeHid = 2, RidevInputSink = 0x100, RidevRemove = 0x1;
    private static readonly nint HwndMessage = -3;

    [StructLayout(LayoutKind.Sequential)] private struct RawInputDevice { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public nint Window; public uint Message; public nint WParam, LParam; public uint Time; public int X, Y; public uint Private; }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(RawInputDevice* devices, uint count, uint size);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Msg message, nint window, uint min, uint max);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref Msg message);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(nint input, uint command, byte* data, ref uint size, uint headerSize);
}
