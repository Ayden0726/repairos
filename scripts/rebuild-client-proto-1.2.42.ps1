#Requires -Version 5.1
<#
.SYNOPSIS
  Build TechBench Lab PROTOTYPE Windows client (side-by-side with WorkshopOS).

.DESCRIPTION
  Same codebase as WorkshopOS release, but:
  - Exe: TechBenchLab.exe
  - Installer: TechBenchLab-Setup-<ver>.exe
  - Start menu / window title: TechBench Lab
  - Settings: %LOCALAPPDATA%\TechBenchLab\
  Does NOT push GitHub tags by default (prototype is local/side channel).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-proto-1.2.42.ps1

  # Zip only:
  powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-proto-1.2.42.ps1 -SkipInstaller
#>
param(
  [string]$Version = '1.2.42',
  [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$Root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $Root

Write-Host ''
Write-Host '=== TechBench Lab PROTOTYPE client build ===' -ForegroundColor Magenta
Write-Host ("  Root={0}" -f $Root)
Write-Host ("  Version={0}  Channel=Prototype" -f $Version)
Write-Host '  Names differ from WorkshopOS so both can sit on one PC.' -ForegroundColor DarkMagenta

$buildArgs = @(
  '-NoProfile', '-ExecutionPolicy', 'Bypass',
  '-File', (Join-Path $Root 'packaging\build-client.ps1'),
  '-Configuration', 'Release',
  '-Channel', 'Prototype',
  '-Version', $Version
)
if ($SkipInstaller) { $buildArgs += '-SkipInstaller' }

& powershell @buildArgs
if ($LASTEXITCODE -ne 0) { throw ("build-client.ps1 -Channel Prototype failed (exit {0})" -f $LASTEXITCODE) }

$builtZip = Join-Path $Root ("packaging\dist\TechBenchLab-Client-win-x64-v{0}.zip" -f $Version)
$setupExe = Join-Path $Root ("packaging\dist\TechBenchLab-Setup-{0}.exe" -f $Version)
if (-not (Test-Path $builtZip)) { throw ("Missing {0}" -f $builtZip) }

Write-Host ''
Write-Host ("OK — Proto zip:  {0}" -f $builtZip) -ForegroundColor Green
if (Test-Path $setupExe) {
  Write-Host ("OK — Proto Setup: {0}" -f $setupExe) -ForegroundColor Green
}
Write-Host 'Main release is still: WorkshopOS.Client.exe / WorkshopOS-Setup-*.exe' -ForegroundColor DarkCyan
Write-Host 'Prototype is:          TechBenchLab.exe / TechBenchLab-Setup-*.exe' -ForegroundColor Magenta
