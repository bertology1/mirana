using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace GameAtlas.App.Services;

/// <summary>
/// Keeps controller input in step with the real foreground window (#33).
/// <para>When Game Atlas starts at sign-in (startup task), Windows may not let it take the foreground while the
/// shell is still loading: the window covers the screen but <c>Activated</c> never reports it active, so the
/// gamepad was never polled. This takes the foreground with retries for up to 15 s, and follows foreground changes
/// from Windows itself (EVENT_SYSTEM_FOREGROUND), so a missed <c>Activated</c> can't leave input off.</para>
/// </summary>
public sealed partial class ForegroundWatcher : IDisposable
{
    private const uint EventSystemForeground = 0x0003;
    private const uint WinEventOutOfContext = 0x0000;
    private const int SwRestore = 9;

    private readonly nint _hwnd;
    private readonly DispatcherQueue _dispatcher;
    private readonly WinEventProc _proc; // kept alive for the hook
    private readonly nint _hook;
    private DispatcherQueueTimer? _retry;
    private bool? _last;

    /// <summary>True when Game Atlas became the foreground window, false when something else did.</summary>
    public event Action<bool>? Changed;
    /// <summary>Still not in front after a few seconds of trying: the user has to tap the screen.</summary>
    public event Action? NeedsTap;
    /// <summary>Any window became the foreground window (#127: the game process resolver watches this after a launch).</summary>
    public event Action<nint>? ForegroundWindowChanged;

    public ForegroundWatcher(nint hwnd, DispatcherQueue dispatcher)
    {
        _hwnd = hwnd;
        _dispatcher = dispatcher;
        _proc = OnWinEvent;
        try { _hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, 0, _proc, 0, 0, WinEventOutOfContext); }
        catch (Exception ex) { CrashLog.Write("Foreground hook", ex); }
    }

    public bool IsForeground => GetForegroundWindow() == _hwnd;

    /// <summary>Reports the current state now (so a missed Activated is corrected at once).</summary>
    public void Check() => Report(IsForeground);

    /// <summary>
    /// At startup: ask for the foreground every 500 ms for up to 15 s, attaching to the foreground window's input
    /// thread when a plain request is refused. Logs how long it took and how many controllers were connected.
    /// </summary>
    public void TakeForeground()
    {
        var clock = Stopwatch.StartNew();
        var warned = false;
        _retry?.Stop();
        _retry = _dispatcher.CreateTimer();
        _retry.Interval = TimeSpan.FromMilliseconds(500);
        void Attempt()
        {
            if (IsForeground)
            {
                _retry?.Stop();
                CrashLog.Note("Startup", $"In the foreground after {clock.ElapsedMilliseconds} ms · controllers: {Controllers()}");
                Report(true);
                return;
            }
            Request();
            if (IsForeground) return; // reported on the next tick or by the hook
            if (!warned && clock.Elapsed > TimeSpan.FromSeconds(5))
            {
                warned = true;
                NeedsTap?.Invoke();
            }
            if (clock.Elapsed > TimeSpan.FromSeconds(15))
            {
                _retry?.Stop();
                CrashLog.Note("Startup", $"Not in the foreground after 15 s · controllers: {Controllers()}");
            }
        }
        _retry.Tick += (_, _) => Attempt();
        Attempt();
        _retry.Start();
    }

    /// <summary>Stops asking: the player is going back to a game.</summary>
    public void StopTaking() => _retry?.Stop();

    private void Request()
    {
        try
        {
            if (IsIconic(_hwnd)) ShowWindow(_hwnd, SwRestore);
            if (SetForegroundWindow(_hwnd)) return;
            // Windows only lets the foreground thread hand over focus: borrow its input state for this one call.
            var foreground = GetForegroundWindow();
            var theirs = foreground == 0 ? 0u : GetWindowThreadProcessId(foreground, out _);
            var ours = GetCurrentThreadId();
            if (theirs == 0 || theirs == ours) return;
            if (!AttachThreadInput(ours, theirs, true)) return;
            try
            {
                BringWindowToTop(_hwnd);
                SetForegroundWindow(_hwnd);
            }
            finally { AttachThreadInput(ours, theirs, false); }
        }
        catch (Exception ex) { CrashLog.Write("Take foreground", ex); }
    }

    private void OnWinEvent(nint hook, uint type, nint hwnd, int idObject, int idChild, uint thread, uint time) =>
        _dispatcher.TryEnqueue(() =>
        {
            Report(IsForeground);
            ForegroundWindowChanged?.Invoke(hwnd);
        });

    private void Report(bool foreground)
    {
        if (_last == foreground) return;
        _last = foreground;
        Changed?.Invoke(foreground);
    }

    private static int Controllers()
    {
        try { return Windows.Gaming.Input.Gamepad.Gamepads.Count; }
        catch (Exception) { return -1; }
    }

    public void Dispose()
    {
        _retry?.Stop();
        if (_hook != 0) UnhookWinEvent(_hook);
    }

    private delegate void WinEventProc(nint hook, uint type, nint hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool on);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
