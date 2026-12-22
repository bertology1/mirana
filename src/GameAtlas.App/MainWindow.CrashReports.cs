using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Models;

namespace GameAtlas.App;

/// <summary>Crash reports with consent (#36): offered once at start when the last session crashed.</summary>
public sealed partial class MainWindow
{
    private CrashReporter.Pending? _pendingReport;

    /// <summary>What a report says about this PC and app (no names): version, Windows, device, scale, counts.</summary>
    private ReportContext ReportContextNow()
    {
        var library = _services.Library.Current;
        string? device = null;
        try { var d = _services.Device.Value; device = d.HandheldName ?? $"{d.Manufacturer} {d.Model}".Trim(); }
        catch (Exception) { }
        return new ReportContext(
            SystemIntegration.Version,
            SystemIntegration.BuildKind.ToString().ToLowerInvariant(),
            Environment.OSVersion.Version.ToString(),
            device,
            Shell.XamlRoot?.RasterizationScale ?? 1,
            library.Games.Count,
            _settings.EnabledStores.Where(kv => kv.Value).Select(kv => kv.Key.Display()).ToList());
    }

    /// <summary>Strings that must never leave the PC: game titles, account names, the profile name.</summary>
    private IEnumerable<string?> SensitiveNow()
    {
        var library = _services.Library.Current;
        return library.Games.Select(g => (string?)g.Title)
            .Concat(library.Accounts.Select(a => a.Name))
            .Append(_profile?.DisplayName);
    }

    /// <summary>Settings › System › Activity log: log.txt and crash.txt in a sheet, with A to copy them for a bug report.</summary>
    private void ShowActivityLog()
    {
        var sensitive = _services.Library.Current.Accounts.Select(a => (string?)a.Name).Concat([_profile?.DisplayName,
            Environment.UserName, Environment.MachineName, Environment.UserDomainName, ApiKeyVault.SteamGridDb.EffectiveKey()]);
        var text = ActivityLog.Compose(
            $"Game Atlas {GameAtlas.Core.Navigation.VersionLabel.Format(SystemIntegration.FullVersion, SystemIntegration.BuildKind)} · Windows {Environment.OSVersion.Version}",
            CrashLog.Read("log.txt"), CrashLog.Read("crash.txt"), sensitive);
        _services.Sounds.Play(UiSound.Open);
        TextSheet.ShowLog("Activity log", "Newest first. Account names, folders and keys are removed; game titles stay in. Nothing is sent.", text);
    }

    private void MaybeOfferCrashReport()
    {
        try
        {
            var context = ReportContextNow();
            var sensitive = SensitiveNow();

            var pending = CrashReporter.Gather(_settings, context, sensitive);
            if (pending is null) return;
            if (_settings.CrashReports == CrashReportMode.Always)
            {
                _ = SendCrashReportAsync(pending, asked: false);
                return;
            }
            _pendingReport = pending;
            CrashReport.SetReport(pending.Report);
            Open(CrashReport);
        }
        catch (Exception ex) { CrashLog.Note("Crash report", ex.GetType().Name); }
    }

    /// <summary>--demo --demo-crash-report: the prompt with a made-up crash, for screenshots. Every choice just goes back.</summary>
    private void ShowDemoCrashReport()
    {
        var now = DateTimeOffset.UtcNow;
        var report = CrashReportBuilder.Build(
            now, closedTheApp: true,
            new ReportContext(SystemIntegration.Version, "demo", Environment.OSVersion.Version.ToString(), "ROG Ally", 1.5, 24, ["Steam", "GOG"]),
            CrashLogReader.Parse($"[{now.AddMinutes(-3):u}] Library · Game Atlas {SystemIntegration.Version}\n" +
                "System.InvalidOperationException: Layout cycle detected.\n   at GameAtlas.App.Views.LibraryView.SizeTiles()\n\n"),
            new WindowsErrorEvent(now.AddMinutes(-3), "0xc000027b", "Microsoft.UI.Xaml.dll", "0x00000000008a1b2c"),
            [new Breadcrumb(now.AddMinutes(-4), "view", "Home"), new Breadcrumb(now.AddMinutes(-4), "action", "RB"),
             new Breadcrumb(now.AddMinutes(-4), "view", "Library"), new Breadcrumb(now.AddMinutes(-3), "action", "Down")],
            []);
        _pendingReport = null;
        CrashReport.SetReport(report);
        Open(CrashReport);
    }

    private async Task FinishCrashReportAsync(CrashReportChoice choice)
    {
        var pending = _pendingReport;
        _pendingReport = null;
        _services.Sounds.Play(choice == CrashReportChoice.DontSend ? UiSound.Back : UiSound.Confirm);
        GoBack();
        if (pending is null) return;
        var next = _settings with
        {
            CrashLogReportedUpTo = pending.CrashLogEnd,
            CrashReports = choice == CrashReportChoice.AlwaysSend ? CrashReportMode.Always : _settings.CrashReports,
        };
        await ChangeSettingsAsync(next);
        if (choice != CrashReportChoice.DontSend) await SendCrashReportAsync(pending, asked: true);
    }

    private async Task SendCrashReportAsync(CrashReporter.Pending pending, bool asked)
    {
        var ok = await CrashReporter.SendAsync(pending.Report);
        // Sent automatically: offered once whatever happens next. Asked: already recorded above.
        if (!asked && ok) await ChangeSettingsAsync(_settings with { CrashLogReportedUpTo = pending.CrashLogEnd });
        if (ok) ShowToast("Crash report sent. Thank you.");
        else if (asked) ShowToast("Couldn't send the crash report. Check your connection.");
    }
}
