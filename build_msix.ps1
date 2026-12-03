<#
.SYNOPSIS
    Builds and packages WiringSim v1.4.1.0 as an unsigned x64 MSIX package
    ready for submission to Microsoft Partner Center (Microsoft Store signs it).
#>
[CmdletBinding()]
param(
    [string]$Version = "1.4.1.0",
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$projectPath = Join-Path $repoRoot "WiringSim\WiringSim.csproj"
$packagingDir = Join-Path $repoRoot "Packaging"
$manifestPath = Join-Path $packagingDir "AppxManifest.xml"
$assetsSourceDir = Join-Path $packagingDir "Assets"
$assetGeneratorScript = Join-Path $packagingDir "generate_assets.ps1"
$publishDir = Join-Path $repoRoot "publish_msix"
$outputMsix = Join-Path $repoRoot "WiringSim_${Version}_x64.msix"
$localToolsDir = Join-Path $repoRoot ".tools\sdk-buildtools"

function Find-MakeAppx {
    # 1. Windows 10/11 SDK standard locations (prefer newest SDK x64)
    $kitRoots = @(
        "C:\Program Files (x86)\Windows Kits\10\bin",
        "C:\Program Files\Windows Kits\10\bin"
    )
    foreach ($root in $kitRoots) {
        if (Test-Path $root) {
            $candidates = Get-ChildItem -Path $root -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
                Sort-Object { [version]$_.Name } -Descending
            foreach ($verDir in $candidates) {
                foreach ($arch in @("x64", "x86")) {
                    $exe = Join-Path $verDir.FullName "$arch\makeappx.exe"
                    if (Test-Path $exe) { return $exe }
                }
            }
            $direct = Join-Path $root "x64\makeappx.exe"
            if (Test-Path $direct) { return $direct }
        }
    }

    # 2. PATH
    $cmd = Get-Command makeappx.exe -ErrorAction SilentlyContinue
    if ($cmd -and (Test-Path $cmd.Source)) {
        return $cmd.Source
    }

    # 3. NuGet global cache or local .tools fallback (official Microsoft.Windows.SDK.BuildTools)
    $searchDirs = @(
        (Join-Path $env:USERPROFILE ".nuget\packages\microsoft.windows.sdk.buildtools"),
        $localToolsDir
    )
    foreach ($dir in $searchDirs) {
        if (Test-Path $dir) {
            $found = Get-ChildItem -Path $dir -Recurse -Filter "makeappx.exe" -ErrorAction SilentlyContinue |
                Where-Object { $_.DirectoryName -match '\\x64$' } |
                Sort-Object FullName -Descending |
                Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }

    return $null
}

function Install-SdkBuildToolsFallback {
    Write-Host "makeappx.exe not found in Windows SDK; downloading official Microsoft.Windows.SDK.BuildTools NuGet package..." -ForegroundColor Yellow

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $pkgVersion = "10.0.26100.1742"
    $nupkgUrl = "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.buildtools/$pkgVersion/microsoft.windows.sdk.buildtools.$pkgVersion.nupkg"
    $tempZip = Join-Path $env:TEMP "Microsoft.Windows.SDK.BuildTools.$pkgVersion.zip"

    New-Item -ItemType Directory -Path $localToolsDir -Force | Out-Null
    Invoke-WebRequest -Uri $nupkgUrl -OutFile $tempZip -UseBasicParsing

    try {
        $extractDir = Join-Path $localToolsDir $pkgVersion
        if (Test-Path $extractDir) {
            Remove-Item -Path $extractDir -Recurse -Force
        }
        [System.IO.Compression.ZipFile]::ExtractToDirectory($tempZip, $extractDir)
    } finally {
        if (Test-Path $tempZip) {
            Remove-Item -Path $tempZip -Force -ErrorAction SilentlyContinue
        }
    }

    $exe = Find-MakeAppx
    if (-not $exe) {
        throw "Failed to locate makeappx.exe after downloading Microsoft.Windows.SDK.BuildTools."
    }
    return $exe
}

Write-Host "=== WiringSim v$Version MSIX Packaging Pipeline ===" -ForegroundColor Cyan

# Step 1: Verify manifest and Store visual assets
if (-not (Test-Path $manifestPath)) {
    throw "AppxManifest.xml not found at: $manifestPath"
}

$requiredAssets = @(
    "StoreLogo.png",
    "Square44x44Logo.png",
    "Square150x150Logo.png",
    "Wide310x150Logo.png"
)
$missingAsset = $requiredAssets | Where-Object { -not (Test-Path (Join-Path $assetsSourceDir $_)) }
if ($missingAsset) {
    Write-Host "Regenerating Store PNG assets..." -ForegroundColor Yellow
    & $assetGeneratorScript
}

# Step 2: Clean and publish self-contained win-x64 app (unpacked files for MSIX)
Write-Host "`n[1/4] Publishing WiringSim ($Configuration, $Runtime, self-contained, PublishSingleFile=false)..." -ForegroundColor Cyan
if (Test-Path $publishDir) {
    Remove-Item -Path $publishDir -Recurse -Force
}

Push-Location $repoRoot
try {
    dotnet publish $projectPath -c $Configuration -r $Runtime --self-contained true -p:PublishSingleFile=false -o $publishDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }
} finally {
    Pop-Location
}

# Remove any accidental local settings file from publish output
$straySettings = Join-Path $publishDir "wiringsim.settings.json"
if (Test-Path $straySettings) {
    Remove-Item -Path $straySettings -Force
}

# Step 3: Copy AppxManifest.xml and Store Assets into publish_msix
Write-Host "`n[2/4] Copying AppxManifest.xml and Packaging\Assets into publish_msix..." -ForegroundColor Cyan
Copy-Item -Path $manifestPath -Destination (Join-Path $publishDir "AppxManifest.xml") -Force

$publishAssetsDir = Join-Path $publishDir "Assets"
New-Item -ItemType Directory -Path $publishAssetsDir -Force | Out-Null
Copy-Item -Path (Join-Path $assetsSourceDir "*.png") -Destination $publishAssetsDir -Force

# Step 4: Locate makeappx.exe and pack unsigned MSIX
Write-Host "`n[3/4] Locating makeappx.exe from Windows 10/11 SDK..." -ForegroundColor Cyan
$makeAppx = Find-MakeAppx
if (-not $makeAppx) {
    $makeAppx = Install-SdkBuildToolsFallback
}
Write-Host "Using makeappx.exe: $makeAppx" -ForegroundColor Green

Write-Host "`n[4/4] Packing unsigned MSIX -> $outputMsix" -ForegroundColor Cyan
if (Test-Path $outputMsix) {
    Remove-Item -Path $outputMsix -Force
}

& $makeAppx pack /v /o /d $publishDir /p $outputMsix
if ($LASTEXITCODE -ne 0) {
    throw "makeappx.exe failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path $outputMsix)) {
    throw "Expected MSIX file was not created: $outputMsix"
}

$msixInfo = Get-Item $outputMsix
$sizeMb = [Math]::Round($msixInfo.Length / 1MB, 2)
Write-Host "`nSUCCESS! Unsigned Microsoft Store MSIX package created:" -ForegroundColor Green
Write-Host "  File : $($msixInfo.FullName)" -ForegroundColor Green
Write-Host "  Size : $sizeMb MB ($($msixInfo.Length) bytes)" -ForegroundColor Green
Write-Host "  Note : Package is intentionally UNSIGNED — ready to upload directly to Microsoft Partner Center." -ForegroundColor Cyan
