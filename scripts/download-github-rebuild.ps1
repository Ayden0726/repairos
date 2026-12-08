# One-shot: hard-reset WorkshopOS to GitHub main, then rebuild the Windows client.
# Does NOT push anything. Safe when local is stale or origin points at the wrong remote.
#
#   cd $env:USERPROFILE\WorkshopOS
#   powershell -ExecutionPolicy Bypass -File .\scripts\download-github-rebuild.ps1
#
# If this script is missing locally, paste the body of build-client-sync-github.ps1
# from GitHub, or run the bootstrap block from the agent chat.

$ErrorActionPreference = "Stop"
& powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "build-client-sync-github.ps1") -ForceMain -SkipSync
exit $LASTEXITCODE
