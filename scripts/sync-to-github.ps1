# Push Workshop OS tip to GitHub (Ayden0726/repairos).
# Run on YOUR machine with GitHub auth (gh auth login or Git Credential Manager).
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\pull-bundle.ps1
#   powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain

param(
    [string]$RemoteUrl = "https://github.com/Ayden0726/repairos.git",
    [string]$Branch = "main",
    [string]$Tag = "",
    [string]$Message = "",
    [switch]$ForceMain,
    [switch]$SkipTag,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

function Refresh-Path {
    $machine = [System.Environment]::GetEnvironmentVariable("Path", "Machine")
    $user = [System.Environment]::GetEnvironmentVariable("Path", "User")
    $env:Path = "$machine;$user"
}

Refresh-Path

if (-not $Tag -and (Test-Path .\VERSION.json)) {
    $meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
    $Tag = "v$($meta.version)"
    if (-not $Message) {
        $Message = "Workshop OS $($meta.version) - $($meta.codename)"
    }
}
if (-not $Message) { $Message = "Workshop OS sync" }

Write-Host ""
Write-Host "Workshop OS -> GitHub" -ForegroundColor Cyan
Write-Host "  Remote: $RemoteUrl"
Write-Host "  Branch: $Branch"
Write-Host "  Tag:    $Tag"
Write-Host "  HEAD:   $((git log -1 --oneline))"
Write-Host ""

$head = (git rev-parse --abbrev-ref HEAD 2>$null)
if (-not $head -or $head -eq "HEAD") {
    Write-Host "  Detached HEAD - checking out $Branch" -ForegroundColor Yellow
    git checkout -B $Branch
}

$remotes = @(git remote)
if ($remotes -notcontains "github") {
    git remote add github $RemoteUrl
    Write-Host "  Added remote github -> $RemoteUrl"
} else {
    git remote set-url github $RemoteUrl
}

$gh = Get-Command gh -ErrorAction SilentlyContinue
if ($gh) {
    $auth = & gh auth status 2>&1 | Out-String
    if ($auth -match "Logged in") {
        & gh auth setup-git 2>$null | Out-Null
        Write-Host "  Using gh credentials for git push"
    } else {
        Write-Host "  gh is installed but not logged in. Run: gh auth login" -ForegroundColor Yellow
    }
}

git add -A
$status = git status --porcelain
if ($status) {
    Write-Host $status
    if ($DryRun) { Write-Host "DryRun: skip commit/push"; exit 0 }
    git commit -m $Message
} else {
    Write-Host "  Working tree clean."
}

if ($DryRun) { exit 0 }

if ($ForceMain) {
    Write-Host "WARNING: force-pushing HEAD to github/$Branch" -ForegroundColor Yellow
    git push -u github "HEAD:$Branch" --force
    if ($LASTEXITCODE -ne 0) {
        throw @"
git push to github failed (exit $LASTEXITCODE).

Fix auth, then re-run:
  winget install --id GitHub.cli -e
  gh auth login
  powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain
"@
    }
} else {
    git push -u github "HEAD:$Branch"
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Push rejected. Re-run with -ForceMain to replace GitHub main with this tip." -ForegroundColor Yellow
        exit 1
    }
}

if (-not $SkipTag -and $Tag) {
    git tag -f $Tag
    git push -f github $Tag
    if ($LASTEXITCODE -ne 0) { throw "git push tag failed (exit $LASTEXITCODE)" }
    Write-Host "  Tag $Tag pushed."
}

Write-Host ""
Write-Host "Done. https://github.com/Ayden0726/repairos"
Write-Host "Confirm tip: git ls-remote github HEAD"
