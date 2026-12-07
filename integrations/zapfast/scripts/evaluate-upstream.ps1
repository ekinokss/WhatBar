#requires -Version 7.0
<#
.SYNOPSIS
Evaluate a newer upstream ZapFast candidate against the WhatBar patch kit.

.DESCRIPTION
This is deliberately separate from reconstruct.ps1:

- it validates the patch set, candidate ref and candidate identity;
- it fetches the candidate commit and builds/tests the pristine newer upstream;
- then it attempts the patch series in declared order with git apply --check
  before each apply;
- a conflict is reported, never fuzzy-applied or repaired;
- if every patch applies, it builds/tests the patched candidate;
- it never writes the accepted lock or expected-source manifest;
- it never installs or launches the candidate;
- skipped builds or tests are reported as INCOMPLETE, never PASS.

The pristine build runs before patch evaluation, so a changed commit is
actually tested instead of merely failing at the pinned-commit check.

.PARAMETER RetainArtifact
Copy the patched executable into the output directory. This is opt-in and is
not used by the public CI workflows. Reports and checksums are always written.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CandidateRef,
    [string]$CandidateCommit,
    [Parameter(Mandatory = $true)][string]$WorkspacePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$KitRoot = (Split-Path -Parent $PSScriptRoot),
    [int]$CompatibilityRevision = 1,
    [switch]$SkipBuild,
    [switch]$SkipTests,
    [switch]$RetainArtifact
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

function Invoke-Git {
    param([string]$WorkDir, [string[]]$Arguments, [switch]$AllowFailure)
    $outputText = & git -C $WorkDir @Arguments 2>&1
    $code = $LASTEXITCODE
    $text = ($outputText | Out-String).TrimEnd()
    if ($code -ne 0 -and -not $AllowFailure) { throw "git $($Arguments -join ' ') failed:`n$text" }
    return [pscustomobject]@{ ExitCode = $code; Output = $text }
}

function Normalize-CandidateRef([string]$Ref) {
    $value = $Ref.Trim()
    if ($value -match '^[0-9a-fA-F]{40}$') {
        return [pscustomobject]@{ Value = $value.ToLowerInvariant(); Kind = 'commit' }
    }
    if ($value -notmatch '^[A-Za-z0-9][A-Za-z0-9._/-]{0,199}$') {
        throw "Candidate ref contains unsupported characters: $Ref"
    }
    if ($value -match '\.\.|@\{|//|^-|\.lock$|/$') {
        throw "Candidate ref is not a safe Git ref: $Ref"
    }
    return [pscustomobject]@{ Value = $value; Kind = 'ref' }
}

function Invoke-CargoPhase {
    param([string]$Phase, [string[]]$Arguments, [switch]$TestPhase)
    $log = Join-Path $logs "$Phase.log"
    Push-Location $source
    try {
        $text = & cargo @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally {
        Pop-Location
    }
    $text | Set-Content -LiteralPath $log -Encoding utf8
    $summary = @($text | Where-Object { $_ -match '^test result:' } | Select-Object -Last 1)
    $entry = [ordered]@{
        status       = 'failed'
        exit_code    = $code
        log          = "logs/$Phase.log"
        summary      = ($summary -join ' ')
        tests_passed = $null
        tests_failed = $null
        reason       = $null
    }
    if ($code -ne 0) {
        $entry.reason = "cargo exited with $code"
        return $entry
    }
    if (-not $TestPhase) {
        $entry.status = 'success'
        return $entry
    }
    if ($summary.Count -eq 0 -or $summary[0] -notmatch 'test result: ok\. (\d+) passed; (\d+) failed;') {
        $entry.status = 'incomplete'
        $entry.reason = 'no successful cargo test summary was produced'
        return $entry
    }
    $entry.tests_passed = [int]$Matches[1]
    $entry.tests_failed = [int]$Matches[2]
    if ($entry.tests_failed -ne 0 -or $entry.tests_passed -eq 0) {
        $entry.status = 'incomplete'
        $entry.reason = 'no tests passed'
    } else {
        $entry.status = 'success'
    }
    return $entry
}

function Get-ArtifactRecord([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return [ordered]@{
        sha256 = Get-Sha256 $Path
        size   = (Get-Item -LiteralPath $Path).Length
    }
}

function Convert-PatchReport($Items) {
    return @($Items | ForEach-Object {
            [ordered]@{
                file         = $_.file
                sha256       = $_.sha256
                size         = $_.size
                status       = $_.status
                check_output = $_.check_output
                apply_output = $_.apply_output
            }
        })
}

$kit = (Get-Item -LiteralPath $KitRoot).FullName
$lock = Get-Content -LiteralPath (Join-Path $kit 'upstream.lock') -Raw | ConvertFrom-Json
$workspace = [System.IO.Path]::GetFullPath($WorkspacePath)
$output = [System.IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $workspace) { throw "Workspace already exists: $workspace" }
New-Item -ItemType Directory -Force -Path $workspace, $output | Out-Null
$source = Join-Path $workspace 'source'
$target = Join-Path $workspace 'target'
$logs = Join-Path $workspace 'logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null

$report = [ordered]@{
    schema              = 2
    generated_utc       = (Get-Date).ToUniversalTime().ToString('o')
    result              = 'INCOMPLETE'
    reasons             = @()
    error               = $null
    pinned_tag          = $lock.tag
    pinned_commit       = $lock.commit
    candidate_ref       = $CandidateRef
    requested_commit    = $CandidateCommit
    resolved_commit     = $null
    candidate_kind      = $null
    cargo_lock_sha256   = $null
    patch_integrity     = $null
    patches             = @()
    patch_result        = 'not_attempted'
    pristine_build      = $null
    pristine_tests      = $null
    pristine_artifact   = $null
    patched_build       = $null
    patched_tests       = $null
    patched_artifact    = $null
    asset_overlay       = @()
    artifact_retained   = $false
    artifact_sha256     = $null
    artifact_size       = $null
    artifact_uploaded   = $false
}

$fatal = $null
try {
    $normalized = Normalize-CandidateRef $CandidateRef
    $report.candidate_ref = $normalized.Value
    $report.candidate_kind = $normalized.Kind
    if ($CandidateCommit) {
        if ($CandidateCommit -notmatch '^[0-9a-fA-F]{40}$') {
            throw "Candidate commit is not a 40-character SHA: $CandidateCommit"
        }
        $report.requested_commit = $CandidateCommit.ToLowerInvariant()
    }

    # Patch integrity is verified before any upstream source is fetched.
    $patchSetPath = Join-Path $kit $lock.patch_set
    $patchSet = Get-Content -LiteralPath $patchSetPath -Raw | ConvertFrom-Json
    if ([int]$patchSet.schema -ne 1) { throw "Unsupported patch-set schema: $($patchSet.schema)" }
    if ($patchSet.upstream_commit -ne $lock.commit) {
        throw "Patch set belongs to upstream $($patchSet.upstream_commit), lock pins $($lock.commit)"
    }
    if (@($patchSet.patches).Count -eq 0) { throw 'Patch set is empty' }
    $patchDir = Join-Path $kit 'patches'
    $patches = @()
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
        $patches += [pscustomobject]@{
            file          = $patch.file
            sha256        = $actualHash
            size          = $size
            path          = $patchPath
            status        = 'not_attempted'
            check_output  = $null
            apply_output  = $null
        }
    }
    $seriesText = ($seriesLines -join "`n") + "`n"
    $seriesHash = Get-Sha256Text $seriesText
    if ($seriesHash -ne ([string]$patchSet.series_sha256).ToUpperInvariant()) {
        throw "Patch-set hash mismatch: expected $($patchSet.series_sha256), got $seriesHash"
    }
    $report.patch_integrity = [ordered]@{ result = 'PASS'; series_sha256 = $seriesHash }
    $report.patches = Convert-PatchReport $patches
    Write-Step "Patch set verified: $seriesHash"

    # Fetch only the requested candidate. No pin check is used to reject a
    # changed commit; a changed candidate is the subject of the evaluation.
    (Invoke-Git $workspace @('init', '-q', $source)) | Out-Null
    (Invoke-Git $source @('remote', 'add', 'origin', $lock.repository)) | Out-Null
    (Invoke-Git $source @('config', 'core.autocrlf', 'false')) | Out-Null
    (Invoke-Git $source @('config', 'core.eol', 'lf')) | Out-Null

    $fetchRefs = if ($normalized.Kind -eq 'commit') {
        @($normalized.Value)
    } elseif ($normalized.Value -like 'refs/*') {
        @($normalized.Value)
    } else {
        @("refs/tags/$($normalized.Value)", "refs/heads/$($normalized.Value)")
    }
    $fetchSucceeded = $false
    $fetchDiagnostics = New-Object System.Collections.Generic.List[string]
    foreach ($fetchRef in $fetchRefs) {
        $fetch = Invoke-Git $source @('fetch', '--no-tags', '--depth', '1', 'origin', $fetchRef) -AllowFailure
        if ($fetch.ExitCode -eq 0) {
            $fetchSucceeded = $true
            break
        }
        $fetchDiagnostics.Add("$fetchRef`: $($fetch.Output)")
    }
    if (-not $fetchSucceeded) {
        throw "Could not fetch candidate $($normalized.Value).`n$($fetchDiagnostics -join "`n")"
    }
    $resolved = (Invoke-Git $source @('rev-parse', 'FETCH_HEAD^{commit}')).Output.Trim()
    if ($resolved -notmatch '^[0-9a-f]{40}$') { throw "Could not resolve candidate commit: $resolved" }
    if ($report.requested_commit -and $resolved -ne $report.requested_commit) {
        throw "Candidate identity mismatch: fetched $resolved, expected $($report.requested_commit)"
    }
    $report.resolved_commit = $resolved
    (Invoke-Git $source @('checkout', '--detach', $resolved)) | Out-Null
    $status = (Invoke-Git $source @('status', '--porcelain')).Output
    if (-not [string]::IsNullOrWhiteSpace($status)) {
        throw "Candidate checkout is not clean:`n$status"
    }
    $cargoLockPath = Join-Path $source 'Cargo.lock'
    if (-not (Test-Path -LiteralPath $cargoLockPath -PathType Leaf)) {
        throw 'Candidate checkout has no Cargo.lock; locked build is required'
    }
    $report.cargo_lock_sha256 = Get-Sha256 $cargoLockPath
    Write-Step "Candidate verified: $resolved"

    if ($SkipBuild) {
        $report.pristine_build = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'build skipped by caller' }
        $report.pristine_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'tests skipped because build was skipped' }
    } else {
        Write-Step 'Building pristine candidate with --locked'
        $report.pristine_build = Invoke-CargoPhase -Phase 'pristine-build' -Arguments @('build', '--release', '--locked', '--bin', 'zapfast', '--target-dir', $target)
        if ($report.pristine_build.status -eq 'success') {
            $pristineArtifactPath = Join-Path $target 'release\zapfast.exe'
            if (-not (Test-Path -LiteralPath $pristineArtifactPath -PathType Leaf)) {
                $report.pristine_build.status = 'failed'
                $report.pristine_build.reason = 'cargo reported success but the pristine artifact is missing'
            } else {
                $report.pristine_artifact = Get-ArtifactRecord $pristineArtifactPath
            }
        }
        if (-not $SkipTests -and $report.pristine_build.status -eq 'success') {
            Write-Step 'Testing pristine candidate'
            $report.pristine_tests = Invoke-CargoPhase -Phase 'pristine-tests' -Arguments @('test', '--release', '--lib', '--locked', '--target-dir', $target) -TestPhase
        } elseif (-not $SkipTests) {
            $report.pristine_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'pristine build did not succeed' }
        } else {
            $report.pristine_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'tests skipped by caller' }
        }
    }

    # Apply in declared order. Each patch is checked immediately before it is
    # applied; a failure leaves later patches explicitly not attempted.
    $patchFailure = $null
    for ($i = 0; $i -lt $patches.Count; $i++) {
        $entry = $patches[$i]
        Write-Step "Checking $($entry.file)"
        $check = Invoke-Git $source @('apply', '--check', '--verbose', $entry.path) -AllowFailure
        $entry.check_output = $check.Output
        if ($check.ExitCode -ne 0) {
            $entry.status = 'conflict'
            $report.patch_result = 'conflict'
            $patchFailure = "Patch conflict in $($entry.file); reconstruction refused."
            break
        }
        Write-Step "Applying $($entry.file)"
        $apply = Invoke-Git $source @('apply', '--index', $entry.path) -AllowFailure
        $entry.apply_output = $apply.Output
        if ($apply.ExitCode -ne 0) {
            $entry.status = 'failed'
            $report.patch_result = 'failed'
            $patchFailure = "Patch apply failed in $($entry.file); reconstruction refused."
            break
        }
        $entry.status = 'applied'
    }
    if (-not $patchFailure) { $report.patch_result = 'applied' }
    $report.patches = Convert-PatchReport $patches

    if ($report.patch_result -eq 'applied') {
        $overlayRecords = @()
        if ($lock.PSObject.Properties['asset_overlay'] -and $lock.asset_overlay) {
            $overlayRoot = Join-Path $kit $lock.asset_overlay.source_directory
            foreach ($asset in @($lock.asset_overlay.files)) {
                $sourceAsset = Join-Path $overlayRoot ($asset.source -replace '/', '\')
                $destination = Join-Path $source ($asset.destination -replace '/', '\')
                if (-not (Test-Path -LiteralPath $sourceAsset -PathType Leaf)) {
                    throw "Asset overlay source is missing: $sourceAsset"
                }
                if ((Get-Sha256 $sourceAsset) -ne ([string]$asset.sha256).ToUpperInvariant()) {
                    throw "Asset overlay hash mismatch: $($asset.source)"
                }
                if ((Get-Item -LiteralPath $sourceAsset).Length -ne [long]$asset.size) {
                    throw "Asset overlay size mismatch: $($asset.source)"
                }
                $destinationDirectory = Split-Path -Parent $destination
                if (-not (Test-Path -LiteralPath $destinationDirectory)) {
                    New-Item -ItemType Directory -Force -Path $destinationDirectory | Out-Null
                }
                Copy-Item -LiteralPath $sourceAsset -Destination $destination -Force
                $overlayRecords += [ordered]@{
                    destination = $asset.destination
                    sha256      = Get-Sha256 $destination
                    size        = (Get-Item -LiteralPath $destination).Length
                }
            }
        }
        if ($overlayRecords.Count -eq 0) { throw 'Asset overlay was not applied' }
        (Invoke-Git $source @('add', '-A')) | Out-Null
        $report.asset_overlay = @($overlayRecords)
        if ($CompatibilityRevision -lt 1) { throw 'CompatibilityRevision must be >= 1' }
        Set-Content -LiteralPath (Join-Path $source 'whatbar-compat-revision.txt') `
            -Value $CompatibilityRevision -NoNewline -Encoding ascii
        $report.compatibility_revision = $CompatibilityRevision

        if ($SkipBuild) {
            $report.patched_build = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'build skipped by caller' }
            $report.patched_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'tests skipped because build was skipped' }
        } else {
            Write-Step 'Building patched candidate with --locked'
            $report.patched_build = Invoke-CargoPhase -Phase 'patched-build' -Arguments @('build', '--release', '--locked', '--bin', 'zapfast', '--target-dir', $target)
            if ($report.patched_build.status -eq 'success') {
                $patchedArtifactPath = Join-Path $target 'release\zapfast.exe'
                if (-not (Test-Path -LiteralPath $patchedArtifactPath -PathType Leaf)) {
                    $report.patched_build.status = 'failed'
                    $report.patched_build.reason = 'cargo reported success but the patched artifact is missing'
                } else {
                    $report.patched_artifact = Get-ArtifactRecord $patchedArtifactPath
                    $report.artifact_sha256 = $report.patched_artifact.sha256
                    $report.artifact_size = $report.patched_artifact.size
                    if ($RetainArtifact) {
                        Copy-Item -LiteralPath $patchedArtifactPath -Destination (Join-Path $output 'zapfast-candidate.exe') -Force
                        "$($report.artifact_sha256)  zapfast.exe" | Set-Content -LiteralPath (Join-Path $output 'SHA256.txt') -Encoding ascii
                        $report.artifact_retained = $true
                    }
                }
            }
            if (-not $SkipTests -and $report.patched_build.status -eq 'success') {
                Write-Step 'Testing patched candidate'
                $report.patched_tests = Invoke-CargoPhase -Phase 'patched-tests' -Arguments @('test', '--release', '--lib', '--locked', '--target-dir', $target) -TestPhase
            } elseif (-not $SkipTests) {
                $report.patched_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'patched build did not succeed' }
            } else {
                $report.patched_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = 'tests skipped by caller' }
            }
        }
    } else {
        $report.patched_build = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = $patchFailure }
        $report.patched_tests = [ordered]@{ status = 'skipped'; exit_code = $null; log = $null; summary = $null; tests_passed = $null; tests_failed = $null; reason = $patchFailure }
        $report.reasons += $patchFailure
    }
} catch {
    $fatal = $_.Exception.Message
    $report.error = $fatal
}

# A result is PASS only when both pristine and patched builds/tests succeeded.
$pristineBuildOk = $report.pristine_build -and $report.pristine_build.status -eq 'success'
$pristineTestsOk = $report.pristine_tests -and $report.pristine_tests.status -eq 'success'
$patchedBuildOk = $report.patched_build -and $report.patched_build.status -eq 'success'
$patchedTestsOk = $report.patched_tests -and $report.patched_tests.status -eq 'success'

if ($fatal) {
    $report.result = 'FAIL'
    if ($report.reasons -notcontains $fatal) { $report.reasons += $fatal }
} elseif (-not $SkipBuild -and -not $pristineBuildOk) {
    $report.result = 'FAIL'
    $report.reasons += 'pristine build did not succeed'
} elseif (-not $SkipBuild -and -not $SkipTests -and -not $pristineTestsOk) {
    $report.result = 'FAIL'
    $report.reasons += 'pristine tests did not succeed'
} elseif ($report.patch_result -eq 'conflict') {
    $report.result = 'CONFLICT'
} elseif ($report.patch_result -ne 'applied') {
    $report.result = 'FAIL'
    $report.reasons += 'patch series did not apply'
} elseif (-not $SkipBuild -and -not $patchedBuildOk) {
    $report.result = 'FAIL'
    $report.reasons += 'patched build did not succeed'
} elseif (-not $SkipBuild -and -not $SkipTests -and -not $patchedTestsOk) {
    $report.result = 'FAIL'
    $report.reasons += 'patched tests did not succeed'
} elseif ($SkipBuild -or $SkipTests) {
    $report.result = 'INCOMPLETE'
    $report.reasons += 'build or tests were skipped; this is not an accepted candidate'
} else {
    $report.result = 'PASS'
}

$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $output 'compatibility-report.json') -Encoding utf8
$pristineBuildText = if ($report.pristine_build) { $report.pristine_build.status } else { 'SKIPPED' }
$pristineTestsText = if ($report.pristine_tests) { $report.pristine_tests.status } else { 'SKIPPED' }
$patchedBuildText = if ($report.patched_build) { $report.patched_build.status } else { 'SKIPPED' }
$patchedTestsText = if ($report.patched_tests) { $report.patched_tests.status } else { 'SKIPPED' }
Write-Output "result=$($report.result) patch_result=$($report.patch_result) pristine_build=$pristineBuildText pristine_tests=$pristineTestsText patched_build=$patchedBuildText patched_tests=$patchedTestsText"
if ($report.result -ne 'PASS') { exit 1 }
exit 0
