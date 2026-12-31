using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.HomeInfo;
using Microsoft.UI.Dispatching;

namespace GameAtlas.App;

/// <summary>
/// #334: feeds Home's info ticker: drives, updates waiting, today's play, battery time and release reminders, read
/// once a minute while Game Atlas is in front (and when the library or settings change). Nothing is read in a game.
/// </summary>
public sealed partial class MainWindow
{
    private DispatcherQueueTimer? _tickerRefresh;

    private void StartTicker()
    {
        HintsBar.TickerOpened += OpenTickerCard;
        _input.ActionRaised += _ => HintsBar.TickerInput();
        _tickerRefresh = _dispatcher.CreateTimer();
        _tickerRefresh.Interval = TimeSpan.FromMinutes(1);
        _tickerRefresh.Tick += (_, _) => { if (_windowActive) RefreshTicker(); };
        _tickerRefresh.Start();
        RefreshTicker();
    }

    private void RefreshTicker()
    {
        try
        {
            var input = new TickerInput(Drives(), AllGames, _services.Analytics.Sessions.All, BatteryState(),
                _settings.ForYou.Reminders, DateTimeOffset.Now);
            HintsBar.SetTicker(InfoTicker.Problems(input), InfoTicker.Cycle(input, _settings.Ticker));
        }
        catch (Exception ex) { CrashLog.Write("Info ticker", ex); }
    }

    /// <summary>Fixed drives that are ready; the one Windows is on first, named "Internal drive".</summary>
    private static List<DriveSpace> Drives()
    {
        if (IsDemo) return [new DriveSpace("Internal SSD", 1_000_000_000_000, 212_000_000_000, 520_000_000_000, System: true), new DriveSpace("microSD", 512_000_000_000, 301_000_000_000, Card: true)];
        var system = System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        var list = new List<DriveSpace>();
        foreach (var d in System.IO.DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType is not (System.IO.DriveType.Fixed or System.IO.DriveType.Removable) || !d.IsReady || d.TotalSize <= 0) continue;
                var isSystem = string.Equals(d.Name, system, StringComparison.OrdinalIgnoreCase);
                var label = isSystem ? "Internal drive"
                    : string.IsNullOrWhiteSpace(d.VolumeLabel) ? $"Drive {d.Name.TrimEnd('\\')}" : d.VolumeLabel.Trim();
                list.Add(new DriveSpace(label, d.TotalSize, d.AvailableFreeSpace, System: isSystem, Card: !isSystem && DriveReader.IsCard(d.Name)));
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        }
        return [.. list.OrderByDescending(d => d.System)];
    }

    private static BatteryNow? BatteryState()
    {
        if (IsDemo) return null;
        try
        {
            var report = Windows.Devices.Power.Battery.AggregateBattery.GetReport();
            if (report.FullChargeCapacityInMilliwattHours is not > 0 || report.RemainingCapacityInMilliwattHours is null) return null;
            var pct = (int)Math.Round(100.0 * report.RemainingCapacityInMilliwattHours.Value / report.FullChargeCapacityInMilliwattHours.Value);
            var plugged = report.Status is Windows.System.Power.BatteryStatus.Charging or Windows.System.Power.BatteryStatus.Idle;
            return new BatteryNow(Math.Clamp(pct, 0, 100), plugged);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Touch or mouse on the ticker: the card's own page.</summary>
    private void OpenTickerCard(TickerCard card)
    {
        if (_current != Home) return;
        switch (card.Kind)
        {
            case TickerCardKind.Updates: OpenUpdates(); break;
            case TickerCardKind.Today or TickerCardKind.Battery or TickerCardKind.Releases: ForYou.Choose(ForYouView.Tab.You); SwitchSection(ForYou); break;
            default: SwitchSection(Library); break; // storage: the games taking the space
        }
    }
}
