<#
.SYNOPSIS
    Builds SpaceSearch: NativeAOT publish plus the Inno Setup installer.

.EXAMPLE
    pwsh installer\build.ps1
    pwsh installer\build.ps1 -Version 1.1.0
    pwsh installer\build.ps1 -SkipPublish
#>
[CmdletBinding()]
param(
    [switch] $SkipPublish,
    [string] $Configuration = 'Release',
    [string] $Runtime = 'win-x64',
    [string] $Version = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'publish'

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
    $Version = ($props.Project.PropertyGroup.Version | Select-Object -First 1).Trim()
    if ([string]::IsNullOrWhiteSpace($Version)) {
        $Version = '1.0.0'
    }
}

$Version = $Version.TrimStart('v', 'V')

function Find-InnoSetup {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 7\ISCC.exe',
        'C:\Program Files\Inno Setup 7\ISCC.exe'
    )

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }

    $found = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }

    throw 'Inno Setup 6 was not found. Install it with: winget install JRSoftware.InnoSetup'
}

if (-not $SkipPublish) {
    Write-Host "==> Publishing SpaceSearch v$Version (NativeAOT)" -ForegroundColor Cyan

    if (Test-Path $publish) {
        Remove-Item -Recurse -Force $publish
    }

    & dotnet publish (Join-Path $root 'src\SpaceSearch.App\SpaceSearch.App.csproj') `
        -c $Configuration `
        -r $Runtime `
        --self-contained true `
        "-p:Version=$Version" `
        -o $publish `
        --nologo
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

    # The symbol files are only needed for debugging and would triple the installer size.
    Get-ChildItem -Path $publish -Filter '*.pdb' -ErrorAction SilentlyContinue | Remove-Item -Force
}

Write-Host "==> Compiling installer for v$Version" -ForegroundColor Cyan

$iscc = Find-InnoSetup
& $iscc "/DMyAppVersion=$Version" (Join-Path $PSScriptRoot 'SpaceSearch.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }

$setup = Join-Path $artifacts "SpaceSearch-$Version-setup.exe"
if (-not (Test-Path $setup)) {
    $setup = (Get-ChildItem -Path $artifacts -Filter '*-setup.exe' |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1).FullName
}

$setupItem = Get-Item $setup
$hash = (Get-FileHash $setupItem.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$sumFile = Join-Path $artifacts 'SHA256SUMS.txt'
"$hash  $($setupItem.Name)" | Set-Content -Path $sumFile -Encoding ascii

Write-Host ''
Write-Host "Installer: $($setupItem.FullName)" -ForegroundColor Green
Write-Host ("Size:      {0:N1} MB" -f ($setupItem.Length / 1MB)) -ForegroundColor Green
Write-Host "SHA-256:   $hash" -ForegroundColor Green
