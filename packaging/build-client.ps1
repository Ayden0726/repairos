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

# WinAppSDK 1.8 XamlCompiler.exe has a resource-name bug that surfaces as WMC9999
# ("ErrorMessages.resources") on non-en-US Windows when using dotnet/Core MSBuild.
# Prefer Visual Studio's full-framework MSBuild (in-process compiler) and force en-US.
try {
    $en = [System.Globalization.CultureInfo]::GetCultureInfo("en-US")
    [System.Globalization.CultureInfo]::DefaultThreadCurrentCulture = $en
    [System.Globalization.CultureInfo]::DefaultThreadCurrentUICulture = $en
    [System.Threading.Thread]::CurrentThread.CurrentCulture = $en
    [System.Threading.Thread]::CurrentThread.CurrentUICulture = $en
} catch { }
$env:DOTNET_CLI_UI_LANGUAGE = "en-US"
$env:LANG = "en-US"
$env:LC_ALL = "en-US"

function Find-VsMsBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) { return $null }
    $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" 2>$null |
        Select-Object -First 1
    if ($found -and (Test-Path $found)) { return $found }
    return $null
}

$msbuild = Find-VsMsBuild
if ($msbuild) {
    Write-Host "  msbuild: $msbuild (preferred - avoids XamlCompiler.exe WMC9999)" -ForegroundColor DarkGray
} else {
    Write-Host "  msbuild: not found - falling back to dotnet publish" -ForegroundColor Yellow
}

# Clean stale WinAppSDK obj artifacts so XamlCompiler runs cleanly
$objDir = Join-Path $Root "apps\windows-client\WorkshopOS.Client\obj"
if (Test-Path $objDir) {
    Write-Host "Cleaning previous client obj/ ..." -ForegroundColor DarkGray
    Remove-Item -Recurse -Force $objDir -ErrorAction SilentlyContinue
}

$publishOk = $false
if ($msbuild) {
    $publishDirMsbuild = $PublishDir
    if (-not $publishDirMsbuild.EndsWith("\") -and -not $publishDirMsbuild.EndsWith("/")) {
        $publishDirMsbuild = $publishDirMsbuild + "\"
    }
    $msbArgs = @(
        $Proj,
        "/restore",
        "/t:Publish",
        "/p:Configuration=$Configuration",
        "/p:Platform=x64",
        "/p:RuntimeIdentifier=win-x64",
        "/p:TargetFramework=net8.0-windows10.0.19041.0",
        "/p:SelfContained=true",
        "/p:WindowsPackageType=None",
        "/p:PublishReadyToRun=true",
        "/p:Version=$Version",
        "/p:InformationalVersion=$Label",
        "/p:PublishDir=$publishDirMsbuild",
        "/v:m",
        "/nologo"
    )
    Write-Host "Publishing via Visual Studio MSBuild ..." -ForegroundColor Cyan
    & $msbuild @msbArgs 2>&1 | Tee-Object -FilePath $PublishLog
    if ($LASTEXITCODE -eq 0) { $publishOk = $true }
}

if (-not $publishOk) {
    # Only fall back to dotnet when MSBuild is missing. If MSBuild already reported
    # real XAML/C# errors, a dotnet retry just masks them behind WMC9999 on en-AU.
    $msbuildHadRealErrors = $false
    if ($msbuild -and (Test-Path $PublishLog)) {
        $msbuildHadRealErrors = $null -ne (Get-Content $PublishLog -ErrorAction SilentlyContinue |
            Select-String -Pattern "error WMC|error CS|error MC|: error ")
    }
    if ($msbuild -and $msbuildHadRealErrors) {
        Write-Host "MSBuild reported compile errors; skipping dotnet fallback." -ForegroundColor Yellow
    }
    else {
        if ($msbuild) {
            Write-Host "MSBuild publish failed or incomplete; retrying with dotnet publish ..." -ForegroundColor Yellow
        }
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
        if ($LASTEXITCODE -eq 0) { $publishOk = $true }
    }
}

if (-not $publishOk) {
    Write-Host ""
    Write-Host "---- XAML / build errors ----" -ForegroundColor Yellow
    if (Test-Path $PublishLog) {
        Get-Content $PublishLog | Select-String -Pattern "error |: error|XamlCompiler|error MC|error WMC" | Select-Object -Last 60 | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    }
    $errLog = Join-Path $LogDir "xaml-errors.json"
    $xamlOut = Get-ChildItem -Path (Join-Path $Root "apps\windows-client") -Recurse -Filter "output.json" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 3
    foreach ($f in $xamlOut) {
        Write-Host "XamlCompiler output: $($f.FullName)" -ForegroundColor Yellow
        try {
            $raw = Get-Content $f.FullName -Raw -ErrorAction Stop
            if ([string]::IsNullOrWhiteSpace($raw)) { continue }
            $json = $raw | ConvertFrom-Json
            $payload = [ordered]@{
                Source = $f.FullName
                Errors = $json.Errors
                CodeGenErrors = $json.CodeGenErrors
                GeneratedCount = @($json.GeneratedXamlFiles).Count
            }
            ($payload | ConvertTo-Json -Depth 12) | Set-Content -Path $errLog -Encoding UTF8
            if ($json.Errors) {
                $json.Errors | ForEach-Object { Write-Host ("XAML: " + ($_ | ConvertTo-Json -Compress -Depth 8)) -ForegroundColor Red }
            }
            if ($json.CodeGenErrors) {
                $json.CodeGenErrors | ForEach-Object { Write-Host ("CodeGen: " + ($_ | ConvertTo-Json -Compress -Depth 8)) -ForegroundColor Red }
            }
            if (-not $json.Errors -and -not $json.CodeGenErrors) {
                Write-Host "No Errors/CodeGenErrors in output.json - see $PublishLog for WMC error lines (WinAppSDK 1.8+)." -ForegroundColor Yellow
            }
        } catch {
            Write-Host "Could not parse $($f.FullName): $_" -ForegroundColor Yellow
        }
    }
    throw @"
dotnet publish failed. See $PublishLog
Structured XAML dump: $errLog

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
