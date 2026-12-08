using System.Text;
using System.Security;
using System.Xml.Linq;

namespace GameAtlas.Core.FrameGen;

/// <summary>
/// The scheduled task that runs Lossless Scaling elevated without a UAC prompt (#123). Registered once from an elevated
/// setup; afterwards <c>schtasks /Run</c> runs it from Game Atlas without elevation. No trigger (on demand only),
/// "don't start a new instance", no time limit.
/// <para>
/// Setup 2: the task runs a short hidden PowerShell script rather than LS itself. LS runs elevated, and Windows doesn't
/// let Game Atlas (not elevated) minimise or close its window, which then sat over the game and kept it out of focus, so
/// LS's auto scale never started. The script is elevated too: when LS isn't running it starts it, minimises its window
/// to the tray as soon as it shows, and gives the foreground back to the window that had it (the game). When LS is
/// running, it stops it (for a settings write, #125).
/// </para>
/// <para>
/// Setup 3: the foreground goes back to the last window in front before LS's window appeared, not to the one in front
/// when the script started. LS is started at Play, while Game Atlas is still in front; setup 2 then handed the front
/// back to Game Atlas after the game had started, so the game lost focus and Game options opened on Now playing. Now
/// only when LS took the front does the script hand it back. The task's RegistrationInfo carries the setup version.
/// </para>
/// </summary>
public static class LsTask
{
    public const string Folder = @"\GameAtlas";
    public const string Name = @"\GameAtlas\LosslessScaling";
    /// <summary>The setup Game Atlas stores in its settings once done (LsSetupVersion). 2: the start-and-hide script.
    /// 3: the script hands the front back to the last window that had it, and only when LS took it.</summary>
    public const int SetupVersion = 3;

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>The task definition for <c>schtasks /Create /XML</c> (saved as UTF-16, as the declaration says).</summary>
    public static string Xml(string exePath, string? userId)
    {
        var principal = userId is null
            ? $"<Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>"
            : $"<Principal id=\"Author\"><UserId>{SecurityElement.Escape(userId)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(Script(exePath)));
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>Game Atlas</Author>
                <Version>{SetupVersion}.0</Version>
                <Description>Starts Lossless Scaling minimised for Game Atlas (or stops it), without a permission prompt each time. Remove it from Game Atlas › Settings › Frame Generation.</Description>
                <Documentation>{SecurityElement.Escape(exePath)}</Documentation>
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
                  <Command>conhost.exe</Command>
                  <Arguments>--headless powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}</Arguments>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    /// <summary>
    /// The task's script: stop LS if it runs; otherwise start it, minimise its window to the tray (MinimizeToTray is on
    /// after setup) and, if LS took the front, give it back to the last window that had it. Up to 20 s for the window.
    /// </summary>
    public static string Script(string exePath)
    {
        var ls = exePath.Replace("'", "''");
        return string.Join("\n",
            "$ProgressPreference = 'SilentlyContinue'",
            $"$ls = '{ls}'",
            "$running = Get-Process -Name 'LosslessScaling' -ErrorAction SilentlyContinue",
            "if ($running) { $running | Stop-Process -Force; exit 0 }",
            "Add-Type -Namespace GameAtlas -Name Win -MemberDefinition '[DllImport(\"user32.dll\")] public static extern System.IntPtr GetForegroundWindow(); [DllImport(\"user32.dll\")] public static extern bool SetForegroundWindow(System.IntPtr h); [DllImport(\"user32.dll\")] public static extern bool ShowWindowAsync(System.IntPtr h, int cmd); [DllImport(\"user32.dll\")] public static extern bool IsIconic(System.IntPtr h); [DllImport(\"user32.dll\")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);'",
            // The last window in front that isn't LS: by the time LS's window shows, usually the game.
            "$last = [GameAtlas.Win]::GetForegroundWindow()",
            "$p = Start-Process -FilePath $ls -WorkingDirectory (Split-Path $ls) -WindowStyle Minimized -PassThru",
            "for ($i = 0; $i -lt 80; $i++) {",
            "  Start-Sleep -Milliseconds 250",
            "  $fg = [GameAtlas.Win]::GetForegroundWindow(); [uint32]$fp = 0; [void][GameAtlas.Win]::GetWindowThreadProcessId($fg, [ref]$fp)",
            "  if ($fg -ne [IntPtr]::Zero -and $fp -ne $p.Id) { $last = $fg }",
            "  $p.Refresh()",
            "  if ($p.HasExited) { break }",
            "  $h = $p.MainWindowHandle",
            "  if ($h -ne [IntPtr]::Zero) {",
            "    Start-Sleep -Milliseconds 400",
            "    if (-not [GameAtlas.Win]::IsIconic($h)) { [void][GameAtlas.Win]::ShowWindowAsync($h, 6) }",
            "    Start-Sleep -Milliseconds 300",
            // Only if LS took the front: give it back. Otherwise leave whatever is in front (the game) alone.
            "    $fg = [GameAtlas.Win]::GetForegroundWindow(); [uint32]$fp = 0; [void][GameAtlas.Win]::GetWindowThreadProcessId($fg, [ref]$fp)",
            "    if (($fg -eq [IntPtr]::Zero -or $fp -eq $p.Id) -and $last -ne [IntPtr]::Zero) { [void][GameAtlas.Win]::SetForegroundWindow($last) }",
            "    break",
            "  }",
            "}");
    }

    /// <summary>
    /// The LS exe a registered task is for, from <c>schtasks /Query /TN … /XML</c>: the Documentation of a setup-2 task,
    /// or the Exec command of a setup-1 task (LS itself); null when it can't be read.
    /// </summary>
    public static string? ExeOf(string queryXml)
    {
        try
        {
            var doc = XDocument.Parse(queryXml.TrimStart('\uFEFF'));
            var documented = (string?)doc.Root?.Element(Ns + "RegistrationInfo")?.Element(Ns + "Documentation");
            if (!string.IsNullOrWhiteSpace(documented)) return documented.Trim();
            var command = (string?)doc.Root?.Element(Ns + "Actions")?.Element(Ns + "Exec")?.Element(Ns + "Command");
            return command?.Trim().Trim('"');
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>A task of the current setup: it runs the start-and-hide script (not LS directly), and its version is
    /// this setup's (setup 2 had none).</summary>
    public static bool IsCurrent(string queryXml)
    {
        try
        {
            var doc = XDocument.Parse(queryXml.TrimStart('\uFEFF'));
            var command = (string?)doc.Root?.Element(Ns + "Actions")?.Element(Ns + "Exec")?.Element(Ns + "Command");
            var version = (string?)doc.Root?.Element(Ns + "RegistrationInfo")?.Element(Ns + "Version");
            return command?.Trim().Trim('"').EndsWith("conhost.exe", StringComparison.OrdinalIgnoreCase) == true
                && Version.TryParse(version, out var v) && v.Major >= SetupVersion;
        }
        catch (System.Xml.XmlException) { return false; }
    }

    /// <summary>
    /// Repair (#123): the task is missing, unreadable, from setup 1, or for an exe other than the installed one (LS moved
    /// to another library), so setup is needed again.
    /// </summary>
    public static bool NeedsRepair(string? queryXml, string installedExe) =>
        queryXml is null || !IsCurrent(queryXml) || ExeOf(queryXml) is not { } exe
        || !string.Equals(Path.GetFullPath(exe), Path.GetFullPath(installedExe), StringComparison.OrdinalIgnoreCase);
}

/// <summary>When Game Atlas shows the Lossless Scaling setup on its own: only if LS is installed but not set up, and it has
/// never shown it before. Otherwise never: the player sets it up from Settings › Frame Generation.</summary>
public static class LsSetupPrompt
{
    public static bool ShouldShow(LsStatus status, bool shownBefore) =>
        !shownBefore && status.Install is not null && status.Availability == LsAvailability.SetupNeeded;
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
