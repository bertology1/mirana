<#
.SYNOPSIS
  Makes Game Atlas's fixed test signing certificate (#320), for the repo secrets TEST_SIGNING_PFX and TEST_SIGNING_PASSWORD.

.DESCRIPTION
  Run once, on your own PC (no admin needed). It makes a code-signing certificate for the package publisher, valid for
  5 years, and writes two files next to this script:
    TEST_SIGNING_PFX.txt       the certificate and its private key (a PFX, as base64)
    TEST_SIGNING_PASSWORD.txt  the PFX's password
  Paste each file's whole contents into a repository secret of the same name on GitHub:
  the repo › Settings › Secrets and variables › Actions › New repository secret.
  Then delete both files. The certificate is removed from your PC's store again; nothing else is changed.
#>
$ErrorActionPreference = 'Stop'
$publisher = 'CN=22D0AF92-BAA7-42DA-B545-D39B1E2FEDA5' # Package.appxmanifest › Identity › Publisher
$cert = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature `
  -FriendlyName 'GameAtlas test signing (fixed)' -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(5) `
  -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyExportPolicy Exportable `
  -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
$bytes = New-Object byte[] 24
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$password = -join ($bytes | ForEach-Object { $_.ToString('x2') })
$pfx = Join-Path $env:TEMP 'GameAtlas-test-signing.pfx'
Export-PfxCertificate -Cert $cert -FilePath $pfx -Password (ConvertTo-SecureString $password -AsPlainText -Force) | Out-Null
[Convert]::ToBase64String([IO.File]::ReadAllBytes($pfx)) | Set-Content -NoNewline (Join-Path $PSScriptRoot 'TEST_SIGNING_PFX.txt')
$password | Set-Content -NoNewline (Join-Path $PSScriptRoot 'TEST_SIGNING_PASSWORD.txt')
Remove-Item $pfx
Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)"
Write-Host "Made the test signing certificate $($cert.Thumbprint), valid until $($cert.NotAfter.ToString('yyyy-MM-dd'))."
Write-Host "Paste TEST_SIGNING_PFX.txt and TEST_SIGNING_PASSWORD.txt (in $PSScriptRoot) into repository secrets of the same names, then delete both files."
