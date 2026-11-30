# Start Workshop OS API on this Windows PC (single-PC / PGlite mode).
# Installs Node.js LTS via winget when npm is missing, then npm install + start.
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
#
# Leave this window open. Pairing code prints when the API is ready.

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

function Refresh-Path {
    $machine = [System.Environment]::GetEnvironmentVariable("Path", "Machine")
    $user = [System.Environment]::GetEnvironmentVariable("Path", "User")
    $env:Path = "$machine;$user"
}

function Ensure-Node {
    Refresh-Path
    $npm = Get-Command npm -ErrorAction SilentlyContinue
    if ($npm) {
        Write-Host "Found npm: $($npm.Source)"
        return
    }

    Write-Host "Node.js / npm not found. Installing OpenJS.NodeJS.LTS with winget..." -ForegroundColor Yellow
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if (-not $winget) {
        throw "winget is not available. Install Node.js 22 LTS from https://nodejs.org then re-run this script."
    }

    & winget install --id OpenJS.NodeJS.LTS -e --accept-package-agreements --accept-source-agreements
    Refresh-Path
    $npm = Get-Command npm -ErrorAction SilentlyContinue
    if (-not $npm) {
        throw "Node was installed but this shell still cannot see npm. Close this window, open a new PowerShell, and run this script again."
    }
}

Ensure-Node

$versionFile = Join-Path $Root "VERSION.json"
$label = "Workshop OS"
if (Test-Path $versionFile) {
    $meta = Get-Content $versionFile -Raw | ConvertFrom-Json
    $label = "$($meta.product) $($meta.version) - $($meta.codename)"
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  $label"
Write-Host "============================================================"
Write-Host "Installing dependencies (first run can take a few minutes)..."
npm install

Write-Host ""
Write-Host "Starting API on http://127.0.0.1:4781" -ForegroundColor Green
Write-Host "Leave this window open."
Write-Host "When ready, this window prints the pairing code (WOS-XXXX)."
Write-Host "Or open: http://127.0.0.1:4781/connect"
Write-Host ""
Write-Host "Windows app: Use this PC, or enter the pairing code."
Write-Host "To wipe a stuck local DB: stop this window (Ctrl+C), delete data\pglite, start again."
Write-Host ""

# Use start (not watch) so shop PCs get a stable process and the pairing banner prints once.
npm run start
