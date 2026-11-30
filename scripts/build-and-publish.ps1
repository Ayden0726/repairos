# Alias for go.ps1 without starting the API.
# Full path (update + GitHub + API + client):
#   powershell -ExecutionPolicy Bypass -File .\scripts\go.ps1
$ErrorActionPreference = "Stop"
& (Join-Path $PSScriptRoot "go.ps1") -SkipApi @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
