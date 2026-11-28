﻿# One command: Workshop OS 2.0.2 - Shop Ready Setup.exe
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild-client-2.0.2.ps1
$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)
powershell -ExecutionPolicy Bypass -File .\scripts\build-setup.ps1
