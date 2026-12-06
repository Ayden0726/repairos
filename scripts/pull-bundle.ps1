# Pull the latest Workshop OS tip from Filebin into the current checkout.
# Safe while on main (does NOT fetch into refs/heads/main directly).
#
#   cd $env:USERPROFILE\WorkshopOS
#   powershell -ExecutionPolicy Bypass -File .\scripts\pull-bundle.ps1
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-only.ps1

param(
    [string]$BundleUrl = ""
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

if (-not $BundleUrl) {
    $urlFile = Join-Path $Root "scripts\LATEST_BUNDLE.url"
    if (Test-Path $urlFile) { $BundleUrl = (Get-Content $urlFile -Raw).Trim() }
}
if (-not $BundleUrl) {
    $BundleUrl = "https://filebin.net/wos300541884/wos-3.0.0.bundle"
}

$bundlePath = Join-Path $env:TEMP "workshopos-latest.bundle"
Write-Host "Downloading: $BundleUrl" -ForegroundColor Cyan
curl.exe -L --fail --retry 3 -o $bundlePath $BundleUrl
if ($LASTEXITCODE -ne 0) { throw "Bundle download failed." }

$head = Get-Content -Path $bundlePath -TotalCount 1 -ErrorAction SilentlyContinue
if (-not $head -or ($head -notmatch '^# (v2|v3) git bundle')) {
    throw "Download is not a git bundle."
}
git bundle verify $bundlePath
if ($LASTEXITCODE -ne 0) { throw "Invalid git bundle." }

# Fetch to FETCH_HEAD, then hard-reset checked-out branch. Do NOT use +main:main.
git fetch $bundlePath main
if ($LASTEXITCODE -ne 0) { throw "git fetch from bundle failed." }
git reset --hard FETCH_HEAD
if ($LASTEXITCODE -ne 0) { throw "git reset --hard FETCH_HEAD failed." }

Write-Host "HEAD is now:" -ForegroundColor Green
git log -1 --oneline
