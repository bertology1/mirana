using System.Diagnostics.Eventing.Reader;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Services;

/// <summary>
/// Crash reports with consent (#36). At start: a session marker, the previous session's breadcrumbs, new crash.txt
/// entries and Windows' own record of a crash that closed the app. A report is only offered when there's evidence,
/// is scrubbed of anything personal, and is only sent with a yes (or "Always send"). The Sentry DSN is injected at
/// build time; without one nothing is ever offered.
/// </summary>
public static class CrashReporter
{
    private const string ExeName = "GameAtlas.App.exe";
    private static readonly Breadcrumbs Crumbs = new();
    private static SessionMarker? _marker;
    private static IReadOnlyList<Breadcrumb> _previousCrumbs = [];
    private static Timer? _flush;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static string Folder => CrashLog.Folder;
    private static string CrumbsPath => Path.Combine(Folder, "breadcrumbs.txt");
    private static string CrashPath => Path.Combine(Folder, "crash.txt");

    public static SentryDsn? Dsn { get; } = SentryDsn.Parse(BuildSecrets.SentryDsn);
    public static bool CanSend => Dsn is not null;

    /// <summary>When the previous session started, if it didn't end cleanly.</summary>
    public static DateTimeOffset? PreviousUncleanStart => _marker?.PreviousUncleanStart;

    public static void StartSession()
    {
        try
        {
            _previousCrumbs = Breadcrumbs.Load(CrumbsPath);
            _marker = new SessionMarker(Folder);
            _marker.Start(DateTimeOffset.UtcNow);
        }
        catch (Exception) { }
    }

    public static void EndSession()
    {
        Flush();
        _marker?.MarkClean();
    }

    /// <summary>A fixed, non-personal step: a screen name, a button, "launch via Steam". Never titles or names.</summary>
    public static void Add(string category, string message)
    {
        Crumbs.Add(category, message);
        // Written a moment later, in one go, so a crash that closes the app still leaves the last steps behind.
        _flush ??= new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        _flush.Change(2000, Timeout.Infinite);
    }

    public static void Flush()
    {
        try { Directory.CreateDirectory(Folder); Crumbs.Save(CrumbsPath); }
        catch (Exception) { }
    }

    /// <summary>What happened since the last report or refusal, if there's anything worth reporting.</summary>
    public sealed record Pending(CrashReport Report, long CrashLogEnd);

    public static Pending? Gather(GameAtlasSettings settings, ReportContext context, IEnumerable<string?> sensitive)
    {
        if (!CanSend || settings.CrashReports == CrashReportMode.Never) return null;
        try
        {
            var (read, end) = CrashLogReader.ReadSince(CrashPath, settings.CrashLogReportedUpTo);
            var entries = read;
            var unclean = PreviousUncleanStart;
            var windowsError = unclean is { } since ? ReadWindowsError(since) : null;
            var boot = DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
            // #300: errors from the minutes before a restart or shutdown, whether or not the app closed cleanly.
            if (entries.Count > 0 && entries.Min(x => x.Time) < boot)
            {
                var before = entries.Count;
                entries = ShutdownCheck.DropNearShutdown(entries, boot, ReadShutdown(entries.Min(x => x.Time)));
                if (entries.Count < before) CrashLog.Note("Crash report", $"{before - entries.Count} errors from while Windows was shutting down left out");
            }
            // #297: Windows shutting down or restarting ends the app without a clean exit: not a crash.
            if (unclean is { } started)
            {
                var ended = ShutdownCheck.EndedBy(started, boot, ReadShutdown(started));
                (unclean, windowsError) = ShutdownCheck.Adjust(unclean, windowsError, ended);
                // Errors written while Windows was ending the app aren't a crash either.
                if (ended is { } cut) entries = entries.Where(x => x.Time < cut - ShutdownCheck.ShutdownWindow).ToList();
                if (ended is { } e) CrashLog.Note("Crash report", $"The last session was ended by Windows ({e:u}){(unclean is null ? ", not a crash" : "")}");
            }
            var fatal = entries.Any(e => e.Where is "Process" or "Startup" or "UI");
            var evidence = windowsError is not null || fatal || (unclean is not null && entries.Count > 0);
            if (CrashReportPolicy.Decide(settings.CrashReports, evidence, CanSend) == CrashReportAction.Nothing) return null;

            var report = CrashReportBuilder.Build(
                DateTimeOffset.UtcNow,
                closedTheApp: windowsError is not null || unclean is not null,
                context, entries, windowsError, _previousCrumbs,
                sensitive.Concat([Environment.UserName, Environment.MachineName, Environment.UserDomainName,
                    ApiKeyVault.SteamGridDb.EffectiveKey(), Dsn?.PublicKey]));
            return new Pending(report, end);
        }
        catch (Exception ex)
        {
            CrashLog.Note("Crash report", ex.GetType().Name);
            return null;
        }
    }

    public static async Task<bool> SendAsync(CrashReport report)
    {
        if (Dsn is null) return false;
        return await SentryEnvelope.SendAsync(Http, report, Dsn, $"game-atlas/{SystemIntegration.Version}");
    }

    /// <summary>
    /// #297: the first shutdown or restart Windows logged since the given time (User32 1074, or the kernel's 13 when
    /// the OS shut down), if any.
    /// </summary>
    private static DateTimeOffset? ReadShutdown(DateTimeOffset since)
    {
        try
        {
            var from = since.UtcDateTime.ToString("o");
            var query = new EventLogQuery("System", PathType.LogName,
                $"*[System[((Provider[@Name='User32'] and EventID=1074) or (Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=13))" +
                $" and TimeCreated[@SystemTime>='{from}']]]");
            using var reader = new EventLogReader(query);
            using var first = reader.ReadEvent();
            return first?.TimeCreated is { } t ? new DateTimeOffset(t.ToUniversalTime(), TimeSpan.Zero) : null;
        }
        catch (Exception) { return null; } // the log can be unreadable: the boot time still tells
    }

    /// <summary>Application Error (1000) or .NET Runtime (1025/1026) for Game Atlas since the given time, if any.</summary>
    private static WindowsErrorEvent? ReadWindowsError(DateTimeOffset since)
    {
        try
        {
            var from = since.UtcDateTime.AddSeconds(-5).ToString("o");
            var query = new EventLogQuery("Application", PathType.LogName,
                $"*[System[(Provider[@Name='Application Error'] and EventID=1000) or (Provider[@Name='.NET Runtime'] and (EventID=1025 or EventID=1026))]" +
                $" and System[TimeCreated[@SystemTime>='{from}']]]") { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            WindowsErrorEvent? found = null;
            string? runtime = null;
            DateTimeOffset runtimeAt = since;
            for (var i = 0; i < 200 && reader.ReadEvent() is { } record; i++)
            {
                using (record)
                {
                    var props = record.Properties.Select(p => p.Value?.ToString() ?? "").ToList();
                    var time = record.TimeCreated is { } t ? new DateTimeOffset(t.ToUniversalTime(), TimeSpan.Zero) : since;
                    if (record.ProviderName == "Application Error" && found is null && props.Count > 7
                        && props[0].Equals(ExeName, StringComparison.OrdinalIgnoreCase))
                    {
                        var code = props[6].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? props[6] : "0x" + props[6];
                        var offset = props[7].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? props[7] : "0x" + props[7];
                        found = new WindowsErrorEvent(time, code, Path.GetFileName(props[3]), offset);
                    }
                    else if (record.ProviderName == ".NET Runtime" && runtime is null && props.Count > 0
                             && props[0].Contains(ExeName, StringComparison.OrdinalIgnoreCase))
                    {
                        runtime = props[0].Length > 3000 ? props[0][..3000] + "…" : props[0];
                        runtimeAt = time;
                    }
                }
                if (found is not null && runtime is not null) break;
            }
            if (found is null && runtime is not null)
                found = new WindowsErrorEvent(runtimeAt, ".NET Runtime", "coreclr", "-", runtime);
            return found is null ? null : found with { RuntimeMessage = runtime ?? found.RuntimeMessage };
        }
        catch (Exception) { return null; } // the log can be unreadable: no report from it
    }
}
