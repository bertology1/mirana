<#
.SYNOPSIS
  Collects Game Atlas's logs into one zip on the Desktop, to attach to a bug report.
.DESCRIPTION
  Copies crash.txt, log.txt, exceptions.txt, widget.log, broker.log and the performance numbers from Game Atlas's data folder, and Windows' records of
  Game Atlas, widget or broker crashes from the last 3 days. No settings, library or account data is included.
  Nothing is sent anywhere: the zip stays on your Desktop.
#>
$ErrorActionPreference = 'Continue'
$pkg = Get-AppxPackage -Name 'mshroom.GameAtlas' | Select-Object -First 1
if (-not $pkg) { Write-Host 'Game Atlas is not installed.'; return }
$state = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
$work = Join-Path $env:TEMP "GameAtlas-logs-$(Get-Date -Format yyyyMMdd-HHmmss)"
New-Item -ItemType Directory -Force $work | Out-Null

foreach ($name in 'crash.txt', 'log.txt', 'exceptions.txt', 'widget.log', 'broker.log', 'performance-report.md', 'perf.jsonl') {
    $file = Join-Path $state $name
    if (Test-Path $file) { Copy-Item $file $work } else { Set-Content (Join-Path $work "$name.missing") 'Not there' }
}
"Game Atlas $($pkg.Version)  ·  Windows $([Environment]::OSVersion.Version)" | Set-Content (Join-Path $work 'version.txt')

Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Application Error', '.NET Runtime', 'Windows Error Reporting'; StartTime = (Get-Date).AddDays(-3) } -ErrorAction SilentlyContinue |
    Where-Object { $_.Message -match 'GameAtlas' } | Select-Object -First 20 |
    ForEach-Object { "[$($_.TimeCreated)] $($_.ProviderName)`n$($_.Message)`n" } | Set-Content (Join-Path $work 'windows-crashes.txt')

$zip = Join-Path ([Environment]::GetFolderPath('Desktop')) "GameAtlas-logs.zip"
Compress-Archive -Path "$work\*" -DestinationPath $zip -Force
Remove-Item $work -Recurse -Force
Write-Host "Saved $zip"
