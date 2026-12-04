<#
.SYNOPSIS
  Installs a GameAtlas test build from the CI artifact (GameAtlas-test-x64.zip).

.DESCRIPTION
  Test builds are signed with a throwaway certificate, so Windows has to trust it first.
  This script (run from the extracted artifact folder) trusts GameAtlas-Test.cer for package
  installs only (Trusted People store) and installs the .msix next to it. It asks for admin
  rights once, for the certificate. Builds from the Microsoft Store don't need any of this.
#>
$ErrorActionPreference = 'Stop'

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  Start-Process powershell.exe -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
  exit
}

$cer = Get-ChildItem -Path $PSScriptRoot -Filter *.cer | Select-Object -First 1
$msix = Get-ChildItem -Path $PSScriptRoot -Recurse -Filter *.msix | Select-Object -First 1
if (-not $cer -or -not $msix) { throw 'Run this from the extracted GameAtlas-test-x64 folder.' }

Import-Certificate -FilePath $cer.FullName -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown -ForceUpdateFromAnyVersion
Write-Host "Installed $($msix.Name). Start GameAtlas from the Start menu." -ForegroundColor Green
Read-Host 'Press Enter to close'
