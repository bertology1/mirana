<#
.SYNOPSIS
  CI only: installs the test package, starts Game Atlas with its demo library and saves screenshots of the
  main screens (home, the Device and Game drawers) to the given folder.
.DESCRIPTION
  Runs on a GitHub-hosted Windows runner. Input is sent as key presses, the same ones a keyboard user would press.
  Never fails the build: problems are reported as warnings.
#>
param(
    [Parameter(Mandatory)] [string] $Package,
    [Parameter(Mandatory)] [string] $Certificate,
    [string] $Out = 'screenshots'
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class GaActivator
{
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationActivationManager
    {
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options, out uint processId);
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    class ApplicationActivationManager { }

    public static uint Start(string aumid, string args)
    {
        var manager = (IApplicationActivationManager)new ApplicationActivationManager();
        uint pid;
        Marshal.ThrowExceptionForHR(manager.ActivateApplication(aumid, args, 0, out pid));
        return pid;
    }
}

public static class Display
{
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
}
'@

function Save-Screen([string] $name) {
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
    $path = Join-Path $Out "$name.png"
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
    Write-Host "Saved $path ($($bounds.Width)x$($bounds.Height))"
}

function Send([string] $keys, [int] $waitMs = 900) {
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    Start-Sleep -Milliseconds $waitMs
}

# A bigger desktop than the runner's default 1024x768, where the server SKU allows it.
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force -ErrorAction Stop; Start-Sleep 3 }
catch { Write-Host "Display resolution unchanged: $($_.Exception.Message)" }

Import-Certificate -FilePath $Certificate -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
Add-AppxPackage -Path $Package
$pkg = Get-AppxPackage -Name 'mshroom.GameAtlas'
$aumid = "$($pkg.PackageFamilyName)!App"
Write-Host "Installed $($pkg.PackageFullName)"

$appPid = [GaActivator]::Start($aumid, '--demo')
Write-Host "Started Game Atlas (pid $appPid) with the demo library"
Start-Sleep 30   # artwork and descriptions download; the backdrop settles

$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if (-not $process) {
    $crash = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\crash.txt"
    if (Test-Path $crash) { Get-Content $crash | Write-Host }
    throw 'Game Atlas exited before the screenshots'
}
[Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
Start-Sleep 1

Save-Screen '01-home'
Send '{RIGHT}' 4000
Save-Screen '02-home-next-game'

Send '`' 3000                    # View: Device drawer (quick settings are read when it opens)
Save-Screen '03-device-drawer'
1..10 | ForEach-Object { Send '{DOWN}' 150 }   # to the last row, Power
Send '{UP}' 400                  # All device settings
Send '~' 2000
Save-Screen '04-device-settings'
Send '{ESC}' 800                 # B from a page closes the drawer
Send '`' 2500                    # open it again, on the quick settings
1..10 | ForEach-Object { Send '{DOWN}' 150 }
Send '~' 2000                    # Power
Save-Screen '05-power'
Send '{ESC}' 600
Send '{ESC}' 800

Send '{TAB}' 2500                # Menu: Game drawer
Save-Screen '06-game-drawer'
Send '{ESC}' 800

# Bright art, for readability checks (#16)
Send '{RIGHT}' 400
Send '{RIGHT}' 5000              # Celeste
Save-Screen '08-home-celeste'
Send '{RIGHT}' 5000              # Stardew Valley
Save-Screen '09-home-stardew'

# The row stops when the last tile reaches the right edge (#30); status badges on Portal 2 and Cyberpunk (#21).
1..10 | ForEach-Object { Send '{RIGHT}' 150 }
Start-Sleep 3
Save-Screen '07-home-row-end'
Send '{DOWN}' 1200               # focus moves to Play (#18)
Save-Screen '10-home-play-focused'
Send '{ESC}' 600

Send 'e' 3000                    # RB: the Library section (#20)
Save-Screen '11-library'
Send 'q' 1500                    # LB: back to Home

Send 'y' 1500                    # Y: Search
Send 'ha' 2500                   # typed on a keyboard; a controller uses the on-screen keys
Save-Screen '12-search'
Send '{ESC}' 1000
Send '{ESC}' 1000

Send '`' 2500                    # Device drawer › All device settings › Game Atlas Settings: Accounts (#31)
1..10 | ForEach-Object { Send '{DOWN}' 150 }
Send '{UP}' 400
Send '~' 1500
Send '~' 2500
1..9 | ForEach-Object { Send '{DOWN}' 200 }    # past Profile to Accounts
Start-Sleep 1
Save-Screen '13-settings-accounts'
Send '{ESC}' 1000

Send 'e' 2500                    # Library, scrolled to the owned games that aren't installed (#27)
1..12 | ForEach-Object { Send '{DOWN}' 200 }
Start-Sleep 2
Save-Screen '14-library-not-installed'

Stop-Process -Id $appPid -ErrorAction SilentlyContinue
