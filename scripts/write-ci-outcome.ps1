#requires -Version 7.0
<#
.SYNOPSIS
Write the final sanitized CI candidate manifest and checksums.

.DESCRIPTION
This helper is used by the public workflows after the verification steps. It
does not build, test or upload binaries. It records the final phase outcomes and
the reports produced by the run. A result is PASS only when every required
phase succeeded and the underlying report is complete. Skipped phases are
INCOMPLETE; failed phases are FAIL; a genuine patch conflict is CONFLICT.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidateSet('pinned', 'upstream')][string]$Kind,
    [Parameter(Mandatory = $true)][string]$ReportDirectory,
    [Parameter(Mandatory = $true)][string]$PhasesJson,
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$reportDir = [System.IO.Path]::GetFullPath($ReportDirectory)
if (-not (Test-Path -LiteralPath $reportDir)) {
    New-Item -ItemType Directory -Force -Path $reportDir | Out-Null
}
$output = if ($OutputPath) {
    [System.IO.Path]::GetFullPath($OutputPath)
} else {
    Join-Path $reportDir 'candidate-manifest.json'
}
$repoRoot = Split-Path -Parent $PSScriptRoot

function Read-JsonIfPresent([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

function Get-PhaseMap([string]$Json) {
    $parsed = $Json | ConvertFrom-Json
    $map = [ordered]@{}
    foreach ($property in $parsed.PSObject.Properties) {
        $map[$property.Name] = [string]$property.Value
    }
    return $map
}

$phaseMap = $null
$phaseError = $null
try {
    $phaseMap = Get-PhaseMap $PhasesJson
} catch {
    $phaseError = "Could not parse phase outcomes: $($_.Exception.Message)"
}

$required = if ($Kind -eq 'pinned') { @('reconstruct', 'regressions', 'failclosed', 'bridgeprobe') } else { @('discover', 'evaluate') }
$missing = @($required | Where-Object { -not $phaseMap -or -not $phaseMap.Contains($_) -or [string]::IsNullOrWhiteSpace($phaseMap[$_]) })
$anyFailure = @($required | Where-Object { $phaseMap -and $phaseMap.Contains($_) -and $phaseMap[$_] -in @('failure', 'cancelled') }).Count -gt 0
$anySkipped = @($required | Where-Object { $phaseMap -and $phaseMap.Contains($_) -and $phaseMap[$_] -eq 'skipped' }).Count -gt 0

$phaseResult = if ($phaseError -or $missing.Count -gt 0) {
    'INCOMPLETE'
} elseif ($anyFailure) {
    'FAIL'
} elseif ($anySkipped) {
    'INCOMPLETE'
} else {
    'PASS'
}

$reconstruction = if ($Kind -eq 'pinned') { Read-JsonIfPresent (Join-Path $reportDir 'reconstruction-manifest.json') } else { $null }
$compatibility = if ($Kind -eq 'upstream') { Read-JsonIfPresent (Join-Path $reportDir 'compatibility-report.json') } else { $null }
$lock = Read-JsonIfPresent (Join-Path $repoRoot 'integrations\zapfast\upstream.lock')
$patchSet = Read-JsonIfPresent (Join-Path $repoRoot 'integrations\zapfast\patch-set.json')

$result = $phaseResult
$sourceRecord = $null
$artifactRecord = $null
$reasons = New-Object System.Collections.Generic.List[string]
if ($phaseError) { $reasons.Add($phaseError) }
foreach ($name in $missing) { $reasons.Add("required phase is missing: $name") }
foreach ($name in $required) {
    if ($phaseMap -and $phaseMap.Contains($name) -and $phaseMap[$name] -ne 'success') {
        $reasons.Add("phase $name is $($phaseMap[$name])")
    }
}

if ($Kind -eq 'upstream') {
    if ($compatibility) {
        $compatResult = if ($compatibility.PSObject.Properties['result']) { [string]$compatibility.result } else { $null }
        if (-not $compatResult) {
            $result = 'FAIL'
            $reasons.Add('compatibility report has no final result')
        } elseif ($phaseResult -eq 'FAIL') {
            $result = if ($compatResult -eq 'CONFLICT') { 'CONFLICT' } else { 'FAIL' }
        } elseif ($compatResult -notin @('PASS', 'FAIL', 'CONFLICT', 'INCOMPLETE')) {
            $result = 'FAIL'
            $reasons.Add("unknown compatibility result: $compatResult")
        } else {
            $result = $compatResult
        }
    } elseif ($phaseResult -ne 'INCOMPLETE') {
        $result = 'FAIL'
        $reasons.Add('compatibility-report.json was not produced')
    }
} elseif ($Kind -eq 'pinned') {
    if ($phaseResult -in @('PASS', 'INCOMPLETE') -and -not $reconstruction) {
        $result = 'FAIL'
        $reasons.Add('reconstruction-manifest.json was not produced')
    } elseif ($reconstruction) {
        $reportResult = if ($reconstruction.PSObject.Properties['result']) { [string]$reconstruction.result } else { $null }
        if ($reportResult -eq 'FAIL') {
            $result = 'FAIL'
        } elseif ($reportResult -eq 'INCOMPLETE' -and $result -eq 'PASS') {
            $result = 'INCOMPLETE'
        }
        $sourceRecord = if ($reconstruction.PSObject.Properties['source']) { $reconstruction.source } else { $null }
        $artifactRecord = if ($reconstruction.PSObject.Properties['artifact']) { $reconstruction.artifact } else { $null }
        if (-not $sourceRecord -or -not $sourceRecord.tree_sha256) {
            $result = 'FAIL'
            $reasons.Add('reconstruction source tree hash is missing')
        }
        if (-not $artifactRecord) {
            $result = 'FAIL'
            $reasons.Add('reconstruction artifact metadata is missing')
        }
    }
}

$upstream = if ($reconstruction -and $reconstruction.PSObject.Properties['upstream']) {
    $reconstruction.upstream
} else {
    [ordered]@{ repository = $lock.repository; tag = $lock.tag; commit = $lock.commit }
}
$patch = if ($reconstruction -and $reconstruction.PSObject.Properties['patch_set']) {
    $reconstruction.patch_set
} else {
    [ordered]@{ series_sha256 = $patchSet.series_sha256; patches = $patchSet.patches }
}
$artifact = if ($reconstruction -and $reconstruction.PSObject.Properties['artifact'] -and $reconstruction.artifact) {
    [ordered]@{
        sha256   = $reconstruction.artifact.sha256
        size     = $reconstruction.artifact.size
        uploaded = $false
    }
} elseif ($compatibility -and $compatibility.PSObject.Properties['patched_artifact'] -and $compatibility.patched_artifact) {
    [ordered]@{
        sha256   = $compatibility.patched_artifact.sha256
        size     = $compatibility.patched_artifact.size
        uploaded = $false
    }
} else {
    $null
}

$candidate = if ($Kind -eq 'upstream' -and $compatibility) {
    [ordered]@{
        ref              = $compatibility.candidate_ref
        requested_commit = $compatibility.requested_commit
        resolved_commit  = $compatibility.resolved_commit
        patch_result     = $compatibility.patch_result
        patch_integrity  = $compatibility.patch_integrity
        pristine_build   = $compatibility.pristine_build
        pristine_tests   = $compatibility.pristine_tests
        patched_build    = $compatibility.patched_build
        patched_tests    = $compatibility.patched_tests
        artifact_retained = $false
        artifact_uploaded = $false
    }
} else {
    $null
}

$reportFiles = @(Get-ChildItem -LiteralPath $reportDir -File | Where-Object {
        $_.Name -notin @('candidate-manifest.json', 'checksums.txt')
    } | Sort-Object Name | ForEach-Object { $_.Name })

$manifest = [ordered]@{
    schema      = 1
    kind        = $Kind
    generated_utc = (Get-Date).ToUniversalTime().ToString('o')
    result      = $result
    reasons     = @($reasons)
    phases      = $phaseMap
    upstream    = $upstream
    candidate   = $candidate
    patch_set   = [ordered]@{
        series_sha256 = $patch.series_sha256
        patches       = @($patch.patches | ForEach-Object { [ordered]@{ file = $_.file; sha256 = $_.sha256; size = $_.size } })
    }
    source      = if ($sourceRecord) {
        [ordered]@{
            file_count   = $sourceRecord.file_count
            tree_sha256  = $sourceRecord.tree_sha256
            expected_files = $sourceRecord.expected_files
        }
    } else { $null }
    artifact    = $artifact
    reports     = $reportFiles
    workflow    = [ordered]@{
        run_id      = $env:GITHUB_RUN_ID
        run_attempt = $env:GITHUB_RUN_ATTEMPT
        sha         = $env:GITHUB_SHA
        ref         = $env:GITHUB_REF
        name        = $env:GITHUB_WORKFLOW
        runner_os   = $env:RUNNER_OS
    }
}

$manifest | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $output -Encoding utf8

$checksumLines = New-Object System.Collections.Generic.List[string]
foreach ($file in @(Get-ChildItem -LiteralPath $reportDir -File | Sort-Object Name)) {
    if ($file.Name -eq 'checksums.txt') { continue }
    $checksumLines.Add(('{0}  {1}' -f (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash, $file.Name))
}
$checksumLines | Set-Content -LiteralPath (Join-Path $reportDir 'checksums.txt') -Encoding ascii

Write-Output "result=$result"
Write-Output "manifest=$output"
Write-Output "reports=$($reportFiles.Count)"
if ($result -ne 'PASS') {
    Write-Output "candidate not accepted: $result"
}



