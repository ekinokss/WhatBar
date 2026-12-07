#requires -Version 7.0
<#
.SYNOPSIS
Write candidate pins, manifests and metadata after a clean evaluation.

.DESCRIPTION
The evaluated workspace has already been fetched, patched, built and tested.
This script never writes the accepted upstream.lock or expected manifest. It
writes candidate copies for review and for the release workflow.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$WorkspacePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [Parameter(Mandatory = $true)][string]$UpstreamTag,
    [Parameter(Mandatory = $true)][string]$UpstreamCommit,
    [Parameter(Mandatory = $true)][int]$CompatibilityRevision,
    [string]$KitRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

$source = [System.IO.Path]::GetFullPath((Join-Path $WorkspacePath 'source'))
$output = [System.IO.Path]::GetFullPath($OutputDirectory)
if (-not (Test-Path -LiteralPath $source -PathType Container)) {
    throw "Evaluated source is missing: $source"
}
New-Item -ItemType Directory -Force -Path $output | Out-Null

$lock = Get-Content -LiteralPath (Join-Path $KitRoot 'upstream.lock') -Raw | ConvertFrom-Json
$patchSet = Get-Content -LiteralPath (Join-Path $KitRoot 'patch-set.json') -Raw | ConvertFrom-Json
$expected = Get-Content -LiteralPath (Join-Path $KitRoot 'expected-source-manifest.json') -Raw | ConvertFrom-Json

$files = [ordered]@{}
foreach ($property in $expected.files.PSObject.Properties) {
    $relative = $property.Name
    $path = Join-Path $source ($relative -replace '/', '\')
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Expected production file is missing from the candidate: $relative"
    }
    $files[$relative] = [ordered]@{
        sha256 = Get-Sha256 $path
        size   = (Get-Item -LiteralPath $path).Length
    }
}

$commit = $UpstreamCommit.Trim().ToLowerInvariant()
if ($commit -notmatch '^[0-9a-f]{40}$') { throw "Invalid upstream commit: $UpstreamCommit" }
$cargoLock = Join-Path $source 'Cargo.lock'
if (-not (Test-Path -LiteralPath $cargoLock -PathType Leaf)) {
    throw "Candidate has no Cargo.lock: $cargoLock"
}

$candidateLock = [ordered]@{
    schema                       = $lock.schema
    repository                   = $lock.repository
    tag                          = $UpstreamTag
    commit                       = $commit
    minimum_rust_version         = $lock.minimum_rust_version
    rust_toolchain               = $lock.rust_toolchain
    cargo_lock_sha256            = Get-Sha256 $cargoLock
    patch_set                    = 'candidate-patch-set.json'
    expected_source_manifest    = 'candidate-expected-source-manifest.json'
    accepted_source_commit       = $lock.accepted_source_commit
    accepted_production_binary_sha256 = $lock.accepted_production_binary_sha256
    build                        = $lock.build
    asset_overlay                = $lock.asset_overlay
    compatibility_revision       = $CompatibilityRevision
}
$candidatePatchSet = [ordered]@{
    schema           = $patchSet.schema
    upstream_commit  = $commit
    patches          = @($patchSet.patches)
    series_sha256    = $patchSet.series_sha256
}
$candidateManifest = [ordered]@{
    schema                = $expected.schema
    upstream_commit       = $commit
    accepted_source_commit = $expected.accepted_source_commit
    files                 = $files
}
$candidateMetadata = [ordered]@{
    schema                   = 1
    upstream_tag             = $UpstreamTag
    upstream_commit          = $commit
    compatibility_revision   = $CompatibilityRevision
    backend_tag              = if ($CompatibilityRevision -gt 1) {
        "backend-v$($UpstreamTag.TrimStart('v','V'))-r$CompatibilityRevision"
    } else {
        "backend-v$($UpstreamTag.TrimStart('v','V'))"
    }
    evaluated_utc            = (Get-Date).ToUniversalTime().ToString('o')
}

$candidateLock | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $output 'candidate-upstream.lock') -Encoding utf8
$candidatePatchSet | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $output 'candidate-patch-set.json') -Encoding utf8
$candidateManifest | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $output 'candidate-expected-source-manifest.json') -Encoding utf8
$candidateMetadata | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $output 'candidate-metadata.json') -Encoding utf8
Write-Output "candidate=$($candidateMetadata.backend_tag) files=$($files.Count) commit=$commit"
