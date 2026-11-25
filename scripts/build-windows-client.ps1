# Build the Workshop OS Windows 11 x64 client installer.
# Run from the repo root in PowerShell:
#   .\scripts\build-windows-client.ps1
#
# Needs Node.js 22+. The installed app works offline from cached data and
# queues safe changes until the workshop server is reachable again.

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

Write-Host "Installing dependencies..."
npm install

Write-Host "Building WorkshopOS-Setup.exe..."
npm run pack:win

$installer = Join-Path (Get-Location) "desktop\release\WorkshopOS-Setup.exe"
if (-not (Test-Path $installer)) {
  throw "Installer was not created at $installer"
}

Write-Host ""
Write-Host "Installer ready:"
Write-Host "  $installer"
Write-Host ""
Write-Host "Next steps:"
Write-Host "  1. Run WorkshopOS-Setup.exe on each counter and bench PC."
Write-Host "  2. Start the workshop server (npm run dev, or docker compose up -d --build)."
Write-Host "  3. Open Workshop OS from the Start menu and set the server address if needed."
Write-Host "  4. Create the owner account (no default password)."
Write-Host ""
Write-Host "The client keeps a local cache and an outbox. Notes, tray moves, checks, and"
Write-Host "timer actions taken offline sync automatically when the server answers again."
Write-Host "Payments, Square, SMS, quotes, and POS need a live server."
