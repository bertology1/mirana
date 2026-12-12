<#
.SYNOPSIS
  Installs a GameAtlas test build from the CI artifact (GameAtlas-test-x64.zip).

.DESCRIPTION
  Test builds are signed with a throwaway certificate, so Windows has to trust it first.
  This script (run from the extracted artifact folder) trusts GameAtlas-Test.cer for package
  installs only (Trusted People store) and installs the .msix next to it. It asks for admin
  rights once, for the certificate. Builds from the Microsoft Store don't need any of this.

  The window always stays open at the end, so any error can be read. A log is written to
  install-log.txt next to this script.

  -Uninstall removes Game Atlas and the hidden Lossless Scaling start task it set up (#136):
  the \GameAtlas folder in Task Scheduler. Lossless Scaling and its own settings stay.
#>
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'

function Pause-AndExit([int]$code) {
  Read-Host 'Press Enter to close' | Out-Null
  exit $code
}

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  Write-Host 'Asking for admin rights (needed once, to trust the test certificate)...'
  try {
    $relaunch = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    if ($Uninstall) { $relaunch += '-Uninstall' }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $relaunch
  } catch {
    Write-Host 'Admin rights were declined, so nothing was installed.' -ForegroundColor Red
    Pause-AndExit 1
  }
  Write-Host 'Continuing in the new administrator window.'
  exit
}

function Remove-LosslessTask {
  # The task Game Atlas registers to start Lossless Scaling hidden (#123), and its \GameAtlas folder.
  try {
    $scheduler = New-Object -ComObject Schedule.Service
    $scheduler.Connect()
    $folder = $scheduler.GetFolder('\GameAtlas')
    foreach ($task in @($folder.GetTasks(1))) { $folder.DeleteTask($task.Name, 0) }
    $scheduler.GetFolder('\').DeleteFolder('GameAtlas', 0)
    Write-Host 'Removed the Lossless Scaling start task (Task Scheduler \GameAtlas).'
  } catch {
    Write-Host 'No Lossless Scaling start task to remove.'
  }
}

if ($Uninstall) {
  foreach ($package in @(Get-AppxPackage -Name 'mshroom.GameAtlas' -ErrorAction SilentlyContinue)) {
    Remove-AppxPackage -Package $package.PackageFullName
    Write-Host "Removed Game Atlas $($package.Version)."
  }
  Remove-LosslessTask
  Pause-AndExit 0
}

Start-Transcript -Path (Join-Path $PSScriptRoot 'install-log.txt') -Force | Out-Null
try {
  Write-Host "Looking for the package in $PSScriptRoot"
  Get-ChildItem -Path $PSScriptRoot -Recurse | Unblock-File -ErrorAction SilentlyContinue

  $cer = Get-ChildItem -Path $PSScriptRoot -Recurse -Filter *.cer | Select-Object -First 1
  $msix = Get-ChildItem -Path $PSScriptRoot -Recurse -Filter *.msix | Select-Object -First 1
  if (-not $cer -or -not $msix) {
    throw 'The .cer or .msix file is missing. Extract the whole zip first (right-click › Extract All), then run this script from the extracted folder.'
  }

  Write-Host "Trusting certificate $($cer.Name)..."
  Import-Certificate -FilePath $cer.FullName -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null

  # A Store install of GameAtlas has the same identity but Microsoft's signature, and Windows won't
  # replace it with a test build (error 0x80073CFB). Offer to remove it first.
  $existing = Get-AppxPackage -Name 'mshroom.GameAtlas' -ErrorAction SilentlyContinue
  if ($existing -and $existing.SignatureKind -ne 'Developer') {
    Write-Host ''
    Write-Host "Game Atlas $($existing.Version) from the Microsoft Store is installed." -ForegroundColor Yellow
    Write-Host 'A test build can only be installed after removing it. Your games are found again on the next sync,'
    Write-Host 'but Game Atlas settings and chosen artwork on this PC are reset.'
    $answer = Read-Host 'Remove the Store version and install the test build? (y/n)'
    if ($answer -notmatch '^(y|yes)$') { throw 'Cancelled: the Store version was kept.' }
    Remove-AppxPackage -Package $existing.PackageFullName
    Write-Host 'Store version removed.'
  }

  # The Game Bar widget needs the app-container C++ runtime (#170). Most PCs have it; install the copy in this
  # build's Dependencies folder when it's missing, so Add-AppxPackage doesn't stop on a missing dependency.
  $arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
  $hasVcLibs = Get-AppxPackage -Name 'Microsoft.VCLibs.140.00' -ErrorAction SilentlyContinue |
    Where-Object { $_.Architecture -match 'X64|Arm64' -and [version]$_.Version -ge [version]'14.0.33519.0' }
  if (-not $hasVcLibs) {
    $vclibs = Get-ChildItem -Path $PSScriptRoot -Recurse -Filter 'Microsoft.VCLibs.*.appx' | Select-Object -First 1
    if ($vclibs) {
      Write-Host "Installing the C++ runtime the Game Bar widget needs ($($vclibs.Name))..."
      Add-AppxPackage -Path $vclibs.FullName -ErrorAction Continue
    } else {
      Write-Host 'The C++ runtime for the Game Bar widget is missing and not in this folder; Windows may refuse the install.' -ForegroundColor Yellow
    }
  }

  Write-Host "Installing $($msix.Name)..."
  try {
    try {
      Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown -ForceUpdateFromAnyVersion
    } catch {
      # An earlier test build with the same version number can't be updated in place (0x80073CFB). Keep its data
      # (settings, chosen artwork, saved library), remove it, install this build and put the data back.
      $installed = Get-AppxPackage -Name 'mshroom.GameAtlas' -ErrorAction SilentlyContinue
      if (-not ($_.Exception.Message -match '0x80073CFB' -and $installed -and $installed.SignatureKind -eq 'Developer')) { throw }
      Write-Host "Game Atlas $($installed.Version) is installed with the same version number. Replacing it and keeping your data..." -ForegroundColor Yellow
      Get-Process -Name GameAtlas -ErrorAction SilentlyContinue | Stop-Process -Force
      $data = Join-Path $env:LOCALAPPDATA "Packages\$($installed.PackageFamilyName)\LocalState"
      $backup = Join-Path $env:TEMP "GameAtlas-LocalState-$(Get-Date -Format yyyyMMddHHmmss)"
      if (Test-Path $data) {
        Copy-Item -Path $data -Destination $backup -Recurse -Force
        Write-Host "Your data is backed up in $backup"
      }
      Remove-AppxPackage -Package $installed.PackageFullName
      Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown
      if (Test-Path $backup) {
        $new = Get-AppxPackage -Name 'mshroom.GameAtlas'
        $target = Join-Path $env:LOCALAPPDATA "Packages\$($new.PackageFamilyName)\LocalState"
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Path (Join-Path $backup '*') -Destination $target -Recurse -Force
        Write-Host 'Your settings, artwork and library were restored.'
      }
    }
  } catch {
    $hr = '0x{0:X8}' -f $_.Exception.HResult
    $hint = switch ($hr) {
      '0x800B0109' { 'Windows does not trust the test certificate. Run this script again and allow admin rights.' }
      '0x80073CFB' { 'A different build of GameAtlas is installed. Uninstall GameAtlas from Settings › Apps, then run this again.' }
      '0x80073CF3' { 'A required component is missing or newer. Run Windows Update, then try again.' }
      '0x80073D02' { 'GameAtlas is running. Close it, then run this again.' }
      '0x80073CFF' { 'Sideloading is turned off by policy on this PC (Settings › System › For developers).' }
      default { $null }
    }
    if ($hint) { throw "$hint (error $hr)" }
    throw
  }

  $pkg = Get-AppxPackage -Name 'mshroom.GameAtlas'
  if (-not $pkg) { throw 'Windows reported success, but GameAtlas is not installed for this user. If you signed in as a different administrator to allow this, run the script again from your own account.' }
  Write-Host "Installed Game Atlas $($pkg.Version). In the Start menu it's called 'Game Atlas'." -ForegroundColor Green

  # Start it once and check it stays up, so a startup problem shows here instead of the app just not appearing.
  Write-Host 'Starting Game Atlas to check it opens...'
  $started = Get-Date
  Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!App"
  Start-Sleep -Seconds 10
  if (Get-Process -Name GameAtlas -ErrorAction SilentlyContinue) {
    Write-Host 'Game Atlas is running.' -ForegroundColor Green
  } else {
    Write-Host 'Game Atlas did not stay open.' -ForegroundColor Red
  }
  $crash = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState\crash.txt"
  if (Test-Path $crash) {
    Write-Host "Errors Game Atlas logged ($crash):" -ForegroundColor Yellow
    Get-Content $crash -Tail 40
  }
  $events = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started.AddSeconds(-5) } -ErrorAction SilentlyContinue |
    Where-Object { $_.Message -match 'GameAtlas' -and $_.LevelDisplayName -eq 'Error' } | Select-Object -First 3
  foreach ($e in $events) { Write-Host "Windows event ($($e.ProviderName)):" -ForegroundColor Yellow; Write-Host $e.Message }
  Write-Host 'To go back to the Store version later: uninstall it in Settings › Apps, then install Game Atlas from the Microsoft Store.'
  Stop-Transcript | Out-Null
  Pause-AndExit 0
} catch {
  Write-Host ''
  Write-Host "Install failed: $($_.Exception.Message)" -ForegroundColor Red
  Write-Host 'Details are in install-log.txt next to this script.'
  Stop-Transcript | Out-Null
  Pause-AndExit 1
}
