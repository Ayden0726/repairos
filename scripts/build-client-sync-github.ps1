param(
    [switch]$ForceMain,
    [switch]$DryRun,
    [switch]$SkipSync,
    [switch]$AllowSync,
    [string]$Message = ""
)

# Downloads latest Workshop OS from GitHub (Ayden0726/repairos), rebuilds the Windows client,
# then optionally syncs. Defaults to SkipSync so a rebuild never force-pushes stale local code.

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

$GithubUrl = "https://github.com/Ayden0726/repairos.git"
$GithubRemote = "github"

Write-Host ""
Write-Host "Workshop OS - download GitHub + build client" -ForegroundColor Cyan
Write-Host "  Repo:     $Root"
Write-Host "  Source:   $GithubUrl"
Write-Host ""

# Kill any running client so packaging\out\client\ files are not locked
Get-Process WorkshopOS.Client -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-Process dotnet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

Write-Host "==> [0/3] Download latest from GitHub" -ForegroundColor Cyan

$remotes = @(git remote)
if ($remotes -notcontains $GithubRemote) {
    git remote add $GithubRemote $GithubUrl
    Write-Host "  Added remote '$GithubRemote' -> $GithubUrl"
}
else {
    git remote set-url $GithubRemote $GithubUrl
    Write-Host "  Using remote '$GithubRemote' -> $GithubUrl"
}

$beforeSha = (git rev-parse HEAD).Trim()
$beforeMsg = (git log -1 --pretty=%s).Trim()
Write-Host "  Local BEFORE: $beforeSha"
Write-Host "               $beforeMsg"

git fetch $GithubRemote --prune
if ($LASTEXITCODE -ne 0) { throw "git fetch $GithubRemote failed. Check network / GitHub auth." }

$remoteRef = "${GithubRemote}/main"
$remoteSha = (git rev-parse $remoteRef).Trim()
$remoteMsg = (git log -1 --pretty=%s $remoteRef).Trim()
Write-Host "  GitHub main:  $remoteSha"
Write-Host "               $remoteMsg"

$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($ForceMain -or $branch -eq "main" -or $branch -eq "HEAD") {
    if ($branch -ne "main") {
        Write-Host "  Checking out main..." -ForegroundColor Yellow
        git checkout -B main $remoteRef
        if ($LASTEXITCODE -ne 0) { throw "git checkout main failed." }
    }
    else {
        # Hard-reset to GitHub tip so diverged local / wrong origin cannot block download.
        git reset --hard $remoteRef
        if ($LASTEXITCODE -ne 0) { throw "git reset --hard $remoteRef failed." }
    }
}
else {
    throw "On branch '$branch' (not main). Re-run with -ForceMain to download GitHub main."
}

$afterSha = (git rev-parse HEAD).Trim()
$afterMsg = (git log -1 --pretty=%s).Trim()

if ($beforeSha -eq $afterSha) {
    Write-Host "  No new commits (already at GitHub tip)." -ForegroundColor Yellow
}
else {
    $stat = git diff --shortstat "$beforeSha..$afterSha" 2>$null
    Write-Host "  DOWNLOADED new code:" -ForegroundColor Green
    Write-Host "    $beforeSha -> $afterSha" -ForegroundColor Green
    if ($stat) { Write-Host "    $stat" -ForegroundColor Green }
}

Write-Host "  Building from HEAD: $afterSha" -ForegroundColor Green
Write-Host "  Message: $afterMsg" -ForegroundColor Green

# Prove the connect-screen fix / version landed before spending minutes on a rebuild.
$versionPath = Join-Path $Root "VERSION.json"
if (-not (Test-Path $versionPath)) { throw "VERSION.json missing after download." }
$version = (Get-Content $versionPath -Raw | ConvertFrom-Json).version
Write-Host "  VERSION.json: $version"
if ($version -ne "3.1.2") {
    Write-Host "  WARNING: expected Workshop OS 3.1.2 on GitHub tip; got $version" -ForegroundColor Yellow
}

$xaml = Join-Path $Root "apps\windows-client\WorkshopOS.Client\Views\ServerConnectPage.xaml"
$xamlText = Get-Content $xaml -Raw
if ($xamlText -notmatch 'Text="\{Binding VersionLabel') {
    throw "ServerConnectPage.xaml still lacks Binding VersionLabel - download did not get the connect-screen fix."
}
if ($xamlText -match 'Text="\{x:Bind ViewModel\.VersionLabel') {
    throw "ServerConnectPage.xaml still has x:Bind VersionLabel - refusing to rebuild a broken tree."
}
Write-Host "  Connect-screen Binding fix: OK" -ForegroundColor Green
Write-Host ""

Write-Host "==> [1/3] Rebuild Windows client" -ForegroundColor Cyan
& powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\rebuild-client-only.ps1")
if ($LASTEXITCODE -ne 0) { throw "Client rebuild failed." }

Write-Host "  Client output: packaging\out\client\WorkshopOS.Client.exe" -ForegroundColor Green
Write-Host ""

# Sync is opt-in. Old notepad builds used -ForceMain and could overwrite GitHub with stale local.
$doSync = $AllowSync -and -not $SkipSync
if ($doSync) {
    Write-Host "==> [2/3] Sync GitHub" -ForegroundColor Cyan

    $syncScript = Join-Path $Root "scripts\sync-to-github.ps1"
    $syncArgs = @()

    if ($ForceMain) { $syncArgs += "-ForceMain" }
    if ($DryRun) { $syncArgs += "-DryRun" }
    if ($Message -and $Message.Trim().Length -gt 0) {
        $syncArgs += "-Message"
        $syncArgs += $Message
    }

    & powershell -ExecutionPolicy Bypass -File $syncScript @syncArgs
    if ($LASTEXITCODE -ne 0) { throw "GitHub sync failed." }
}
else {
    Write-Host "==> [2/3] Sync skipped (download+build only). Pass -AllowSync to push." -ForegroundColor Yellow
}

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "  Client: $Root\packaging\out\client\WorkshopOS.Client.exe"
Write-Host "  Built from: $afterSha - $afterMsg"
Write-Host "  Version: $version"
Write-Host "  GitHub: https://github.com/Ayden0726/repairos"
