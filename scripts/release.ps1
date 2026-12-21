#!/usr/bin/env pwsh
<#
.SYNOPSIS
Trigger the GitHub Release workflow for an existing tag.

.DESCRIPTION
Validates the tag name, confirms the tag exists on GitHub, dispatches
Release.yml through the GitHub CLI, and prints the new workflow run URL.

.PARAMETER Tag
Release tag, with or without a leading "v" (for example v1.0.0).

.PARAMETER Draft
Create the GitHub release as a draft.

.PARAMETER Prerelease
Mark the GitHub release as a prerelease.

.PARAMETER Watch
Wait for the release workflow to finish and print the release URL.

.EXAMPLE
./scripts/release.ps1 v1.0.0 -Watch
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Tag,

    [switch]$Draft,

    [switch]$Prerelease,

    [switch]$Watch
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw "GitHub CLI ('gh') is not installed. See https://cli.github.com/."
}

if (-not $Tag.StartsWith('v')) {
    $Tag = "v$Tag"
}

if ($Tag -notmatch '^v\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "Invalid release tag '$Tag'. Expected vMAJOR.MINOR.PATCH or vMAJOR.MINOR.PATCH-prerelease."
}

$repo = & gh repo view --json nameWithOwner --jq .nameWithOwner
if ($LASTEXITCODE -ne 0 -or -not $repo) {
    throw "Could not resolve the GitHub repository. Run this script inside the repository checkout and log in with 'gh auth login'."
}

$defaultBranch = & gh repo view --json defaultBranchRef --jq .defaultBranchRef.name
if ($LASTEXITCODE -ne 0 -or -not $defaultBranch) {
    throw "Could not determine the repository's default branch."
}

& gh api "repos/$repo/git/ref/tags/$Tag" 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "Tag '$Tag' does not exist on GitHub. Create and push it first: git tag -a $Tag -m 'Release $Tag' && git push origin $Tag"
}

$beforeId = 0
$lastRun = & gh run list --workflow release.yml --limit 1 --json databaseId --jq '.[0].databaseId // empty'
if ($LASTEXITCODE -eq 0 -and $lastRun) {
    $beforeId = [long]($lastRun | Select-Object -First 1)
}

$draftValue = $Draft.IsPresent.ToString().ToLowerInvariant()
$prereleaseValue = $Prerelease.IsPresent.ToString().ToLowerInvariant()
& gh workflow run release.yml --ref $defaultBranch -f "tag=$Tag" -f "draft=$draftValue" -f "prerelease=$prereleaseValue"
if ($LASTEXITCODE -ne 0) {
    throw "Failed to dispatch the Release workflow."
}

$run = $null
for ($attempt = 0; $attempt -lt 30 -and -not $run; $attempt++) {
    Start-Sleep -Seconds 2
    $runsJson = & gh run list --workflow release.yml --limit 10 --json databaseId,url,status,displayTitle
    if ($LASTEXITCODE -ne 0 -or -not $runsJson) {
        continue
    }
    $run = @($runsJson | ConvertFrom-Json) |
        Where-Object { [long]$_.databaseId -ne $beforeId -and $_.displayTitle -eq "Release $Tag" } |
        Select-Object -First 1
}

if (-not $run) {
    Write-Host "Release workflow dispatched for $Tag."
    Write-Host "Check https://github.com/$repo/actions/workflows/release.yml for its status."
    return
}

Write-Host "Release workflow: $($run.url)"

if ($Watch) {
    & gh run watch $run.databaseId --exit-status --interval 5
    if ($LASTEXITCODE -ne 0) {
        throw "Release workflow failed: $($run.url)"
    }

    $releaseUrl = & gh release view $Tag --json url --jq .url
    if ($LASTEXITCODE -eq 0 -and $releaseUrl) {
        Write-Host "Release: $releaseUrl"
    }
}
