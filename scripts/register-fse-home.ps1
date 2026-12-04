<#
.SYNOPSIS
  Registers Mirana as a selectable "Home app" for the Windows 11 Full screen experience
  (the Xbox handheld shell), or removes / reports that registration.

.DESCRIPTION
  Windows lists any package that declares the `windows.gamingApp` app extension and the
  `Microsoft.appCategory.gamingHome_8wekyb3d8bbwe` custom capability. Mirana is a normal
  Win32 app, so this script writes AppxManifest.xml into the install folder and registers
  that folder as a loose package. Loose registration requires Developer Mode
  (Settings > System > For developers). No admin rights or certificate are needed.

  After registering: Settings > Gaming > Full screen experience > Home app > Mirana.

.EXAMPLE
  .\register-fse-home.ps1                       # register (install dir auto-detected)
  .\register-fse-home.ps1 -Status               # print JSON status
  .\register-fse-home.ps1 -Unregister
#>
[CmdletBinding()]
param(
  [string]$InstallDir,
  [string]$Executable = 'Mirana.exe',
  [string]$Version = '0.1.0.0',
  [switch]$Unregister,
  [switch]$Status
)

$ErrorActionPreference = 'Stop'
$PackageName = 'Mirana.Launcher'
$Publisher = 'CN=Mirana'

# Shipped in <install>\resources\fse\ ; the template + assets sit next to this script.
$FseDir = $PSScriptRoot
if (-not $InstallDir) { $InstallDir = (Resolve-Path (Join-Path $FseDir '..\..')).Path }

function Test-DeveloperMode {
  $v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -ErrorAction SilentlyContinue
  return ($v -and $v.AllowDevelopmentWithoutDevLicense -eq 1)
}

function Get-StatusObject([string]$message) {
  $build = [Environment]::OSVersion.Version.Build
  [pscustomobject]@{
    supported     = ($build -ge 26100)   # Full screen experience: Windows 11 24H2+
    developerMode = (Test-DeveloperMode)
    registered    = [bool](Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue)
    message       = $message
  }
}

if ($Status) { Get-StatusObject $null | ConvertTo-Json -Compress; exit 0 }

if ($Unregister) {
  Get-AppxPackage -Name $PackageName | Remove-AppxPackage
  Remove-Item (Join-Path $InstallDir 'AppxManifest.xml') -ErrorAction SilentlyContinue
  Get-StatusObject 'Mirana was removed from the Full screen experience home apps.' | ConvertTo-Json -Compress
  exit 0
}

if (-not (Test-DeveloperMode)) {
  Get-StatusObject 'Turn on Developer Mode (Settings > System > For developers), then try again.' | ConvertTo-Json -Compress
  exit 2
}

$exePath = Join-Path $InstallDir $Executable
if (-not (Test-Path $exePath)) { throw "Could not find $exePath. Pass -InstallDir." }

# Package versions must be four numeric parts.
$parts = @($Version -split '[^0-9]+' | Where-Object { $_ -ne '' })
while ($parts.Count -lt 4) { $parts += '0' }
$Version = ($parts[0..3] -join '.')

Copy-Item (Join-Path $FseDir 'Assets') $InstallDir -Recurse -Force
Copy-Item (Join-Path $FseDir 'CustomCapability.SCCD') $InstallDir -Force
New-Item -ItemType Directory -Force -Path (Join-Path $InstallDir 'Public') | Out-Null

$manifest = Get-Content (Join-Path $FseDir 'AppxManifest.template.xml') -Raw
$manifest = $manifest.Replace('{{VERSION}}', $Version).Replace('{{EXECUTABLE}}', $Executable).Replace('{{PUBLISHER}}', $Publisher)
$manifestPath = Join-Path $InstallDir 'AppxManifest.xml'
Set-Content -Path $manifestPath -Value $manifest -Encoding UTF8

Get-AppxPackage -Name $PackageName | Remove-AppxPackage
Add-AppxPackage -Register $manifestPath -ForceApplicationShutdown

Get-StatusObject 'Registered. Choose Mirana in Settings > Gaming > Full screen experience > Home app.' | ConvertTo-Json -Compress
