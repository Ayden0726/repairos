# One-shot Windows server install for Workshop OS v2 (Node + deps). Does not start Docker.
# Prefer scripts\start-server-windows.ps1 for day-to-day use.
#
#   powershell -ExecutionPolicy Bypass -File .\scripts\install-server-windows.ps1

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $Root

function Refresh-Path {
    $machine = [System.Environment]::GetEnvironmentVariable("Path", "Machine")
    $user = [System.Environment]::GetEnvironmentVariable("Path", "User")
    $env:Path = "$machine;$user"
}

Refresh-Path
if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
    Write-Host "Installing Node.js LTS..." -ForegroundColor Yellow
    winget install --id OpenJS.NodeJS.LTS -e --accept-package-agreements --accept-source-agreements
    Refresh-Path
}

if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
    throw "npm still not on PATH. Open a new PowerShell and re-run."
}

npm install
Write-Host "Server dependencies installed." -ForegroundColor Green
Write-Host "Start with:  powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1"
Write-Host "Or Docker:   copy .env.example .env  then  docker compose up -d --build"
