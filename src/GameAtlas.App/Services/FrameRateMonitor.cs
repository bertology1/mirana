using System.Runtime.InteropServices;
using GameAtlas.Core.Tuning;

namespace GameAtlas.App.Services;

/// <summary>
/// Frame-rate logging (#98), the PresentMon method: a real-time Windows event tracing (ETW) session on the DXGI
/// provider counts each Present call of the game in front. Nothing is injected into the game, so there's no overlay,
/// no GPU cost and nothing for anti-cheat to see. Frame times go into a fixed-size histogram (constant memory) only
/// while the game is in the foreground, checked once a second; one summary is saved per session.
/// <para>
/// Windows only lets administrators and members of the "Performance Log Users" group start a trace session. Game Atlas
/// never changes group membership itself: without it, <see cref="Status"/> says so and nothing is logged.
/// </para>
/// </summary>
public sealed partial class FrameRateMonitor : IDisposable
{
    private const string SessionName = "GameAtlas-FrameRate";
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private const ushort PresentStart = 42;

    public enum State { Off, Running, NoPermission, Failed }

    public State Status { get; private set; } = State.Off;

    private ulong _session;
    private ulong _trace = InvalidTrace;
    private nint _props;
    private nint _logfile;
    private nint _loggerName;
    private Thread? _thread;
    private Timer? _foreground;
    private EventRecordCallback? _callback; // kept alive while the trace runs

    // Frame-time histogram: 0.1 ms bins up to 250 ms; slower frames go in the last bin.
    private const int Bins = 2500;
    private readonly long[] _histogram = new long[Bins];
    private long _frames;
    private double _totalMs;
    private long _lastStamp;
    private volatile int _targetPid;
    private readonly int _ownPid = Environment.ProcessId;

    /// <summary>
    /// Whether this account may start a trace session: an elevated administrator, or a member of Performance Log Users
    /// (S-1-5-32-559). Read only; Game Atlas never changes group membership.
    /// </summary>
    public static bool CanTrace()
    {
        try
        {
            var principal = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)
                || principal.IsInRole(new System.Security.Principal.SecurityIdentifier("S-1-5-32-559"));
        }
        catch (Exception) { return false; }
    }

    /// <summary>Starts counting for a game session. False (and <see cref="Status"/> says why) if tracing isn't allowed.</summary>
    public bool Start()
    {
        Stop();
        Array.Clear(_histogram);
        _frames = 0;
        _totalMs = 0;
        _lastStamp = 0;
        _targetPid = 0;
        try
        {
            var size = 120 + 2 * 512;
            _props = Marshal.AllocHGlobal(size);
            Fill(_props, size);
            var err = StartTraceW(out _session, SessionName, _props);
            if (err == ErrorAlreadyExists)
            {
                // Left over from a crash: stop it and start again.
                Fill(_props, size);
                ControlTraceW(0, SessionName, _props, EventTraceControlStop);
                Fill(_props, size);
                err = StartTraceW(out _session, SessionName, _props);
            }
            if (err != 0)
            {
                Status = err == ErrorAccessDenied ? State.NoPermission : State.Failed;
                Free();
                return false;
            }
            var provider = DxgiProvider;
            err = EnableTraceEx2(_session, ref provider, EventControlCodeEnableProvider, TraceLevelInformation, 0, 0, 0, 0);
            if (err != 0) { Status = State.Failed; Stop(); return false; }

            _callback = OnEvent;
            _loggerName = Marshal.StringToHGlobalUni(SessionName);
            _logfile = Marshal.AllocHGlobal(LogfileSize);
            for (var i = 0; i < LogfileSize; i += 8) Marshal.WriteInt64(_logfile, i, 0);
            Marshal.WriteIntPtr(_logfile, 8, _loggerName);
            Marshal.WriteInt32(_logfile, 28, ProcessTraceModeRealTime | ProcessTraceModeEventRecord);
            Marshal.WriteIntPtr(_logfile, 424, Marshal.GetFunctionPointerForDelegate(_callback));
            _trace = OpenTraceW(_logfile);
            if (_trace == InvalidTrace) { Status = State.Failed; Stop(); return false; }
            var trace = _trace;
            _thread = new Thread(() => { try { ProcessTrace([trace], 1, 0, 0); } catch (Exception) { } })
            {
                IsBackground = true, Name = "Frame-rate trace", Priority = ThreadPriority.BelowNormal,
            };
            _thread.Start();
            // Once a second: which process is in front. Frames only count while it isn't Game Atlas.
            _foreground = new Timer(_ => _targetPid = ForegroundPid(), null, 0, 1000);
            Status = State.Running;
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Write("Frame-rate trace", ex);
            Status = State.Failed;
            Stop();
            return false;
        }
    }

    /// <summary>Stops counting and returns the session's frame rate, or null when too little was seen.</summary>
    public FrameStats? Stop()
    {
        _foreground?.Dispose();
        _foreground = null;
        if (_session != 0 && _props != 0)
        {
            Fill(_props, 120 + 2 * 512);
            ControlTraceW(_session, null, _props, EventTraceControlStop);
        }
        if (_trace != InvalidTrace) { CloseTrace(_trace); _trace = InvalidTrace; }
        _session = 0;
        _thread?.Join(2000);
        _thread = null;
        Free();
        if (Status == State.Running) Status = State.Off;
        return Summary();
    }

    private FrameStats? Summary()
    {
        if (_frames < 600 || _totalMs <= 0) return null; // under about 10 s of play
        var slowest = Math.Max(1, _frames / 100);
        long seen = 0;
        double sum = 0;
        for (var b = Bins - 1; b >= 0 && seen < slowest; b--)
        {
            var take = Math.Min(_histogram[b], slowest - seen);
            sum += take * (b + 0.5) / 10;
            seen += take;
        }
        return new FrameStats(1000.0 * _frames / _totalMs, 1000.0 / (sum / seen), (int)Math.Min(int.MaxValue, _frames), _totalMs / 1000);
    }

    private void OnEvent(nint record)
    {
        try
        {
            if (Marshal.ReadInt16(record, 40) != PresentStart) return;
            var pid = Marshal.ReadInt32(record, 12);
            var target = _targetPid;
            if (target == 0 || pid != target) return;
            var provider = new Guid(new ReadOnlySpan<byte>(ReadBytes(record, 24, 16)));
            if (provider != DxgiProvider) return;
            var stamp = Marshal.ReadInt64(record, 16); // 100 ns units
            if (_lastStamp != 0 && stamp > _lastStamp)
            {
                var ms = (stamp - _lastStamp) / 10000.0;
                if (ms < 1000) // longer gaps are pauses, not frames
                {
                    _histogram[Math.Min(Bins - 1, (int)(ms * 10))]++;
                    _frames++;
                    _totalMs += ms;
                }
            }
            _lastStamp = stamp;
        }
        catch (Exception) { }
    }

    private static byte[] ReadBytes(nint p, int offset, int length)
    {
        var b = new byte[length];
        Marshal.Copy(p + offset, b, 0, length);
        return b;
    }

    private int ForegroundPid()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0) return 0;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == _ownPid) { _lastStamp = 0; return 0; } // back in Game Atlas: not counted
        if (pid != _targetPid) _lastStamp = 0;
        return (int)pid;
    }

    private static void Fill(nint props, int size)
    {
        for (var i = 0; i < size; i += 4) Marshal.WriteInt32(props, i, 0);
        Marshal.WriteInt32(props, 0, size);           // Wnode.BufferSize
        Marshal.WriteInt32(props, 40, 1);             // Wnode.ClientContext: QPC timestamps
        Marshal.WriteInt32(props, 44, WnodeFlagTracedGuid);
        Marshal.WriteInt32(props, 48, 64);            // BufferSize (KB)
        Marshal.WriteInt32(props, 52, 4);             // MinimumBuffers
        Marshal.WriteInt32(props, 56, 16);            // MaximumBuffers
        Marshal.WriteInt32(props, 64, EventTraceRealTimeMode);
        Marshal.WriteInt32(props, 68, 1);             // FlushTimer: 1 s
        Marshal.WriteInt32(props, 116, 120);          // LoggerNameOffset
    }

    private void Free()
    {
        if (_props != 0) { Marshal.FreeHGlobal(_props); _props = 0; }
        if (_logfile != 0) { Marshal.FreeHGlobal(_logfile); _logfile = 0; }
        if (_loggerName != 0) { Marshal.FreeHGlobal(_loggerName); _loggerName = 0; }
    }

    public void Dispose() => Stop();

    // ------------------------------------------------------------------ Win32

    private const int LogfileSize = 448; // EVENT_TRACE_LOGFILEW on 64-bit Windows
    private const ulong InvalidTrace = ulong.MaxValue;
    private const int ErrorAccessDenied = 5;
    private const int ErrorAlreadyExists = 183;
    private const int WnodeFlagTracedGuid = 0x00020000;
    private const int EventTraceRealTimeMode = 0x00000100;
    private const int EventTraceControlStop = 1;
    private const int EventControlCodeEnableProvider = 1;
    private const byte TraceLevelInformation = 4;
    private const int ProcessTraceModeRealTime = 0x00000100;
    private const int ProcessTraceModeEventRecord = 0x10000000;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(nint record);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int StartTraceW(out ulong handle, string name, nint properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int ControlTraceW(ulong handle, string? name, nint properties, int control);

    [DllImport("advapi32.dll")]
    private static extern int EnableTraceEx2(ulong handle, ref Guid provider, int control, byte level, ulong anyKeyword, ulong allKeyword, int timeout, nint parameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern ulong OpenTraceW(nint logfile);

    [DllImport("advapi32.dll")]
    private static extern int ProcessTrace(ulong[] handles, int count, nint start, nint end);

    [DllImport("advapi32.dll")]
    private static extern int CloseTrace(ulong handle);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
}
