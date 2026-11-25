@echo off
cd /d "%~dp0\.."
echo.
echo === TechBench Lab side-by-side client build (optional) ===
echo Same features as WorkshopOS 1.2.44 — different install names only.
echo Working directory: %CD%
echo Prefer: Developer PowerShell for VS 2022
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-client.ps1" -Configuration Release -Channel Prototype -Version 1.2.44
echo.
if errorlevel 1 (
  echo BUILD FAILED - no zip was created from a failed publish.
  echo Check packaging\out\logs\publish-last.log for XamlCompiler details.
  pause
  exit /b 1
)
echo.
echo Done. Output: packaging\dist\TechBenchLab-Client-win-x64-v1.2.44.zip
explorer "%CD%\packaging\dist"
pause
