<#
.SYNOPSIS
  CI only: installs the test package, starts Game Atlas with its demo library and saves screenshots of the
  main screens (home, Library, Game options, Settings) to the given folder.
.DESCRIPTION
  Runs on a GitHub-hosted Windows runner. Input is sent as key presses, the same ones a keyboard user would press.
  Never fails the build: problems are reported as warnings.
#>
param(
    [Parameter(Mandatory)] [string] $Package,
    [Parameter(Mandatory)] [string] $Certificate,
    [string[]] $Dependencies = @(),
    [string] $Out = 'screenshots'
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes

# Per-monitor DPI aware, so the screen size and captures are in physical pixels: at 150 % scaling the captures used
# to be only the top-left 1280x720 of a 1920x1080 screen, which cut off the hint bar and the top-right status (#45).
Add-Type -Namespace Native -Name DpiAwareness -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);'
[Native.DpiAwareness]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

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

// Display scaling without signing out (#34): the same display-config call Settings uses. Undocumented, so any
// failure is reported, never thrown.
public static class Dpi
{
    [StructLayout(LayoutKind.Sequential)] struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public int Type; public int Size; public Luid Adapter; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct GetScale { public Header H; public int Min; public int Cur; public int Max; }
    [StructLayout(LayoutKind.Sequential)] struct SetScale { public Header H; public int Scale; }
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, IntPtr pathArray, ref uint modes, IntPtr modeArray, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref GetScale info);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref SetScale info);
    static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    public static string Set(int percent)
    {
        uint paths, modes;
        int r = GetDisplayConfigBufferSizes(2, out paths, out modes);
        if (r != 0) return "buffer sizes failed: " + r;
        IntPtr pathArray = Marshal.AllocHGlobal((int)paths * 72), modeArray = Marshal.AllocHGlobal((int)modes * 64);
        try
        {
            r = QueryDisplayConfig(2, ref paths, pathArray, ref modes, modeArray, IntPtr.Zero);
            if (r != 0 || paths == 0) return "query failed: " + r;
            var adapter = new Luid { Low = (uint)Marshal.ReadInt32(pathArray, 0), High = Marshal.ReadInt32(pathArray, 4) };
            var id = (uint)Marshal.ReadInt32(pathArray, 8);
            var get = new GetScale();
            get.H = new Header { Type = -3, Size = Marshal.SizeOf(typeof(GetScale)), Adapter = adapter, Id = id };
            r = DisplayConfigGetDeviceInfo(ref get);
            if (r != 0) return "get failed: " + r;
            int relative = Array.IndexOf(Steps, percent) - Math.Abs(get.Min);
            if (relative < get.Min || relative > get.Max) return "not offered (range " + get.Min + ".." + get.Max + ")";
            var set = new SetScale { Scale = relative };
            set.H = new Header { Type = -4, Size = Marshal.SizeOf(typeof(SetScale)), Adapter = adapter, Id = id };
            r = DisplayConfigSetDeviceInfo(ref set);
            return r == 0 ? "ok" : "set failed: " + r;
        }
        finally { Marshal.FreeHGlobal(pathArray); Marshal.FreeHGlobal(modeArray); }
    }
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

# The hint bar and the top-right status must be on screen (#45): checked through UI Automation after each Home and
# Library capture. A miss is reported as a CI warning annotation (this script never fails the build).
function Assert-Chrome([string] $name, [string[]] $hints) {
    try {
        $proc = Get-Process -Id $appPid -ErrorAction Stop
        $window = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
        $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        $byId = @{}; $texts = @()
        foreach ($e in $all) {
            $c = $e.Current
            if ($c.AutomationId) { $byId[$c.AutomationId] = $c }
            if ($c.Name -and -not $c.IsOffscreen) { $texts += $c }
        }
        $missing = @()
        foreach ($id in 'ClockText', 'BatteryText') {
            $c = $byId[$id]
            if (-not $c -or $c.IsOffscreen -or -not $c.Name -or $c.BoundingRectangle.Right -gt $screen.Width) { $missing += $id }
        }
        # #382: every main page has the sidebar; these are pages of their own.
        if ($name -notin '22-art-picker', '43-font-style', '55-tuning' -and -not $byId['SidebarProfile']) { $missing += 'sidebar' }
        foreach ($h in $hints) {
            $found = $texts | Where-Object { $_.Name -eq $h -and $_.BoundingRectangle.Bottom -gt $screen.Height * 0.85 -and $_.BoundingRectangle.Bottom -le $screen.Height }
            if (-not $found) { $missing += "hint '$h'" }
        }
        if ($missing.Count) { Write-Host "::warning::${name} is missing: $($missing -join ', ')" }
        else { Write-Host "${name}: hint bar and top-right status present" }
    }
    catch { Write-Host "::warning::${name}: couldn't check the hint bar and status ($($_.Exception.Message))" }
}

function Send([string] $keys, [int] $waitMs = 900) {
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    Start-Sleep -Milliseconds $waitMs
}

# A bigger desktop than the runner's default 1024x768, where the server SKU allows it.
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force -ErrorAction Stop; Start-Sleep 3 }
catch { Write-Host "Display resolution unchanged: $($_.Exception.Message)" }

Import-Certificate -FilePath $Certificate -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
if ($Dependencies) { Add-AppxPackage -Path $Package -DependencyPath $Dependencies } else { Add-AppxPackage -Path $Package }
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
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Application Error', '.NET Runtime'; StartTime = (Get-Date).AddMinutes(-5) } -ErrorAction SilentlyContinue |
        Select-Object -First 4 | ForEach-Object { Write-Host "[$($_.ProviderName)] $(($_.Message -split "`n" | Select-Object -First 25) -join "`n")" }
    throw 'Game Atlas exited before the screenshots'
}
[Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
Start-Sleep 1

# Whether SteamGridDB filled in the square tiles (the demo's covers are Steam's portrait posters).
$artCheck = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\art-check.txt"
if (Test-Path $artCheck) {
    Write-Host '--- SteamGridDB square art ---'
    $lines = Get-Content $artCheck
    $lines | Write-Host
    if (-not ($lines -match 'square: \d+ found, saved |lookups are paused')) { Write-Host '::warning::SteamGridDB returned no square art: Home tiles show the portrait posters' }
} else { Write-Host '::warning::No art-check.txt: the SteamGridDB lookup did not finish before the screenshots' }

Save-Screen '01-home'
Assert-Chrome '01-home' @('Search', 'Play')
Send '{LEFT}' 1200               # #382: the sidebar, from the first game
Save-Screen '120-sidebar-home'
Send '{DOWN}' 500
Save-Screen '120b-sidebar-home-library'
Send '{RIGHT}' 800               # back to the same game
Send '{RIGHT}' 4000
Save-Screen '02-home-next-game'

# #331 / #333 / #338: Home layouts, switched from Settings › Appearance › Home screen › Home layout, as on the device.
function Open-HomeLayout {
    Send '^,' 2500                   # Settings, on the rail
    1..12 | ForEach-Object { Send '{UP}' 150 }
    1..2 | ForEach-Object { Send '{DOWN}' 250 }   # Accounts & profile, Library, Appearance
    Send '{RIGHT}' 1200              # into the pane
    1..8 | ForEach-Object { Send '{UP}' 150 }     # the first row: Home layout
}
function Show-LayoutLog([string] $step) {
    $f = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\log.txt"
    if (Test-Path $f) { Write-Host "--- log.txt, Home layout lines ($step) ---"; Get-Content $f | Select-String 'Home layout|Synopsis' | Select-Object -Last 8 | ForEach-Object { Write-Host $_.Line } }
    $c = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\crash.txt"
    if (Test-Path $c) { Get-Content $c | Select-String 'Home layout' -Context 0, 6 | Select-Object -Last 2 | ForEach-Object { Write-Host $_ } }
}
Open-HomeLayout
Send '{RIGHT}' 800               # look at Footlights
Save-Screen '63a-settings-home-layout'
Send '~' 1500                    # A: switch
Send '{ESC}' 800                 # B: the categories
Send '{ESC}' 3000                # B: Home
Save-Screen '63b-home-footlights'
Show-LayoutLog 'Footlights'
Open-HomeLayout
Send '{RIGHT}' 800               # Wall of Fame
Send '~' 1500
Send '{ESC}' 800
Send '{ESC}' 3500
Save-Screen '63c-home-wall'
Send '{DOWN}' 600
Send '{RIGHT}' 2500
Save-Screen '63d-home-wall-moved'
Show-LayoutLog 'Wall of Fame'
Send '{ESC}' 1000                # B: back to the first game, the top row
Open-HomeLayout                  # #348: Stage Left, the fourth card
Send '{RIGHT}' 800
Send '~' 1500
Send '{ESC}' 800
Send '{ESC}' 3500
Save-Screen '63f-home-stage-left'
Send '{RIGHT}' 2500
Save-Screen '63g-home-stage-left-moved'
Show-LayoutLog 'Stage Left'
Send '{ESC}' 1000
Open-HomeLayout
Send '{LEFT}' 400
Send '{LEFT}' 400
Send '{LEFT}' 600                # Top Shelf, for the rest of the run
Send '~' 1500
Send '{ESC}' 800
Send '{ESC}' 3000
Save-Screen '63e-home-top-shelf'
Show-LayoutLog 'Top Shelf'

Send 'f' 2500                    # X (F): Game options (Menu's game drawer is gone)
Save-Screen '06-game-options-home'
Send '{UP}' 400                  # Up from Play: the icons on the art (#279)
Send '{RIGHT}' 400               # Change artwork (#56): the picker, then each type with RB
Send '~' 8000
Save-Screen '22-art-picker'
Assert-Chrome '22-art-picker' @('Use this', 'Full screen')
Send 'e' 5000
Save-Screen '23-art-picker-poster'
Send 'e' 5000
Save-Screen '24-art-picker-background'
Send 'e' 5000
Save-Screen '25-art-picker-logo'
Send 'f' 3000                    # X (F): full screen
Save-Screen '26-art-picker-full'
Send '{ESC}' 800
Send '{ESC}' 1200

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

Send 'e' 3000                    # RB: the Library section (#20): store posters on the 224/32 grid (#61, #63)
Save-Screen '11-library'
Assert-Chrome '11-library' @('Game options', 'Play')
Send 'c' 1500                    # RT: the next category (#383)
Save-Screen '121-library-installed'
Send 'z' 1500                    # LT: back to All games
Send '{LEFT}' 900                # the sidebar, from the first column
Save-Screen '122-sidebar-library'
Send '~' 1200                    # A on Library: the categories
Save-Screen '110-library-rail'
Send '{ESC}' 700                 # B: back to the games
Send 'f' 2500                    # X (F): Game options, the right drawer (#62)
Save-Screen '36-game-options'
Send '{UP}' 600                  # #279: Up from Play: Favourite, Change artwork, Reset artwork on the art
Save-Screen '37-game-options-icons'
Send '{RIGHT}' 600               # Change artwork, its label under it
Save-Screen '37b-game-options-icon-label'
Send '{DOWN}' 400                # back to Play
1..2 | ForEach-Object { Send '{DOWN}' 250 }    # Play, Frame generation (#128), Tuning (#97)
Send '~' 3000                    # A: Tuning, "Find the sweet spot" with the demo frame logs
Save-Screen '55-tuning'
Assert-Chrome '55-tuning' @('Show guide', 'Back')
Send 'e' 1500                    # RB: goal Best performance
Save-Screen '56-tuning-best-performance'
Send '/' 1500                    # Y (/): the guide (where to set the power limit and frame cap)
Save-Screen '57-tuning-guide'
Send '{ESC}' 800                 # B: closes the guide
Send '{ESC}' 1200                # B: back to the Library, same tile
Send '{LEFT}' 1200               # the sidebar, down to the profile picture (#382)
1..4 | ForEach-Object { Send '{DOWN}' 250 }
Save-Screen '38b-sidebar-profile-focus'
Send '{ESC}' 800                 # B: back to the same tile
Send 'q' 1500                    # LB: back to Home
Send 'f' 2500                    # X (F) on Home: the same drawer
Save-Screen '39-home-game-options'
Send '{ESC}' 1200

Send '/' 1500                    # Y (/): Search
Send 'ha' 2500                   # typed on a keyboard; a controller uses the on-screen keys
Save-Screen '12-search'
Send '{ESC}' 1000
Send '{ESC}' 1000

Send '^,' 2500                   # Ctrl+,: Settings opens on the rail
1..12 | ForEach-Object { Send '{UP}' 150 }   # Accounts & profile (#31, #57)
Send '{RIGHT}' 800               # into the pane: Profile picture
Send '{DOWN}' 300
Send '{DOWN}' 300                # past Show my name to the first store card's row
Start-Sleep 1
Save-Screen '13-settings-accounts'
Assert-Chrome '13-settings-accounts' @('Categories', 'Select')
Send '{ESC}' 800                 # B: the categories
Send '{LEFT}' 1200               # the sidebar beside Settings (#382)
Save-Screen '123-sidebar-settings'
Send '{ESC}' 800
Send '{DOWN}' 1200               # Library
Save-Screen '27-settings-library'
Send '{DOWN}' 500                # Appearance, then its sections with RT to Font style (#82)
Send '{RIGHT}' 800
1..2 | ForEach-Object { Send 'c' 600 }
Send '~' 2000                    # A: the Font style page, Atlas in use
Save-Screen '43-font-style'
Assert-Chrome '43-font-style' @('Apply', 'Back')
Send '{RIGHT}' 400
Send '{RIGHT}' 400
Send '~' 2500                    # A: Arcade, the whole app restyles
Save-Screen '44-font-style-arcade'
Send '{ESC}' 1500                # B: Settings in the Arcade style
Save-Screen '45-settings-arcade'
Send '~' 2000                    # back to Font style and put Atlas back for the rest of the run
Send '{LEFT}' 400
Send '{LEFT}' 400
Send '~' 2500
Send '{ESC}' 1500
Send '{ESC}' 800                 # B: the categories
Send '{DOWN}' 1200               # For You settings: content rating, Not for me, reminders, data sources (#76, #78)
Save-Screen '52-settings-for-you'
1..2 | ForEach-Object { Send '{DOWN}' 300 }    # Game improvements, System
Send '{RIGHT}' 800
1..2 | ForEach-Object { Send 'c' 800 }         # RT: Sounds, Notifications (#110): Position, Chime, Show test notifications
Save-Screen '58-settings-notifications'
Send '{DOWN}' 300
Send '{DOWN}' 300
Send '~' 1000                    # A: Show test notifications; the first toast pops and expands into a pill
Save-Screen '59-toast-done'
Start-Sleep -Milliseconds 5300   # the next one: attention (amber)
Save-Screen '60-toast-attention'
Start-Sleep -Milliseconds 11800  # the fourth: a big moment with an action ("Hold View to open")
Save-Screen '61-toast-big'
Start-Sleep 8                    # the toast has gone
Send '{ESC}' 800                 # B: back to the categories
Send '{ESC}' 1500                # B: leave Settings
Send '`' 1500                    # View on its own opens nothing: the Device drawer is gone
Save-Screen '62-view-opens-nothing'
Send '^,' 2500                   # Settings opens on the rail
1..12 | ForEach-Object { Send '{UP}' 150 }
1..5 | ForEach-Object { Send '{DOWN}' 250 }  # down the rail to System
Send '{RIGHT}' 1000
1..4 | ForEach-Object { Send 'c' 400 }       # RT: About Game Atlas, on Version
Send '{DOWN}' 600                # Activity log
Save-Screen '117-settings-about'
Send '~' 1500
Send '~' 1000                    # A: Copy
Save-Screen '118-activity-log'
$copied = Get-Clipboard -Raw
if ("$copied" -notlike 'Game Atlas v*') { Write-Host '::warning::118-activity-log: Copy put nothing on the clipboard' } else { Write-Host "Activity log copied: $($copied.Length) characters" }
Send '{ESC}' 800                 # B: close the sheet
Send '{ESC}' 800                 # B: back to the categories
1..12 | ForEach-Object { Send '{UP}' 150 }   # Settings reopens on the last category: go to the top first
1..3 | ForEach-Object { Send '{DOWN}' 250 }  # down the rail to Appearance (#121)
Send '{RIGHT}' 1200              # into the pane: Font style, then Backdrop style
Send '{DOWN}' 400                # Backdrop style: Game duotone (the default)
Save-Screen '70-settings-backdrop-style'
Send '{RIGHT}' 400
Send '{RIGHT}' 2500              # Duotone + grain: the dimmed backdrop behind Settings takes the still grain
Save-Screen '71-settings-duotone-grain'
Send '{LEFT}' 400
Send '{LEFT}' 1500               # back to Game duotone for the rest of the run
Send '{ESC}' 800                 # B: back to the categories
1..5 | ForEach-Object { Send '{DOWN}' 250 }  # down the rail to Controller (#120)
Send '{RIGHT}' 1200              # Buttons: what each button does in Game Atlas (#164: no handheld button bindings)
Save-Screen '66-settings-controller'
Send '{ESC}' 800                 # B: back to the categories
Send '{DOWN}' 250                # down the rail to Game improvements (#171)
Send '{RIGHT}' 1500              # into the pane: In-game controls, Off
Save-Screen '85-settings-game-improvements'
Send '{DOWN}' 300
Send '{DOWN}' 300                # "Preview: Turn on in-game controls?" (demo only)
Send '~' 2000                    # A: the card over Settings, Turn on focused
Save-Screen '86-in-game-controls-ask'
Send '~' 2000                    # A: Turn on (the demo skips Windows' permission prompt): In-game controls are on
Save-Screen '87-in-game-controls-on'
Send '~' 1500                    # A: Got it, back to Settings: In-game controls now On
1..3 | ForEach-Object { Send '{UP}' 250 }
Save-Screen '88-settings-in-game-controls-on'
Send '{ESC}' 800                 # B: back to the categories
Send '{DOWN}' 250                # down the rail to Frame Generation (#129, #136)
Send '{RIGHT}' 1500              # into the pane: the demo shows Lossless Scaling as ready
Save-Screen '72-settings-frame-gen-ready'
1..3 | ForEach-Object { Send '{DOWN}' 250 }  # to "Preview: Lossless Scaling state" (demo only)
Send '{RIGHT}' 1200              # Not installed: the card with the Steam logo
Save-Screen '73-settings-frame-gen-not-installed'
Send '{RIGHT}' 1200              # Setup needed
Save-Screen '74-settings-frame-gen-setup'
Send '{RIGHT}' 1200              # An untested LS version: read-only
Save-Screen '75-settings-frame-gen-untested'
Send '{RIGHT}' 1200              # A damaged Settings.xml: restore the copy
Save-Screen '76-settings-frame-gen-damaged'
Send '{RIGHT}' 1000              # back to Ready for the rest of the run
Send '{ESC}' 800                 # B: back to the categories
Send '{ESC}' 1000                # B: leave Settings
Send 'f' 2500                    # X (F): Game options, with Frame generation under Play (#128)
Send '{DOWN}' 600                # the Frame generation row: Off
Save-Screen '77-game-options-frame-gen-off'
Send 'f' 1500                    # X (F): quick toggle, On · 2x
Save-Screen '78-game-options-frame-gen-on'
Send '~' 1800                    # A: the Frame generation panel
Save-Screen '79-frame-gen-panel'
Send '{DOWN}' 400                # Mode
Send '{RIGHT}' 1200              # Adaptive: Target fps replaces Multiplier
Save-Screen '80-frame-gen-adaptive'
1..5 | ForEach-Object { Send '{DOWN}' 300 }  # down to Game exe
Save-Screen '81-frame-gen-exe-row'
Send '~' 1500                    # A: the game exe list
Save-Screen '82-frame-gen-exe-list'
Send '{ESC}' 1000                # B: back to the panel
Send '/' 1200                    # Y (/): Reset to defaults (Fixed 2x)
Save-Screen '83-frame-gen-reset'
Send '{ESC}' 1200                # B: back to Game options, on the Frame generation row
Save-Screen '84-game-options-after-panel'
Send '{ESC}' 1500                # B: close Game options

Send 'e' 2500                    # Library, scrolled to the owned games that aren't installed (#27)
1..12 | ForEach-Object { Send '{DOWN}' 200 }
Start-Sleep 2
Save-Screen '14-library-not-installed'

Send 'e' 3000                    # RB: Apps (#73, #74): Steam's apps and the Microsoft Store, then Add app
Save-Screen '40-apps'
Assert-Chrome '40-apps' @('Options', 'Open')
Send 'f' 2000                    # X (F): the app's options
Save-Screen '41-apps-options'
Send '{ESC}' 800
1..3 | ForEach-Object { Send '{RIGHT}' 250 }   # to the Add app tile
Send '~' 12000                   # A: Add an app, the Start menu's apps with their icons
Save-Screen '42-add-app'
Get-Content (Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\log.txt") -ErrorAction SilentlyContinue | Select-String 'Add app' | Select-Object -Last 12 | ForEach-Object { Write-Host $_.Line }
Send '{ESC}' 1000                # B: closes, focus back on Add app
Send 'e' 3500                    # RB: For You (#76): Highlights, on the first suggestion
Save-Screen '46-for-you-highlights'
Assert-Chrome '46-for-you-highlights' @('View in store', 'Why this?')
Send '/' 2000                    # Y (/): Why this?
Save-Screen '53-for-you-why'
Send '{ESC}' 1000                # B: close it
1..5 | ForEach-Object { Send '{RIGHT}' 250 }   # past the last poster to Coming soon
Send 'f' 1500                    # X (F): remind me on release day
Save-Screen '54-for-you-reminder'
Send 'f' 1000                    # X (F): reminder off again
Send '{LEFT}' 300                # back to the shelf
Send '{DOWN}' 300                # down to the cards
Send '{LEFT}' 300
Send '{LEFT}' 300                # Latest unlock (the cards: go-to, beaten, latest, handheld)
Send '{RIGHT}' 300
Send '/' 2500                    # Y (/): Share your progress (#81)
Save-Screen '47-share-sheet'
Send '~' 3000                    # A: Send to my phone, the QR code
Save-Screen '48-share-qr'
Send '{ESC}' 800                 # B: back to the card
Send '{ESC}' 1000                # B: close the sheet
Send '{PGDN}' 2500               # RT: Your games (#77)
Save-Screen '49-analytics-games'
Send '{PGDN}' 2500               # RT: Your handheld (#79)
Save-Screen '50-analytics-health'
Send '{PGDN}' 2500               # RT: Expedition (#80)
Send '~' 2500                    # A: the recap
Send '~' 2500                    # A: next card, the most explored world
Save-Screen '51-expedition'
Send '{ESC}' 1000                # B: exit the recap
Send '{ESC}' 1000                # B: back to Highlights
Send 'q' 2000                    # LB: Apps
Send 'q' 2000                    # LB: back to the Library

Send 'q' 2500                    # back to Home
Send '~' 1600                    # A: the tile flies into the splash cover (#32)
Save-Screen '18-launch-splash'
Send '{ESC}' 1500                # B: the cover flies back and Home returns
Save-Screen '19-launch-back'
$log = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\log.txt"
if (Test-Path $log) { Write-Host '--- log.txt ---'; Get-Content $log -Tail 30 | Write-Host }
$crashFile = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\crash.txt"
if (Test-Path $crashFile) { Write-Host '--- crash.txt ---'; Get-Content $crashFile -Tail 40 | Write-Host }

Stop-Process -Id $appPid -ErrorAction SilentlyContinue

# ---- Real start and the widget (#163, #170) -------------------------------------------------------------------------
# Everything above runs the demo library. These start Game Atlas for real, with a stand-in Lossless Scaling "install"
# (a Steam library with LS's manifest and a placeholder exe), then the widget app on its own, and report whether each
# stays running, with the logs and any Windows crash records. Reported as warnings, never thrown.
$state = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
function Show-Logs([string[]] $names) {
    foreach ($n in $names) {
        $f = Join-Path $state $n
        if (Test-Path $f) { Write-Host "--- $n ---"; Get-Content $f -Tail 40 | Write-Host }
    }
}
function Show-CrashRecords {
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Application Error', '.NET Runtime', 'Windows Error Reporting'; StartTime = $smokeStart } -ErrorAction SilentlyContinue |
        Where-Object { $_.Message -match 'GameAtlas' } | Select-Object -First 6 |
        ForEach-Object { Write-Host "::warning::Windows recorded a crash ($($_.ProviderName)):"; Write-Host ($_.Message -split "`n" | Select-Object -First 20 | Out-String) }
}
function Show-WhyExited {
    Write-Host "Game Atlas processes now: $((Get-Process -Name 'GameAtlas*' -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Name) $($_.Id)" }) -join ', ')"
    Show-Logs 'crash.txt', 'log.txt', 'exceptions.txt'
    Show-CrashRecords
}
$smokeStart = Get-Date
try {
    Get-ChildItem $state -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    $steam = Join-Path $env:RUNNER_TEMP 'StandInSteam'
    $ls = Join-Path $steam 'steamapps\common\Lossless Scaling'
    New-Item -ItemType Directory -Force $ls | Out-Null
    Copy-Item "$env:WINDIR\System32\where.exe" (Join-Path $ls 'LosslessScaling.exe')
    Set-Content (Join-Path $steam 'steamapps\appmanifest_993090.acf') "`"AppState`"`n{`n`t`"appid`"`t`t`"993090`"`n`t`"installdir`"`t`t`"Lossless Scaling`"`n`t`"buildid`"`t`t`"1`"`n}"
    New-Item -Path 'HKCU:\Software\Valve\Steam' -Force | Out-Null
    Set-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -Value $steam

    $appPid = [GaActivator]::Start($aumid, '')
    Write-Host "Started Game Atlas for real (pid $appPid), with a stand-in Lossless Scaling"
    Start-Sleep 40
    $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
    if ($process) {
        Write-Host 'Real start: Game Atlas is still running after 40 s'
        [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
        Start-Sleep 1
        Save-Screen '88-terms-first-run'   # #261: a fresh install opens on the Beta Terms
        Send '~' 1200           # Let's go is off until the box is ticked: A ticks it
        Save-Screen '88-terms-ticked'
        Send '/' 1500           # Y (/): the full terms, with the QR code
        Save-Screen '89-terms-read'
        Send '{ESC}' 1200       # B: back to the box
        Send '{RIGHT}' 600
        Send '~' 3000           # A on Let's go: agreed, Home
        Save-Screen '90-real-start'
        Send '{ESC}' 1500        # B: Not now, if the in-game controls card is up
        Save-Screen '91-real-start-not-now'
        if (-not (Get-Process -Id $appPid -ErrorAction SilentlyContinue)) { Write-Host '::warning::Real start: Game Atlas exited after Not now' }
    }
    else { Write-Host '::warning::Real start: Game Atlas exited within 40 s' }
    Show-Logs 'crash.txt', 'log.txt'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
    Start-Sleep 2

    $widgetPid = 0
    try {
        $widgetPid = [GaActivator]::Start("$($pkg.PackageFamilyName)!Widget", '')
        Write-Host "Started the widget on its own (pid $widgetPid)"
    }
    catch { Write-Host "::warning::Widget: Windows couldn't start it: $($_.Exception.Message)" }
    Start-Sleep 25
    $widget = if ($widgetPid) { Get-Process -Id $widgetPid -ErrorAction SilentlyContinue } else { Get-Process -Name 'GameAtlas.Widget' -ErrorAction SilentlyContinue | Select-Object -First 1 }
    if ($widget) {
        Write-Host 'Widget: still running after 25 s'
        Save-Screen '93-widget-standalone'
    }
    else { Write-Host '::warning::Widget: exited within 25 s' }
    $broker = Get-Process -Name 'GameAtlas.Broker' -ErrorAction SilentlyContinue
    Write-Host "Broker: $(if ($broker) { "running (pid $($broker.Id -join ', '))" } else { 'not running' })"
    Show-Logs 'widget.log', 'broker.log'
    Show-CrashRecords
    # Why Windows didn't start it: the app model's own logs.
    foreach ($logName in 'Microsoft-Windows-AppModel-Runtime/Admin', 'Microsoft-Windows-TWinUI/Operational', 'Microsoft-Windows-Immersive-Shell/Operational') {
        # A log this Windows doesn't have throws ("The parameter is incorrect") even with SilentlyContinue: skip it.
        try {
            Get-WinEvent -FilterHashtable @{ LogName = $logName; StartTime = $smokeStart } -ErrorAction Stop |
                Where-Object { $_.Message -match 'GameAtlas|Widget' -or $_.LevelDisplayName -in 'Error', 'Warning' } | Select-Object -First 8 |
                ForEach-Object { Write-Host "[$logName $($_.Id) $($_.LevelDisplayName)] $(($_.Message -split "`n" | Select-Object -First 6) -join ' ')" }
        }
        catch { }
    }
}
catch { Write-Host "::warning::Real start and widget checks: $($_.Exception.Message)" }
finally {
    Remove-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue
    # Nothing from these checks may stay running: the demo screenshots below start Game Atlas again.
    Get-Process -Name 'GameAtlas', 'GameAtlas.App', 'GameAtlas.Widget', 'GameAtlas.Broker' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep 2
}

# The crash report prompt (#36), with a made-up crash; nothing is sent.
Start-Sleep 2
$appPid = [GaActivator]::Start($aumid, '--demo --demo-crash-report')
Start-Sleep 12
$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if ($process) {
    [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep 1
    Save-Screen '20-crash-report'
    Send '/' 1500                # Y (/): exactly what would be sent
    Save-Screen '21-crash-report-view'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
}
else { Write-Warning 'Game Atlas exited before the crash report screenshots'; Show-WhyExited }

# The first-run Beta Terms (#261) over the demo library; agreeing in the demo saves nothing.
Start-Sleep 2
$appPid = [GaActivator]::Start($aumid, '--demo --demo-terms')
Start-Sleep 12
$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if ($process) {
    [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep 1
    Save-Screen '22-terms'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
}
else { Write-Warning 'Game Atlas exited before the terms screenshot'; Show-WhyExited }

# The uninstall dialog (#267): hold A to confirm, with the store open (#265). Nothing is removed in the demo.
Start-Sleep 2
$appPid = [GaActivator]::Start($aumid, '--demo --demo-uninstall')
Start-Sleep 12
$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if ($process) {
    [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep 1
    Save-Screen '96-uninstall'
    Send '{RIGHT}' 600      # focus "Uninstall" (Steam restarts around it)
    Save-Screen '96-uninstall-hold-button'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
}
else { Write-Warning 'Game Atlas exited before the uninstall screenshot'; Show-WhyExited }

# The install screen (#281): Game Atlas's own, Steam stays hidden. Nothing is written in the demo.
Start-Sleep 2
$appPid = [GaActivator]::Start($aumid, '--demo --demo-install')
Start-Sleep 12
$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if ($process) {
    [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep 2
    Save-Screen '98-install'
    Send '{DOWN}' 600       # the microSD: not enough space, in amber
    Save-Screen '98-install-no-room'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
}
else { Write-Warning 'Game Atlas exited before the install screenshot'; Show-WhyExited }

# The pause screen (#379): as it opens, with a Lossless Scaling row focused, and a game that didn't close.
foreach ($shot in @(@('--demo-ingame', '112-pause'), @('--demo-ingame-improvements', '113-pause-scaling'), @('--demo-ingame-quit', '114-ingame-didnt-close'))) {
    Start-Sleep 2
    $appPid = [GaActivator]::Start($aumid, "--demo $($shot[0])")
    Start-Sleep 16
    if (Get-Process -Id $appPid -ErrorAction SilentlyContinue) {
        Save-Screen $shot[1]
        Stop-Process -Id $appPid -ErrorAction SilentlyContinue
    }
    else { Write-Warning "Game Atlas exited before $($shot[1])"; Show-WhyExited }
}

# The library sync progress on the hint bar (#64), frozen part-way with --demo-sync.
Start-Sleep 2
$appPid = [GaActivator]::Start($aumid, '--demo --demo-sync')
Start-Sleep 30
$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if ($process) {
    [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep 1
    Save-Screen '41-sync-progress-home'
    Send 'e' 3000
    Save-Screen '42-sync-progress-library'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
}
else { Write-Warning 'Game Atlas exited before the sync progress screenshots'; Show-WhyExited }

# The Microsoft Store listing (store-*.png): the demo without its test tiles, with the controller's glyphs although
# the keys drive it (--demo-store). 1920x1080, the size the Store asks for.
Start-Sleep 2
$appPid = [GaActivator]::Start($aumid, '--demo --demo-store')
Start-Sleep 35
$process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
if ($process) {
    [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
    Start-Sleep 1
    Save-Screen 'store-01-home'
    Send '{RIGHT}' 5000
    Save-Screen 'store-02-home-elden-ring'
    Send '{RIGHT}' 400
    Send '{RIGHT}' 5000
    Save-Screen 'store-03-home-celeste'
    Send 'f' 2500                    # X: Game options
    Save-Screen 'store-04-game-options'
    Send '{ESC}' 1200
    Send 'e' 3000                    # RB: Library
    Save-Screen 'store-05-library'
    1..4 | ForEach-Object { Send '{RIGHT}' 200 }
    Send '{DOWN}' 2500               # the second row: the owned games that aren't installed
    Save-Screen 'store-06-library-install'
    Send 'e' 3000                    # RB: Apps
    Send 'e' 4000                    # RB: For You
    Save-Screen 'store-07-for-you'
    Stop-Process -Id $appPid -ErrorAction SilentlyContinue
}
else { Write-Warning 'Game Atlas exited before the store screenshots'; Show-WhyExited }

# The same screens at 150 % display scaling, as on most handhelds (#34): smaller tiles, owned games in the Library.
$scale = [Dpi]::Set(150)
Write-Host "Display scale 150 %: $scale"
if ($scale -eq 'ok') {
    Start-Sleep 3
    $appPid = [GaActivator]::Start($aumid, '--demo')
    Start-Sleep 30
    $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
    if ($process) {
        [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
        Start-Sleep 1
        Save-Screen '15-home-150'
        Assert-Chrome '15-home-150' @('Search', 'Play')
        Send 'e' 3000
        Save-Screen '16-library-150'
        Assert-Chrome '16-library-150' @('Game options', 'Play')
        Send '{LEFT}' 1200
        Save-Screen '124-sidebar-library-150'
        Send '~' 1200
        Save-Screen '111-library-rail-150'
        Send '{ESC}' 700
        1..12 | ForEach-Object { Send '{DOWN}' 200 }
        Start-Sleep 2
        Save-Screen '17-library-150-not-installed'
        if (-not (Get-Process -Id $appPid -ErrorAction SilentlyContinue)) {
            Write-Warning 'Game Atlas closed while the Library was open at 150 %'
            $crash = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\crash.txt"
            if (Test-Path $crash) { Get-Content $crash -Tail 40 | Write-Host }
        }
        Stop-Process -Id $appPid -ErrorAction SilentlyContinue
    }
    else { Write-Warning 'Game Atlas exited at 150 % before the screenshots' }
    # The pause screen and its message at a handheld's scale.
    foreach ($shot in @(@('--demo-ingame', '115-pause-150'), @('--demo-ingame-improvements', '119-pause-scaling-150'), @('--demo-ingame-quit', '116-ingame-didnt-close-150'))) {
        Start-Sleep 2
        $appPid = [GaActivator]::Start($aumid, "--demo $($shot[0])")
        Start-Sleep 16
        if (Get-Process -Id $appPid -ErrorAction SilentlyContinue) {
            Save-Screen $shot[1]
            Stop-Process -Id $appPid -ErrorAction SilentlyContinue
        }
        else { Write-Warning "Game Atlas exited before $($shot[1])"; Show-WhyExited }
    }
    Write-Host "Display scale back to 100 %: $([Dpi]::Set(100))"
}

# The mockup screens again at 1280x800, the other handheld size the issues are checked at.
try {
    Set-DisplayResolution -Width 1280 -Height 800 -Force -ErrorAction Stop; Start-Sleep 3
    $appPid = [GaActivator]::Start($aumid, '--demo')
    Start-Sleep 30
    $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
    if ($process) {
        [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
        Start-Sleep 1
        Save-Screen '30-home-1280'
        Assert-Chrome '30-home-1280' @('Search', 'Play')
        Send 'f' 2500                    # X (F): Game options
        Save-Screen '31-game-options-1280'
        Send '{UP}' 400              # the icons on the art (#279)
        Send '{RIGHT}' 400           # Change artwork
        Send '~' 8000
        Save-Screen '34-art-picker-1280'
        Send '{ESC}' 1200
        Send '^,' 2500                   # Game Atlas Settings
        1..12 | ForEach-Object { Send '{UP}' 150 }
        Send '{RIGHT}' 800
        Send '{DOWN}' 300
        Send '{DOWN}' 300
        Start-Sleep 1
        Save-Screen '33-settings-accounts-1280'
        Send '{ESC}' 800
        Send '{LEFT}' 1200
        Save-Screen '125-sidebar-settings-1280'
        Send '{ESC}' 800
        Send '{ESC}' 1000
        Send 'e' 3000
        Save-Screen '34-library-1280'
        Assert-Chrome '34-library-1280' @('Game options', 'Play')
        Send 'f' 2500                    # X (F): Game options drawer (#62)
        Save-Screen '40-game-options-1280'
        Send '{ESC}' 1200
        Send 'q' 2500
        Send '~' 1600
        Save-Screen '35-launch-splash-1280'
        Send '{ESC}' 1500
        Stop-Process -Id $appPid -ErrorAction SilentlyContinue
        Start-Sleep 2
        $appPid = [GaActivator]::Start($aumid, '--demo --demo-crash-report')
        Start-Sleep 12
        $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
        if ($process) {
            [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
            Start-Sleep 1
            Save-Screen '36-crash-report-1280'
            Stop-Process -Id $appPid -ErrorAction SilentlyContinue
        }
        Start-Sleep 2
        $appPid = [GaActivator]::Start($aumid, '--demo --demo-terms')
        Start-Sleep 12
        $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
        if ($process) {
            [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
            Start-Sleep 1
            Save-Screen '37-terms-1280'
            Send '/' 1500   # Y (/)
            Save-Screen '37-terms-read-1280'
            Stop-Process -Id $appPid -ErrorAction SilentlyContinue
        }
        Start-Sleep 2
        $appPid = [GaActivator]::Start($aumid, '--demo --demo-uninstall')
        Start-Sleep 12
        $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
        if ($process) {
            [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
            Start-Sleep 1
            Save-Screen '97-uninstall-1280'
            Stop-Process -Id $appPid -ErrorAction SilentlyContinue
        }
        Start-Sleep 2
        $appPid = [GaActivator]::Start($aumid, '--demo --demo-sync')
        Start-Sleep 30
        $process = Get-Process -Id $appPid -ErrorAction SilentlyContinue
        if ($process) {
            [Display]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
            Start-Sleep 1
            Send 'e' 3000
            Save-Screen '43-sync-progress-1280'
            Stop-Process -Id $appPid -ErrorAction SilentlyContinue
        }
    }
    else { Write-Warning 'Game Atlas exited at 1280x800 before the screenshots' }
}
catch { Write-Host "1280x800 not available here: $($_.Exception.Message)" }
