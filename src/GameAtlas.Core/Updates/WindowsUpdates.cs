namespace GameAtlas.Core.Updates;

public enum UpdateKind { Software, Driver }

/// <summary>How an install went (IUpdateInstallationResult.ResultCode).</summary>
public enum UpdateOutcome { NotStarted, InProgress, Succeeded, SucceededWithErrors, Failed, Aborted }

/// <summary>The raw fields read from a Windows Update Agent IUpdate, before mapping.</summary>
public sealed record RawUpdate
{
    public string Title { get; init; } = "";
    public IReadOnlyList<string> KbArticleIds { get; init; } = [];
    public decimal MaxDownloadSize { get; init; }
    /// <summary>1 = software, 2 = driver (UpdateType).</summary>
    public int Type { get; init; } = 1;
    public IReadOnlyList<string> Categories { get; init; } = [];
    /// <summary>0 = never reboots, 1 = always requires reboot, 2 = can request reboot.</summary>
    public int RebootBehavior { get; init; }
    public bool BrowseOnly { get; init; }
    public string? DriverClass { get; init; }
    public string? DriverProvider { get; init; }
    public DateTime? DriverVerDate { get; init; }
    public string? UpdateId { get; init; }
}

public sealed record UpdateItem(
    string Id,
    string Title,
    string? Kb,
    long SizeBytes,
    UpdateKind Kind,
    bool MayNeedRestart,
    bool Optional,
    /// <summary>Feature updates and similar are handed to Windows Settings rather than installed here.</summary>
    bool HandOffToSettings,
    string? DriverClass,
    DateTime? DriverDate)
{
    public string SizeText => SizeBytes switch
    {
        <= 0 => "",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0} KB",
        < 1024L * 1024 * 1024 => $"{SizeBytes / 1024.0 / 1024:0.#} MB",
        _ => $"{SizeBytes / 1024.0 / 1024 / 1024:0.##} GB",
    };
}

/// <summary>Windows Update Agent, behind an interface so the hub can be tested without Windows.</summary>
public interface IWindowsUpdateAgent
{
    bool IsAvailable { get; }
    /// <summary>Searches for updates that aren't installed. Doesn't need admin.</summary>
    Task<IReadOnlyList<RawUpdate>> SearchAsync(UpdateKind kind, CancellationToken ct = default);
    bool RebootRequired { get; }
}

public static class UpdateMapper
{
    public static UpdateItem Map(RawUpdate u)
    {
        var featureUpdate = u.Categories.Any(c => c.Equals("Upgrades", StringComparison.OrdinalIgnoreCase)) ||
                            u.Title.Contains("Feature update", StringComparison.OrdinalIgnoreCase);
        var kb = u.KbArticleIds.FirstOrDefault(k => !string.IsNullOrWhiteSpace(k));
        return new UpdateItem(
            u.UpdateId ?? u.Title,
            u.Title,
            kb is null ? null : (kb.StartsWith("KB", StringComparison.OrdinalIgnoreCase) ? kb : "KB" + kb),
            (long)Math.Max(0, u.MaxDownloadSize),
            u.Type == 2 ? UpdateKind.Driver : UpdateKind.Software,
            u.RebootBehavior != 0,
            u.BrowseOnly,
            featureUpdate || u.BrowseOnly,
            u.DriverClass,
            u.DriverVerDate);
    }

    /// <summary>OperationResultCode → outcome.</summary>
    public static UpdateOutcome Outcome(int resultCode) => resultCode switch
    {
        0 => UpdateOutcome.NotStarted,
        1 => UpdateOutcome.InProgress,
        2 => UpdateOutcome.Succeeded,
        3 => UpdateOutcome.SucceededWithErrors,
        4 => UpdateOutcome.Failed,
        5 => UpdateOutcome.Aborted,
        _ => UpdateOutcome.Failed,
    };

    public static string Describe(UpdateOutcome outcome) => outcome switch
    {
        UpdateOutcome.Succeeded => "Installed",
        UpdateOutcome.SucceededWithErrors => "Installed with errors",
        UpdateOutcome.Failed => "Failed",
        UpdateOutcome.Aborted => "Cancelled",
        UpdateOutcome.InProgress => "Installing…",
        _ => "Not installed",
    };
}

/// <summary>When the hub may check or install, so it never gets in the way of playing or drains the battery.</summary>
public static class UpdatePolicy
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);
    public const int MinBatteryForInstall = 30;

    public static bool ShouldAutoCheck(DateTimeOffset? lastCheck, DateTimeOffset now, bool foreground, bool batterySaver, bool gameRunning) =>
        foreground && !batterySaver && !gameRunning && (lastCheck is null || now - lastCheck.Value >= CheckInterval);

    /// <summary>Null when installing is fine; otherwise why not (blocked) or a warning to confirm.</summary>
    public static (bool Allowed, string? Message) CanInstall(bool onBattery, int? batteryPercent, long sizeBytes)
    {
        if (!onBattery || batteryPercent is null) return (true, null);
        if (batteryPercent < MinBatteryForInstall)
            return (false, $"Battery is at {batteryPercent}%. Plug in or charge to at least {MinBatteryForInstall}% to install updates.");
        return (true, sizeBytes > 500L * 1024 * 1024 ? "You're on battery and this is a large download. Plug in if you can." : "You're on battery.");
    }

    public static string Status(int available, bool restartPending) =>
        restartPending ? "Restart required" : available == 0 ? "Up to date" : available == 1 ? "1 update available" : $"{available} updates available";
}
