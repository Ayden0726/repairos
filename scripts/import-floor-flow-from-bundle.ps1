# Import Workshop OS 2.0.11 Floor Flow from a git bundle, fix GitHub main/tag, rebuild client.
# Usage (from C:\Users\Ayden\repairos):
#   powershell -ExecutionPolicy Bypass -File .\scripts\import-floor-flow-from-bundle.ps1
# Or pass a local bundle path:
#   powershell -ExecutionPolicy Bypass -File .\scripts\import-floor-flow-from-bundle.ps1 -BundlePath "$HOME\Downloads\workshop-os-2.0.11-floor-flow.bundle"

param(
  [string]$BundlePath = "",
  [string]$BundleUrl = "https://d.uguu.se/kVoETNgRBbon.bin",
  [switch]$SkipPush,
  [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS — import Floor Flow (2.0.11)" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan

if (-not $BundlePath) {
  $candidates = @(
    (Join-Path $env:USERPROFILE "Downloads\workshop-os-2.0.11-floor-flow.bundle"),
    (Join-Path $env:USERPROFILE "Downloads\workshop-os-2.0.11-floor-flow.bundle.bin"),
    (Join-Path $repoRoot "workshop-os-2.0.11-floor-flow.bundle")
  )
  foreach ($c in $candidates) {
    if (Test-Path -LiteralPath $c) { $BundlePath = $c; break }
  }
}

if (-not $BundlePath -or -not (Test-Path -LiteralPath $BundlePath)) {
  $BundlePath = Join-Path $env:USERPROFILE "Downloads\workshop-os-2.0.11-floor-flow.bundle"
  Write-Host "==> Downloading Floor Flow bundle..." -ForegroundColor Yellow
  Write-Host "    $BundleUrl"
  New-Item -ItemType Directory -Force -Path (Split-Path $BundlePath) | Out-Null
  Invoke-WebRequest -Uri $BundleUrl -OutFile $BundlePath -UseBasicParsing
}

Write-Host "==> Bundle: $BundlePath"
git bundle verify $BundlePath
if ($LASTEXITCODE -ne 0) { throw "Not a valid git bundle: $BundlePath" }

Write-Host "==> Fetch into local branch floor-flow"
git fetch $BundlePath main:floor-flow
if ($LASTEXITCODE -ne 0) {
  Write-Host "    Branch may already exist — updating..." -ForegroundColor DarkYellow
  git fetch $BundlePath +main:floor-flow
}

Write-Host "==> Reset main to Floor Flow"
git checkout main
git reset --hard floor-flow

$ver = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
Write-Host "    VERSION.json => $($ver.version) - $($ver.codename)" -ForegroundColor Green
if ($ver.version -ne "2.0.11") {
  throw "Expected VERSION 2.0.11 after import; got $($ver.version). Aborting."
}

if (-not (Test-Path .\scripts\rebuild-client-2.0.11.ps1)) {
  throw "rebuild-client-2.0.11.ps1 missing after import — wrong tree."
}

if (-not $SkipPush) {
  Write-Host "==> Force-push main + retag v2.0.11 on GitHub"
  $remote = "origin"
  $remotes = git remote
  if ($remotes -match "(?m)^github$") { $remote = "github" }
  elseif ($remotes -match "(?m)^origin$") { $remote = "origin" }

  git push $remote main --force
  git tag -f v2.0.11
  git push $remote v2.0.11 --force
  Write-Host "    Pushed via remote '$remote'" -ForegroundColor Green
}

if (-not $SkipBuild) {
  Write-Host "==> Build WorkshopOS-Setup-2.0.11.exe"
  powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.11.ps1
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host "  Floor Flow ready" -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green
Write-Host "  Setup: packaging\dist\WorkshopOS-Setup-2.0.11.exe (after build)"
Write-Host "  Then:  scripts\start-server-windows.ps1  + open the client"
Write-Host ""
