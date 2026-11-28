# Build Workshop OS v2 named release artifacts (client + server notes).
# Run on Windows 11 with VS 2022 + .NET 8 (Inno Setup 6 optional).
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1 -SkipInstaller

param(
    [switch]$SkipInstaller,
    [switch]$SkipServer,
    [string]$Version = "",
    [string]$Codename = ""
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

$versionFile = Join-Path $Root "VERSION.json"
if ((-not $Version -or -not $Codename) -and (Test-Path $versionFile)) {
    $meta = Get-Content $versionFile -Raw | ConvertFrom-Json
    if (-not $Version) { $Version = [string]$meta.version }
    if (-not $Codename) { $Codename = [string]$meta.codename }
}
if (-not $Version) { $Version = "2.0.4" }
if (-not $Codename) { $Codename = "Clean Start" }

Write-Host ""
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Workshop OS $Version - $Codename  (release build)"
Write-Host "============================================================"
Write-Host ""

$clientArgs = @(
    "-ExecutionPolicy", "Bypass",
    "-File", (Join-Path $Root "packaging\build-client.ps1"),
    "-Configuration", "Release",
    "-Version", $Version,
    "-Codename", $Codename
)
if ($SkipInstaller) { $clientArgs += "-SkipInstaller" }

powershell @clientArgs
if ($LASTEXITCODE -ne 0) { throw "Client build failed." }

if (-not $SkipServer) {
    Write-Host ""
    Write-Host "Packing server bundle..." -ForegroundColor Cyan
    powershell -ExecutionPolicy Bypass -File (Join-Path $Root "scripts\publish-server.ps1") -Version $Version -Codename $Codename
}

Write-Host ""
Write-Host "Release artifacts in packaging\dist\:" -ForegroundColor Green
Get-ChildItem (Join-Path $Root "packaging\dist") -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host ("  " + $_.Name)
}
Write-Host ""
Write-Host "Publish to GitHub:"
Write-Host "  1. Commit + push main"
Write-Host "  2. git tag v$Version && git push origin v$Version"
Write-Host "  3. Upload Setup.exe from this PC onto the GitHub Release if CI skipped Inno"
Write-Host "  4. Or: .\scripts\sync-to-github.ps1 -Tag v$Version"
Write-Host ""
