# Wipe local Workshop OS data so the next API start has no owner (setup wizard).
# Stop the API first. Does not touch Docker named volumes — use docker compose down -v for that.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$targets = @(
    (Join-Path $root "data\pglite"),
    (Join-Path $root "server\data\pglite")
)
foreach ($path in $targets) {
    if (Test-Path $path) {
        Remove-Item -Recurse -Force $path
        Write-Host "Removed $path"
    } else {
        Write-Host "Skip (missing): $path"
    }
}
Write-Host "Done. Start the API, then in Workshop OS press Use this PC."
