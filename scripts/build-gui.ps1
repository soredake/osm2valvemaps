#!/usr/bin/env pwsh
<#
.SYNOPSIS
Build and publish the Osm2ValveMaps GUI application.

.DESCRIPTION
Builds the GUI project in Release configuration, publishes it as a
self-contained single-file executable for Windows x64, and outputs to
bin/Release/net10.0/win-x64/publish/

.PARAMETER Configuration
Build configuration (default: Release)

.PARAMETER Runtime
Target runtime identifier (default: win-x64)

.PARAMETER SelfContained
Publish as self-contained application (default: true)

.PARAMETER OutputPath
Publish output directory (default: bin/Release/net10.0/win-x64/publish)

.PARAMETER NoRestore
Skip NuGet restore (default: false)

.EXAMPLE
./scripts/build-gui.ps1

.EXAMPLE
./scripts/build-gui.ps1 -Configuration Debug -Runtime win-x64
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SelfContained = $true,
    [string]$OutputPath = "bin/Release/net10.0/win-x64/publish",
    [switch]$NoRestore
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectPath = "src/Osm2ValveMaps.Gui/Osm2ValveMaps.Gui.csproj"
$solutionPath = "Osm2ValveMaps.sln"

Write-Host "Building Osm2ValveMaps GUI..." -ForegroundColor Cyan
Write-Host "  Configuration: $Configuration" -ForegroundColor Gray
Write-Host "  Runtime: $Runtime" -ForegroundColor Gray
Write-Host "  Self-contained: $SelfContained" -ForegroundColor Gray
Write-Host "  Output: $OutputPath" -ForegroundColor Gray
Write-Host ""

# Build the solution first to ensure all dependencies are built
$buildArgs = @("build", $solutionPath, "--configuration", $Configuration)
if ($NoRestore) { $buildArgs += "--no-restore" }

Write-Host "Running: dotnet $($buildArgs -join ' ')" -ForegroundColor Gray
$exitCode = & dotnet @buildArgs
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Write-Host ""
Write-Host "Publishing GUI application..." -ForegroundColor Cyan

$publishArgs = @(
    "publish", $projectPath,
    "--configuration", $Configuration,
    "--runtime", $Runtime,
    "--self-contained", $SelfContained.ToString().ToLowerInvariant(),
    "--output", $OutputPath
)
if ($NoRestore) { $publishArgs += "--no-restore" }

Write-Host "Running: dotnet $($publishArgs -join ' ')" -ForegroundColor Gray
$exitCode = & dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "Publish failed with exit code $LASTEXITCODE"
}

Write-Host ""
Write-Host "Publish complete!" -ForegroundColor Green
Write-Host "Executable: $(Resolve-Path "$OutputPath/osm2valvemaps-gui.exe")" -ForegroundColor Gray

# Show file info
$exe = Get-Item "$OutputPath/osm2valvemaps-gui.exe"
Write-Host "Size: $("{0:N2}" -f ($exe.Length / 1MB)) MB" -ForegroundColor Gray
Write-Host "Modified: $($exe.LastWriteTime)" -ForegroundColor Gray