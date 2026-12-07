#requires -Version 7.0
<#
.SYNOPSIS
Reconstruct the WhatBar ZapFast integration from pristine upstream and a pinned
patch kit, then optionally build a release candidate.

.DESCRIPTION
This script is deterministic and fail-closed:
- reads integrations/zapfast/upstream.lock;
- fetches the exact upstream tag and verifies its commit;
- verifies every patch hash and the patch-set hash;
- creates a new, isolated workspace supplied by the caller;
- applies every patch with git apply --check first (no fuzz, no repair);
- verifies the expected source hashes;
- builds with the repository-pinned Rust toolchain and --locked;
- writes a reconstruction manifest.

It never installs, registers or launches the produced binary. It does not read
or depend on the private ZapFast fork or any production directory.

.PARAMETER WorkspacePath
A new directory. The script refuses to reuse an existing directory.

.PARAMETER OutputDirectory
Optional directory for the release candidate (zapfast.exe, manifest, SHA256).

.PARAMETER LockFile / PatchSetFile / PatchDirectory
Optional overrides used by the fail-closed tests. Normal use keeps the
defaults inside this kit.

.PARAMETER UpstreamRepository
Optional override for a mirror. The tag and commit are still verified.

.PARAMETER SkipBuild
Fetch, apply and verify source only. Useful for source-equivalence checks and
for conflict tests.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$WorkspacePath,

    [string]$KitRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$LockFile,
    [string]$PatchSetFile,
    [string]$PatchDirectory,
    [string]$ExpectedManifestFile,
    [string]$OutputDirectory,
    [string]$ManifestPath,
    [string]$UpstreamRepository,
    [string]$TargetDirectory,
    [int]$CompatibilityRevision = 1,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Write-Step([string]$Message) {
    Write-Host "==> $Message"
}

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Get-Sha256Text([string]$Text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
        return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '')
    } finally {
        $sha.Dispose()
    }
}

function Get-VersionLine {
    param(
        [object[]]$Output,
        [string]$Pattern
    )
    $lines = @($Output | ForEach-Object { $_.ToString() })
    $match = @($lines | Where-Object { $_ -match $Pattern } | Select-Object -Last 1)
    if ($match.Count -gt 0) { return $match[0].Trim() }
    return (($lines -join "`n").Trim())
}

function Invoke-Git {
    param(
        [Parameter(Mandatory = $true)][string]$WorkDir,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [switch]$AllowFailure
    )
    $output = & git -C $WorkDir @Arguments 2>&1
    $code = $LASTEXITCODE
    $text = ($output | Out-String).TrimEnd()
    if ($code -ne 0 -and -not $AllowFailure) {
        throw "git $($Arguments -join ' ') failed with exit $code.`n$text"
    }
    return [pscustomobject]@{ ExitCode = $code; Output = $text }
}

function Get-TreeManifest {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [string[]]$ExcludeTopLevel = @('.git', 'target', 'logs')
    )
    $items = @(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Where-Object {
            $relative = $_.FullName.Substring($Root.Length).TrimStart('\')
            $first = ($relative -split '[\\/]')[0]
            $first -notin $ExcludeTopLevel
        })
    $byRelative = @{}
    foreach ($item in $items) {
        $relative = $item.FullName.Substring($Root.Length).TrimStart('\').Replace('\', '/')
        $byRelative[$relative] = $item
    }
    $relativePaths = [string[]]@($byRelative.Keys)
    [Array]::Sort($relativePaths, [StringComparer]::Ordinal)
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($relative in $relativePaths) {
        $item = $byRelative[$relative]
        $lines.Add(('{0}  {1}  {2}' -f (Get-Sha256 $item.FullName), $item.Length, $relative))
    }
    $text = ($lines -join "`n") + "`n"
    return [pscustomobject]@{
        Lines = $lines
        Text  = $text
        Hash  = Get-Sha256Text $text
        Count = $lines.Count
    }
}

function Read-JsonFile([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Required JSON file is missing: $Path"
    }
    return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

function Resolve-FullPath([string]$Path, [string]$Base) {
    if ([System.IO.Path]::IsPathRooted($Path)) {
        return [System.IO.Path]::GetFullPath($Path)
    }
    return [System.IO.Path]::GetFullPath((Join-Path $Base $Path))
}

# ---------------------------------------------------------------------------
# Load and verify the pinned kit before creating anything.
# ---------------------------------------------------------------------------
$kit = (Get-Item -LiteralPath $KitRoot).FullName
$lockPath = if ($LockFile) { Resolve-FullPath $LockFile (Get-Location).Path } else { Join-Path $kit 'upstream.lock' }
$lock = Read-JsonFile $lockPath
if ([int]$lock.schema -ne 1) { throw "Unsupported upstream.lock schema: $($lock.schema)" }
if ([string]::IsNullOrWhiteSpace($lock.repository)) { throw 'upstream.lock is missing repository' }
if ([string]::IsNullOrWhiteSpace($lock.tag)) { throw 'upstream.lock is missing tag' }
if ($lock.commit -notmatch '^[0-9a-fA-F]{40}$') { throw "upstream.lock commit is not a 40-character SHA: $($lock.commit)" }
if ([string]::IsNullOrWhiteSpace($lock.accepted_source_commit)) { throw 'upstream.lock is missing accepted_source_commit' }

$patchSetPath = if ($PatchSetFile) { Resolve-FullPath $PatchSetFile (Get-Location).Path } else { Join-Path $kit $lock.patch_set }
$patchSet = Read-JsonFile $patchSetPath
if ([int]$patchSet.schema -ne 1) { throw "Unsupported patch-set schema: $($patchSet.schema)" }
if ($patchSet.upstream_commit -ne $lock.commit) {
    throw "Patch set belongs to upstream $($patchSet.upstream_commit), lock pins $($lock.commit)"
}
$patchDir = if ($PatchDirectory) { Resolve-FullPath $PatchDirectory (Get-Location).Path } else { Join-Path $kit 'patches' }
if (-not (Test-Path -LiteralPath $patchDir -PathType Container)) {
    throw "Patch directory is missing: $patchDir"
}
if (@($patchSet.patches).Count -eq 0) { throw 'Patch set is empty' }

$seriesLines = New-Object System.Collections.Generic.List[string]
foreach ($patch in @($patchSet.patches)) {
    $patchPath = Join-Path $patchDir $patch.file
    if (-not (Test-Path -LiteralPath $patchPath -PathType Leaf)) {
        throw "Patch file is missing: $patchPath"
    }
    $actualHash = Get-Sha256 $patchPath
    if ($actualHash -ne ([string]$patch.sha256).ToUpperInvariant()) {
        throw "Patch hash mismatch for $($patch.file): expected $($patch.sha256), got $actualHash"
    }
    $size = (Get-Item -LiteralPath $patchPath).Length
    if ($size -ne [long]$patch.size) {
        throw "Patch size mismatch for $($patch.file): expected $($patch.size), got $size"
    }
    $seriesLines.Add("$($patch.file):$actualHash")
}
$seriesText = ($seriesLines -join "`n") + "`n"
$seriesHash = Get-Sha256Text $seriesText
if ($seriesHash -ne ([string]$patchSet.series_sha256).ToUpperInvariant()) {
    throw "Patch-set hash mismatch: expected $($patchSet.series_sha256), got $seriesHash"
}

$expectedManifestPath = if ($ExpectedManifestFile) {
    Resolve-FullPath $ExpectedManifestFile (Get-Location).Path
} elseif ($lock.expected_source_manifest) {
    Join-Path $kit $lock.expected_source_manifest
} else {
    Join-Path $kit 'expected-source-manifest.json'
}
$expectedManifest = Read-JsonFile $expectedManifestPath
if ($expectedManifest.upstream_commit -ne $lock.commit) {
    throw 'Expected source manifest belongs to a different upstream commit'
}
$expectedFiles = @($expectedManifest.files.PSObject.Properties.Name)
if ($expectedFiles.Count -eq 0) { throw 'Expected source manifest contains no files' }

$repository = if ($UpstreamRepository) { $UpstreamRepository } else { $lock.repository }
Write-Step "Pinned upstream: $repository $($lock.tag) $($lock.commit)"
Write-Step "Patch set: $patchSetPath ($seriesHash)"

# ---------------------------------------------------------------------------
# Create the isolated workspace. It must not already exist.
# ---------------------------------------------------------------------------
$workspace = [System.IO.Path]::GetFullPath($WorkspacePath)
if (Test-Path -LiteralPath $workspace) {
    throw "Workspace already exists; choose a new path: $workspace"
}
$kitPrefix = $kit.TrimEnd('\') + '\'
if ($workspace.StartsWith($kitPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Workspace must be outside the patch kit: $workspace"
}
if ($kitPrefix.StartsWith($workspace.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw "Workspace must not be an ancestor of the patch kit: $workspace"
}

$source = Join-Path $workspace 'source'
$logs = Join-Path $workspace 'logs'
$target = if ($TargetDirectory) {
    [System.IO.Path]::GetFullPath($TargetDirectory)
} else {
    Join-Path $workspace 'target'
}
New-Item -ItemType Directory -Force -Path $workspace, $logs | Out-Null
Write-Step "Workspace: $workspace"

# ---------------------------------------------------------------------------
# Fetch the exact upstream tag, verify the commit, and check out a clean tree.
# ---------------------------------------------------------------------------
Write-Step 'Initializing disposable source workspace'
(Invoke-Git $workspace @('init', '-q', $source)) | Out-Null
(Invoke-Git $source @('remote', 'add', 'origin', $repository)) | Out-Null
# Canonical source bytes are LF. Do not inherit a user's core.autocrlf setting;
# the expected-source manifest hashes are computed from the committed blobs.
(Invoke-Git $source @('config', 'core.autocrlf', 'false')) | Out-Null
(Invoke-Git $source @('config', 'core.eol', 'lf')) | Out-Null

$refspec = "refs/tags/$($lock.tag):refs/tags/$($lock.tag)"
Write-Step "Fetching $($lock.tag) from upstream"
$fetch = Invoke-Git $source @('fetch', '--no-tags', '--depth', '1', 'origin', $refspec) -AllowFailure
if ($fetch.ExitCode -ne 0) {
    throw "Could not fetch pinned upstream tag $($lock.tag).`n$($fetch.Output)"
}

$tagCommit = (Invoke-Git $source @('rev-parse', "refs/tags/$($lock.tag)^{commit}")).Output.Trim()
if ($tagCommit -ne $lock.commit) {
    throw "Upstream identity mismatch: tag $($lock.tag) resolves to $tagCommit, but the lock pins $($lock.commit)"
}
(Invoke-Git $source @('checkout', '--detach', $lock.commit)) | Out-Null
$head = (Invoke-Git $source @('rev-parse', 'HEAD')).Output.Trim()
if ($head -ne $lock.commit) {
    throw "Checked-out upstream identity is $head, expected $($lock.commit)"
}
$status = (Invoke-Git $source @('status', '--porcelain')).Output
if (-not [string]::IsNullOrWhiteSpace($status)) {
    throw "Upstream checkout is not clean:`n$status"
}

$cargoLockPath = Join-Path $source 'Cargo.lock'
if (-not (Test-Path -LiteralPath $cargoLockPath -PathType Leaf)) {
    throw 'Pristine upstream checkout has no Cargo.lock'
}
$cargoLockHash = Get-Sha256 $cargoLockPath
if ($lock.cargo_lock_sha256 -and $cargoLockHash -ne ([string]$lock.cargo_lock_sha256).ToUpperInvariant()) {
    throw "Cargo.lock hash mismatch: expected $($lock.cargo_lock_sha256), got $cargoLockHash"
}
Write-Step "Upstream identity verified: $head"

# ---------------------------------------------------------------------------
# Apply the patch series without fuzz, repair or partial success.
# ---------------------------------------------------------------------------
foreach ($patch in @($patchSet.patches)) {
    $patchPath = Join-Path $patchDir $patch.file
    Write-Step "Checking $($patch.file)"
    $check = Invoke-Git $source @('apply', '--check', '--verbose', $patchPath) -AllowFailure
    if ($check.ExitCode -ne 0) {
        throw "Patch conflict in $($patch.file); reconstruction refused.`n$($check.Output)"
    }
    Write-Step "Applying $($patch.file)"
    $apply = Invoke-Git $source @('apply', '--index', $patchPath) -AllowFailure
    if ($apply.ExitCode -ne 0) {
        throw "Patch failed in $($patch.file); reconstruction refused.`n$($apply.Output)"
    }
}

# ---------------------------------------------------------------------------
# Deterministic asset overlay. The original notification WAVs are replaced by
# WhatBar's procedurally generated MIT assets; no Pidgin recording is used.
# ---------------------------------------------------------------------------
$overlayRecords = @()
if ($lock.PSObject.Properties['asset_overlay'] -and $lock.asset_overlay) {
    $overlayRoot = Join-Path $kit $lock.asset_overlay.source_directory
    foreach ($asset in @($lock.asset_overlay.files)) {
        $sourceAsset = Join-Path $overlayRoot ($asset.source -replace '/', '\')
        $destination = Join-Path $source ($asset.destination -replace '/', '\')
        if (-not (Test-Path -LiteralPath $sourceAsset -PathType Leaf)) {
            throw "Asset overlay source is missing: $sourceAsset"
        }
        $sourceHash = Get-Sha256 $sourceAsset
        if ($sourceHash -ne ([string]$asset.sha256).ToUpperInvariant()) {
            throw "Asset overlay hash mismatch for $($asset.source): expected $($asset.sha256), got $sourceHash"
        }
        if ((Get-Item -LiteralPath $sourceAsset).Length -ne [long]$asset.size) {
            throw "Asset overlay size mismatch for $($asset.source)"
        }
        $destinationDirectory = Split-Path -Parent $destination
        if (-not (Test-Path -LiteralPath $destinationDirectory)) {
            New-Item -ItemType Directory -Force -Path $destinationDirectory | Out-Null
        }
        Copy-Item -LiteralPath $sourceAsset -Destination $destination -Force
        $destinationHash = Get-Sha256 $destination
        if ($destinationHash -ne $sourceHash) {
            throw "Asset overlay copy failed for $($asset.destination)"
        }
        $overlayRecords += [ordered]@{
            source = $asset.source
            destination = $asset.destination
            sha256 = $destinationHash
            size = (Get-Item -LiteralPath $destination).Length
        }
        Write-Step "Overlay verified: $($asset.destination)"
    }
}
(Invoke-Git $source @('add', '-A')) | Out-Null

if ($CompatibilityRevision -lt 1) { throw 'CompatibilityRevision must be >= 1' }
if (Test-Path -LiteralPath (Join-Path $source 'whatbar-compat-revision.txt')) {
    Set-Content -LiteralPath (Join-Path $source 'whatbar-compat-revision.txt') `
        -Value $CompatibilityRevision -NoNewline -Encoding ascii
}
$actualChanged = @((Invoke-Git $source @('diff', '--cached', '--name-only')).Output -split "`r?`n" |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
$missing = @($expectedFiles | Where-Object { $_ -notin $actualChanged })
$extra = @($actualChanged | Where-Object { $_ -notin $expectedFiles })
if ($missing.Count -gt 0) {
    throw "Patch series did not modify expected files: $($missing -join ', ')"
}
if ($extra.Count -gt 0) {
    throw "Patch series modified unexpected files: $($extra -join ', ')"
}

foreach ($relative in $expectedFiles) {
    $expected = $expectedManifest.files.PSObject.Properties[$relative].Value
    if ($null -eq $expected) {
        throw "Expected source entry is missing from the manifest: $relative"
    }
    $full = Join-Path $source ($relative -replace '/', '\')
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) {
        throw "Expected source file is missing after patching: $relative"
    }
    $actualSize = (Get-Item -LiteralPath $full).Length
    if ($actualSize -ne [long]$expected.size) {
        throw "Expected source size mismatch for $relative`: expected $($expected.size), got $actualSize"
    }
    $actualHash = Get-Sha256 $full
    if ($actualHash -ne ([string]$expected.sha256).ToUpperInvariant()) {
        throw "Expected source hash mismatch for $relative`: expected $($expected.sha256), got $actualHash"
    }
}
Write-Step "Source manifest verified: $($expectedFiles.Count) production files match"

$sourceManifest = Get-TreeManifest -Root $source
$sourceManifestPath = Join-Path $workspace 'source-manifest.txt'
$sourceManifest.Lines | Set-Content -LiteralPath $sourceManifestPath -Encoding utf8
Write-Step "Reconstructed source: $($sourceManifest.Count) files, manifest $($sourceManifest.Hash)"

# ---------------------------------------------------------------------------
# Toolchain and build.
# ---------------------------------------------------------------------------
$toolchainInfo = [ordered]@{
    rustc_version = $null
    cargo_version = $null
    rustc_verbose = $null
    active_toolchain = $null
}
Push-Location $source
try {
    $rustcVersionOutput = @(& rustc --version 2>&1)
    $toolchainInfo.rustc_version = Get-VersionLine $rustcVersionOutput '^rustc \d+\.\d+\.\d+'
    $cargoVersionOutput = @(& cargo --version 2>&1)
    $toolchainInfo.cargo_version = Get-VersionLine $cargoVersionOutput '^cargo \d+\.\d+\.\d+'

    $verboseLines = @(& rustc -Vv 2>&1 | ForEach-Object { $_.ToString() })
    $verboseStart = -1
    for ($i = 0; $i -lt $verboseLines.Count; $i++) {
        if ($verboseLines[$i] -match '^rustc \d+\.\d+\.\d+') { $verboseStart = $i; break }
    }
    if ($verboseStart -ge 0) {
        $verboseLines = @($verboseLines[$verboseStart..($verboseLines.Count - 1)])
    }
    $toolchainInfo.rustc_verbose = ($verboseLines -join "`n").Trim()

    $activeLines = @(& rustup show active-toolchain 2>&1 | ForEach-Object { $_.ToString() })
    $activeLine = @($activeLines | Where-Object { $_ -match '\S' } | Select-Object -Last 1)
    $toolchainInfo.active_toolchain = if ($activeLine.Count -gt 0) {
        $activeLine[0].Trim()
    } else {
        ($activeLines -join "`n").Trim()
    }
    foreach ($property in @('rustc_version', 'cargo_version', 'rustc_verbose', 'active_toolchain')) {
        if ($toolchainInfo[$property]) {
            $sanitized = $toolchainInfo[$property].Replace($source, '<workspace>/source')
            $toolchainInfo[$property] = $sanitized.Replace($workspace, '<workspace>')
        }
    }
} finally {
    Pop-Location
}
Write-Step "Toolchain: $($toolchainInfo.rustc_version) / $($toolchainInfo.cargo_version)"
if ($lock.rust_toolchain) {
    $expectedPrefix = "rustc $($lock.rust_toolchain) "
    if (-not $toolchainInfo.rustc_version.StartsWith($expectedPrefix, [StringComparison]::Ordinal)) {
        throw "Toolchain mismatch: expected rustc $($lock.rust_toolchain), got $($toolchainInfo.rustc_version)"
    }
}

$artifact = $null
$buildInfo = [ordered]@{
    command = 'cargo build --release --locked --bin zapfast'
    features = @()
    target_dir = $target
    exit_code = $null
    log = $null
}
if (-not $SkipBuild) {
    $buildLog = Join-Path $logs 'cargo-build.log'
    $buildInfo.log = $buildLog
    Write-Step "Building release binary with --locked (this can take several minutes)"
    Push-Location $source
    try {
        $buildOutput = & cargo build --release --locked --bin zapfast --target-dir $target 2>&1
        $buildExit = $LASTEXITCODE
    } finally {
        Pop-Location
    }
    $buildOutput | Set-Content -LiteralPath $buildLog -Encoding utf8
    $buildInfo.exit_code = $buildExit
    if ($buildExit -ne 0) {
        throw "Release build failed with exit $buildExit; see $buildLog"
    }
    $artifactPath = Join-Path $target 'release\zapfast.exe'
    if (-not (Test-Path -LiteralPath $artifactPath -PathType Leaf)) {
        throw "Release build reported success but the artifact is missing: $artifactPath"
    }
    $artifact = [ordered]@{
        path = $artifactPath
        sha256 = Get-Sha256 $artifactPath
        size = (Get-Item -LiteralPath $artifactPath).Length
        accepted_production_sha256 = $lock.accepted_production_binary_sha256
        binary_equivalent = ((Get-Sha256 $artifactPath) -eq ([string]$lock.accepted_production_binary_sha256).ToUpperInvariant())
    }
    Write-Step "Artifact: $($artifact.sha256) ($($artifact.size) bytes); binary-equivalent=$($artifact.binary_equivalent)"
}

$manifest = [ordered]@{
    schema = 2
    generated_utc = (Get-Date).ToUniversalTime().ToString('o')
    result = if ($SkipBuild) { 'INCOMPLETE' } else { 'PASS' }
    upstream = [ordered]@{
        repository = $repository
        tag = $lock.tag
        commit = $lock.commit
        tag_commit = $tagCommit
        cargo_lock_sha256 = $cargoLockHash
    }
    patch_set = [ordered]@{
        path = Split-Path -Leaf $patchSetPath
        series_sha256 = $seriesHash
        patches = @($patchSet.patches | ForEach-Object { [ordered]@{ file = $_.file; sha256 = $_.sha256; size = $_.size } })
    }
    asset_overlay = @($overlayRecords)
    source = [ordered]@{
        workspace_name = Split-Path -Leaf $workspace
        file_count = $sourceManifest.Count
        tree_sha256 = $sourceManifest.Hash
        manifest_path = 'source-manifest.txt'
        expected_files = $expectedFiles.Count
        expected_source_commit = $lock.accepted_source_commit
    }
    toolchain = $toolchainInfo
    build = [ordered]@{
        command = $buildInfo.command
        features = $buildInfo.features
        target_dir = '<caller-supplied>'
        status = if ($SkipBuild) { 'skipped' } elseif ($buildInfo.exit_code -eq 0) { 'success' } else { 'failed' }
        exit_code = $buildInfo.exit_code
        log = 'logs/cargo-build.log'
    }
    artifact = if ($artifact) {
        [ordered]@{
            path = 'target/release/zapfast.exe'
            sha256 = $artifact.sha256
            size = $artifact.size
            accepted_production_sha256 = $artifact.accepted_production_sha256
            binary_equivalent = $artifact.binary_equivalent
            uploaded = $false
        }
    } else { $null }
}

$manifestDefault = Join-Path $workspace 'reconstruction-manifest.json'
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestDefault -Encoding utf8
if ($ManifestPath) {
    $manifestFull = [System.IO.Path]::GetFullPath($ManifestPath)
    $manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestFull -Encoding utf8
}

if ($OutputDirectory) {
    $output = [System.IO.Path]::GetFullPath($OutputDirectory)
    New-Item -ItemType Directory -Force -Path $output | Out-Null
    if ($artifact) {
        Copy-Item -LiteralPath $artifact.path -Destination (Join-Path $output 'zapfast.exe') -Force
        "$($artifact.sha256)  zapfast.exe" | Set-Content -LiteralPath (Join-Path $output 'SHA256.txt') -Encoding ascii
    }
    Copy-Item -LiteralPath $sourceManifestPath -Destination (Join-Path $output 'source-manifest.txt') -Force
    Copy-Item -LiteralPath $manifestDefault -Destination (Join-Path $output 'reconstruction-manifest.json') -Force
}

Write-Step 'Reconstruction complete. The binary was not installed or launched.'
Write-Output "workspace=$workspace"
Write-Output "source_manifest=$sourceManifestPath"
Write-Output "reconstruction_manifest=$manifestDefault"
if ($artifact) {
    Write-Output "artifact=$($artifact.path)"
    Write-Output "artifact_sha256=$($artifact.sha256)"
    Write-Output "artifact_size=$($artifact.size)"
    Write-Output "binary_equivalent=$($artifact.binary_equivalent)"
}
