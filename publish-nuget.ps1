<#
.SYNOPSIS
    Builds and publishes the SchwabApiCS NuGet package to \\Bart\MyNuget,
    labelled with the current version defined in the assembly source.

.DESCRIPTION
    The package version is taken from the   public const string Version = "x.y.z";
    declaration in SchwabApiCS\SchwabApi.cs (the project's single source of truth for
    its version). That version is stamped into both the .nupkg and the built assembly,
    then the resulting package is copied to the build share.

.PARAMETER Configuration
    Build configuration to pack. Defaults to Release.

.PARAMETER Destination
    UNC path (or any folder) to publish the .nupkg to. Defaults to \\Bart\MyNuget.

.PARAMETER Version
    Optional explicit version override. When omitted the version is read from
    SchwabApi.cs.

.EXAMPLE
    .\publish-nuget.ps1

.EXAMPLE
    .\publish-nuget.ps1 -Version 7.4.4 -Configuration Release
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Destination   = '\\Bart\MyNuget',
    [string]$Version
)

$ErrorActionPreference = 'Stop'

$scriptRoot  = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectDir  = Join-Path $scriptRoot 'SchwabApiCS'
$projectPath = Join-Path $projectDir 'SchwabApiCS.csproj'
$sourceFile  = Join-Path $projectDir 'SchwabApi.cs'

if (-not (Test-Path $projectPath)) {
    throw "Project not found: $projectPath"
}

# --- Determine the version -------------------------------------------------
if (-not $Version) {
    if (-not (Test-Path $sourceFile)) {
        throw "Cannot read version: $sourceFile not found. Pass -Version to override."
    }

    $match = Select-String -Path $sourceFile `
        -Pattern 'const\s+string\s+Version\s*=\s*"([^"]+)"' | Select-Object -First 1

    if (-not $match) {
        throw "Could not find a 'const string Version' declaration in $sourceFile. Pass -Version to override."
    }

    $Version = $match.Matches[0].Groups[1].Value
}

Write-Host "Packaging SchwabApiCS version $Version ($Configuration)..." -ForegroundColor Cyan

# --- Pack ------------------------------------------------------------------
$packageOut = Join-Path $projectDir "bin\$Configuration"

dotnet pack $projectPath `
    --configuration $Configuration `
    -p:PackageVersion=$Version `
    -p:Version=$Version `
    -p:FileVersion=$Version `
    --output $packageOut

if ($LASTEXITCODE -ne 0) {
    throw "dotnet pack failed with exit code $LASTEXITCODE."
}

$package = Get-ChildItem -Path $packageOut -Filter "SchwabApiCS.$Version.nupkg" |
           Sort-Object LastWriteTime -Descending | Select-Object -First 1

if (-not $package) {
    throw "Expected package SchwabApiCS.$Version.nupkg was not produced in $packageOut."
}

# --- Publish ---------------------------------------------------------------
if (-not (Test-Path $Destination)) {
    throw "Destination not reachable: $Destination"
}

$target = Join-Path $Destination $package.Name
Copy-Item -Path $package.FullName -Destination $target -Force

Write-Host "Published $($package.Name) -> $target" -ForegroundColor Green
