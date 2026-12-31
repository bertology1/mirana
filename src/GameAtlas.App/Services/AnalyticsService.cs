using System.Diagnostics;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.ForYou;
using GameAtlas.Core.Models;
using GameAtlas.Core.Platform;
using GameAtlas.Core.Stores;
using Windows.Devices.Power;

namespace GameAtlas.App.Services;

/// <summary>
/// Gathers what the Analytics tab shows (#76–#81): play sessions Game Atlas records, Steam achievements (public
/// profile pages, no key), the curated per-game list (#78) and Windows' own battery report (#79). Everything is saved
/// in the data folder; nothing is uploaded.
/// </summary>
public sealed class AnalyticsService
{
    private readonly string _dataDir;
    private readonly SteamAchievements _achievements;
    private BatteryHealth? _battery;
    private DateTimeOffset _batteryReadAt;
    private CuratedGames? _curated;

    private readonly ForYouSource _forYou;
    private ForYouShelves _shelves = ForYouShelves.Empty;

    public AnalyticsService(HttpClient http, string dataDir)
    {
        _dataDir = dataDir;
        _forYou = new ForYouSource();
        Sessions = new SessionLog(Path.Combine(dataDir, "sessions.json"));
        _totals = new PlayTotals(Path.Combine(dataDir, "foryou"));
        _achievements = new SteamAchievements(http, Path.Combine(dataDir, "achievements"));
    }

    public SessionLog Sessions { get; }

    // ------------------------------------------------------------------ Steam's own play time (#453)

    private readonly PlayTotals _totals;
    private IReadOnlyDictionary<string, int> _recent = new Dictionary<string, int>();
    private IReadOnlySet<string> _owned = new HashSet<string>();
    private DateTimeOffset _playReadAt;

    /// <summary>Steam's files on this device: the play time of the last two weeks, and which games are the player's. Every few hours, so each day's totals are kept. Not on the UI thread.</summary>
    public void ReadSteamPlay(bool now = false)
    {
        if (Demo is not null || !now && DateTimeOffset.Now - _playReadAt < TimeSpan.FromHours(4)) return;
        try
        {
            _playReadAt = DateTimeOffset.Now;
            if (new SteamScanner(Registries.Default).FindSteamRoot() is not { } root || SteamAccount.CurrentUser(root) is not { AccountId.Length: > 0 } user) return;
            var play = SteamAccount.LocalPlay(root, user);
            if (play.Count == 0) return; // Steam is writing it, or nothing was played
            var recent = _totals.Take(user.AccountId, play, DateTimeOffset.Now);
            var owned = SteamOwnedSource.Ids(root, play).Select(id => $"steam:{id}").ToHashSet();
            var same = recent.Count == _recent.Count && recent.All(r => _recent.GetValueOrDefault(r.Key) == r.Value) && owned.SetEquals(_owned);
            (_recent, _owned) = (recent, owned);
            if (!same) Updated?.Invoke();
        }
        catch (Exception ex) { CrashLog.Write("Steam play time", ex); }
    }

    /// <summary>Frame-rate summaries per session (#98).</summary>
    public GameAtlas.Core.Tuning.FrameLogStore FrameLogs => _frameLogs ??= new(Path.Combine(_dataDir, "frame-log.json"));
    private GameAtlas.Core.Tuning.FrameLogStore? _frameLogs;
    public FrameRateMonitor FrameRate { get; } = new();

    /// <summary>The settings now: whether frame logging is on, and the power limit the game's Tuning profile set.</summary>
    public Func<GameAtlasSettings>? CurrentSettings { get; set; }

    /// <summary>The graphics driver in use, saved with each frame log so results from an older driver are marked stale.</summary>
    public Func<string?>? Platform { get; set; }

    /// <summary>The game whose next session is a 10-minute auto-test (#97), set from Tuning's X.</summary>
    public string? AutoTestGame { get; set; }
    private Timer? _autoTestTimer;
    private bool _frameLogged;

    public static string ProfileKey(string gameId, bool onBattery) => $"{gameId}|{(onBattery ? "battery" : "plugged")}";

    /// <summary>Set by --demo: fixed sample data for screenshots.</summary>
    public Func<IReadOnlyList<Game>, AnalyticsInput>? Demo { get; set; }

    /// <summary>A line for the Overview when something is missing, e.g. a private Steam profile.</summary>
    public string? Problem { get; private set; }

    public event Action? Updated;

    public CuratedGames Curated => _curated ??= CuratedGames.Load(
        Path.Combine(AppContext.BaseDirectory, "Assets", "curated-games.json"),
        Path.Combine(_dataDir, "curated-games.json"));

    public AnalyticsInput Input(IReadOnlyList<Game> games, GameAtlasSettings settings)
    {
        if (Demo is not null) return Demo(games);
        return new AnalyticsInput(
            games,
            _achievements.AllCached(games.Select(g => g.Id)),
            Curated,
            Sessions.All,
            _battery,
            BatteryPercent().Percent,
            settings.StatusOverrides,
            settings.TrackAnyway.ToHashSet(),
            DateTimeOffset.Now,
            _shelves,
            settings.ForYou.Reminders,
            _recent,
            _owned);
    }

    /// <summary>Battery report (once an hour) and Steam achievements for played games (each every 12 hours).</summary>
    public async Task RefreshAsync(IReadOnlyList<Game> games, GameAtlasSettings settings, CancellationToken ct = default)
    {
        if (Demo is not null) return;
        try
        {
            // For You (#76): worked out here, on the device.
            var input = Input(games, settings);
            var owned = await _forYou.OwnedAsync(games, AnalyticsCalculator.AllProgress(input), settings.Favourites);
            var shelves = await _forYou.ShelvesAsync(owned, settings.ForYou, ct);
            if (shelves != _shelves) { _shelves = shelves; Updated?.Invoke(); }

            if (DateTimeOffset.Now - _batteryReadAt > TimeSpan.FromHours(1))
            {
                _batteryReadAt = DateTimeOffset.Now;
                _battery = await Task.Run(ReadBatteryReport, ct);
                Updated?.Invoke();
            }
            await Task.Run(() => ReadSteamPlay(now: true), ct);
            var root = new SteamScanner(Registries.Default).FindSteamRoot();
            var user = root is null ? null : SteamAccount.CurrentUser(root);
            if (user is null) { Problem = null; return; }
            var played = games.Where(g => g.Store == StoreId.Steam && g.Shortcut is null && (g.PlaytimeMinutes > 0 || g.LastPlayed is not null))
                .OrderByDescending(g => g.LastPlayed).Select(g => (g.Id, g.StoreGameId)).ToList();
            var n = await _achievements.RefreshAsync(user.SteamId64, played, DateTimeOffset.Now, ct);
            Problem = _achievements.ProfilePrivate
                ? "Steam achievements need your profile's game details set to Public (Steam › Profile › Edit profile › Privacy)."
                : null;
            if (n > 0 || Problem is not null) Updated?.Invoke();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { CrashLog.Write("Analytics refresh", ex); }
    }

    /// <summary>#459: a game's achievements, from what's kept.</summary>
    public GameAchievements? KeptAchievements(Game game) => Demo is null ? _achievements.Cached(game.Id) : (_demoAchievements ??= Demo([game]).Achievements).GetValueOrDefault(game.Id);
    private IReadOnlyDictionary<string, GameAchievements>? _demoAchievements;

    /// <summary>#459: asks Steam for one game's achievements when what's kept is old or from before its last session. True when they're new.</summary>
    public async Task<bool> RefreshAchievementsAsync(Game game)
    {
        if (Demo is not null || GameAtlas.Core.Details.SteamStore.AppId(game) is not { } app || _achievements.ProfilePrivate) return false;
        var last = Sessions.All.Where(s => s.GameId == game.Id).Select(s => s.End).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        return await Task.Run(async () =>
        {
            var root = new SteamScanner(Registries.Default).FindSteamRoot();
            return root is not null && SteamAccount.CurrentUser(root) is { } user && await _achievements.FetchAsync(user.SteamId64, game.Id, app, DateTimeOffset.Now, last);
        });
    }

    /// <summary>powercfg's XML battery report: Windows' own data, no drivers. Null without a battery.</summary>
    private BatteryHealth? ReadBatteryReport()
    {
        var path = Path.Combine(_dataDir, "battery-report.xml");
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powercfg.exe", $"/batteryreport /xml /output \"{path}\"")
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            });
            if (p is null) return null;
            if (!p.WaitForExit(20000)) { try { p.Kill(); } catch (Exception) { } return null; }
            return File.Exists(path) ? GameAtlas.Core.Analytics.BatteryReport.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }

    /// <summary>Charge now and whether it's on battery. Null percent without a battery.</summary>
    public static (int? Percent, bool OnBattery) BatteryPercent()
    {
        try
        {
            var r = Battery.AggregateBattery.GetReport();
            if (r.FullChargeCapacityInMilliwattHours is not > 0 || r.RemainingCapacityInMilliwattHours is null) return (null, false);
            var pct = (int)Math.Round(100.0 * r.RemainingCapacityInMilliwattHours.Value / r.FullChargeCapacityInMilliwattHours.Value);
            return (Math.Clamp(pct, 0, 100), r.Status == Windows.System.Power.BatteryStatus.Discharging);
        }
        catch (Exception) { return (null, false); }
    }

    /// <summary>Windows' power mode now (Settings › System › Power): the "profile" a session ran with.</summary>
    public static string? PowerMode() => DeviceControls.GetPowerMode() is { } m ? DeviceControls.Describe(m) : null;

    // ------------------------------------------------------------------ Sessions

    private (string GameId, DateTimeOffset Start, int? Battery, bool OnBattery, string? Profile)? _open;

    /// <summary>#368: when the session being recorded for this game started, for the in-game drawer's clock; null for none.</summary>
    public DateTimeOffset? SessionStart(string gameId) => _open is { } o && o.GameId == gameId ? o.Start : null;

    /// <summary>A game was launched: the session starts now.</summary>
    public void SessionStarted(Game game)
    {
        var (pct, onBattery) = BatteryPercent();
        _open = (game.Id, DateTimeOffset.Now, pct, onBattery, PowerMode());
        _frameLogged = false;
        _autoTestTimer?.Dispose();
        _autoTestTimer = null;
        if (CurrentSettings?.Invoke() is { FrameLogging: true } && FrameRate.Start()) // #98
        {
            if (AutoTestGame == game.Id)
            {
                // Auto-test: the first 10 minutes are logged on their own, marked as a test, then logging stops.
                AutoTestGame = null;
                var open = _open.Value;
                _autoTestTimer = new Timer(_ => LogFrames(open.GameId, open.Start, open.OnBattery, open.Profile, autoTest: true), null, TimeSpan.FromMinutes(10), Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>Game Atlas is in front again: the session ends and is saved.</summary>
    public void SessionEnded()
    {
        if (_open is not { } o) return;
        _open = null;
        var (pct, onBattery) = BatteryPercent();
        var battery = o.OnBattery && onBattery;
        var profile = CurrentSettings?.Invoke().Tuning.GetValueOrDefault(ProfileKey(o.GameId, battery));
        // Your handheld's drain table shows the profile, e.g. "18 W · FSR on" (#79); Windows' power mode without one.
        var label = profile is { } p ? $"{p.TdpWatts} W · {(p.Upscaling.StartsWith("Off", StringComparison.OrdinalIgnoreCase) ? "FSR off" : "FSR on")}" : o.Profile;
        Sessions.Add(new PlaySession(o.GameId, o.Start, DateTimeOffset.Now, battery, o.Battery, pct, label));
        // One frame-rate summary per session, tagged with the TDP the profile set (#98).
        _autoTestTimer?.Dispose();
        _autoTestTimer = null;
        LogFrames(o.GameId, o.Start, battery, o.Profile, autoTest: false);
        Updated?.Invoke();
    }

    private readonly object _logLock = new();

    private void LogFrames(string gameId, DateTimeOffset start, bool onBattery, string? powerMode, bool autoTest)
    {
        lock (_logLock)
        {
            if (_frameLogged) return;
            _frameLogged = true;
            if (FrameRate.Stop() is not { } fps) return;
            var tdp = CurrentSettings?.Invoke().Tuning.GetValueOrDefault(ProfileKey(gameId, onBattery))?.TdpWatts;
            string? platform = null;
            try { platform = Platform?.Invoke(); } catch (Exception) { }
            FrameLogs.Add(new GameAtlas.Core.Tuning.FrameLog(gameId, start, onBattery, tdp, powerMode, fps.AverageFps, fps.OnePercentLow, fps.Seconds, platform, autoTest));
        }
    }
}
