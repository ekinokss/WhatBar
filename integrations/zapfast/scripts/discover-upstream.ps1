#requires -Version 7.0
<#
.SYNOPSIS
Discover a newer public ZapFast candidate for compatibility evaluation.

.DESCRIPTION
Reads the pinned upstream tag/commit from upstream.lock and compares it with
the latest semantic-version tag and the upstream default-branch HEAD. It does
not build the pinned source and does not modify any accepted manifest.

Output is a single JSON object for the workflow. A branch HEAD candidate is
used only when no newer semantic tag exists, so scheduled runs still exercise
newer upstream source instead of repeatedly rebuilding the pin.
#>
[CmdletBinding()]
param(
    [string]$LockFile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'upstream.lock'),
    [string]$EvaluatedFile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'evaluated-upstream.json'),
    [string]$Repository,
    [string]$PublishedRepository = 'https://github.com/ekinokss/WhatBar.git',
    [string]$ManualRef,
    [switch]$IncludeHead
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$lock = Get-Content -LiteralPath $LockFile -Raw | ConvertFrom-Json
$evaluated = Get-Content -LiteralPath $EvaluatedFile -Raw | ConvertFrom-Json
$repo = if ($Repository) { $Repository } else { $lock.repository }
$evaluatedTags = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$evaluatedCommits = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
if ($evaluated.accepted) {
    [void]$evaluatedTags.Add([string]$evaluated.accepted.tag)
    [void]$evaluatedCommits.Add([string]$evaluated.accepted.commit)
}
foreach ($entry in @($evaluated.evaluated)) {
    if ($entry.tag) { [void]$evaluatedTags.Add([string]$entry.tag) }
    if ($entry.commit) { [void]$evaluatedCommits.Add([string]$entry.commit) }
}
[void]$evaluatedTags.Add([string]$lock.tag)
[void]$evaluatedCommits.Add([string]$lock.commit)
$manual = $null
if ($ManualRef) {
    $manual = $ManualRef.Trim()
    if ($manual -match '^[0-9a-fA-F]{40}$') {
        $manual = $manual.ToLowerInvariant()
    } elseif ($manual -notmatch '^[A-Za-z0-9][A-Za-z0-9._/-]{0,199}$' -or
        $manual -match '\.\.|@\{|//|^-|\.lock$|/$') {
        throw "Candidate ref is not a safe Git ref: $ManualRef"
    }
}
$output = [ordered]@{
    has_candidate = $false
    pinned_tag = $lock.tag
    pinned_commit = $lock.commit
    latest_tag = $null
    latest_tag_commit = $null
    latest_unevaluated_tag = $null
    latest_unevaluated_commit = $null
    latest_published_upstream = $null
    skipped_evaluated_tags = @()
    head_commit = $null
    candidate_ref = $null
    candidate_commit = $null
    candidate_tag = $null
    candidate_kind = $null
}
if ($manual) {
    $output.has_candidate = $true
    $output.candidate_ref = $manual
    $output.candidate_commit = if ($manual -match '^[0-9a-f]{40}$') { $manual } else { $null }
    if ($manual -match '^[vV]?\d+\.\d+\.\d+$') {
        $output.candidate_tag = $manual
        $output.candidate_kind = 'tag'
    } else {
        $output.candidate_kind = 'manual'
    }
    $output | ConvertTo-Json -Depth 8
    return
}

$tagLines = & git ls-remote --tags $repo 2>$null
if ($LASTEXITCODE -ne 0) { throw "Could not list upstream tags from $repo" }

$tags = @{}
foreach ($line in $tagLines) {
    if ($line -notmatch '^([0-9a-f]{40})\s+refs/tags/(.+)$') { continue }
    $sha = $Matches[1]
    $name = $Matches[2]
    if ($name.EndsWith('^{}')) {
        $plain = $name.Substring(0, $name.Length - 3)
        $tags[$plain] = $sha
    } elseif (-not $tags.ContainsKey($name)) {
        $tags[$name] = $sha
    }
}

$parsed = @()
foreach ($tag in $tags.Keys) {
    $raw = $tag.TrimStart('v', 'V')
    $version = $null
    if ([version]::TryParse($raw, [ref]$version)) {
        $parsed += [pscustomobject]@{ Tag = $tag; Version = $version; Commit = $tags[$tag] }
    }
}
$pinnedVersion = $null
[void][version]::TryParse(([string]$lock.tag).TrimStart('v', 'V'), [ref]$pinnedVersion)
$publishedVersions = @()
$publishedLines = & git ls-remote --tags $PublishedRepository 2>$null
if ($LASTEXITCODE -eq 0) {
    foreach ($line in $publishedLines) {
        if ($line -match 'refs/tags/backend-v(\d+\.\d+\.\d+)(?:-r\d+)?(?:\^\{\})?$') {
            $candidateVersion = $null
            if ([version]::TryParse($Matches[1], [ref]$candidateVersion)) {
                $publishedVersions += $candidateVersion
            }
        }
    }
}
$publishedVersion = $publishedVersions | Sort-Object -Descending | Select-Object -First 1
if ($publishedVersion) {
    $output.latest_published_upstream = $publishedVersion.ToString()
}
$floorVersion = if ($publishedVersion -and (-not $pinnedVersion -or $publishedVersion -gt $pinnedVersion)) {
    $publishedVersion
} else {
    $pinnedVersion
}
$allOrdered = @($parsed | Sort-Object Version -Descending)
$ordered = @($allOrdered | Where-Object { $floorVersion -and $_.Version -gt $floorVersion })
$latest = $allOrdered | Select-Object -First 1
if ($latest) {
    $output.latest_tag = $latest.Tag
    $output.latest_tag_commit = $latest.Commit
}
$unevaluated = @($ordered | Where-Object {
        -not $evaluatedTags.Contains($_.Tag) -and
        -not $evaluatedCommits.Contains($_.Commit)
    })
$next = $unevaluated | Select-Object -First 1
if ($next) {
    $output.latest_unevaluated_tag = $next.Tag
    $output.latest_unevaluated_commit = $next.Commit
}
$output.skipped_evaluated_tags = @($ordered | Where-Object {
        $evaluatedTags.Contains($_.Tag) -or $evaluatedCommits.Contains($_.Commit)
    } | ForEach-Object { $_.Tag })

$headLine = & git ls-remote $repo HEAD 2>$null
if ($LASTEXITCODE -eq 0 -and $headLine -match '^([0-9a-f]{40})\s+HEAD$') {
    $output.head_commit = $Matches[1]
}

if ($next) {
    $output.has_candidate = $true
    $output.candidate_ref = $next.Tag
    $output.candidate_commit = $next.Commit
    $output.candidate_tag = $next.Tag
    $output.candidate_kind = 'tag'
} elseif ($IncludeHead -and $output.head_commit -and
    -not $evaluatedCommits.Contains($output.head_commit) -and
    $output.head_commit -ne $lock.commit) {
    $output.has_candidate = $true
    $output.candidate_ref = $output.head_commit
    $output.candidate_commit = $output.head_commit
    $output.candidate_kind = 'branch-head'
}

$output | ConvertTo-Json -Depth 5
