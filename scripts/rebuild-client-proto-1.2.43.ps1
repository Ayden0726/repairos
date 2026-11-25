#Requires -Version 5.1
<#
.SYNOPSIS
  Optional TechBench Lab packaging (same 1.2.43 features, different install names).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-proto-1.2.43.ps1
#>
param(
  [string]$Version = '1.2.43',
  [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$Root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $Root

Write-Host ''
Write-Host '=== TechBench Lab side-by-side build (features = main 1.2.43) ===' -ForegroundColor Magenta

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
if (-not (Test-Path $builtZip)) { throw ("Missing {0}" -f $builtZip) }
Write-Host ("OK — {0}" -f $builtZip) -ForegroundColor Green
Write-Host 'Prefer main WorkshopOS for shop use; Lab is only for a second install name.' -ForegroundColor DarkCyan
