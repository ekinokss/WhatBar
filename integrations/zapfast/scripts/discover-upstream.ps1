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
    [string]$Repository,
    [string]$ManualRef
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$lock = Get-Content -LiteralPath $LockFile -Raw | ConvertFrom-Json
$repo = if ($Repository) { $Repository } else { $lock.repository }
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
    head_commit = $null
    candidate_ref = $null
    candidate_commit = $null
    candidate_kind = $null
}
if ($manual) {
    $output.has_candidate = $true
    $output.candidate_ref = $manual
    $output.candidate_commit = if ($manual -match '^[0-9a-f]{40}$') { $manual } else { $null }
    $output.candidate_kind = 'manual'
    $output | ConvertTo-Json -Depth 5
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
$latest = $parsed | Sort-Object Version -Descending | Select-Object -First 1
if ($latest) {
    $output.latest_tag = $latest.Tag
    $output.latest_tag_commit = $latest.Commit
}

$headLine = & git ls-remote $repo HEAD 2>$null
if ($LASTEXITCODE -eq 0 -and $headLine -match '^([0-9a-f]{40})\s+HEAD$') {
    $output.head_commit = $Matches[1]
}

if ($latest -and $latest.Commit -ne $lock.commit) {
    $output.has_candidate = $true
    $output.candidate_ref = $latest.Tag
    $output.candidate_commit = $latest.Commit
    $output.candidate_kind = 'tag'
} elseif ($output.head_commit -and $output.head_commit -ne $lock.commit) {
    $output.has_candidate = $true
    $output.candidate_ref = $output.head_commit
    $output.candidate_commit = $output.head_commit
    $output.candidate_kind = 'branch-head'
}

$output | ConvertTo-Json -Depth 5
