# Alias — same as go.ps1 (update · GitHub · API · client).
$ErrorActionPreference = "Stop"
& (Join-Path $PSScriptRoot "go.ps1") @args
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
