# Alias for the full one-command path (pull, GitHub, start API, build Setup.exe).
# Prefer:
#   powershell -ExecutionPolicy Bypass -File .\scripts\do-everything.ps1

$ErrorActionPreference = "Stop"
& (Join-Path $PSScriptRoot "do-everything.ps1")
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
