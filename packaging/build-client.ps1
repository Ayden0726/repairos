# Build the native WinUI 3 Workshop OS Windows client (unpackaged win-x64).
# Run on Windows 11 with Visual Studio 2022 + Windows App SDK / .NET 8 Desktop workload.
#
#   powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1
#   powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -SkipInstaller

param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipInstaller,
    [string]$Version = "2.0.0"
)

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
$Proj = Join-Path $Root "apps\windows-client\WorkshopOS.Client\WorkshopOS.Client.csproj"
$PublishDir = Join-Path $Root "packaging\out\client"
$DistDir = Join-Path $Root "packaging\dist"
$LogDir = Join-Path $Root "packaging\out\logs"
$PublishLog = Join-Path $LogDir "publish-last.log"

New-Item -ItemType Directory -Force -Path $PublishDir, $DistDir, $LogDir | Out-Null
if (Test-Path $PublishDir) { Get-ChildItem $PublishDir -Force | Remove-Item -Recurse -Force }

Write-Host "Workshop OS WinUI client $Version" -ForegroundColor Cyan
Write-Host "  Project: $Proj"
Write-Host "  Output:  $PublishDir"

$publishArgs = @(
    "publish", $Proj,
    "-c", $Configuration,
    "-r", "win-x64",
    "--self-contained", "true",
    "-p:Platform=x64",
    "-p:WindowsPackageType=None",
    "-p:PublishReadyToRun=true",
    "-p:Version=$Version",
    "-p:InformationalVersion=$Version",
    "-o", $PublishDir
)

& dotnet @publishArgs 2>&1 | Tee-Object -FilePath $PublishLog
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed. See $PublishLog" }

$exe = Join-Path $PublishDir "WorkshopOS.Client.exe"
if (-not (Test-Path $exe)) { throw "WorkshopOS.Client.exe was not produced." }

$zip = Join-Path $DistDir "WorkshopOS-Client-win-x64-v$Version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $PublishDir "*") -DestinationPath $zip -Force
Write-Host "Zip: $zip" -ForegroundColor Green

if (-not $SkipInstaller) {
    $iscc = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1

    if (-not $iscc) {
        Write-Host "Inno Setup 6 not found. Zip client is ready; install Inno Setup to build WorkshopOS-Setup-$Version.exe." -ForegroundColor Yellow
    }
    else {
        $iss = Join-Path $Root "packaging\WorkshopOS-Setup.iss"
        & $iscc /DMyAppVersion=$Version "/DPublishDir=$PublishDir" "/DDistDir=$DistDir" $iss
        if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed." }
        Write-Host "Installer: $(Join-Path $DistDir "WorkshopOS-Setup-$Version.exe")" -ForegroundColor Green
    }
}

Write-Host ""
Write-Host "Next: start the workshop API (npm run dev or docker compose up -d --build),"
Write-Host "run WorkshopOS.Client.exe, enter the server address, create the owner account."
