# Pull latest tip, rebuild Windows client, then force-push tip to GitHub.
# ASCII-only for Windows PowerShell 5.1.
#
#   powershell -ExecutionPolicy Bypass -File $env:USERPROFILE\WorkshopOS\scripts\pull-rebuild-github.ps1
#
# Or from the WorkshopOS folder:
#   powershell -ExecutionPolicy Bypass -File .\scripts\pull-rebuild-github.ps1

param(
    [string]$BundleUrl = "",
    [string]$ExpectSha = "",
    [switch]$SkipPull,
    [switch]$SkipBuild,
    [switch]$SkipGithub
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

Write-Host ""
Write-Host "Workshop OS - pull / rebuild client / GitHub" -ForegroundColor Cyan
Write-Host "  Folder: $Root"
Write-Host ""

if (-not $SkipPull) {
    Write-Host "==> [1/3] Pull latest tip" -ForegroundColor Cyan
    Remove-Item (Join-Path $env:TEMP "workshopos-latest.bundle") -Force -ErrorAction SilentlyContinue
    $pullArgs = @("-ExecutionPolicy", "Bypass", "-File", (Join-Path $Root "scripts\pull-bundle.ps1"))
    if ($BundleUrl) { $pullArgs += @("-BundleUrl", $BundleUrl) }
    if ($ExpectSha) { $pullArgs += @("-ExpectSha", $ExpectSha) }
    & powershell @pullArgs
    if ($LASTEXITCODE -ne 0) { throw "pull-bundle.ps1 failed." }
    Write-Host "  HEAD: $(git log -1 --oneline)" -ForegroundColor Green
} else {
    Write-Host "==> [1/3] Skip pull (using current tree)" -ForegroundColor Yellow
    Write-Host "  HEAD: $(git log -1 --oneline)"
}

if (-not $SkipBuild) {
    Write-Host ""
    Write-Host "==> [2/3] Rebuild Windows client" -ForegroundColor Cyan
    & powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\rebuild-client-only.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Client rebuild failed." }
} else {
    Write-Host ""
    Write-Host "==> [2/3] Skip client rebuild" -ForegroundColor Yellow
}

if (-not $SkipGithub) {
    Write-Host ""
    Write-Host "==> [3/3] Update GitHub (Ayden0726/repairos)" -ForegroundColor Cyan
    & powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\sync-to-github.ps1") -ForceMain
    if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }
} else {
    Write-Host ""
    Write-Host "==> [3/3] Skip GitHub" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "  Client: packaging\out\client\WorkshopOS.Client.exe"
Write-Host "  GitHub: https://github.com/Ayden0726/repairos"
Write-Host ""
