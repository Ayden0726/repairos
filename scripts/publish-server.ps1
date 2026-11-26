# Pack Workshop OS v2 server bundle on Windows (uses tar if available, else zip).
#   powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1

param(
    [string]$Version = "",
    [string]$Codename = ""
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
$versionFile = Join-Path $Root "VERSION.json"
if ((-not $Version -or -not $Codename) -and (Test-Path $versionFile)) {
    $meta = Get-Content $versionFile -Raw | ConvertFrom-Json
    if (-not $Version) { $Version = [string]$meta.version }
    if (-not $Codename) { $Codename = [string]$meta.codename }
}
if (-not $Version) { $Version = "2.0.1" }
if (-not $Codename) { $Codename = "Fresh Bench" }

$safe = ($Codename.ToLowerInvariant() -replace '[^a-z0-9]+', '-').Trim('-')
$Out = Join-Path $Root "packaging\dist"
$Staging = Join-Path $Out "staging"
$BundleName = "WorkshopOS-Server-v$Version-$safe"
$Bundle = Join-Path $Staging $BundleName

New-Item -ItemType Directory -Force -Path $Out | Out-Null
if (Test-Path $Staging) { Remove-Item $Staging -Recurse -Force }
New-Item -ItemType Directory -Force -Path $Bundle | Out-Null

$copy = @(
    "server", "packages", "scripts", "docs",
    "package.json", "package-lock.json", "docker-compose.yml", "Dockerfile",
    ".dockerignore", ".env.example", "VERSION.json", "README.md", "CHANGELOG.md"
)
foreach ($item in $copy) {
    $src = Join-Path $Root $item
    if (Test-Path $src) {
        Copy-Item $src -Destination $Bundle -Recurse -Force
    }
}

$notes = @"
Workshop OS Server v$Version — $Codename

Single PC:  powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
Docker:     copy .env.example .env ; docker compose up -d --build
Health:     http://127.0.0.1:4781/health
"@
Set-Content -Path (Join-Path $Bundle "README-SERVER.txt") -Value $notes -Encoding UTF8
Set-Content -Path (Join-Path $Out "RELEASE-SERVER-v$Version-$safe.txt") -Value $notes -Encoding UTF8

$archive = Join-Path $Out "$BundleName.zip"
if (Test-Path $archive) { Remove-Item $archive -Force }
Compress-Archive -Path $Bundle -DestinationPath $archive -Force
Remove-Item $Staging -Recurse -Force
Write-Host "Server bundle: $archive" -ForegroundColor Green
