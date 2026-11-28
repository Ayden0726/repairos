# Push Workshop OS v2 to GitHub (Ayden0726/repairos).
# Run on YOUR machine with GitHub auth (gh auth login or Git Credential Manager).
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1
#   powershell -ExecutionPolicy Bypass -File .\scripts\sync-to-github.ps1 -ForceMain -Tag v2.0.2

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

if (-not $Tag -and (Test-Path .\VERSION.json)) {
    $meta = Get-Content .\VERSION.json -Raw | ConvertFrom-Json
    $Tag = "v$($meta.version)"
    if (-not $Message) {
        $Message = "Workshop OS $($meta.version) - $($meta.codename): functional v2 client/server for TechBench NQ"
    }
}
if (-not $Message) { $Message = "Workshop OS v2 sync" }

Write-Host ""
Write-Host "Workshop OS v2 -> GitHub" -ForegroundColor Cyan
Write-Host "  Remote: $RemoteUrl"
Write-Host "  Branch: $Branch"
Write-Host "  Tag:    $Tag"
Write-Host ""

$remotes = @(git remote)
if ($remotes -notcontains "github") {
    git remote add github $RemoteUrl
} else {
    git remote set-url github $RemoteUrl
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
    if ($LASTEXITCODE -ne 0) { throw "git push to github failed (exit $LASTEXITCODE)" }
} else {
    git push -u github "HEAD:$Branch"
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Push rejected. Re-run with -ForceMain once you are sure you want to replace Repair OS 1.2.x with Workshop OS v2." -ForegroundColor Yellow
        exit 1
    }
}

if (-not $SkipTag -and $Tag) {
    git tag -f $Tag
    git push -f github $Tag
    if ($LASTEXITCODE -ne 0) { throw "git push tag failed (exit $LASTEXITCODE)" }
    Write-Host "Release workflow: https://github.com/Ayden0726/repairos/actions"
}

Write-Host ""
Write-Host "Done. https://github.com/Ayden0726/repairos"
Write-Host "Linux install: curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash"
