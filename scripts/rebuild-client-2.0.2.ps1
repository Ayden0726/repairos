# Named release build: Workshop OS 2.0.2 — Shop Ready
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
Write-Host "Building Workshop OS 2.0.2 — Shop Ready (full release)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 -Version 2.0.2 -Codename "Shop Ready"
