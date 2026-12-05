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
#>
$ErrorActionPreference = 'Stop'

function Pause-AndExit([int]$code) {
  Read-Host 'Press Enter to close' | Out-Null
  exit $code
}

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  Write-Host 'Asking for admin rights (needed once, to trust the test certificate)...'
  try {
    Start-Process powershell.exe -Verb RunAs -ArgumentList @(
      '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
  } catch {
    Write-Host 'Admin rights were declined, so nothing was installed.' -ForegroundColor Red
    Pause-AndExit 1
  }
  Write-Host 'Continuing in the new administrator window.'
  exit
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

  Write-Host "Installing $($msix.Name)..."
  Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown -ForceUpdateFromAnyVersion

  Write-Host 'Installed. Start Game Atlas from the Start menu.' -ForegroundColor Green
  Stop-Transcript | Out-Null
  Pause-AndExit 0
} catch {
  Write-Host ''
  Write-Host "Install failed: $($_.Exception.Message)" -ForegroundColor Red
  Write-Host 'Details are in install-log.txt next to this script.'
  Stop-Transcript | Out-Null
  Pause-AndExit 1
}
