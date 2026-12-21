<#
.SYNOPSIS
  Removes the installed Show Me How: the Program Files folder, the Start menu shortcut and the signing
  certificate (both the trusted public half and your private signing key). Lessons and settings in
  %APPDATA%\ShowMeHow are kept unless you pass -RemoveData.
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'ShowMeHow'),
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'
$CertSubject = 'CN=Show Me How Local Code Signing'

Get-Process ShowMeHow -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) } |
    Stop-Process -Force

$thumbs = @(Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -eq $CertSubject | ForEach-Object Thumbprint)

$work = Join-Path ([IO.Path]::GetTempPath()) 'ShowMeHow-uninstall'
New-Item -ItemType Directory -Path $work -Force | Out-Null
$elevated = Join-Path $work 'elevated.ps1'
@'
param([string]$InstallDir, [string]$Subject)
Remove-Item $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Show Me How.lnk') -Force -ErrorAction SilentlyContinue
Get-ChildItem Cert:\LocalMachine\Root | Where-Object Subject -eq $Subject | Remove-Item -Force
'@ | Set-Content -Path $elevated -Encoding UTF8

Write-Host 'Windows will ask you to approve removing the app and the trusted certificate...'
Start-Process powershell.exe -Verb RunAs -Wait -WindowStyle Hidden `
    -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$elevated`" -InstallDir `"$InstallDir`" -Subject `"$CertSubject`""

foreach ($t in $thumbs) { Remove-Item "Cert:\CurrentUser\My\$t" -DeleteKey -Force -ErrorAction SilentlyContinue }
if ($RemoveData) { Remove-Item (Join-Path $env:APPDATA 'ShowMeHow') -Recurse -Force -ErrorAction SilentlyContinue }
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'Show Me How has been removed.'
