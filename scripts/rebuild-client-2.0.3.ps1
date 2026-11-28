# One command: Workshop OS 2.0.3 - Open Floor Setup.exe
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
