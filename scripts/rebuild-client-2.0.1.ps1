# Named release build: Workshop OS 2.0.1 - Fresh Bench
# Run on Windows 11 with VS 2022 + .NET 8 (+ optional Inno Setup 6).
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.1.ps1

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

Write-Host "Building Workshop OS 2.0.1 - Fresh Bench (client)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Configuration Release -Version 2.0.1 -Codename "Fresh Bench"

Write-Host ""
Write-Host "Artifacts under packaging\dist\:"
Write-Host "  WorkshopOS-Client-win-x64-v2.0.1.zip"
Write-Host "  WorkshopOS-Setup-2.0.1.exe   (if Inno Setup 6 is installed)"
Write-Host "  RELEASE-2.0.1-Fresh-Bench.txt"
Write-Host ""
Write-Host "Also pack the server:"
Write-Host "  powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
