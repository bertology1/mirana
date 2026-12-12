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
/// <para>
/// Setup 4 (#241): mid-game the last window in front is Game Bar, not the game, and once Game Bar closed nothing gave
/// the game its focus back (LS's small window stayed over it). The broker now writes the game's window to
/// <see cref="FocusFileName"/> in Game Atlas's data folder before it starts LS; the script reads it (a number and
/// nothing else, written in the last 30 s), waits until Game Bar is no longer in front, and if LS, Game Bar or nothing
/// has the front then, gives it to the game.
/// </para>
/// </summary>
public static class LsTask
{
    public const string Folder = @"\GameAtlas";
    public const string Name = @"\GameAtlas\LosslessScaling";
    /// <summary>The setup Game Atlas stores in its settings once done (LsSetupVersion). 2: the start-and-hide script.
    /// 3: the script hands the front back to the last window that had it, and only when LS took it.
    /// 4: after Game Bar closes, the front goes to the game named in <see cref="FocusFileName"/> (#241).</summary>
    public const int SetupVersion = 4;

    /// <summary>#241: in Game Atlas's data folder, the game window (a decimal handle) the script gives the front to.</summary>
    public const string FocusFileName = "ls-focus.txt";

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>The task definition for <c>schtasks /Create /XML</c> (saved as UTF-16, as the declaration says).</summary>
    public static string Xml(string exePath, string? userId, string? focusFile = null)
    {
        var principal = userId is null
            ? $"<Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>"
            : $"<Principal id=\"Author\"><UserId>{SecurityElement.Escape(userId)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(Script(exePath, focusFile)));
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
    public static string Script(string exePath, string? focusFile = null)
    {
        var ls = exePath.Replace("'", "''");
        var focus = (focusFile ?? "").Replace("'", "''");
        return string.Join("\n",
            "$ProgressPreference = 'SilentlyContinue'",
            $"$ls = '{ls}'",
            $"$focusFile = '{focus}'",
            "$running = Get-Process -Name 'LosslessScaling' -ErrorAction SilentlyContinue",
            "if ($running) { $running | Stop-Process -Force; exit 0 }",
            "Add-Type -Namespace GameAtlas -Name Win -MemberDefinition '[DllImport(\"user32.dll\")] public static extern System.IntPtr GetForegroundWindow(); [DllImport(\"user32.dll\")] public static extern bool SetForegroundWindow(System.IntPtr h); [DllImport(\"user32.dll\")] public static extern bool ShowWindowAsync(System.IntPtr h, int cmd); [DllImport(\"user32.dll\")] public static extern bool IsIconic(System.IntPtr h); [DllImport(\"user32.dll\")] public static extern bool IsWindow(System.IntPtr h); [DllImport(\"user32.dll\")] public static extern void keybd_event(byte k, byte s, uint f, System.UIntPtr e); [DllImport(\"user32.dll\")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);'",
            // #241: the game the broker named, if it named one in the last 30 s. Only a number is read from the file.
            "$game = [IntPtr]::Zero",
            "if ($focusFile -and (Test-Path -LiteralPath $focusFile)) {",
            "  $item = Get-Item -LiteralPath $focusFile",
            "  [long]$n = 0",
            "  if (((Get-Date) - $item.LastWriteTime).TotalSeconds -lt 30 -and [long]::TryParse((Get-Content -LiteralPath $focusFile -TotalCount 1), [ref]$n) -and $n -gt 0) { $game = [IntPtr]$n }",
            "  Remove-Item -LiteralPath $focusFile -ErrorAction SilentlyContinue",
            "}",
            "function OwnerName($h) { [uint32]$q = 0; [void][GameAtlas.Win]::GetWindowThreadProcessId($h, [ref]$q); if ($q -eq 0) { return '' }; $pr = Get-Process -Id $q -ErrorAction SilentlyContinue; if ($pr) { $pr.ProcessName } else { '' } }",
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
            "}",
            // #241: Game Bar was in front. Wait (up to 2 minutes) until it closes, then the game gets the front, unless
            // the player moved on to another window meanwhile. Never Game Bar or LS.
            "if ($game -ne [IntPtr]::Zero -and [GameAtlas.Win]::IsWindow($game)) {",
            "  for ($i = 0; $i -lt 480; $i++) {",
            "    $fg = [GameAtlas.Win]::GetForegroundWindow()",
            "    if ((OwnerName $fg) -notlike 'GameBar*') { break }",
            "    Start-Sleep -Milliseconds 250",
            "  }",
            "  Start-Sleep -Milliseconds 300",
            "  $fg = [GameAtlas.Win]::GetForegroundWindow(); $owner = OwnerName $fg",
            "  if ($fg -ne $game -and ($fg -eq [IntPtr]::Zero -or $owner -eq 'LosslessScaling' -or $owner -like 'GameBar*')) {",
            "    if ([GameAtlas.Win]::IsIconic($game)) { [void][GameAtlas.Win]::ShowWindowAsync($game, 9) }",
            // Windows only lets a process that just had input take the front: a tap of Alt counts.
            "    if (-not [GameAtlas.Win]::SetForegroundWindow($game)) { [GameAtlas.Win]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [GameAtlas.Win]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero); [void][GameAtlas.Win]::SetForegroundWindow($game) }",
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
