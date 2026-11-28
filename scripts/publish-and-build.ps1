# One script on YOUR Windows PC:
#   1) pull latest from Origin
#   2) push Workshop OS v2 to GitHub (Ayden0726/repairos)
#   3) build WorkshopOS-Setup-<version>.exe
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\publish-and-build.ps1
#
# Needs: git, GitHub auth (gh auth login), VS 2022 + .NET 8, Inno Setup 6 for Setup.exe

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS - pull, GitHub sync, build Setup.exe"
Write-Host "============================================================"
Write-Host ""

Write-Host "==> [1/3] Pull latest from Origin" -ForegroundColor Cyan
git fetch origin
git checkout main
git pull origin main

$meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
$Version = [string]$meta.version
$Codename = [string]$meta.codename
$Tag = "v$Version"
Write-Host "    Version: $Version - $Codename" -ForegroundColor Green

Write-Host ""
Write-Host "==> [2/3] Sync to GitHub Ayden0726/repairos" -ForegroundColor Cyan
$gh = Get-Command gh -ErrorAction SilentlyContinue
if (-not $gh) {
    $env:Path = [System.Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path","User")
    $gh = Get-Command gh -ErrorAction SilentlyContinue
}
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

Write-Host ""
Write-Host "==> [3/3] Build Setup.exe" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
if ($LASTEXITCODE -ne 0) { throw "Client build failed." }

$setup = Join-Path $Root "packaging\dist\WorkshopOS-Setup-$Version.exe"
Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "  GitHub:  https://github.com/Ayden0726/repairos"
Write-Host "  Release: https://github.com/Ayden0726/repairos/releases/tag/$Tag"
if (Test-Path $setup) {
    Write-Host "  Setup:   $setup" -ForegroundColor Green
    Write-Host "  Upload Setup.exe to the GitHub Release if Actions did not attach it."
} else {
    Write-Host "  Setup.exe missing - install Inno Setup 6 and re-run build-setup.ps1" -ForegroundColor Yellow
}
Write-Host ""
