# Start Workshop OS API on this Windows PC (single-PC / PGlite mode).
# Installs Node.js LTS via winget when npm is missing, then npm install + npm run dev.
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1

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
Write-Host $label -ForegroundColor Cyan
Write-Host "Installing dependencies (first run can take a few minutes)..."
npm install

Write-Host ""
Write-Host "Starting API on http://127.0.0.1:4781  (leave this window open)" -ForegroundColor Green
Write-Host "In Workshop OS, tap Use this PC. Create the owner account if this is a fresh database."
Write-Host ""

npm run dev
