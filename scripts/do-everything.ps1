# One command on YOUR Windows PC — optional pull, GitHub sync, start API, build Setup.exe.
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1
#
# Works after a git-bundle install (no Origin remote) and after a normal clone.
# Needs: git, Node (or winget), GitHub auth (gh auth login), VS 2022 + .NET 8,
#        Inno Setup 6 for Setup.exe. Run from C:\Users\Ayden\WorkshopOS (not System32).
#
# Prefer build-and-publish.ps1 if you only want client + GitHub (no API window).

param(
    [switch]$SkipPull,
    [switch]$SkipGithub,
    [switch]$SkipApi,
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

function Write-Step([string]$n, [string]$msg) {
    Write-Host ""
    Write-Host "==> [$n] $msg" -ForegroundColor Cyan
}

function Refresh-Path {
    $machine = [System.Environment]::GetEnvironmentVariable("Path", "Machine")
    $user = [System.Environment]::GetEnvironmentVariable("Path", "User")
    $env:Path = "$machine;$user"
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS - do everything"
Write-Host "============================================================"

if (-not (Test-Path .\VERSION.json)) {
    throw "VERSION.json missing. cd to C:\Users\Ayden\WorkshopOS first."
}

# --- 1) Pull (soft — bundle installs have no origin) ---
if (-not $SkipPull) {
    Write-Step "1/5" "Pull latest (if a remote exists)"
    $remotes = @(git remote 2>$null)
    if ($remotes -contains "origin") {
        git fetch origin
        git checkout main 2>$null
        git pull origin main
        if ($LASTEXITCODE -ne 0) {
            Write-Host "    pull origin failed — continuing with local tree." -ForegroundColor Yellow
        }
    } else {
        Write-Host "    No 'origin' remote (bundle install). Using local main." -ForegroundColor Yellow
        $branch = (git rev-parse --abbrev-ref HEAD 2>$null)
        if ($branch -and $branch -ne "main") {
            git checkout -B main
        }
    }
} else {
    Write-Step "1/5" "Skip pull"
}

$meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
$Version = [string]$meta.version
$Codename = [string]$meta.codename
$Tag = "v$Version"
Write-Host "    Version: $Version - $Codename" -ForegroundColor Green

# --- 2) GitHub ---
if (-not $SkipGithub) {
    Write-Step "2/5" "Sync to GitHub Ayden0726/repairos"
    Refresh-Path
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if (-not $gh) {
        $winget = Get-Command winget -ErrorAction SilentlyContinue
        if ($winget) {
            Write-Host "    Installing GitHub CLI..." -ForegroundColor Yellow
            & winget install --id GitHub.cli -e --accept-package-agreements --accept-source-agreements
            Refresh-Path
            $gh = Get-Command gh -ErrorAction SilentlyContinue
        }
    }
    if ($gh) {
        $auth = & gh auth status 2>&1 | Out-String
        if ($auth -notmatch "Logged in") {
            Write-Host ""
            Write-Host "  GitHub login required — browser will open." -ForegroundColor Yellow
            Write-Host "  Choose: GitHub.com → HTTPS → Login with a web browser" -ForegroundColor Yellow
            Write-Host ""
            & gh auth login -h github.com -p https -w
            if ($LASTEXITCODE -ne 0) { throw "gh auth login failed." }
        }
        & gh auth setup-git 2>$null | Out-Null
    } else {
        Write-Host "    gh not found — git will prompt for GitHub credentials." -ForegroundColor Yellow
    }
    powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain -Tag $Tag
    if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }
} else {
    Write-Step "2/5" "Skip GitHub"
}

# --- 3) Start API in a new window ---
if (-not $SkipApi) {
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
} else {
    Write-Step "3/5" "Skip API"
    $pairingCode = $null
}

# --- 4) Build client ---
if (-not $SkipBuild) {
    Write-Step "4/5" "Build WorkshopOS-Setup-$Version.exe"
    Refresh-Path
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        Write-Host "    .NET SDK missing — installing Microsoft.DotNet.SDK.8 ..." -ForegroundColor Yellow
        $winget = Get-Command winget -ErrorAction SilentlyContinue
        if (-not $winget) {
            throw "Install .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0 then re-run."
        }
        & winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements
        Refresh-Path
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw ".NET installed — open a NEW PowerShell, cd WorkshopOS, and re-run this script."
        }
    }
    powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
    if ($LASTEXITCODE -ne 0) { throw "Client build failed." }
} else {
    Write-Step "4/5" "Skip build"
}

# --- 5) Summary ---
Write-Step "5/5" "Done"
$setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
$zip = Join-Path $Root "packaging\dist\WorkshopOS-Client-win-x64-v$Version.zip"
$exe = Join-Path $Root "packaging\out\client\WorkshopOS.Client.exe"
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
} elseif (Test-Path $zip) {
    Write-Host "  Zip:      $zip" -ForegroundColor Green
    Write-Host "  Setup.exe missing — zip works; install Inno Setup 6 for Setup.exe." -ForegroundColor Yellow
} else {
    Write-Host "  Client not built. Need VS 2022 Desktop + .NET 8, then re-run." -ForegroundColor Yellow
}
if (Test-Path $exe) {
    Write-Host "  Run app:  $exe" -ForegroundColor Green
}
Write-Host "  Leave the API PowerShell window open while you use the app."
Write-Host ""
