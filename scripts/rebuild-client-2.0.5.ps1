# One command: Workshop OS 2.0.5 - Ticket Deck Setup.exe
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
Write-Host "Building Workshop OS 2.0.5 - Ticket Deck (client)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Configuration Release -Version 2.0.5 -Codename "Ticket Deck"
Write-Host "Also pack the server: powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
