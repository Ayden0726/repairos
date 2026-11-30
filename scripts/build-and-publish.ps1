# Build the Windows client and publish this tree to GitHub (Ayden0726/repairos).
#
# Run from C:\Users\Ayden\WorkshopOS in a normal PowerShell (not System32):
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1
#
# Options:
#   -SkipBuild     only push GitHub
#   -SkipPush      only build client
#   -SkipRelease   push code/tag but do not upload a GitHub Release
#   -ForceMain     force-push main (default on — replaces GitHub main with this tree)

param(
    [switch]$SkipBuild,
    [switch]$SkipPush,
    [switch]$SkipRelease,
    [switch]$NoForce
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

function Ensure-DotNet {
    Refresh-Path
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnet) {
        Write-Host "    Found dotnet: $($dotnet.Source)"
        & dotnet --list-sdks 2>$null | Out-Host
        return
    }
    Write-Host "    .NET SDK not found. Installing Microsoft.DotNet.SDK.8 via winget..." -ForegroundColor Yellow
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if (-not $winget) {
        throw "Install .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0 then re-run."
    }
    & winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements
    Refresh-Path
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        throw ".NET was installed but this shell cannot see it. Close PowerShell, open a new window, cd to WorkshopOS, and re-run."
    }
}

function Ensure-GitHubAuth {
    Refresh-Path
    $gh = Get-Command gh -ErrorAction SilentlyContinue
    if (-not $gh) {
        Write-Host "    GitHub CLI (gh) not found. Installing..." -ForegroundColor Yellow
        $winget = Get-Command winget -ErrorAction SilentlyContinue
        if ($winget) {
            & winget install --id GitHub.cli -e --accept-package-agreements --accept-source-agreements
            Refresh-Path
            $gh = Get-Command gh -ErrorAction SilentlyContinue
        }
    }
    if ($gh) {
        $auth = & gh auth status 2>&1 | Out-String
        if ($auth -notmatch "Logged in") {
            Write-Host ""
            Write-Host "  GitHub login required. A browser window will open." -ForegroundColor Yellow
            Write-Host "  Choose GitHub.com → HTTPS → Login with a web browser." -ForegroundColor Yellow
            Write-Host ""
            & gh auth login -h github.com -p https -w
            if ($LASTEXITCODE -ne 0) { throw "gh auth login failed." }
        } else {
            Write-Host "    gh is logged in."
        }
        # Prefer gh credentials for git push
        & gh auth setup-git 2>$null | Out-Null
        return $true
    }
    Write-Host "    gh not available — git will prompt for GitHub credentials." -ForegroundColor Yellow
    return $false
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS — build client + publish GitHub"
Write-Host "============================================================"

if (-not (Test-Path .\VERSION.json)) {
    throw "VERSION.json missing. Run this from C:\Users\Ayden\WorkshopOS (the repo root)."
}

$meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
$Version = [string]$meta.version
$Codename = [string]$meta.codename
$Tag = "v$Version"
Write-Host "  Version: $Version - $Codename" -ForegroundColor Green
Write-Host "  Folder:  $Root"

# --- Build ---
if (-not $SkipBuild) {
    Write-Step "1/3" "Build Windows client"
    Ensure-DotNet
    powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 `
        -Configuration Release `
        -Version $Version `
        -Codename $Codename
    if ($LASTEXITCODE -ne 0) { throw "Client build failed." }

    $zip = Join-Path $Root "packaging\dist\WorkshopOS-Client-win-x64-v$Version.zip"
    $setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
    if (Test-Path $zip) {
        Write-Host "    Zip: $zip" -ForegroundColor Green
    } else {
        throw "Client zip was not produced."
    }
    if (Test-Path $setup) {
        Write-Host "    Setup: $setup" -ForegroundColor Green
    } else {
        Write-Host "    Setup.exe not built (Inno Setup 6 optional). Zip is enough to run." -ForegroundColor Yellow
    }
} else {
    Write-Step "1/3" "Skip build"
}

# --- GitHub push ---
if (-not $SkipPush) {
    Write-Step "2/3" "Push to GitHub Ayden0726/repairos"
    $hasGh = Ensure-GitHubAuth

    $remoteUrl = "https://github.com/Ayden0726/repairos.git"
    $remotes = @(git remote)
    if ($remotes -notcontains "github") {
        git remote add github $remoteUrl
    } else {
        git remote set-url github $remoteUrl
    }

    # Bundle installs have no upstream — ensure we are on main with commits
    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    if ($branch -ne "main") {
        git checkout -B main
    }

    git add -A
    $status = git status --porcelain
    if ($status) {
        git commit -m "Workshop OS $Version - $Codename (Windows publish)"
    } else {
        Write-Host "    Working tree clean."
    }

    Write-Host "    Pushing main + $Tag ..."
    if ($NoForce) {
        git push -u github HEAD:main
    } else {
        git push -u github HEAD:main --force
    }
    if ($LASTEXITCODE -ne 0) {
        throw @"
git push to GitHub failed.

Fix auth, then re-run:
  gh auth login
  powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1 -SkipBuild
"@
    }

    git tag -f $Tag
    git push -f github $Tag
    if ($LASTEXITCODE -ne 0) { throw "Failed to push tag $Tag" }
    Write-Host "    Code + tag on GitHub." -ForegroundColor Green

    # --- Release assets ---
    if (-not $SkipRelease -and $hasGh) {
        Write-Step "3/3" "Upload GitHub Release $Tag"
        $assets = @()
        $zip = Join-Path $Root "packaging\dist\WorkshopOS-Client-win-x64-v$Version.zip"
        $setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
        if (Test-Path $zip) { $assets += $zip }
        if (Test-Path $setup) { $assets += $setup }
        if ($assets.Count -eq 0) {
            Write-Host "    No zip/setup to upload — release notes only." -ForegroundColor Yellow
        }

        $notes = @"
## Workshop OS $Version — $Codename

Windows client + API for this release.

### Install on this PC
1. Start the API: ``powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1``
2. Install ``WorkshopOS-Setup-$Version.exe`` (or unzip the client zip)
3. Open the app → **Use this PC** → finish owner setup

### Server (Linux)
``````bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
``````
"@

        $existing = & gh release view $Tag --repo Ayden0726/repairos 2>$null
        if ($LASTEXITCODE -eq 0) {
            Write-Host "    Updating existing release $Tag ..."
            if ($assets.Count -gt 0) {
                & gh release upload $Tag @assets --repo Ayden0726/repairos --clobber
            }
            & gh release edit $Tag --repo Ayden0726/repairos --title "Workshop OS $Version - $Codename" --notes $notes
        } else {
            Write-Host "    Creating release $Tag ..."
            $args = @("release", "create", $Tag, "--repo", "Ayden0726/repairos", "--title", "Workshop OS $Version - $Codename", "--notes", $notes)
            foreach ($a in $assets) { $args += $a }
            & gh @args
        }
        if ($LASTEXITCODE -ne 0) {
            Write-Host "    Release upload had an error — code/tag are on GitHub; upload assets manually if needed." -ForegroundColor Yellow
        } else {
            Write-Host "    Release: https://github.com/Ayden0726/repairos/releases/tag/$Tag" -ForegroundColor Green
        }
    } else {
        Write-Step "3/3" "Skip GitHub Release upload"
    }
} else {
    Write-Step "2/3" "Skip GitHub push"
    Write-Step "3/3" "Skip release"
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host "  Done — Workshop OS $Version - $Codename"
Write-Host "============================================================"
Write-Host "  Repo:     https://github.com/Ayden0726/repairos"
Write-Host "  Release:  https://github.com/Ayden0726/repairos/releases/tag/$Tag"
$exe = Join-Path $Root "packaging\out\client\WorkshopOS.Client.exe"
if (Test-Path $exe) {
    Write-Host "  Run app:  $exe" -ForegroundColor Green
}
Write-Host "  API:      powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1"
Write-Host "  (Leave the API window open, then open the client → Use this PC)"
Write-Host ""
