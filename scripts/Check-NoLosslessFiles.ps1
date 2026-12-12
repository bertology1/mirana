# #136: Game Atlas works with Lossless Scaling, which is sold separately. None of its files may ever ship with Game
# Atlas: this fails the build if Lossless.dll or LosslessScaling.exe is in the build output or inside a package.
param([string[]]$Paths = @('src\GameAtlas.App\bin', 'artifacts', 'store'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$banned = @('Lossless.dll', 'LosslessScaling.exe')
$found = @()
foreach ($root in $Paths) {
    if (-not (Test-Path $root)) { continue }
    $found += Get-ChildItem $root -Recurse -File | Where-Object { $banned -contains $_.Name } | ForEach-Object { $_.FullName }
    # Packages are zips (an .msixupload and .msixbundle hold more packages): look inside, one level of nesting deep.
    foreach ($pkg in Get-ChildItem $root -Recurse -File -Include *.msix, *.msixbundle, *.msixupload, *.appx) {
        $zip = [System.IO.Compression.ZipFile]::OpenRead($pkg.FullName)
        try {
            foreach ($entry in $zip.Entries) {
                if ($banned -contains [System.IO.Path]::GetFileName($entry.FullName)) { $found += "$($pkg.Name)!$($entry.FullName)" }
                elseif ($entry.FullName -match '\.(msix|appx)$') {
                    $inner = New-Object System.IO.Compression.ZipArchive($entry.Open())
                    try {
                        foreach ($e in $inner.Entries) {
                            if ($banned -contains [System.IO.Path]::GetFileName($e.FullName)) { $found += "$($pkg.Name)!$($entry.FullName)!$($e.FullName)" }
                        }
                    } finally { $inner.Dispose() }
                }
            }
        } finally { $zip.Dispose() }
    }
}
if ($found.Count -gt 0) {
    $found | ForEach-Object { Write-Host "::error::Lossless Scaling file in the build: $_" }
    throw 'Lossless Scaling is sold separately: its files must never ship with Game Atlas (#136)'
}
Write-Host 'No Lossless Scaling files in the build output or packages'
