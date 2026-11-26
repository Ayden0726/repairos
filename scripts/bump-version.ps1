# Bump Workshop OS to a new named release and sync pins.
#   powershell -ExecutionPolicy Bypass -File .\scripts\bump-version.ps1 -Version 2.0.2 -Codename "Counter Calm"
#
# Updates VERSION.json, package.json pins, WinUI ClientBrand + csproj, Inno default,
# and writes scripts\rebuild-client-<version>.ps1 plus a CHANGELOG stub.

param(
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$Codename,
    [string]$Released = (Get-Date -Format "yyyy-MM-dd")
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")

$versionJson = @{
    product = "Workshop OS"
    majorLine = "v2"
    version = $Version
    codename = $Codename
    released = $Released
    notes = "Named release line for TechBench NQ. Each update gets a version number and a short codename so you can install, compare, and roll back from GitHub Releases."
} | ConvertTo-Json
Set-Content -Path (Join-Path $Root "VERSION.json") -Value $versionJson -Encoding UTF8

function Set-JsonVersion([string]$path) {
    if (-not (Test-Path $path)) { return }
    $raw = Get-Content $path -Raw | ConvertFrom-Json
    $raw.version = $Version
    ($raw | ConvertTo-Json -Depth 20) | Set-Content $path -Encoding UTF8
}
Set-JsonVersion (Join-Path $Root "package.json")
Set-JsonVersion (Join-Path $Root "server\package.json")

$brand = Join-Path $Root "apps\windows-client\WorkshopOS.Client\Services\ClientBrand.cs"
if (Test-Path $brand) {
    $text = Get-Content $brand -Raw
    $text = [regex]::Replace($text, 'public const string Version = "[^"]+";', "public const string Version = `"$Version`";")
    $text = [regex]::Replace($text, 'public const string Codename = "[^"]+";', "public const string Codename = `"$Codename`";")
    Set-Content $brand $text -Encoding UTF8 -NoNewline
}

$csproj = Join-Path $Root "apps\windows-client\WorkshopOS.Client\WorkshopOS.Client.csproj"
if (Test-Path $csproj) {
    $text = Get-Content $csproj -Raw
    $text = [regex]::Replace($text, '<Version>[^<]+</Version>', "<Version>$Version</Version>")
    $text = [regex]::Replace($text, '<InformationalVersion>[^<]+</InformationalVersion>', "<InformationalVersion>$Version — $Codename</InformationalVersion>")
    Set-Content $csproj $text -Encoding UTF8 -NoNewline
}

$iss = Join-Path $Root "packaging\WorkshopOS-Setup.iss"
if (Test-Path $iss) {
    $text = Get-Content $iss -Raw
    $text = [regex]::Replace($text, '#define MyAppVersion "[^"]+"', "#define MyAppVersion `"$Version`"")
    Set-Content $iss $text -Encoding UTF8 -NoNewline
}

$safe = ($Codename -replace '[^\w\-]+', '-')
$rebuild = Join-Path $Root "scripts\rebuild-client-$Version.ps1"
@"
# Named release build: Workshop OS $Version — $Codename
`$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent `$PSScriptRoot)
Write-Host "Building Workshop OS $Version — $Codename (client)" -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -Configuration Release -Version $Version -Codename "$Codename"
Write-Host "Also pack the server: powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
"@ | Set-Content $rebuild -Encoding UTF8

$changelog = Join-Path $Root "CHANGELOG.md"
$stub = @"
## $Version — $Codename ($Released)

- Describe the changes in this named release.
- API / client version ``$Version``.

"@
if (Test-Path $changelog) {
    $existing = Get-Content $changelog -Raw
    if ($existing -notmatch [regex]::Escape("## $Version —")) {
        if ($existing -match '^# Changelog\s*\r?\n') {
            $updated = $existing -replace '(# Changelog\s*\r?\n)', "`$1`n$stub"
        } else {
            $updated = "# Changelog`n`n$stub`n$existing"
        }
        Set-Content $changelog $updated -Encoding UTF8
    }
} else {
    Set-Content $changelog "# Changelog`n`n$stub" -Encoding UTF8
}

Write-Host "Bumped to $Version — $Codename" -ForegroundColor Green
Write-Host "Build client: powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-$Version.ps1"
Write-Host "Pack server:  powershell -ExecutionPolicy Bypass -File .\scripts\publish-server.ps1"
Write-Host "Tag release:  git tag v$Version && git push origin v$Version"
