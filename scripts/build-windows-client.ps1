# Build the native WinUI 3 Workshop OS Windows client for the current VERSION.json.
# Run from the repo root in PowerShell on Windows 11:
#   .\scripts\build-windows-client.ps1
#
# Needs: Visual Studio 2022 with .NET desktop + Windows App SDK workloads, .NET 8.
# Optional: Inno Setup 6 for WorkshopOS-Setup-<version>.exe

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

$meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
Write-Host "Building native WinUI Workshop OS $($meta.version) — $($meta.codename)..."
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Version $meta.version -Codename $meta.codename

Write-Host ""
Write-Host "Artifacts:"
Write-Host "  packaging\out\client\WorkshopOS.Client.exe"
Write-Host "  packaging\dist\WorkshopOS-Client-win-x64-v$($meta.version).zip"
Write-Host "  packaging\dist\WorkshopOS-Setup-$($meta.version).exe  (if Inno Setup is installed)"
Write-Host ""
Write-Host "Start the API with: powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1"
Write-Host "Then open the client and tap Use this PC."
