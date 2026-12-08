# Rebuild the Windows client only (no bundle download, no API restart).
# Use this when iterating on XAML / C# build fixes.
#
#   cd $env:USERPROFILE\WorkshopOS
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-only.ps1
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-only.ps1 -SyncGithub
#
# Pull + rebuild + GitHub in one go:
#   powershell -ExecutionPolicy Bypass -File .\scripts\pull-rebuild-github.ps1
#
# If publish fails, read:
#   packaging\out\logs\publish-last.log
#   packaging\out\logs\xaml-errors.json
# Look for lines containing "error WMC" or "error CS" - those name the file and line.

param(
    [switch]$SyncGithub
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root
Write-Host "Workshop OS - client rebuild only" -ForegroundColor Cyan
Write-Host "  Folder: $Root"

# Wipe stale WinUI generated Connect()/x:Bind code that can keep old TextBox casts alive.
$clientProj = Join-Path $Root "apps\windows-client\WorkshopOS.Client"
$objDir = Join-Path $clientProj "obj"
$binDir = Join-Path $clientProj "bin"
$outClient = Join-Path $Root "packaging\out\client"
foreach ($path in @($objDir, $binDir, $outClient)) {
    if (Test-Path $path) {
        Write-Host "  Cleaning $path" -ForegroundColor DarkGray
        Remove-Item -Recurse -Force $path -ErrorAction SilentlyContinue
    }
}

& (Join-Path $Root "scripts\build-setup.ps1")
if ($LASTEXITCODE -ne 0) { throw "Client build failed." }
Write-Host ""
Write-Host "Done. Run the client from packaging\out\client\WorkshopOS.Client.exe" -ForegroundColor Green
Write-Host "API (if needed): powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1"

if ($SyncGithub) {
    Write-Host ""
    Write-Host "Updating GitHub..." -ForegroundColor Cyan
    & powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\sync-to-github.ps1") -ForceMain
    if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }
}
