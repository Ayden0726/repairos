# One command on YOUR Windows PC — pull, GitHub sync, start API (pairing code), build Setup.exe.
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1
#
# Needs: git, Node (or winget), GitHub auth (gh auth login), VS 2022 + .NET 8,
#        Inno Setup 6 for Setup.exe. Run from any shell inside the workshop-os repo.

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

function Write-Step([string]$n, [string]$msg) {
    Write-Host ""
    Write-Host "==> [$n] $msg" -ForegroundColor Cyan
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS - do everything"
Write-Host "============================================================"

# --- 1) Pull ---
Write-Step "1/5" "Pull latest from Origin"
git fetch origin
git checkout main
git pull origin main

$meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
$Version = [string]$meta.version
$Codename = [string]$meta.codename
$Tag = "v$Version"
Write-Host "    Version: $Version - $Codename" -ForegroundColor Green

# --- 2) GitHub ---
Write-Step "2/5" "Sync to GitHub Ayden0726/repairos"
$env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path", "User")
$gh = Get-Command gh -ErrorAction SilentlyContinue
if ($gh) {
    $auth = gh auth status 2>&1 | Out-String
    if ($auth -notmatch "Logged in") {
        Write-Host "    Run: gh auth login   then re-run this script." -ForegroundColor Yellow
        throw "GitHub CLI is not logged in."
    }
} else {
    Write-Host "    gh not found - sync will use git credentials / browser prompt." -ForegroundColor Yellow
}
powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain -Tag $Tag
if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }

# --- 3) Start API in a new window (shows pairing code; leave it open) ---
Write-Step "3/5" "Start API in a new window (pairing code prints there)"
$startScript = Join-Path $Root "scripts\start-server-windows.ps1"
Start-Process powershell -ArgumentList @(
    "-NoExit",
    "-ExecutionPolicy", "Bypass",
    "-File", $startScript
) | Out-Null
Write-Host "    API window opened. Waiting for http://127.0.0.1:4781/health ..."

$pairingCode = $null
$shopName = $null
for ($i = 1; $i -le 90; $i++) {
    try {
        $health = Invoke-RestMethod -Uri "http://127.0.0.1:4781/health" -TimeoutSec 2
        if ($health.ok) {
            $pairingCode = [string]$health.pairingCode
            $shopName = [string]$health.shopName
            Write-Host "    API healthy." -ForegroundColor Green
            break
        }
    } catch {
        # still starting
    }
    Start-Sleep -Seconds 2
    if (($i % 10) -eq 0) {
        Write-Host "    still waiting... ($i/90)"
    }
}

if (-not $pairingCode) {
    Write-Host "    API did not answer yet. Check the new PowerShell window for errors." -ForegroundColor Yellow
    Write-Host "    Build will continue; open http://127.0.0.1:4781/connect once the API is up." -ForegroundColor Yellow
} else {
    Write-Host ""
    Write-Host "  **********************************************************" -ForegroundColor Green
    Write-Host "  PAIRING CODE:  $pairingCode" -ForegroundColor Green
    if ($shopName) { Write-Host "  Shop name:     $shopName" }
    Write-Host "  Connect page:  http://127.0.0.1:4781/connect"
    Write-Host "  **********************************************************" -ForegroundColor Green
}

# --- 4) Build client ---
Write-Step "4/5" "Build WorkshopOS-Setup-$Version.exe"
powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
if ($LASTEXITCODE -ne 0) { throw "Client build failed." }

# --- 5) Summary ---
Write-Step "5/5" "Done"
$setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host "  Workshop OS $Version - $Codename ready"
Write-Host "============================================================"
Write-Host "  GitHub:   https://github.com/Ayden0726/repairos"
Write-Host "  Release:  https://github.com/Ayden0726/repairos/releases/tag/$Tag"
if ($pairingCode) {
    Write-Host "  Pairing:  $pairingCode" -ForegroundColor Green
}
Write-Host "  Connect:  http://127.0.0.1:4781/connect"
if (Test-Path $setup) {
    Write-Host "  Setup:    $setup" -ForegroundColor Green
    Write-Host "  Install that Setup.exe, then enter the pairing code (or Use this PC)."
} else {
    Write-Host "  Setup.exe missing - install Inno Setup 6 and re-run." -ForegroundColor Yellow
}
Write-Host "  Leave the API PowerShell window open while you use the app."
Write-Host ""
