<#
.SYNOPSIS
    Downloads OpenStreetMap data as an .osm XML file for osm2valvemaps.

.DESCRIPTION
    Two sources are supported:

    -Bounds  Uses the OSM editing API map call, GET /api/0.6/map?bbox=...
             Small areas only (the API caps the area; see docs/OSM_EXPORT.md).
    -Query   Sends an Overpass API query and expects XML output (out:xml).

    The response is written only after it has been checked to be an <osm> XML
    document, so a failed request never leaves a half-written .osm file behind.
    Retries 429/502/503/504 with exponential backoff.

.PARAMETER Out
    Output .osm path. Parent directories are created.

.PARAMETER Bounds
    minLat,minLon,maxLat,maxLon - the same order as the converter's --bounds
    option. Example: 52.5163,13.3777,52.5188,13.3828 (Brandenburg Gate area).

.PARAMETER Query
    Overpass QL query. Must end in an XML out statement, for example
    "[out:xml][timeout:60];(way(52.51,13.37,52.52,13.39););out body;>;out skel qt;"

.PARAMETER Endpoint
    Overpass endpoint for -Query. Defaults to https://overpass-api.de/api/interpreter.

.PARAMETER UserAgent
    User-Agent sent with the request. Keep it identifying and honest, as the OSM
    usage policy requires.

.EXAMPLE
    ./scripts/fetch-osm.ps1 -Bounds 52.5163,13.3777,52.5188,13.3828 -Out testdata/brandenburg-gate.osm

.EXAMPLE
    ./scripts/fetch-osm.ps1 -Out testdata/towers.osm -Query '[out:xml][timeout:120];(way["building"](52.50,13.37,52.52,13.39););out body;>;out skel qt;'
#>
[CmdletBinding(DefaultParameterSetName = 'Bounds')]
param(
    [Parameter(Mandatory = $true)]
    [string]$Out,

    # Comma-separated string rather than double[]: with pwsh -File an array
    # parameter receives the raw text on this shell.
    [Parameter(Mandatory = $true, ParameterSetName = 'Bounds')]
    [string]$Bounds,

    [Parameter(Mandatory = $true, ParameterSetName = 'Query')]
    [string]$Query,

    [Parameter(ParameterSetName = 'Query')]
    [string]$Endpoint = 'https://overpass-api.de/api/interpreter',

    [string]$UserAgent = 'osm2valvemaps-fetch/1.0'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Get-OsmXml {
    param(
        [string]$Uri,
        [hashtable]$Headers,
        [string]$Method = 'Get',
        [hashtable]$Body
    )

    $delaySeconds = 5
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        try {
            $params = @{ Uri = $Uri; Headers = $Headers; Method = $Method; TimeoutSec = 180 }
            if ($Body) { $params.Body = $Body }
            $response = Invoke-WebRequest @params
            return $response
        }
        catch {
            $status = $null
            # PS 7.4+ sets StatusCode on the exception; older versions and
            # non-HTTP failures leave it null.
            if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
            elseif ($_.Exception.StatusCode) { $status = [int]$_.Exception.StatusCode }
            $retry = $status -in 429, 502, 503, 504
            if (-not $retry -or $attempt -eq 5) {
                throw "OSM request to $Uri failed (HTTP $status): $($_.Exception.Message)"
            }
            Write-Warning "HTTP $status from $Uri; retrying in $delaySeconds s (attempt $attempt of 5)."
            Start-Sleep -Seconds $delaySeconds
            $delaySeconds *= 2
        }
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Bounds') {
    $culture = [System.Globalization.CultureInfo]::InvariantCulture
    $parts = @($Bounds.Split(',').Trim() | Where-Object { $_ -ne '' })
    if ($parts.Count -ne 4) {
        throw '-Bounds needs exactly four values: minLat,minLon,maxLat,maxLon'
    }
    $values = foreach ($part in $parts) {
        try { [double]::Parse($part, $culture) }
        catch { throw "-Bounds value '$part' is not a number" }
    }
    $minLat, $minLon, $maxLat, $maxLon = $values
    if ($minLat -ge $maxLat -or $minLon -ge $maxLon) {
        throw '-Bounds must be minLat < maxLat and minLon < maxLon'
    }
    # The map call orders the box left,bottom,right,top (lon,lat,lon,lat).
    $bbox = '{0},{1},{2},{3}' -f @(
        $minLon.ToString($culture), $minLat.ToString($culture),
        $maxLon.ToString($culture), $maxLat.ToString($culture))
    $uri = "https://api.openstreetmap.org/api/0.6/map?bbox=$bbox"
    $response = Get-OsmXml -Uri $uri -Headers @{ 'User-Agent' = $UserAgent }
}
else {
    $response = Get-OsmXml -Uri $Endpoint -Method 'Post' -Body @{ data = $Query } `
        -Headers @{ 'User-Agent' = $UserAgent }
}

$content = $response.Content
if ($content -is [byte[]]) {
    $content = [System.Text.Encoding]::UTF8.GetString($content)
}
if ($content -notmatch '^\s*<\?xml' -or $content -notmatch '<osm\b') {
    throw "The response body is not OSM XML. Overpass errors and HTML pages are rejected; check the query and endpoint."
}

$elementCount = ([regex]::Matches($content, '<(node|way|relation)[\s>]')).Count
if ($elementCount -eq 0) {
    Write-Warning 'The extract contains no nodes, ways, or relations. -Bounds is minLat,minLon,maxLat,maxLon, so check that the box is where you expect (an inverted box silently selects the wrong place).'
}

$outPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$outDir = Split-Path -Parent $outPath
if ($outDir -and -not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

# Write through a temporary file so an interrupted write cannot truncate an
# existing extract.
$tempPath = "$outPath.download"
try {
    [System.IO.File]::WriteAllText($tempPath, $content, [System.Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $tempPath -Destination $outPath -Force
}
finally {
    if (Test-Path -LiteralPath $tempPath) { Remove-Item -LiteralPath $tempPath -Force }
}

$bytes = (Get-Item -LiteralPath $outPath).Length
$sizeMb = [math]::Round($bytes / 1MB, 2)
Write-Host "Wrote $outPath ($sizeMb MB, $elementCount elements)"
