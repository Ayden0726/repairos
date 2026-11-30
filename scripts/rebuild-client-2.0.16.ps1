# Named release build: Workshop OS 2.0.16 - Ops Complete
# Prefer the full path (build + GitHub):
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
Write-Host "Building Workshop OS 2.0.16 - Ops Complete (client)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Configuration Release -Version 2.0.16 -Codename "Ops Complete"
if ($LASTEXITCODE -ne 0) { throw "Client build failed." }
Write-Host ""
Write-Host "Client built. To push GitHub + release:" -ForegroundColor Green
Write-Host "  powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1 -SkipBuild"
Write-Host "Also pack the server: powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
