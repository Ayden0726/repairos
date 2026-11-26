# Build the native WinUI 3 Workshop OS Windows client.
# Run from the repo root in PowerShell on Windows 11:
#   .\scripts\build-windows-client.ps1
#
# Needs: Visual Studio 2022 with .NET desktop + Windows App SDK workloads, .NET 8.
# Optional: Inno Setup 6 for WorkshopOS-Setup-2.0.0.exe

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

Write-Host "Building native WinUI Workshop OS client..."
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1

Write-Host ""
Write-Host "Artifacts:"
Write-Host "  packaging\out\client\WorkshopOS.Client.exe"
Write-Host "  packaging\dist\WorkshopOS-Client-win-x64-v2.0.0.zip"
Write-Host "  packaging\dist\WorkshopOS-Setup-2.0.0.exe  (if Inno Setup is installed)"
Write-Host ""
Write-Host "Start the API with: npm run dev   or   docker compose up -d --build"
Write-Host "Then open the client, set the server address, and create the owner account."
