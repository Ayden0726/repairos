param(
    [switch]$ForceMain,
    [switch]$DryRun,
    [switch]$SkipSync,
    [string]$Message = ""
)

# Always pulls latest from origin before rebuilding the Windows client, then syncs to GitHub.

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

Write-Host ""
Write-Host "Workshop OS - pull latest + build client + sync GitHub" -ForegroundColor Cyan
Write-Host "  Repo:     $Root"
Write-Host ""

# Kill any running client so packaging\out\client\ files are not locked
Get-Process WorkshopOS.Client -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-Process dotnet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

Write-Host "==> [0/3] Fetch / pull latest code" -ForegroundColor Cyan
git fetch origin
if ($LASTEXITCODE -ne 0) { throw "git fetch origin failed." }

$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($ForceMain -or $branch -eq "main") {
    if ($branch -ne "main") {
        Write-Host "  Checking out main (-ForceMain)..." -ForegroundColor Yellow
        git checkout main
        if ($LASTEXITCODE -ne 0) { throw "git checkout main failed." }
        $branch = "main"
    }
    git pull --ff-only origin main
    if ($LASTEXITCODE -ne 0) {
        throw "git pull --ff-only origin main failed (diverged or conflict). Resolve locally, then re-run."
    }
}
else {
    Write-Host "  On branch '$branch' (not main); fetched remotes only. Use -ForceMain to checkout/pull main." -ForegroundColor Yellow
}

$headSha = (git rev-parse HEAD).Trim()
$headMsg = (git log -1 --pretty=%s).Trim()
Write-Host "  Building from HEAD: $headSha" -ForegroundColor Green
Write-Host "  Message: $headMsg" -ForegroundColor Green
Write-Host ""

Write-Host "==> [1/3] Rebuild Windows client" -ForegroundColor Cyan
& powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\rebuild-client-only.ps1")
if ($LASTEXITCODE -ne 0) { throw "Client rebuild failed." }

Write-Host "  Client output: packaging\out\client\WorkshopOS.Client.exe" -ForegroundColor Green
Write-Host ""

if (-not $SkipSync) {
    Write-Host "==> [2/3] Sync GitHub" -ForegroundColor Cyan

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
Write-Host "  Built from: $headSha — $headMsg"
Write-Host "  GitHub: https://github.com/Ayden0726/repairos"
