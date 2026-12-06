# Build the native WinUI 3 Workshop OS Windows client (unpackaged win-x64).
# Run on Windows 11 with Visual Studio 2022 + Windows App SDK / .NET 8 Desktop workload.
#
#   powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1
#   powershell -ExecutionPolicy Bypass -File .\packaging\build-client.ps1 -SkipInstaller

param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$SkipInstaller,
    [string]$Version = "",
    [string]$Codename = ""
)

if (-not $Version -or -not $Codename) {
    $versionFile = Join-Path (Resolve-Path (Join-Path $PSScriptRoot "..")) "VERSION.json"
    if (Test-Path $versionFile) {
        $meta = Get-Content $versionFile -Raw | ConvertFrom-Json
        if (-not $Version) { $Version = [string]$meta.version }
        if (-not $Codename) { $Codename = [string]$meta.codename }
    }
}
if (-not $Version) { $Version = "2.0.5" }
if (-not $Codename) { $Codename = "Ticket Deck" }

$ErrorActionPreference = "Stop"
$Root = Resolve-Path (Join-Path $PSScriptRoot "..")
$Proj = Join-Path $Root "apps\windows-client\WorkshopOS.Client\WorkshopOS.Client.csproj"
$PublishDir = Join-Path $Root "packaging\out\client"
$DistDir = Join-Path $Root "packaging\dist"
$LogDir = Join-Path $Root "packaging\out\logs"
$PublishLog = Join-Path $LogDir "publish-last.log"

# Refresh PATH so winget-installed SDKs are visible in this shell
$env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" +
            [System.Environment]::GetEnvironmentVariable("Path", "User")

if (-not (Test-Path $Proj)) {
    throw "Client project missing: $Proj - are you in WorkshopOS repo root?"
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw @"
dotnet not found on PATH.

Install .NET 8 SDK + Visual Studio 2022 Desktop development with C#:
  winget install --id Microsoft.DotNet.SDK.8 -e
  winget install --id Microsoft.VisualStudio.2022.Community --override "--add Microsoft.VisualStudio.Workload.ManagedDesktop --includeRecommended --passive"

Then open a NEW PowerShell and re-run this script.
"@
}

New-Item -ItemType Directory -Force -Path $PublishDir, $DistDir, $LogDir | Out-Null
if (Test-Path $PublishDir) { Get-ChildItem $PublishDir -Force | Remove-Item -Recurse -Force }

$Label = "$Version - $Codename"
Write-Host "Workshop OS WinUI client $Label" -ForegroundColor Cyan
Write-Host "  Project: $Proj"
Write-Host "  Output:  $PublishDir"
Write-Host "  dotnet:  $($dotnet.Source)"

$publishArgs = @(
    "publish", $Proj,
    "-c", $Configuration,
    "-r", "win-x64",
    "--self-contained", "true",
    "-p:Platform=x64",
    "-p:WindowsPackageType=None",
    "-p:PublishReadyToRun=true",
    "-p:Version=$Version",
    "-p:InformationalVersion=$Label",
    "-o", $PublishDir
)

& dotnet @publishArgs 2>&1 | Tee-Object -FilePath $PublishLog
if ($LASTEXITCODE -ne 0) {
    Write-Host ""
    Write-Host "---- XAML / build errors (tail) ----" -ForegroundColor Yellow
    if (Test-Path $PublishLog) {
        Get-Content $PublishLog | Select-String -Pattern "error |: error|XamlCompiler|error MC" | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
    }
    $xamlOut = Get-ChildItem -Path (Join-Path $Root "apps\windows-client") -Recurse -Filter "output.json" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 3
    foreach ($f in $xamlOut) {
        Write-Host "XamlCompiler output: $($f.FullName)" -ForegroundColor Yellow
        try {
            $raw = Get-Content $f.FullName -Raw -ErrorAction Stop
            if ([string]::IsNullOrWhiteSpace($raw)) {
                Write-Host "(empty output.json)" -ForegroundColor Yellow
                continue
            }
            # Always dump a readable slice — WinAppSDK 1.6 often hides structured Errors.
            $slice = if ($raw.Length -gt 6000) { $raw.Substring(0, 6000) + "`n... (truncated)" } else { $raw }
            Write-Host $slice -ForegroundColor Red
            try {
                $json = $raw | ConvertFrom-Json
                if ($json.PSObject.Properties.Name -contains "Errors" -and $json.Errors) {
                    $json.Errors | ForEach-Object { Write-Host ("Error: " + ($_ | ConvertTo-Json -Compress -Depth 6)) -ForegroundColor Red }
                }
                if ($json.PSObject.Properties.Name -contains "CodeGenErrors" -and $json.CodeGenErrors) {
                    $json.CodeGenErrors | ForEach-Object { Write-Host ("CodeGen: " + ($_ | ConvertTo-Json -Compress -Depth 6)) -ForegroundColor Red }
                }
            } catch { }
        } catch {
            Write-Host "Could not read $($f.FullName): $_" -ForegroundColor Yellow
        }
    }
    $xamlIn = Get-ChildItem -Path (Join-Path $Root "apps\windows-client") -Recurse -Filter "input.json" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($xamlIn) {
        Write-Host "XamlCompiler input: $($xamlIn.FullName)" -ForegroundColor Yellow
    }
    throw @"
dotnet publish failed. See $PublishLog

Common fix on a fresh PC:
  winget install --id Microsoft.DotNet.SDK.8 -e
  winget install --id Microsoft.VisualStudio.2022.Community --override "--add Microsoft.VisualStudio.Workload.ManagedDesktop --includeRecommended --passive"
Then open a NEW PowerShell and re-run.
"@
}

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

$notes = Join-Path $DistDir "RELEASE-$Version-$($Codename -replace '[^\w\-]+','-').txt"
@"
Workshop OS $Label
Built: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
Client zip: WorkshopOS-Client-win-x64-v$Version.zip
Installer: WorkshopOS-Setup-$Version.exe (when Inno Setup is present)

Start the API on the host PC:
  powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1

Then open the client, tap Use this PC, and finish the owner setup wizard (no default password).
"@ | Set-Content -Path $notes -Encoding UTF8
Write-Host "Notes: $notes" -ForegroundColor Green
Write-Host ""
Write-Host "Next: scripts\start-server-windows.ps1  then open WorkshopOS.Client.exe"
