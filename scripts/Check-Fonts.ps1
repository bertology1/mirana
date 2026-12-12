<#
.SYNOPSIS
  CI only (#227): checks that a font style reaches every screen.
.DESCRIPTION
  Starts Game Atlas with --demo --font-check. The app switches to Famicom, Bitcount and Easy-read text in turn, opens
  Home, Library, Apps, For You, Settings, both drawers, Game options and a toast, and lists every visible text that
  isn't in the style's own fonts (LocalState\font-check.txt). Fails the build if the list isn't empty, naming the
  style, the screen and the element. #235: Famicom is saved in settings.json first, so the check also proves a saved
  style is the one drawn at start.
#>
param(
    [Parameter(Mandatory)] [string] $Package,
    [Parameter(Mandatory)] [string] $Certificate,
    [string[]] $Dependencies = @()
)

$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class GaFontCheck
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
'@

$pkg = Get-AppxPackage -Name 'mshroom.GameAtlas'
if (-not $pkg) {
    Import-Certificate -FilePath $Certificate -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
    if ($Dependencies) { Add-AppxPackage -Path $Package -DependencyPath $Dependencies } else { Add-AppxPackage -Path $Package }
    $pkg = Get-AppxPackage -Name 'mshroom.GameAtlas'
}
Get-Process -Name 'GameAtlas' -ErrorAction SilentlyContinue | Stop-Process -Force
$state = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
$file = Join-Path $state 'font-check.txt'
Remove-Item $file -ErrorAction SilentlyContinue

# #235: a saved style (Famicom = 5) the app must draw from the start. The rest of settings.json is kept.
$settingsFile = Join-Path $state 'settings.json'
$settings = if (Test-Path $settingsFile) { Get-Content $settingsFile -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
$settings | Add-Member -NotePropertyName fontStyle -NotePropertyValue 5 -Force
$settings | Add-Member -NotePropertyName easyReadText -NotePropertyValue $false -Force
New-Item -ItemType Directory -Force -Path $state | Out-Null
$settings | ConvertTo-Json -Depth 20 | Set-Content -Path $settingsFile -Encoding utf8

$appPid = [GaFontCheck]::Start("$($pkg.PackageFamilyName)!App", '--demo --font-check')
Write-Host "Started Game Atlas (pid $appPid) for the font check"
$deadline = (Get-Date).AddMinutes(6)
while ((Get-Date) -lt $deadline -and -not ((Test-Path $file) -and (Select-String -Path $file -Pattern '^RESULT: ' -Quiet))) { Start-Sleep 5 }
Stop-Process -Id $appPid -ErrorAction SilentlyContinue

if (-not (Test-Path $file)) {
    $log = Join-Path $state 'log.txt'
    if (Test-Path $log) { Get-Content $log -Tail 30 | Write-Host }
    throw 'The font check did not finish (no font-check.txt)'
}
$lines = Get-Content $file
$result = [int](($lines | Where-Object { $_ -match '^RESULT: (\d+)' } | Select-Object -Last 1) -replace '^RESULT: ', '')
$misses = $lines | Where-Object { $_ -notmatch '^RESULT: ' }
foreach ($m in $misses) { Write-Host "::error title=Text not in the font style::$m" }
Write-Host "Font check: $result text(s) not in the style's font"
if ($result -gt 0) { exit 1 }
