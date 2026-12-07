using System.Security;
using System.Xml.Linq;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// The scheduled task that starts Lossless Scaling elevated and minimised without a UAC prompt (#123). Registered
/// once from an elevated setup; afterwards <c>schtasks /Run</c> starts it from Game Atlas without elevation.
/// No trigger (on demand only), "don't start a new instance", no time limit.
/// </summary>
public static class LsTask
{
    public const string Folder = @"\GameAtlas";
    public const string Name = @"\GameAtlas\LosslessScaling";
    public const string StartMinimized = "-StartMinimized";
    /// <summary>The setup Game Atlas stores in its settings once done (LsSetupVersion).</summary>
    public const int SetupVersion = 1;

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>The task definition for <c>schtasks /Create /XML</c> (saved as UTF-16, as the declaration says).</summary>
    public static string Xml(string exePath, string? userId)
    {
        var dir = Path.GetDirectoryName(exePath) ?? "";
        var principal = userId is null
            ? $"<Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>"
            : $"<Principal id=\"Author\"><UserId>{SecurityElement.Escape(userId)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>";
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>Game Atlas</Author>
                <Description>Starts Lossless Scaling minimised for Game Atlas, without a permission prompt each time. Remove it from Game Atlas › Settings › Frame Generation.</Description>
                <URI>{Name}</URI>
              </RegistrationInfo>
              <Principals>
                {principal}
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>"{SecurityElement.Escape(exePath)}"</Command>
                  <Arguments>{StartMinimized}</Arguments>
                  <WorkingDirectory>{SecurityElement.Escape(dir)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    /// <summary>The exe a registered task starts, from <c>schtasks /Query /TN … /XML</c>; null when it can't be read.</summary>
    public static string? ExeOf(string queryXml)
    {
        try
        {
            var doc = XDocument.Parse(queryXml.TrimStart('\uFEFF'));
            var command = (string?)doc.Root?.Element(Ns + "Actions")?.Element(Ns + "Exec")?.Element(Ns + "Command");
            return command?.Trim().Trim('"');
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>
    /// Repair (#123): the task is missing, unreadable or starts an exe other than the installed one (LS moved to
    /// another library), so setup is needed again.
    /// </summary>
    public static bool NeedsRepair(string? queryXml, string installedExe) =>
        queryXml is null || ExeOf(queryXml) is not { } exe || !string.Equals(Path.GetFullPath(exe), Path.GetFullPath(installedExe), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Where Lossless Scaling stands, as the cards (#129) and the frame generation row (#128) show it.</summary>
public sealed record LsStatus(LsAvailability Availability, LsInstall? Install, LsReadResult? Read, bool TaskOk)
{
    public static LsStatus NotInstalled { get; } = new(LsAvailability.NotInstalled, null, null, false);

    /// <summary>Settings.xml is damaged (#129's Corrupt card): it wins over every other card but Not installed.</summary>
    public bool Corrupt => Read?.Gate == LsWriteGate.Corrupt;
    /// <summary>The row shows (Ready, or read-only on an untested version).</summary>
    public bool ShowsRow => Availability is LsAvailability.Ready or LsAvailability.UnsupportedVersion && !Corrupt;
    public bool CanWrite => Availability == LsAvailability.Ready && Read?.Gate is LsWriteGate.Writable or LsWriteGate.Missing;
    public string? Version => Install?.FileVersion.ToString();

    public static LsStatus Compute(LsInstall? install, LsReadResult? read, int setupVersion, bool taskOk, bool allowUntested = false)
    {
        if (install is null) return NotInstalled;
        if (setupVersion < LsTask.SetupVersion || !taskOk) return new(LsAvailability.SetupNeeded, install, read, taskOk);
        if (!LsSchema.IsTested(install.FileVersion) && !allowUntested) return new(LsAvailability.UnsupportedVersion, install, read, taskOk);
        return new(LsAvailability.Ready, install, read, taskOk);
    }
}
