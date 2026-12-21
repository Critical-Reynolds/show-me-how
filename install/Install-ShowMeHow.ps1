<#
.SYNOPSIS
  Builds, signs and installs Show Me How so its overlay can draw above the Start menu and other system pop-ups.

.DESCRIPTION
  Windows only lets an app draw above the Start menu, search and the taskbar's pop-ups if it is marked as an
  accessibility tool ("UI Access"), and it only honours that mark when the program is signed with a certificate
  the PC trusts and is installed in a protected folder. This script:

    1. Creates a code-signing certificate for this PC, once, in your user certificate store. Its private key is
       marked non-exportable and the certificate can only be used for signing code.
    2. Publishes the app with the UI Access manifest and signs ShowMeHow.exe with that certificate.
    3. In one elevated step (Windows asks you to approve it): trusts the certificate's public half on this PC,
       copies the app to Program Files and adds a Start menu shortcut.
    4. Starts the installed app.

  Run it again after changing the code to rebuild, re-sign and reinstall. Uninstall-ShowMeHow.ps1 removes
  everything, including the certificate.
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'ShowMeHow'),
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$CertSubject = 'CN=Show Me How Local Code Signing'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'ShowMeHow.csproj'
$work = Join-Path ([IO.Path]::GetTempPath()) 'ShowMeHow-install'
$stage = Join-Path $work 'app'
$cerPath = Join-Path $work 'ShowMeHow-signing.cer'

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Path $stage -Force | Out-Null

# ---- 1. signing certificate (created once) ----
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq $CertSubject -and $_.NotAfter -gt (Get-Date).AddDays(30) } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
    Write-Host 'Creating a code-signing certificate for this PC...'
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $CertSubject `
        -FriendlyName 'Show Me How local code signing' -CertStoreLocation Cert:\CurrentUser\My `
        -KeyExportPolicy NonExportable -KeyUsage DigitalSignature -HashAlgorithm SHA256 `
        -NotAfter (Get-Date).AddYears(5)
}
Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null
Write-Host "Certificate: $($cert.Thumbprint)"

# ---- 2. build and sign ----
Write-Host 'Publishing...'
& dotnet publish $project -c Release -p:UIAccess=true -o $stage --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

foreach ($file in 'ShowMeHow.exe', 'ShowMeHow.dll') {
    $sig = Set-AuthenticodeSignature -FilePath (Join-Path $stage $file) -Certificate $cert -HashAlgorithm SHA256
    if (-not $sig.SignerCertificate) { throw "Signing $file failed: $($sig.StatusMessage)" }
}
Write-Host 'Signed.'

# ---- 3. elevated: trust the certificate, copy to Program Files, Start menu shortcut ----
Get-Process ShowMeHow -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) } |
    Stop-Process -Force
Start-Sleep -Milliseconds 500

$elevated = Join-Path $work 'elevated.ps1'
$resultFile = Join-Path $work 'elevated-result.txt'
@'
param([string]$Cer, [string]$Stage, [string]$InstallDir, [string]$Result)
$ErrorActionPreference = 'Stop'
try {
    $c = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($Cer)
    if (-not (Test-Path "Cert:\LocalMachine\Root\$($c.Thumbprint)")) {
        Import-Certificate -FilePath $Cer -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
    }
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    robocopy $Stage $InstallDir /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE)" }
    $lnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Show Me How.lnk'
    $sh = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
    $sh.TargetPath = Join-Path $InstallDir 'ShowMeHow.exe'
    $sh.WorkingDirectory = $InstallDir
    $sh.Description = 'An on-screen tutor that shows you how, step by step'
    $sh.Save()
    Set-Content -Path $Result -Value 'ok'
} catch {
    Set-Content -Path $Result -Value ("error: " + $_.Exception.Message)
}
'@ | Set-Content -Path $elevated -Encoding UTF8

Write-Host 'Windows will ask you to approve the install (trust the certificate, copy to Program Files)...'
$argLine = "-NoProfile -ExecutionPolicy Bypass -File `"$elevated`" -Cer `"$cerPath`" -Stage `"$stage`" -InstallDir `"$InstallDir`" -Result `"$resultFile`""
try {
    Start-Process powershell.exe -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList $argLine
} catch {
    throw 'The install was not approved, so nothing was installed.'
}
$result = if (Test-Path $resultFile) { (Get-Content $resultFile -Raw).Trim() } else { 'no result' }
if ($result -ne 'ok') { throw "Install step failed: $result" }

# ---- 4. check and start ----
$check = Get-AuthenticodeSignature (Join-Path $InstallDir 'ShowMeHow.exe')
Write-Host "Installed to $InstallDir (signature: $($check.Status))"
if ($check.Status -ne 'Valid') { Write-Warning $check.StatusMessage }

if (-not $NoLaunch) {
    Start-Process (Join-Path $InstallDir 'ShowMeHow.exe')
    Write-Host 'Show Me How is running. It is also in the Start menu.'
}
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
