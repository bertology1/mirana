using System.Diagnostics;
using GameAtlas.App.Services;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Navigation;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace GameAtlas.App;

/// <summary>
/// #315: Game Atlas measures itself on the device: start-up, resume, idle on Home, scrolling, a library sync and its
/// cost while a game runs, each on battery and plugged in. Numbers go to perf.jsonl and performance-report.md in the
/// data folder and to Settings › About › Performance; nothing is sent anywhere. Every measure is cheap: a timestamp,
/// a 10 s sample of the process's own counters, or frame times only while a direction is held.
/// </summary>
public sealed partial class MainWindow
{
    private PerfStore? _perf;
    private DispatcherQueueTimer? _perfTimer;
    private DateTime _lastInputAt = DateTime.UtcNow;
    private bool _idleMeasured, _gameMeasured;
    private DateTime? _gameInFrontSince;
    private Stopwatch? _resumeClock;

    private PerfStore Perf => _perf ??= new PerfStore(Path.Combine(_services.DataDir, "perf.jsonl"));

    private static PowerSource PowerNow() => PowerInfo.Battery().OnBattery ? PowerSource.Battery : PowerSource.PluggedIn;

    private void RecordPerf(string measure, double value, string? note = null)
    {
        if (IsDemo || Performance.Find(measure) is not { } m) return;
        try
        {
            var power = PowerNow();
            Perf.Add(new PerfResult(measure, power, value, DateTimeOffset.UtcNow, note));
            CrashLog.Note("Performance", $"{m.Name}: {Performance.Format(value, m.Unit)} ({(power == PowerSource.Battery ? "battery" : "plugged in")}){(note is null ? "" : $", {note}")}");
            WritePerfReport();
        }
        catch (Exception ex) { CrashLog.Note("Performance", ex.GetType().Name); }
    }

    private string PerfReportText()
    {
        string device = "this device";
        try { var d = _services.Device.Value; device = d.HandheldName ?? $"{d.Manufacturer} {d.Model}".Trim(); }
        catch (Exception) { }
        return Performance.Report(Perf.All(), SystemIntegration.FullVersion.ToString(), device);
    }

    private void WritePerfReport()
    {
        try { File.WriteAllText(Path.Combine(_services.DataDir, "performance-report.md"), PerfReportText()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Called once Home is drawn at start: start-up time, cold or warm, then the idle and game watch.</summary>
    private void InitPerformance()
    {
        if (IsDemo) return;
        try
        {
            void FirstFrame(object? s, object e)
            {
                CompositionTarget.Rendering -= FirstFrame;
                var started = Process.GetCurrentProcess().StartTime.ToUniversalTime();
                var seconds = Math.Round((DateTime.UtcNow - started).TotalSeconds, 2);
                var boot = DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
                var marker = Path.Combine(_services.DataDir, "once", "last-start-boot");
                DateTimeOffset? last = null;
                try { if (File.Exists(marker) && DateTimeOffset.TryParse(File.ReadAllText(marker), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var l)) last = l; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                var cold = Performance.IsColdStart(boot, last);
                try { Directory.CreateDirectory(Path.GetDirectoryName(marker)!); File.WriteAllText(marker, boot.ToString("o", System.Globalization.CultureInfo.InvariantCulture)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                // A start long after sign-in that waited on the Beta Terms or a dialog isn't a start-up time.
                if (seconds is > 0 and < 120) RecordPerf(cold ? Performance.ColdStart : Performance.WarmStart, seconds, $"{_services.Library.Current.Games.Count} games");
            }
            CompositionTarget.Rendering += FirstFrame;
            _input.ActionRaised += OnPerfInput;
            Microsoft.Windows.System.Power.PowerManager.SystemSuspendStatusChanged += (_, _) =>
            {
                if (Microsoft.Windows.System.Power.PowerManager.SystemSuspendStatus is Microsoft.Windows.System.Power.SystemSuspendStatus.AutoResume
                    or Microsoft.Windows.System.Power.SystemSuspendStatus.ManualResume)
                    _dispatcher.TryEnqueue(StartResumeClock);
            };
            _perfTimer = _dispatcher.CreateTimer();
            _perfTimer.Interval = TimeSpan.FromSeconds(5);
            _perfTimer.Tick += (_, _) => _ = PerfTickAsync();
            _perfTimer.Start();
        }
        catch (Exception ex) { CrashLog.Note("Performance", ex.GetType().Name); }
    }

    private void StartResumeClock()
    {
        // Windows can report one wake-up several times: the clock starts again, with one frame handler in all.
        var waiting = _resumeClock is not null;
        _resumeClock = Stopwatch.StartNew();
        if (waiting) return;
        void Frame(object? s, object e)
        {
            if (_resumeClock is null) { CompositionTarget.Rendering -= Frame; return; }
            if (!_windowActive && _resumeClock.Elapsed < TimeSpan.FromSeconds(30)) return; // wait until Game Atlas is in front
            CompositionTarget.Rendering -= Frame;
            if (_windowActive) RecordPerf(Performance.Resume, Math.Round(_resumeClock.Elapsed.TotalSeconds, 2));
            _resumeClock = null;
        }
        CompositionTarget.Rendering += Frame;
    }

    // ---- Scrolling: frame times while a direction is held (repeats come every 90 ms) ----

    private DateTime _lastDirectionAt;
    private Stopwatch? _scrollClock;
    private List<double>? _scrollFrames;
    private double _lastFrameMs;
    private string _scrollView = "";

    private void OnPerfInput(GameAction action)
    {
        var now = DateTime.UtcNow;
        _lastInputAt = now;
        _idleMeasured = false;
        if (action is not (GameAction.Up or GameAction.Down or GameAction.Left or GameAction.Right)) return;
        var held = (now - _lastDirectionAt).TotalMilliseconds < 450; // a repeat, not a single press
        _lastDirectionAt = now;
        if (!held || _scrollFrames is not null) return;
        if (_current != Home && _current != Library) return;
        _scrollView = _current == Home ? "Home" : "Library";
        _scrollFrames = [];
        _scrollClock = Stopwatch.StartNew();
        _lastFrameMs = 0;
        CompositionTarget.Rendering += OnScrollFrame;
    }

    private void OnScrollFrame(object? sender, object e)
    {
        if (_scrollClock is null || _scrollFrames is null) return;
        var ms = _scrollClock.Elapsed.TotalMilliseconds;
        if (_lastFrameMs > 0) _scrollFrames.Add(ms - _lastFrameMs);
        _lastFrameMs = ms;
        if ((DateTime.UtcNow - _lastDirectionAt).TotalMilliseconds < 250 && _scrollFrames.Count < 3000) return;
        CompositionTarget.Rendering -= OnScrollFrame;
        var frames = _scrollFrames;
        _scrollFrames = null;
        _scrollClock = null;
        if (Performance.Frames(frames) is { } f)
        {
            RecordPerf(Performance.ScrollSlow, f.SlowPercent, $"{_scrollView}, {f.Frames} frames");
            RecordPerf(Performance.ScrollWorst, f.WorstMs, _scrollView);
        }
    }

    // ---- Idle on Home, and while a game runs: a 10 s sample of the process's own counters ----

    private bool _sampling;

    private async Task PerfTickAsync()
    {
        if (_sampling) return;
        try
        {
            var now = DateTime.UtcNow;
            if (_windowActive) _gameInFrontSince = null;
            else if (_launchedSinceActive) _gameInFrontSince ??= now;
            else _gameInFrontSince = null;

            if (_windowActive && !_idleMeasured && _current == Home && !_syncing && (now - _lastInputAt).TotalSeconds >= 60)
            {
                _idleMeasured = true;
                var note = $"smoke {(_settings.BackdropMotion ? "on" : "off")}, grain {(_settings.BackdropGrain ? "on" : "off")}, square art {(_settings.Artwork.SquareTiles ? "on" : "off")}";
                var (cpu, priv, ws, stillIdle) = await SampleAsync(() => _windowActive && _current == Home && (DateTime.UtcNow - _lastInputAt).TotalSeconds >= 60);
                if (stillIdle)
                {
                    RecordPerf(Performance.IdleCpu, cpu, note);
                    RecordPerf(Performance.IdlePrivate, priv, note);
                    RecordPerf(Performance.IdleWorkingSet, ws, note);
                }
            }
            if (_gameInFrontSince is { } since && !_gameMeasured && (now - since).TotalSeconds >= 60)
            {
                _gameMeasured = true;
                var (cpu, _, ws, still) = await SampleAsync(() => !_windowActive);
                if (still)
                {
                    RecordPerf(Performance.GameCpu, cpu);
                    RecordPerf(Performance.GameWorkingSet, ws);
                }
            }
            if (_windowActive) _gameMeasured = false; // the next game session is measured again
        }
        catch (Exception ex) { CrashLog.Note("Performance", ex.GetType().Name); }
    }

    /// <summary>CPU share over 10 s, then private bytes and working set (MB); false if the condition broke meanwhile.</summary>
    private async Task<(double Cpu, double Private, double WorkingSet, bool Held)> SampleAsync(Func<bool> stillTrue)
    {
        _sampling = true;
        try
        {
            using var p = Process.GetCurrentProcess();
            var cpu0 = p.TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 10; i++)
            {
                await Task.Delay(1000);
                if (!stillTrue()) return (0, 0, 0, false);
            }
            p.Refresh();
            var cpu = Performance.CpuPercent(p.TotalProcessorTime - cpu0, clock.Elapsed, Environment.ProcessorCount);
            return (cpu, Performance.Megabytes(p.PrivateMemorySize64), Performance.Megabytes(p.WorkingSet64), true);
        }
        finally { _sampling = false; }
    }

    // ---- Library sync: time and peak working set ----

    private Stopwatch? _syncClock;
    private long _syncPeak;
    private DispatcherQueueTimer? _syncPeakTimer;

    private void PerfSyncStarted()
    {
        if (IsDemo) return;
        _syncClock = Stopwatch.StartNew();
        _syncPeak = 0;
        _syncPeakTimer ??= _dispatcher.CreateTimer();
        _syncPeakTimer.Interval = TimeSpan.FromMilliseconds(500);
        _syncPeakTimer.Tick -= OnSyncPeakTick;
        _syncPeakTimer.Tick += OnSyncPeakTick;
        _syncPeakTimer.Start();
    }

    private void OnSyncPeakTick(DispatcherQueueTimer t, object e)
    {
        using var p = Process.GetCurrentProcess();
        _syncPeak = Math.Max(_syncPeak, p.WorkingSet64);
    }

    private void PerfSyncFinished(int games, bool ok)
    {
        _syncPeakTimer?.Stop();
        if (_syncClock is not { } clock) return;
        _syncClock = null;
        if (!ok) return;
        OnSyncPeakTick(null!, null!);
        RecordPerf(Performance.SyncTime, Math.Round(clock.Elapsed.TotalSeconds, 1), $"{games} games");
        RecordPerf(Performance.SyncPeak, Performance.Megabytes(_syncPeak), $"{games} games");
    }

    /// <summary>Settings › About › Performance: the report, and a way to start over.</summary>
    private async Task ShowPerformanceAsync()
    {
        var text = Performance.Summary(Perf.All());
        if (await ConfirmAsync("Performance on this device", text + "\n\nThe full report is saved as performance-report.md in Game Atlas's data folder.", "Start over", "Close"))
        {
            Perf.Clear();
            WritePerfReport();
            ShowToast("Performance numbers cleared. They're measured again as you use Game Atlas.");
        }
        RefreshSettings();
    }

    private string PerformanceRowDetail()
    {
        var all = Perf.All();
        var measured = Performance.Measured(all);
        var total = Performance.Measures.Count * 2;
        var misses = Performance.HotSpots(all).Count;
        return measured == 0 ? "Measured as you use Game Atlas, on battery and plugged in. Nothing is sent anywhere."
            : $"{measured} of {total} numbers measured{(misses > 0 ? $" · {misses} miss their target" : "")}. Nothing is sent anywhere.";
    }
}
