param(
    [switch]$ForceMain,
    [switch]$DryRun,
    [switch]$SkipSync,
    [string]$Message = ""
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

Write-Host ""
Write-Host "Workshop OS - build client + sync GitHub" -ForegroundColor Cyan
Write-Host "  Repo:     $Root"
Write-Host ""

# Kill any running client so packaging\out\client\ files are not locked
Get-Process WorkshopOS.Client -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-Process dotnet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

Write-Host "==> [1/2] Rebuild Windows client" -ForegroundColor Cyan
& powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\rebuild-client-only.ps1")
if ($LASTEXITCODE -ne 0) { throw "Client rebuild failed." }

Write-Host "  Client output: packaging\out\client\WorkshopOS.Client.exe" -ForegroundColor Green
Write-Host ""

if (-not $SkipSync) {
    Write-Host "==> [2/2] Sync GitHub" -ForegroundColor Cyan

    $syncScript = Join-Path $Root "scripts\sync-to-github.ps1"
    $args = @()

    if ($ForceMain) { $args += "-ForceMain" }
    if ($DryRun) { $args += "-DryRun" }
    if ($Message -and $Message.Trim().Length -gt 0) {
        $args += "-Message"
        $args += $Message
    }

    & powershell -ExecutionPolicy Bypass -File $syncScript @args
    if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }
}
else {
    Write-Host "==> Sync skipped (--SkipSync)" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "  Client: $Root\packaging\out\client\WorkshopOS.Client.exe"
Write-Host "  GitHub: https://github.com/Ayden0726/repairos"