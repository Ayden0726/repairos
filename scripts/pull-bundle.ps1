# Pull the latest Workshop OS tip from Filebin into the current checkout.
# Safe while on main (does NOT fetch into refs/heads/main directly).
#
#   cd $env:USERPROFILE\WorkshopOS
#   powershell -ExecutionPolicy Bypass -File .\scripts\pull-bundle.ps1
#   git log -1 --oneline
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-only.ps1

param(
    [string]$BundleUrl = "",
    [string]$ExpectSha = ""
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

if (-not $ExpectSha) {
    $shaFile = Join-Path $Root "scripts\LATEST_TIP.sha"
    if (Test-Path $shaFile) { $ExpectSha = (Get-Content $shaFile -Raw).Trim() }
}

$bundlePath = Join-Path $env:TEMP "workshopos-latest.bundle"
if (Test-Path $bundlePath) { Remove-Item -Force $bundlePath }

Write-Host "Downloading: $BundleUrl" -ForegroundColor Cyan
# --retry + fail on HTTP errors; remove partial file on failure
curl.exe -L --fail --retry 5 --retry-delay 2 --retry-all-errors `
    --connect-timeout 30 --max-time 600 `
    -o $bundlePath $BundleUrl
if ($LASTEXITCODE -ne 0) {
    if (Test-Path $bundlePath) { Remove-Item -Force $bundlePath -ErrorAction SilentlyContinue }
    throw "Bundle download failed (curl exit $LASTEXITCODE). Delete any partial file and retry."
}

$size = (Get-Item $bundlePath).Length
if ($size -lt 100000) {
    throw "Download too small ($size bytes) - likely incomplete or an HTML error page. Retry."
}
Write-Host ("Downloaded {0:N0} bytes" -f $size) -ForegroundColor DarkGray

$head = Get-Content -Path $bundlePath -TotalCount 1 -ErrorAction SilentlyContinue
if (-not $head -or ($head -notmatch '^# (v2|v3) git bundle')) {
    throw "Download is not a git bundle (got: $head)."
}
git bundle verify $bundlePath
if ($LASTEXITCODE -ne 0) { throw "Invalid git bundle." }

# Fetch to FETCH_HEAD, then hard-reset checked-out branch. Do NOT use +main:main.
git fetch $bundlePath main
if ($LASTEXITCODE -ne 0) { throw "git fetch from bundle failed." }
git reset --hard FETCH_HEAD
if ($LASTEXITCODE -ne 0) { throw "git reset --hard FETCH_HEAD failed." }

$headSha = (git rev-parse HEAD).Trim()
$short = (git log -1 --oneline)
Write-Host "HEAD is now: $short" -ForegroundColor Green

if ($ExpectSha -and ($headSha -ne $ExpectSha) -and -not $headSha.StartsWith($ExpectSha) -and -not $ExpectSha.StartsWith($headSha)) {
    Write-Host "WARNING: expected tip $ExpectSha but got $headSha" -ForegroundColor Yellow
    Write-Host "Filebin may still be serving a cached older bundle. Wait ~30s and re-run pull-bundle.ps1." -ForegroundColor Yellow
} else {
    Write-Host "Tip matches expected SHA." -ForegroundColor Green
}
