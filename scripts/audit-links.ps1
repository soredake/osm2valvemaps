[CmdletBinding()]
param(
    [string]$LinksPath = (Join-Path $PSScriptRoot '..\docs\LINKS.md'),
    [string]$NotesPath = 'C:\Users\ruruo\Мій диск\osm2valvemaps.txt',
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\docs\LINK_AUDIT.md'),
    [int]$TimeoutSec = 20,
    [int]$Throttle = 12
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$DebugPreference = 'Continue'

function Get-UrlsFromText([string]$Text) {
    $urls = [System.Collections.Generic.List[string]]::new()
    # Markdown destinations may contain balanced parentheses, so do not use a
    # whitespace regex for them. Read the destination until the matching ')'.
    foreach ($line in ($Text -split "`r?`n")) {
        $trimmed = $line.Trim()
        $open = $trimmed.IndexOf('](')
        while ($open -ge 0) {
            $start = $open + 2
            $depth = 0
            $end = -1
            for ($i = $start; $i -lt $trimmed.Length; $i++) {
                $char = $trimmed[$i]
                if ($char -eq '(') { $depth++ }
                elseif ($char -eq ')') {
                    if ($depth -eq 0) { $end = $i; break }
                    $depth--
                }
            }
            if ($end -gt $start) {
                $candidate = $trimmed.Substring($start, $end - $start)
                if ($candidate -match '^https?://') { $urls.Add($candidate) }
            }
            $next = $trimmed.IndexOf('](', $start)
            $open = $next
        }

        # Plain URL lines (the external notes file) and prose URLs. Markdown
        # destinations were already parsed above; skipping the second pass on
        # those lines avoids creating truncated duplicates for balanced parens.
        if ($trimmed -notmatch '\]\(') {
            foreach ($match in [regex]::Matches($trimmed, '(?<![\w])https?://\S+')) {
                $candidate = $match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ']', '}', '"', "'")
                if ($candidate -match '^https?://') { $urls.Add($candidate) }
            }
        }
    }
    return $urls | Sort-Object -Unique
}

$sourceFiles = @($LinksPath, $NotesPath) | Where-Object { Test-Path -LiteralPath $_ }
if ($sourceFiles.Count -eq 0) { throw 'No link source files found.' }
$records = [System.Collections.Generic.List[object]]::new()
foreach ($source in $sourceFiles) {
    $text = [IO.File]::ReadAllText($source)
    foreach ($url in (Get-UrlsFromText $text)) {
        $records.Add([pscustomobject]@{ Url = $url; Sources = @((Split-Path $source -Leaf)) })
    }
}
$records = $records | Group-Object Url | ForEach-Object {
    [pscustomobject]@{ Url = $_.Name; Sources = ($_.Group.Sources | Sort-Object -Unique) -join ', ' }
}

function Get-Category([string]$Url) {
    if ($Url -match 'openstreetmap|osmcode|geofabrik|learnosm|overpass') { return 'OSM' }
    if ($Url -match 'MAP|Valve_Map|sledge|ericwa|qbsp|zhlt|v[h]?hlt|SDHLT|ohlt|PrimeXT|compiler|CSG|VIS|RAD') { return 'MAP/compiler' }
    if ($Url -match 'BSP|bsp|wad|WAD|Texture|gchimp|resguy') { return 'BSP/WAD' }
    if ($Url -match 'Xash|Sven|svencoop|GoldSrc|Half-Life|halflife|Counter-Strike|ReGame|ReAPI|TWHL|the303|TrenchBroom|JACK|VDC|developer.valvesoftware') { return 'Engine/tools' }
    if ($Url -match 'google\.com/search|notifications\?') { return 'Non-source/search' }
    return 'Other'
}

$jobs = @()
foreach ($record in $records) {
    $jobs += [pscustomobject]@{ Record = $record; Job = Start-Job -ScriptBlock {
        param($url, $timeout)
        try {
            $response = Invoke-WebRequest -Uri $url -Method Head -MaximumRedirection 8 -TimeoutSec $timeout -UseBasicParsing
            [pscustomobject]@{ Status = 'OK'; Code = [int]$response.StatusCode; FinalUrl = $response.BaseResponse.ResponseUri.AbsoluteUri; Type = $response.Headers['Content-Type']; Error = '' }
        } catch {
            try {
                $response = Invoke-WebRequest -Uri $url -Method Get -MaximumRedirection 8 -TimeoutSec $timeout -UseBasicParsing
                [pscustomobject]@{ Status = 'OK'; Code = [int]$response.StatusCode; FinalUrl = $response.BaseResponse.ResponseUri.AbsoluteUri; Type = $response.Headers['Content-Type']; Error = '' }
            } catch {
                $code = ''
                if ($_.Exception.Response -and $_.Exception.Response.StatusCode) { $code = [int]$_.Exception.Response.StatusCode }
                [pscustomobject]@{ Status = 'FAIL'; Code = $code; FinalUrl = ''; Type = ''; Error = $_.Exception.Message }
            }
        }
    } -ArgumentList $record.Url, $TimeoutSec }
    while (($jobs | Where-Object { $_.Job.State -eq 'Running' }).Count -ge $Throttle) {
        Start-Sleep -Milliseconds 100
    }
}

$results = foreach ($entry in $jobs) {
    $probe = Receive-Job -Job $entry.Job -Wait
    Remove-Job -Job $entry.Job -Force
    [pscustomobject]@{ Url = $entry.Record.Url; Sources = $entry.Record.Sources; Category = Get-Category $entry.Record.Url; Status = $probe.Status; Code = $probe.Code; FinalUrl = $probe.FinalUrl; Type = $probe.Type; Error = $probe.Error }
}

$generated = Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz'
$ok = @($results | Where-Object Status -eq 'OK').Count
$fail = @($results | Where-Object Status -eq 'FAIL').Count
$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add('# Link audit')
$lines.Add('')
$lines.Add("Generated: $generated")
$lines.Add('')
$lines.Add('This report checks the URLs found in `docs/LINKS.md` and the external research note. It records reachability and provenance; it does not treat every reachable page as a format specification. Claims used by the project are distilled into the owning documents listed in `AGENTS.md`.')
$lines.Add('')
$lines.Add("Unique URLs: **$($results.Count)**. Reachable: **$ok**. Failed or blocked: **$fail**.")
$lines.Add('')
$lines.Add('## Automated reachability snapshot')
$lines.Add('')
$lines.Add('`OK` means an endpoint responded to HEAD or GET; it does not validate technical content. `FAIL` includes dead, blocked, TLS/DNS, and automated-request-rejection cases.')
$lines.Add('')
$lines.Add('| Blocked/failed URL | Status | Error |')
$lines.Add('| --- | ---: | --- |')
foreach ($failed in ($results | Where-Object Status -eq 'FAIL')) {
    $lines.Add("| [$($failed.Url)]($($failed.Url)) | $($failed.Code) | $($failed.Error -replace '\|', '/') |")
}
$lines.Add('')
$lines.Add('| Category | URL | Source file | Result | HTTP | Final URL / error |')
$lines.Add('| --- | --- | --- | --- | ---: | --- |')
foreach ($r in ($results | Sort-Object Category, Url)) {
    $safeUrl = $r.Url.Replace('|', '%7C')
    $detail = if ($r.Status -eq 'OK') { [string]$r.FinalUrl } else { [string]($r.Error -replace '\|', '/') }
    if ($detail.Length -gt 180) { $detail = $detail.Substring(0, 177) + '...' }
    $lines.Add("| $($r.Category) | [$safeUrl]($safeUrl) | $($r.Sources) | $($r.Status) | $($r.Code) | $detail |")
}
$lines.Add('')
$lines.Add('## Interpretation rules')
$lines.Add('')
$lines.Add('- `OK` means the endpoint responded to a HEAD or GET request. It does not prove that the page is authoritative or that its current text matches a project claim.')
$lines.Add('- `FAIL` includes dead links, TLS/DNS errors, anti-bot pages, and sources that reject automated requests. These require browser/manual review before removal.')
$lines.Add('- Google searches, GitHub notifications, and community indexes are discovery links, not normative format or engine-limit sources.')
$lines.Add('- Primary-source facts must remain linked from `docs/LINKS.md` and be recorded in `docs/ENGINE_LIMITS.md`, `docs/OSM_EXPORT.md`, or the relevant format reference.')
$outputFullPath = if ([IO.Path]::IsPathRooted($OutputPath)) { $OutputPath } else { Join-Path $PSScriptRoot $OutputPath }
$outputDirectory = Split-Path -Parent $outputFullPath
if (-not (Test-Path -LiteralPath $outputDirectory)) { New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null }
[IO.File]::WriteAllLines($outputFullPath, $lines)
$results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $outputDirectory 'LINK_AUDIT.json') -Encoding UTF8
Write-Output "Audited $($results.Count) unique URLs: $ok reachable, $fail failed or blocked."

