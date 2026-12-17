using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GameAtlas.Core.FrameGen;
using GameAtlas.Core.Models;
using Microsoft.UI.Dispatching;

namespace GameAtlas.App.Services;

/// <summary>
/// Works out which exe a game really runs as after Play (#127). For up to 120 s it looks at the foreground window,
/// whenever Windows reports a change (the <see cref="ForegroundWatcher"/> hook) and every 500 ms, and hands each one
/// to <see cref="GameWindowPicker"/>: the first new process with a real, visible window that stays in front for 3 s.
/// Runs without elevation; an elevated game's path can't be read, so only its name is kept then.
/// </summary>
public sealed partial class GameProcessResolver : IDisposable
{
    private readonly DispatcherQueue _dispatcher;
    private readonly int _ownProcess = Environment.ProcessId;
    private DispatcherQueueTimer? _timer;
    private GameWindowPicker? _picker;
    private HashSet<int> _before = [];
    private Game? _game;

    /// <summary>The game and the window picked for it.</summary>
    public event Action<Game, GameWindowPicker.Seen>? Resolved;

    public GameProcessResolver(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

    public bool Watching => _picker is not null;

    /// <summary>Starts watching for <paramref name="game"/>; call just before the launch, so its processes count as new.</summary>
    public void Start(Game game, IReadOnlyCollection<string> extraSkip)
    {
        Stop();
        _game = game;
        _before = ProcessIds();
        _picker = new GameWindowPicker(DateTimeOffset.Now, extraSkip);
        _timer = _dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(500);
        _timer.Tick += (_, _) => Look(0);
        _timer.Start();
        CrashLog.Note("Game exe", $"Watching after the launch of {game.Title}");
    }

    /// <summary>From the foreground hook: a window came to the front.</summary>
    public void OnForeground(nint hwnd)
    {
        if (_picker is not null) Look(hwnd);
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
        _picker = null;
        _game = null;
    }

    private void Look(nint hwnd)
    {
        if (_picker is null || _game is null) return;
        var now = DateTimeOffset.Now;
        if (_picker.Expired(now))
        {
            CrashLog.Note("Game exe", $"Nothing stayed in front within {GameExeLookup.WatchFor.TotalSeconds:0} s of launching {_game.Title}");
            Stop();
            return;
        }
        var seen = Describe(hwnd == 0 ? GetForegroundWindow() : hwnd);
        if (_picker.Observe(seen, now) is not { } picked) return;
        var game = _game;
        Stop();
        CrashLog.Note("Game exe", $"{game.Title} runs as {picked.ExeName} ({picked.Width}×{picked.Height})");
        Resolved?.Invoke(game, picked);
    }

    private GameWindowPicker.Seen? Describe(nint hwnd)
    {
        if (hwnd == 0) return null;
        try
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == _ownProcess) return null;
            var path = ImagePath(pid);
            string exe;
            if (path is not null) exe = Path.GetFileName(path);
            else
            {
                using var p = Process.GetProcessById((int)pid);
                exe = p.ProcessName + ".exe";
            }
            GetWindowRect(hwnd, out var r);
            var style = GetWindowLongPtr(hwnd, GwlExStyle);
            return new GameWindowPicker.Seen(
                (int)pid, exe, path, Title(hwnd), !_before.Contains((int)pid), IsWindowVisible(hwnd),
                (style & WsExToolWindow) != 0, r.Right - r.Left, r.Bottom - r.Top);
        }
        catch (Exception) { return null; } // the process ended or can't be read
    }

    private static HashSet<int> ProcessIds()
    {
        var ids = new HashSet<int>();
        foreach (var p in Process.GetProcesses()) using (p) ids.Add(p.Id);
        return ids;
    }

    /// <summary>The exe's full path, readable without elevation for most processes (null for an elevated one).</summary>
    private static string? ImagePath(uint pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally { CloseHandle(handle); }
    }

    private static string? Title(nint hwnd)
    {
        var buffer = new StringBuilder(256);
        return GetWindowText(hwnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : null;
    }

    public void Dispose() => Stop();

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern long GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int max);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint process, int flags, StringBuilder name, ref int size);
}
