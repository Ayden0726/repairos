# One command: build WorkshopOS-Setup-<version>.exe for the current VERSION.json.
# Needs: Windows 11, VS 2022 + .NET 8, Inno Setup 6 (for the .exe).
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

$meta = Get-Content (Join-Path $Root "VERSION.json") -Raw | ConvertFrom-Json
$Version = [string]$meta.version
$Codename = [string]$meta.codename

Write-Host ""
Write-Host "Building Workshop OS $Version - $Codename Setup.exe" -ForegroundColor Cyan
Write-Host ""

powershell -ExecutionPolicy Bypass -File (Join-Path $Root "packaging\build-client.ps1") `
    -Configuration Release `
    -Version $Version `
    -Codename $Codename

if ($LASTEXITCODE -ne 0) { throw "Client build failed." }

$setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
$zip = Join-Path $Root "packaging\dist\WorkshopOS-Client-win-x64-v$Version.zip"

Write-Host ""
if (Test-Path $setup) {
    Write-Host "OK: $setup" -ForegroundColor Green
} else {
    Write-Host "Setup.exe was not produced. Zip is ready; install Inno Setup 6 then re-run:" -ForegroundColor Yellow
    Write-Host "  https://jrsoftware.org/isdl.php"
    if (Test-Path $zip) { Write-Host "Zip: $zip" -ForegroundColor Green }
}
Write-Host ""
