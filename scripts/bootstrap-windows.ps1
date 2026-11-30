# Self-contained Windows bootstrap - paste or download, then run.
# Creates/updates %USERPROFILE%\WorkshopOS from a git bundle, then runs go.ps1.
#
#   powershell -ExecutionPolicy Bypass -File .\bootstrap-windows.ps1
#   powershell -ExecutionPolicy Bypass -File .\bootstrap-windows.ps1 -BundleUrl 'https://...'
# IMPORTANT: ASCII-only so Windows PowerShell 5.1 can parse it.

param(
    [string]$BundleUrl = "PLACEHOLDER_BUNDLE_URL",
    [string]$InstallDir = ""
)

$ErrorActionPreference = "Stop"

if (-not $InstallDir) { $InstallDir = Join-Path $env:USERPROFILE "WorkshopOS" }
$bundlePath = Join-Path $env:TEMP "workshopos-latest.bundle"

Write-Host ""
Write-Host "Workshop OS bootstrap" -ForegroundColor Cyan
Write-Host "  Folder: $InstallDir"
Write-Host "  Bundle: $BundleUrl"

if ($BundleUrl -eq "PLACEHOLDER_BUNDLE_URL") {
    throw "BundleUrl not set. Pass -BundleUrl or use the one-liner from the agent chat."
}

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw "git is required. Install Git for Windows, open a NEW PowerShell, and re-run."
}
if (-not (Get-Command curl.exe -ErrorAction SilentlyContinue)) {
    throw "curl.exe is required (built into Windows 10+)."
}

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

Write-Host "==> Downloading bundle..."
curl.exe -L --fail --retry 3 -o $bundlePath $BundleUrl
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $bundlePath)) {
    throw "Bundle download failed."
}

Set-Location $InstallDir

if (-not (Test-Path (Join-Path $InstallDir ".git"))) {
    git init | Out-Null
    git checkout -b main 2>$null | Out-Null
}

# Fetch to FETCH_HEAD (safe while main is checked out), then hard-reset.
Write-Host "==> Applying bundle to main..."
git fetch $bundlePath main
if ($LASTEXITCODE -ne 0) { throw "git fetch from bundle failed." }

$branch = (git rev-parse --abbrev-ref HEAD 2>$null)
if ($branch -ne "main") {
    git checkout -B main FETCH_HEAD
} else {
    git reset --hard FETCH_HEAD
}
if ($LASTEXITCODE -ne 0) { throw "git reset --hard failed." }

# Keep pointer current for later go.ps1 runs
$urlFile = Join-Path $InstallDir "scripts\LATEST_BUNDLE.url"
if (Test-Path (Split-Path $urlFile)) {
    Set-Content -Path $urlFile -Value $BundleUrl -Encoding ascii
}

$go = Join-Path $InstallDir "scripts\go.ps1"
if (-not (Test-Path $go)) {
    throw "scripts\go.ps1 missing after update - wrong bundle?"
}

Write-Host "==> Running go.ps1 (GitHub / API / client)..." -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File $go -SkipUpdate -InstallDir $InstallDir
exit $LASTEXITCODE
