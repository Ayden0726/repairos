# Alias — Workshop OS one command. Prefer:
#   powershell -ExecutionPolicy Bypass -File .\scripts\go.ps1
$ErrorActionPreference = "Stop"
& (Join-Path $PSScriptRoot "go.ps1") @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
