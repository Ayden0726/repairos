# Alias: build Windows client + push/update GitHub (Ayden0726/repairos).
# Prefer the explicit name:
#   powershell -ExecutionPolicy Bypass -File .\scripts\build-and-publish.ps1
#
# Full path (also starts API): do-everything.ps1

$ErrorActionPreference = "Stop"
& (Join-Path $PSScriptRoot "build-and-publish.ps1") @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
