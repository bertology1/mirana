using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GameAtlas.Core.Platform;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// Lossless Scaling for Game Atlas (#122, #123, #125): finds it, does the one-time elevated setup, starts it hidden
/// through the scheduled task, and writes its settings through <see cref="LsSettingsWriter"/>. Nothing here runs on
/// the UI thread. LS is sold separately: Game Atlas never ships or loads any of its files (#136).
/// </summary>
public sealed class LosslessService : ILsProcess
{
    /// <summary>Where notes go (Game Atlas: its crash log; the broker: its own log). Area, message.</summary>
    public static Action<string, string>? Note { get; set; }
    /// <summary>Where failures go. Area, exception.</summary>
    public static Action<string, Exception>? Error { get; set; }

    private readonly string _backupDir;
    private readonly string? _privateCopy;
    private readonly string _localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private LsSettingsWriter? _writer;

    public LosslessService(string dataDir)
    {
        _backupDir = Path.Combine(dataDir, "ls-backups");
        _privateCopy = LsSettingsWriter.PrivateCopyFor(dataDir);
        _focusFile = Path.Combine(dataDir, LsTask.FocusFileName);
    }

    /// <summary>#241: where the game's window is written for the task's script, before LS is started over a game.</summary>
    private readonly string _focusFile;

    /// <summary>The last worked-out state (cached; <see cref="RefreshAsync"/> updates it at start, on resume and when settings open).</summary>
    public LsStatus Status { get; private set; } = LsStatus.NotInstalled;
    /// <summary>Close-to-tray is on in LS's own settings, so closing a stray LS window only hides it.</summary>
    public bool CloseToTrayConfirmed => Status.Read?.Settings?.CloseToTray == true;
    public event Action<LsStatus>? Changed;

    /// <summary>Settings › Frame Generation's hidden developer toggle (#124): write on an untested LS version.</summary>
    public bool AllowUntested { get; set; }

    public LsSettingsWriter? Writer => _writer;

    public async Task<LsStatus> RefreshAsync(int setupVersion)
    {
        await _refresh.WaitAsync();
        try
        {
            var status = await Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                var install = new LsLocator(Registries.Default, FileVersion, _localAppData).Locate();
                var located = clock.ElapsedMilliseconds;
                if (install is null)
                {
                    if (Status.Install is not null || Status.Availability != LsAvailability.NotInstalled)
                        Note?.Invoke("Lossless Scaling", $"Not installed (looked in {located} ms)");
                    return LsStatus.NotInstalled;
                }
                LsSettingsWriter.SetPrivateCopyAside(_privateCopy, _backupDir, m => Note?.Invoke("LS settings", m)); // #374
                var read = LsSettingsReader.Read(install.SettingsPath, install.FileVersion, AllowUntested);
                var (xml, missing) = QueryTask();
                // #123: only a task Windows says is missing, or one that starts another exe, needs the setup again. When
                // the query itself fails (access, a busy Task Scheduler), the setup Game Atlas recorded stands: asking
                // for permission again every time is worse than one failed start, which is logged.
                var taskOk = xml is not null ? !LsTask.NeedsRepair(xml, install.ExePath) : !missing && setupVersion >= LsTask.SetupVersion;
                var s = LsStatus.Compute(install, read, setupVersion, taskOk, AllowUntested);
                Note?.Invoke("Lossless Scaling",
                    $"{install.ExePath} · {install.FileVersion} · build {install.SteamBuildId ?? "?"} · located in {located} ms · " +
                    $"settings {read.Gate} · task {(xml is not null ? (taskOk ? "ok" : "starts another exe") : missing ? "missing" : "couldn't be read, assumed ok")} · {s.Availability}");
                return s;
            });
            if (status.Install is { } i)
                _writer = new LsSettingsWriter(i.SettingsPath, _backupDir, () => i.FileVersion, this)
                {
                    AllowUntested = AllowUntested,
                    PrivateCopy = _privateCopy,
                    Log = m => Note?.Invoke("LS settings", m),
                };
            else _writer = null;
            var changed = status.Availability != Status.Availability || status.Version != Status.Version || status.Corrupt != Status.Corrupt;
            Status = status;
            if (changed) Changed?.Invoke(status);
            return status;
        }
        finally { _refresh.Release(); }
    }

    private static Version? FileVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        return info.FileVersion is { } v && Version.TryParse(v.Split(' ')[0], out var parsed)
            ? parsed
            : new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    // ---- Is LS running? -------------------------------------------------------------------------------------------

    /// <summary>A LosslessScaling process whose exe is the installed one; by name alone when the path can't be read (LS runs elevated).</summary>
    public bool IsRunning()
    {
        var exe = Status.Install?.ExePath;
        var found = false;
        foreach (var p in Process.GetProcessesByName(LsLocator.ProcessName))
        {
            using (p)
            {
                if (found) continue;
                var path = ImagePath((uint)p.Id);
                found = path is null || exe is null || string.Equals(path, exe, StringComparison.OrdinalIgnoreCase);
            }
        }
        return found;
    }

    // ---- Start and stop -------------------------------------------------------------------------------------------

    /// <summary>Starts LS through the task (no UAC prompt, minimised), then hides any window it shows (#123).</summary>
    public async Task StartAsync(CancellationToken ct)
    {
        if (IsRunning()) return;
        var focus = GetForegroundWindow();
        var code = await RunAsync("schtasks.exe", $"/Run /TN \"{LsTask.Name}\"", ct);
        Note?.Invoke("Lossless Scaling", $"Started through the task (schtasks exit {code})");
        if (code != 0) return;
        _ = Task.Run(() => HideStrayWindowAsync(focus));
    }

    /// <summary>
    /// Starts LS unless it's running: at app start (a game has frame generation on), before a game launches, and from the
    /// widget. <paramref name="gameWindow"/> (#241): a game in front behind Game Bar, which gets the front back once Game
    /// Bar closes.
    /// </summary>
    public async Task EnsureRunningAsync(long gameWindow = 0)
    {
        if (Status.Availability is not (LsAvailability.Ready or LsAvailability.UnsupportedVersion)) return;
        try
        {
            if (gameWindow != 0 && !IsRunning())
            {
                try { await File.WriteAllTextAsync(_focusFile, gameWindow.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Note?.Invoke("Lossless Scaling", $"Couldn't note the game's window: {ex.Message}"); }
            }
            await Task.Run(() => StartAsync(CancellationToken.None));
        }
        catch (Exception ex) { Error?.Invoke("Start Lossless Scaling", ex); }
    }

    /// <summary>
    /// Never activates LS's window. If it shows one anyway: wait 1 s, close it to the tray (only when Close to tray is
    /// confirmed in its settings, so closing can't quit it), and put back whatever was in front.
    /// </summary>
    private async Task HideStrayWindowAsync(nint focus)
    {
        var until = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < until)
        {
            await Task.Delay(250);
            var window = VisibleWindow();
            if (window == 0) continue;
            await Task.Delay(1000);
            window = VisibleWindow();
            if (window == 0) return;
            if (CloseToTrayConfirmed)
            {
                PostMessage(window, WmClose, 0, 0);
                Note?.Invoke("Lossless Scaling", "Its window showed; closed it to the tray");
            }
            else Note?.Invoke("Lossless Scaling", "Its window showed; Close to tray isn't confirmed, so it was left open");
            // Never take the foreground back here: a game may have started meanwhile, and putting Game Atlas in front
            // took its focus (Game options opened over it, and LS's auto scale never started). The task's script
            // gives the foreground back from the elevated side.
            return;
        }
    }

    /// <summary>Stops LS for a settings write (#125): WM_CLOSE, then the task's /End (LS is elevated), then a kill.</summary>
    public async Task<bool> StopAsync(TimeSpan grace, CancellationToken ct)
    {
        foreach (var w in Windows()) PostMessage(w, WmClose, 0, 0);
        if (await WaitAsync(() => !IsRunning(), grace, ct)) return true;
        // LS is elevated, so the close above doesn't reach it: the task's script stops it when it's running (setup 2).
        await RunAsync("schtasks.exe", $"/Run /TN \"{LsTask.Name}\"", ct);
        if (await WaitAsync(() => !IsRunning(), TimeSpan.FromSeconds(4), ct)) return true;
        await RunAsync("schtasks.exe", $"/End /TN \"{LsTask.Name}\"", ct);
        if (await WaitAsync(() => !IsRunning(), TimeSpan.FromSeconds(2), ct)) return true;
        foreach (var p in Process.GetProcessesByName(LsLocator.ProcessName))
            using (p) try { p.Kill(); } catch (Exception) { }
        return await WaitAsync(() => !IsRunning(), TimeSpan.FromSeconds(2), ct);
    }

    private static async Task<bool> WaitAsync(Func<bool> done, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (done()) return true;
            await Task.Delay(100, ct);
        }
        return done();
    }

    // ---- Setup (#123) ---------------------------------------------------------------------------------------------

    public enum SetupResult { Done, Declined, Failed }

    /// <summary>
    /// The one-time setup: registers the task elevated (Windows asks once), then turns on Minimize and Close to tray
    /// and turns off Start with Windows in LS's settings. Returns Declined when the permission prompt is refused.
    /// </summary>
    public async Task<SetupResult> SetupAsync()
    {
        if (Status.Install is not { } install) return SetupResult.Failed;
        var xmlPath = Path.Combine(Path.GetTempPath(), "GameAtlas-LosslessScaling-task.xml");
        await File.WriteAllTextAsync(xmlPath, LsTask.Xml(install.ExePath, UserSid(), _focusFile), Encoding.Unicode);
        try
        {
            var code = await RunElevatedAsync("schtasks.exe", $"/Create /TN \"{LsTask.Name}\" /XML \"{xmlPath}\" /F");
            if (code is null) return SetupResult.Declined;
            if (code != 0) { Note?.Invoke("Lossless Scaling", $"Setup: schtasks exit {code}"); return SetupResult.Failed; }
        }
        finally { try { File.Delete(xmlPath); } catch (Exception) { } }
        Note?.Invoke("Lossless Scaling", $"Setup: task {LsTask.Name} registered for {install.ExePath}");
        await ApplyTraySettingsAsync();
        return SetupResult.Done;
    }

    /// <summary>MinimizeToTray, CloseToTray on and StartAtWindowsStartup off, through the transactional writer.</summary>
    public async Task<LsWriteResult> ApplyTraySettingsAsync()
    {
        if (_writer is null) return LsWriteResult.NotWritable;
        var result = await _writer.ApplyAsync(doc =>
        {
            var root = doc.Root!;
            var changed = false;
            foreach (var (name, value) in new[] { ("MinimizeToTray", "true"), ("CloseToTray", "true"), ("StartAtWindowsStartup", "false") })
                if (root.Element(name) is { } e && e.Value != value) { e.Value = value; changed = true; }
            return changed;
        });
        Note?.Invoke("Lossless Scaling", $"Tray settings: {result}");
        return result;
    }

    /// <summary>Removes the task and its \GameAtlas folder (Settings › Frame Generation, and before uninstalling, #136).</summary>
    public async Task<bool> RemoveSetupAsync()
    {
        const string script =
            "$s=New-Object -ComObject Schedule.Service;$s.Connect();" +
            "try{$f=$s.GetFolder('\\GameAtlas');foreach($t in @($f.GetTasks(1))){$f.DeleteTask($t.Name,0)};$s.GetFolder('\\').DeleteFolder('GameAtlas',0)}catch{}";
        var code = await RunElevatedAsync("powershell.exe", $"-NoProfile -WindowStyle Hidden -Command \"{script}\"");
        Note?.Invoke("Lossless Scaling", $"Setup removed (exit {code?.ToString() ?? "declined"})");
        return code == 0;
    }

    /// <summary>
    /// The registered task's XML; or none, with whether Windows said it doesn't exist (as opposed to a query that
    /// failed for another reason, such as access).
    /// </summary>
    private static (string? Xml, bool Missing) QueryTask()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{LsTask.Name}\" /XML")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            });
            if (p is null) return (null, false);
            // schtasks writes UTF-16 to a pipe on some Windows builds and the console code page on others.
            using var bytes = new MemoryStream();
            p.StandardOutput.BaseStream.CopyTo(bytes);
            var error = p.StandardError.ReadToEnd();
            var raw = bytes.ToArray();
            var output = raw.Length > 1 && raw.Take(200).Count(b => b == 0) > 20 ? Encoding.Unicode.GetString(raw) : Encoding.UTF8.GetString(raw);
            p.WaitForExit(3000);
            if (p.ExitCode == 0 && output.Contains("<Task", StringComparison.Ordinal)) return (output, false);
            return (null, error.Contains("cannot find", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception) { return (null, false); }
    }

    private static async Task<int> RunAsync(string exe, string args, CancellationToken ct)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });
            if (p is null) return -1;
            await p.WaitForExitAsync(ct);
            return p.ExitCode;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return -1; }
    }

    /// <summary>Runs a command elevated: Windows asks for permission. Null when the prompt is declined.</summary>
    private static async Task<int?> RunElevatedAsync(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (p is null) return -1;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return null; } // ERROR_CANCELLED: the prompt was declined
    }

    private static string? UserSid()
    {
        try { return System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value; }
        catch (Exception) { return null; }
    }

    // ---- Windows of the LS process ----------------------------------------------------------------------------------

    private static List<nint> Windows()
    {
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(LsLocator.ProcessName)) using (p) pids.Add((uint)p.Id);
        var found = new List<nint>();
        if (pids.Count == 0) return found;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pids.Contains(pid) && GetWindow(hwnd, GwOwner) == 0) found.Add(hwnd);
            return true;
        }, 0);
        return found;
    }

    /// <summary>LS's main window when it is visible on screen (not minimised to the tray).</summary>
    private static nint VisibleWindow() =>
        Windows().FirstOrDefault(w => IsWindowVisible(w) && !IsIconic(w) && GetWindowRect(w, out var r) && r.Right - r.Left > 200);

    private static string? ImagePath(uint pid)
    {
        var handle = OpenProcess(0x1000, false, pid);
        if (handle == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally { CloseHandle(handle); }
    }

    private const uint WmClose = 0x0010;
    private const uint GwOwner = 4;

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, nint lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint process, int flags, StringBuilder name, ref int size);
}
