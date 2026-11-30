# Named release build: Workshop OS 2.0.17 - Quote Desk
# Prefer the full path (build + GitHub):
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
Write-Host "Building Workshop OS 2.0.17 - Quote Desk (client)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Configuration Release -Version 2.0.17 -Codename "Quote Desk"
if ($LASTEXITCODE -ne 0) { throw "Client build failed." }
Write-Host ""
Write-Host "Client built. To push GitHub + release:" -ForegroundColor Green
Write-Host "  powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1 -SkipBuild"
Write-Host "Also pack the server: powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
