using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GameAtlas.Core.Diagnostics;

/// <summary>Crash reports setting (#36). Ask is the default: nothing is sent without a yes.</summary>
public enum CrashReportMode { Ask, Always, Never }

/// <summary>Windows' own record of a crash that closed the app (Application Error, event 1000).</summary>
public sealed record WindowsErrorEvent(DateTimeOffset Time, string ExceptionCode, string FaultingModule, string Offset, string? RuntimeMessage = null);

/// <summary>About the device and app, without anything personal.</summary>
public sealed record ReportContext(
    string AppVersion, string BuildKind, string WindowsBuild, string? DeviceModel, double DisplayScale,
    int GameCount, IReadOnlyList<string> StoresOn);

/// <summary>What happened, scrubbed and ready to show the user ("View the full report") and to send.</summary>
public sealed record CrashReport(
    string EventId, DateTimeOffset Time, bool ClosedTheApp, ReportContext Context,
    IReadOnlyList<CrashLogEntry> Errors, WindowsErrorEvent? WindowsError, IReadOnlyList<Breadcrumb> Breadcrumbs,
    bool IsTest = false)
{
    public string Summary =>
        IsTest ? "Test report from Game Atlas Settings (not a real problem)"
        : WindowsError is { } w ? $"Game Atlas closed unexpectedly ({w.ExceptionCode} in {w.FaultingModule})"
        : Errors.LastOrDefault() is { } e ? $"{e.ExceptionType ?? "Error"} in {e.Where}"
        : "Game Atlas closed unexpectedly";

    /// <summary>Exactly what will be sent, as plain text.</summary>
    public string ToText()
    {
        var sb = new StringBuilder();
        sb.AppendLine(Summary).AppendLine();
        sb.AppendLine($"Game Atlas {Context.AppVersion} ({Context.BuildKind}) · Windows {Context.WindowsBuild}");
        sb.AppendLine($"Device: {Context.DeviceModel ?? "unknown"} · display scale {Context.DisplayScale.ToString("P0", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"Games: {Context.GameCount} · stores on: {string.Join(", ", Context.StoresOn)}");
        if (WindowsError is { } w)
        {
            sb.AppendLine().AppendLine($"Windows error: {w.ExceptionCode} in {w.FaultingModule} at {w.Offset} ({w.Time:u})");
            if (!string.IsNullOrWhiteSpace(w.RuntimeMessage)) sb.AppendLine(w.RuntimeMessage);
        }
        foreach (var e in Errors) sb.AppendLine().AppendLine($"[{e.Time:u}] {e.Where}").AppendLine(e.Text);
        if (Breadcrumbs.Count > 0)
        {
            sb.AppendLine().AppendLine("Last steps:");
            foreach (var b in Breadcrumbs) sb.AppendLine($"  {b.Time:HH:mm:ss} {b.Category}: {b.Message}");
        }
        return sb.ToString();
    }
}

/// <summary>Builds a report, removing anything personal on the way (#36).</summary>
public static class CrashReportBuilder
{
    private const int MaxText = 8000;

    /// <param name="sensitive">Strings that must never leave the PC: the Windows user name, account names, game titles, keys.</param>
    public static CrashReport Build(
        DateTimeOffset now, bool closedTheApp, ReportContext context, IEnumerable<CrashLogEntry> errors,
        WindowsErrorEvent? windowsError, IEnumerable<Breadcrumb> breadcrumbs, IEnumerable<string?> sensitive, string? eventId = null)
    {
        var secrets = sensitive.ToList();
        string S(string? s) => Truncate(Scrubber.Scrub(s, secrets));
        var ctx = context with
        {
            DeviceModel = context.DeviceModel is null ? null : S(context.DeviceModel),
            StoresOn = context.StoresOn.Select(S).ToList(),
        };
        return new CrashReport(
            eventId ?? Guid.NewGuid().ToString("N"),
            now,
            closedTheApp,
            ctx,
            errors.TakeLast(5).Select(e => e with { Where = S(e.Where), Text = S(e.Text) }).ToList(),
            windowsError is null ? null : windowsError with
            {
                FaultingModule = S(windowsError.FaultingModule),
                RuntimeMessage = windowsError.RuntimeMessage is null ? null : S(windowsError.RuntimeMessage),
            },
            breadcrumbs.TakeLast(50).Select(b => b with { Category = S(b.Category), Message = S(b.Message) }).ToList());
    }

    /// <summary>
    /// A clearly-marked test report (Settings › System › Test crash reports): the same path, scrubbing and envelope as a
    /// real one, tagged test=yes at level info, so it can be filtered out in Sentry.
    /// </summary>
    public static CrashReport Test(DateTimeOffset now, ReportContext context, IEnumerable<Breadcrumb> breadcrumbs, IEnumerable<string?> sensitive) =>
        Build(now, closedTheApp: false, context,
            [new CrashLogEntry(now, "Settings test", "GameAtlas.TestReportException: sent from Settings › System › Test crash reports. Nothing went wrong.")],
            null, breadcrumbs, sensitive) with { IsTest = true };

    private static string Truncate(string s) => s.Length <= MaxText ? s : s[..MaxText] + "…";
}

/// <summary>What to do at startup with a pending report (#36).</summary>
public enum CrashReportAction { Nothing, Ask, SendQuietly }

public static class CrashReportPolicy
{
    /// <summary>
    /// Never: nothing. No evidence (a leftover marker alone, e.g. after a shutdown) or no way to send: nothing.
    /// Ask: show the prompt. Always: send and show a toast.
    /// </summary>
    public static CrashReportAction Decide(CrashReportMode mode, bool hasEvidence, bool canSend) =>
        mode == CrashReportMode.Never || !hasEvidence || !canSend ? CrashReportAction.Nothing
        : mode == CrashReportMode.Always ? CrashReportAction.SendQuietly
        : CrashReportAction.Ask;
}

/// <summary>A Sentry DSN, https://&lt;key&gt;@&lt;host&gt;/&lt;project&gt;. Injected at build time; never committed.</summary>
public sealed record SentryDsn(Uri Endpoint, string PublicKey, string ProjectId)
{
    public static SentryDsn? Parse(string? dsn)
    {
        if (string.IsNullOrWhiteSpace(dsn) || !Uri.TryCreate(dsn.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.UserInfo)) return null;
        var key = uri.UserInfo.Split(':')[0];
        var path = uri.AbsolutePath.Trim('/');
        var slash = path.LastIndexOf('/');
        var project = slash >= 0 ? path[(slash + 1)..] : path;
        var prefix = slash >= 0 ? "/" + path[..slash] : "";
        if (key.Length == 0 || project.Length == 0 || !project.All(char.IsDigit)) return null;
        var endpoint = new Uri($"https://{uri.Authority}{prefix}/api/{project}/envelope/");
        return new SentryDsn(endpoint, key, project);
    }

    public string AuthHeader(string client) => $"Sentry sentry_version=7, sentry_client={client}, sentry_key={PublicKey}";
}

/// <summary>What happened to a report sent to Sentry: <paramref name="Status"/> is null when Sentry wasn't reached.</summary>
public sealed record SentrySendResult(bool Accepted, int? Status, string? Problem)
{
    /// <summary>A line for the player (Settings › Test crash reports). Never shows the key.</summary>
    public string Describe(SentryDsn dsn, string eventId) =>
        Accepted ? $"Sentry accepted the test report (event {eventId[..8]}). Look for it in the Sentry project, tagged test: yes."
        : Status is 401 or 403 ? $"Sentry refused the report (HTTP {Status}): the SENTRY_DSN key isn't accepted by project {dsn.ProjectId}."
        : Status is 429 ? "Sentry is rate-limiting this project (HTTP 429). Try again in a minute."
        : Status is { } code ? $"Sentry refused the report (HTTP {code})."
        : $"Couldn't reach {dsn.Endpoint.Host} ({Problem ?? "no connection"}). Check the network.";
}

/// <summary>A Sentry envelope for one report: header line, item header line, event JSON (no SDK needed).</summary>
public static class SentryEnvelope
{
    public static string Build(CrashReport report, SentryDsn dsn)
    {
        var evt = EventJson(report);
        var sb = new StringBuilder();
        sb.Append("{\"event_id\":\"").Append(report.EventId).Append("\",\"sent_at\":\"")
          .Append(report.Time.UtcDateTime.ToString("o", CultureInfo.InvariantCulture)).Append("\"}\n");
        sb.Append("{\"type\":\"event\",\"length\":").Append(Encoding.UTF8.GetByteCount(evt)).Append("}\n");
        sb.Append(evt).Append('\n');
        return sb.ToString();
    }

    public static string EventJson(CrashReport r)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("event_id", r.EventId);
            w.WriteString("timestamp", r.Time.UtcDateTime.ToString("o", CultureInfo.InvariantCulture));
            w.WriteString("platform", "csharp");
            w.WriteString("level", r.IsTest ? "info" : r.ClosedTheApp ? "fatal" : "error");
            w.WriteString("release", "game-atlas@" + r.Context.AppVersion);
            w.WriteString("environment", r.Context.BuildKind);
            w.WriteStartObject("message"); w.WriteString("formatted", r.Summary); w.WriteEndObject();

            w.WriteStartObject("exception");
            w.WriteStartArray("values");
            if (r.WindowsError is { } we)
            {
                w.WriteStartObject();
                w.WriteString("type", we.ExceptionCode);
                w.WriteString("value", $"{we.FaultingModule} at {we.Offset}");
                w.WriteEndObject();
            }
            foreach (var e in r.Errors)
            {
                w.WriteStartObject();
                w.WriteString("type", e.ExceptionType ?? "Error");
                w.WriteString("value", FirstLine(e.Text));
                w.WriteString("module", e.Where);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();

            w.WriteStartObject("breadcrumbs");
            w.WriteStartArray("values");
            foreach (var b in r.Breadcrumbs)
            {
                w.WriteStartObject();
                w.WriteString("timestamp", b.Time.UtcDateTime.ToString("o", CultureInfo.InvariantCulture));
                w.WriteString("category", b.Category);
                w.WriteString("message", b.Message);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();

            w.WriteStartObject("contexts");
            w.WriteStartObject("os"); w.WriteString("name", "Windows"); w.WriteString("build", r.Context.WindowsBuild); w.WriteEndObject();
            w.WriteStartObject("device"); w.WriteString("model", r.Context.DeviceModel ?? "unknown"); w.WriteEndObject();
            w.WriteEndObject();

            w.WriteStartObject("tags");
            w.WriteString("display_scale", r.Context.DisplayScale.ToString("0.##", CultureInfo.InvariantCulture));
            w.WriteString("closed_the_app", r.ClosedTheApp ? "yes" : "no");
            w.WriteString("test", r.IsTest ? "yes" : "no");
            w.WriteEndObject();

            w.WriteStartObject("extra");
            w.WriteNumber("game_count", r.Context.GameCount);
            w.WriteString("stores_on", string.Join(", ", r.Context.StoresOn));
            w.WriteString("report", r.ToText());
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Sends the report. Returns true when Sentry accepted it.</summary>
    public static async Task<bool> SendAsync(HttpClient http, CrashReport report, SentryDsn dsn, string client, CancellationToken ct = default) =>
        (await TrySendAsync(http, report, dsn, client, ct)).Accepted;

    /// <summary>Sends the report and says what happened: accepted, refused (with the HTTP status) or not reached.</summary>
    public static async Task<SentrySendResult> TrySendAsync(HttpClient http, CrashReport report, SentryDsn dsn, string client, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, dsn.Endpoint)
        {
            Content = new StringContent(Build(report, dsn), Encoding.UTF8, "application/x-sentry-envelope"),
        };
        request.Headers.TryAddWithoutValidation("X-Sentry-Auth", dsn.AuthHeader(client));
        try
        {
            using var response = await http.SendAsync(request, ct);
            return new SentrySendResult(response.IsSuccessStatusCode, (int)response.StatusCode, null);
        }
        catch (HttpRequestException ex) { return new SentrySendResult(false, null, ex.HttpRequestError.ToString()); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return new SentrySendResult(false, null, "Timeout"); }
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n', 2)[0].Trim();
        return line.Length > 300 ? line[..300] + "…" : line;
    }
}
