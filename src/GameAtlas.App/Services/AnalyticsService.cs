using System.Diagnostics;
using GameAtlas.Core.Analytics;
using GameAtlas.Core.Details;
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

    public AnalyticsService(HttpClient http, string dataDir, GameDetailsService details)
    {
        _dataDir = dataDir;
        _forYou = new ForYouSource(details, Path.Combine(dataDir, "for-you-catalogue.json"));
        Sessions = new SessionLog(Path.Combine(dataDir, "sessions.json"));
        _achievements = new SteamAchievements(http, Path.Combine(dataDir, "achievements"));
    }

    public SessionLog Sessions { get; }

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
            settings.ForYou.Reminders);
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
            var root = new SteamScanner(Registries.Default).FindSteamRoot();
            var user = root is null ? null : SteamAccount.CurrentUser(root);
            if (user is null) { Problem = null; return; }
            var played = games.Where(g => g.Store == StoreId.Steam && (g.PlaytimeMinutes > 0 || g.LastPlayed is not null))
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

    /// <summary>A game was launched: the session starts now.</summary>
    public void SessionStarted(Game game)
    {
        var (pct, onBattery) = BatteryPercent();
        _open = (game.Id, DateTimeOffset.Now, pct, onBattery, PowerMode());
    }

    /// <summary>Game Atlas is in front again: the session ends and is saved.</summary>
    public void SessionEnded()
    {
        if (_open is not { } o) return;
        _open = null;
        var (pct, onBattery) = BatteryPercent();
        Sessions.Add(new PlaySession(o.GameId, o.Start, DateTimeOffset.Now, o.OnBattery && onBattery, o.Battery, pct, o.Profile));
        Updated?.Invoke();
    }
}
