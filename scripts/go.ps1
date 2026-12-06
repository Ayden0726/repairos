# Workshop OS - ONE command that does everything on Windows.
#
# From any PowerShell (not System32):
#
#   powershell -ExecutionPolicy Bypass -File $env:USERPROFILE\WorkshopOS\scripts\go.ps1
#
# First time / update + build + GitHub + API (copy-paste one liner - see README).
#
# Steps: refresh from latest bundle -> GitHub push/release -> start API -> build client.
# IMPORTANT: ASCII-only script body so Windows PowerShell 5.1 can parse it.

param(
    [string]$BundleUrl = "",
    [string]$InstallDir = "",
    [switch]$SkipUpdate,
    [switch]$SkipGithub,
    [switch]$SkipApi,
    [switch]$SkipBuild,
    [switch]$SkipRelease
)

$ErrorActionPreference = "Stop"

function Write-Step([string]$n, [string]$msg) {
    Write-Host ""
    Write-Host "==> [$n] $msg" -ForegroundColor Cyan
}

function Refresh-Path {
    $machine = [System.Environment]::GetEnvironmentVariable("Path", "Machine")
    $user = [System.Environment]::GetEnvironmentVariable("Path", "User")
    $env:Path = "$machine;$user"
}

function Ensure-Command([string]$Name, [string]$WingetId) {
    Refresh-Path
    if (Get-Command $Name -ErrorAction SilentlyContinue) { return $true }
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if (-not $winget) { return $false }
    Write-Host "    Installing $WingetId ..." -ForegroundColor Yellow
    & winget install --id $WingetId -e --accept-package-agreements --accept-source-agreements
    Refresh-Path
    return [bool](Get-Command $Name -ErrorAction SilentlyContinue)
}

# Resolve install root: prefer explicit, else script parent, else %USERPROFILE%\WorkshopOS
if ($InstallDir) {
    $Root = $InstallDir
} elseif ($PSScriptRoot) {
    $Root = Resolve-Path (Join-Path $PSScriptRoot "..")
} else {
    $Root = Join-Path $env:USERPROFILE "WorkshopOS"
}
New-Item -ItemType Directory -Force -Path $Root | Out-Null
Set-Location $Root

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS - one command (update / GitHub / API / client)"
Write-Host "============================================================"
Write-Host "  Folder: $Root"

# --- 0) Ensure git ---
if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    if (-not (Ensure-Command "git" "Git.Git")) {
        throw "git is required. Install Git for Windows, open a NEW PowerShell, and re-run."
    }
}

# --- 1) Update from bundle (works with no Origin remote) ---
if (-not $SkipUpdate) {
    Write-Step "1/5" "Update from latest release bundle"
    if (-not $BundleUrl) {
        $urlFile = Join-Path $Root "scripts\LATEST_BUNDLE.url"
        if (Test-Path $urlFile) {
            $BundleUrl = (Get-Content $urlFile -Raw).Trim()
        }
    }
    if (-not $BundleUrl) {
        Write-Host "    No bundle URL - skipping update (using local tree)." -ForegroundColor Yellow
    } else {
        $bundlePath = Join-Path $env:TEMP "workshopos-latest.bundle"
        Write-Host "    Downloading: $BundleUrl"
        curl.exe -L --fail --retry 3 -o $bundlePath $BundleUrl
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path $bundlePath)) {
            throw "Bundle download failed. Check the URL / network and re-run."
        }
        # Reject HTML / multipart junk (Filebin sometimes serves a page instead of the file)
        $head = Get-Content -Path $bundlePath -TotalCount 1 -ErrorAction SilentlyContinue
        if (-not $head -or ($head -notmatch '^# (v2|v3) git bundle')) {
            throw "Download is not a git bundle (got HTML or junk). Re-run with a fresh -BundleUrl from the agent."
        }
        git bundle verify $bundlePath
        if ($LASTEXITCODE -ne 0) { throw "Downloaded file is not a valid git bundle." }

        if (-not (Test-Path (Join-Path $Root ".git"))) {
            git init
            # Empty repo - create main so reset has a branch to land on
            git checkout -b main 2>$null
        }

        # Cannot fetch into a checked-out branch - fetch to FETCH_HEAD then hard-reset.
        git fetch $bundlePath main
        if ($LASTEXITCODE -ne 0) { throw "git fetch from bundle failed." }
        $branch = (git rev-parse --abbrev-ref HEAD 2>$null)
        if ($branch -ne "main") {
            git checkout -B main FETCH_HEAD
        } else {
            git reset --hard FETCH_HEAD
        }
        if ($LASTEXITCODE -ne 0) { throw "Failed to reset main to bundle." }

        Write-Host "    Tree updated from bundle." -ForegroundColor Green

        # Re-launch the NEW go.ps1 so we run the latest script body
        $fresh = Join-Path $Root "scripts\go.ps1"
        Write-Host "    Re-launching updated go.ps1 ..." -ForegroundColor Cyan
        $reArgs = @(
            "-NoProfile", "-ExecutionPolicy", "Bypass",
            "-File", $fresh,
            "-SkipUpdate"
        )
        if ($SkipGithub) { $reArgs += "-SkipGithub" }
        if ($SkipApi) { $reArgs += "-SkipApi" }
        if ($SkipBuild) { $reArgs += "-SkipBuild" }
        if ($SkipRelease) { $reArgs += "-SkipRelease" }
        $reArgs += "-InstallDir", $Root
        & powershell @reArgs
        exit $LASTEXITCODE
    }
} else {
    Write-Step "1/5" "Skip bundle update"
}

if (-not (Test-Path (Join-Path $Root "VERSION.json"))) {
    throw "VERSION.json missing in $Root - update step failed or wrong folder."
}

$meta = Get-Content (Join-Path $Root "VERSION.json") -Raw | ConvertFrom-Json
$Version = [string]$meta.version
$Codename = [string]$meta.codename
$Tag = "v$Version"
Write-Host "  Version: $Version - $Codename" -ForegroundColor Green

# --- 2) GitHub push + tag ---
$hasGh = $false
if (-not $SkipGithub) {
    Write-Step "2/5" "Push to GitHub Ayden0726/repairos"
    Refresh-Path
    $hasGh = Ensure-Command "gh" "GitHub.cli"
    if ($hasGh) {
        $auth = & gh auth status 2>&1 | Out-String
        if ($auth -notmatch "Logged in") {
            Write-Host ""
            Write-Host "  GitHub login - browser will open." -ForegroundColor Yellow
            Write-Host "  Choose: GitHub.com -> HTTPS -> Login with a web browser" -ForegroundColor Yellow
            Write-Host ""
            & gh auth login -h github.com -p https -w
            if ($LASTEXITCODE -ne 0) { throw "gh auth login failed." }
        }
        & gh auth setup-git 2>$null | Out-Null
    } else {
        Write-Host "    gh unavailable - git will prompt for credentials." -ForegroundColor Yellow
    }

    powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\sync-to-github.ps1") -ForceMain -Tag $Tag
    if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }
} else {
    Write-Step "2/5" "Skip GitHub"
}

# --- 3) Start API ---
$pairingCode = $null
$shopName = $null
if (-not $SkipApi) {
    Write-Step "3/5" "Start API (pairing code)"
    # Ensure Node for the API
    if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
        if (-not (Ensure-Command "node" "OpenJS.NodeJS.LTS")) {
            Write-Host "    Node not found - start-server script will try winget itself." -ForegroundColor Yellow
        }
    }
    $startScript = Join-Path $Root "scripts\start-server-windows.ps1"
    Start-Process powershell -ArgumentList @(
        "-NoExit", "-ExecutionPolicy", "Bypass", "-File", $startScript
    ) | Out-Null
    Write-Host "    API window opened. Waiting for http://127.0.0.1:4781/health ..."

    for ($i = 1; $i -le 90; $i++) {
        try {
            $health = Invoke-RestMethod -Uri "http://127.0.0.1:4781/health" -TimeoutSec 2
            if ($health.ok) {
                $pairingCode = [string]$health.pairingCode
                $shopName = [string]$health.shopName
                Write-Host "    API healthy." -ForegroundColor Green
                break
            }
        } catch { }
        Start-Sleep -Seconds 2
        if (($i % 10) -eq 0) { Write-Host "    still waiting... ($i/90)" }
    }

    if ($pairingCode) {
        Write-Host ""
        Write-Host "  **********************************************************" -ForegroundColor Green
        Write-Host "  PAIRING CODE:  $pairingCode" -ForegroundColor Green
        if ($shopName) { Write-Host "  Shop name:     $shopName" }
        Write-Host "  Connect page:  http://127.0.0.1:4781/connect"
        Write-Host "  **********************************************************" -ForegroundColor Green
    } else {
        Write-Host "    API not ready yet - check the other PowerShell window." -ForegroundColor Yellow
    }
} else {
    Write-Step "3/5" "Skip API"
}

# --- 4) Build client ---
if (-not $SkipBuild) {
    Write-Step "4/5" "Build Windows client"
    Refresh-Path
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        if (-not (Ensure-Command "dotnet" "Microsoft.DotNet.SDK.8")) {
            throw "Install .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0 then re-run."
        }
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw ".NET installed - open a NEW PowerShell and re-run go.ps1 (PATH needs refresh)."
        }
    }
    powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\build-setup.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Client build failed." }
} else {
    Write-Step "4/5" "Skip build"
}

# --- 5) Upload release assets ---
Write-Step "5/5" "Finish"
$setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
$zip = Join-Path $Root "packaging\dist\WorkshopOS-Client-win-x64-v$Version.zip"
$exe = Join-Path $Root "packaging\out\client\WorkshopOS.Client.exe"

if (-not $SkipGithub -and -not $SkipRelease) {
    Refresh-Path
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if ($gh) {
        $assets = @()
        if (Test-Path $zip) { $assets += $zip }
        if (Test-Path $setup) { $assets += $setup }
        $notes = @"
## Workshop OS $Version - $Codename

### On this PC
1. API should already be running (pairing code above)
2. Install Setup.exe or unzip the client
3. Open the app -> Use this PC -> owner setup

### Linux server
``````bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
``````
"@
        # PS 5.1 + ErrorAction Stop treats gh stderr ("release not found") as terminating.
        $prevEap = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        $null = & gh release view $Tag --repo Ayden0726/repairos 2>&1
        $releaseExists = ($LASTEXITCODE -eq 0)
        $ErrorActionPreference = $prevEap

        if ($releaseExists) {
            if ($assets.Count -gt 0) {
                & gh release upload $Tag @assets --repo Ayden0726/repairos --clobber
            }
            & gh release edit $Tag --repo Ayden0726/repairos --title "Workshop OS $Version - $Codename" --notes $notes
        } else {
            $ghArgs = @("release", "create", $Tag, "--repo", "Ayden0726/repairos", "--title", "Workshop OS $Version - $Codename", "--notes", $notes)
            foreach ($a in $assets) { $ghArgs += $a }
            & gh @ghArgs
        }
        if ($LASTEXITCODE -eq 0) {
            Write-Host "    Release: https://github.com/Ayden0726/repairos/releases/tag/$Tag" -ForegroundColor Green
        } else {
            Write-Host "    Release upload skipped/failed - code/tag are on GitHub." -ForegroundColor Yellow
        }
    }
}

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
} elseif (Test-Path $zip) {
    Write-Host "  Zip:      $zip" -ForegroundColor Green
}
if (Test-Path $exe) {
    Write-Host "  Run app:  $exe" -ForegroundColor Green
}
Write-Host "  Leave the API window open -> open the client -> Use this PC"
Write-Host ""
