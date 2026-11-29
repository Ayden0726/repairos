# Named release build: Workshop OS 2.0.15 - Bench Pack
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
Write-Host "Building Workshop OS 2.0.15 - Bench Pack (client)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Configuration Release -Version 2.0.15 -Codename "Bench Pack"
Write-Host "Also pack the server: powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
