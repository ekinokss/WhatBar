#requires -Version 7.0
<#
.SYNOPSIS
Deliberate fail-closed checks for the zapfast reconstruction pipeline.

.DESCRIPTION
Runs two negative tests against the real pinned upstream fetch:
1. upstream identity mismatch: tag resolves to a different commit than the lock;
2. patch conflict: the patch series cannot apply to the pristine source.
Both must exit non-zero. No artifact may be produced.

The tests fetch upstream twice at depth 1. They do not build and never touch a
WhatsApp account or the production deployment.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$WorkRoot,
    [string]$ReconstructScript = (Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\reconstruct.ps1')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$kit = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
$reconstruct = (Get-Item -LiteralPath $ReconstructScript).FullName
$lockPath = Join-Path $kit 'upstream.lock'
$patchSetPath = Join-Path $kit 'patch-set.json'
$expectedManifestPath = Join-Path $kit 'expected-source-manifest.json'
$lock = Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json
$patchSet = Get-Content -LiteralPath $patchSetPath -Raw | ConvertFrom-Json
$expected = Get-Content -LiteralPath $expectedManifestPath -Raw | ConvertFrom-Json

$root = [System.IO.Path]::GetFullPath($WorkRoot)
if (Test-Path -LiteralPath $root) {
    throw "Test root already exists; choose a new path: $root"
}
New-Item -ItemType Directory -Force -Path $root | Out-Null

function Invoke-Reconstruction {
    param([string[]]$Arguments)
    $output = & pwsh -NoProfile -ExecutionPolicy Bypass -File $reconstruct @Arguments 2>&1
    $code = $LASTEXITCODE
    return [pscustomobject]@{ ExitCode = $code; Output = (($output | Out-String).TrimEnd()) }
}

$results = New-Object System.Collections.Generic.List[object]

# ---------------------------------------------------------------------------
# 1. Upstream identity mismatch.
# ---------------------------------------------------------------------------
Write-Host '==> Test: upstream identity mismatch'
$identityRoot = Join-Path $root 'identity'
New-Item -ItemType Directory -Force -Path $identityRoot | Out-Null
$badCommit = '1111111111111111111111111111111111111111'

$badLock = $lock | ConvertTo-Json -Depth 10 | ConvertFrom-Json
$badLock.commit = $badCommit
$badPatchSet = $patchSet | ConvertTo-Json -Depth 10 | ConvertFrom-Json
$badPatchSet.upstream_commit = $badCommit
$badExpected = $expected | ConvertTo-Json -Depth 10 | ConvertFrom-Json
$badExpected.upstream_commit = $badCommit

$badLockPath = Join-Path $identityRoot 'upstream.lock'
$badPatchSetPath = Join-Path $identityRoot 'patch-set.json'
$badExpectedPath = Join-Path $identityRoot 'expected-source-manifest.json'
$badLock | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $badLockPath -Encoding utf8
$badPatchSet | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $badPatchSetPath -Encoding utf8
$badExpected | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $badExpectedPath -Encoding utf8

$identityWorkspace = Join-Path $identityRoot 'workspace'
$identity = Invoke-Reconstruction @(
    '-WorkspacePath', $identityWorkspace,
    '-KitRoot', $kit,
    '-LockFile', $badLockPath,
    '-PatchSetFile', $badPatchSetPath,
    '-ExpectedManifestFile', $badExpectedPath,
    '-SkipBuild'
)
$identity.Output | Set-Content -LiteralPath (Join-Path $identityRoot 'output.log') -Encoding utf8
$identityArtifact = Test-Path -LiteralPath (Join-Path $identityWorkspace 'target\release\zapfast.exe')
$identityPass = $identity.ExitCode -ne 0 -and -not $identityArtifact -and
    $identity.Output -match 'Upstream identity mismatch'
$results.Add([pscustomobject]@{
        test = 'upstream identity mismatch'
        exit_code = $identity.ExitCode
        artifact_created = $identityArtifact
        result = if ($identityPass) { 'PASS' } else { 'FAIL' }
    })
Write-Host "identity_exit=$($identity.ExitCode) artifact=$identityArtifact result=$($results[-1].result)"

# ---------------------------------------------------------------------------
# 2. Patch conflict.
# ---------------------------------------------------------------------------
Write-Host '==> Test: patch conflict'
$conflictRoot = Join-Path $root 'conflict'
$conflictPatches = Join-Path $conflictRoot 'patches'
New-Item -ItemType Directory -Force -Path $conflictPatches | Out-Null

$conflictPatch = @'
diff --git a/src/main.rs b/src/main.rs
--- a/src/main.rs
+++ b/src/main.rs
@@ -1,1 +1,1 @@
-this line does not exist in pristine upstream
+deliberate conflict
'@
$conflictPatchPath = Join-Path $conflictPatches '9999-conflict.patch'
$conflictPatch | Set-Content -LiteralPath $conflictPatchPath -Encoding ascii
$conflictHash = (Get-FileHash -LiteralPath $conflictPatchPath -Algorithm SHA256).Hash
$conflictSize = (Get-Item -LiteralPath $conflictPatchPath).Length
$seriesText = "9999-conflict.patch:$conflictHash`n"
$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $conflictSeries = ([BitConverter]::ToString($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($seriesText)))).Replace('-', '')
} finally {
    $sha.Dispose()
}
$conflictPatchSet = [ordered]@{
    schema = 1
    upstream_commit = $lock.commit
    patches = @([ordered]@{ file = '9999-conflict.patch'; sha256 = $conflictHash; size = $conflictSize })
    series_sha256 = $conflictSeries
}
$conflictPatchSetPath = Join-Path $conflictRoot 'patch-set.json'
$conflictPatchSet | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $conflictPatchSetPath -Encoding utf8

$conflictWorkspace = Join-Path $conflictRoot 'workspace'
$conflict = Invoke-Reconstruction @(
    '-WorkspacePath', $conflictWorkspace,
    '-KitRoot', $kit,
    '-LockFile', $lockPath,
    '-PatchSetFile', $conflictPatchSetPath,
    '-PatchDirectory', $conflictPatches,
    '-ExpectedManifestFile', $expectedManifestPath,
    '-SkipBuild'
)
$conflict.Output | Set-Content -LiteralPath (Join-Path $conflictRoot 'output.log') -Encoding utf8
$conflictArtifact = Test-Path -LiteralPath (Join-Path $conflictWorkspace 'target\release\zapfast.exe')
$conflictPass = $conflict.ExitCode -ne 0 -and -not $conflictArtifact -and
    $conflict.Output -match 'Patch conflict'
$results.Add([pscustomobject]@{
        test = 'patch conflict'
        exit_code = $conflict.ExitCode
        artifact_created = $conflictArtifact
        result = if ($conflictPass) { 'PASS' } else { 'FAIL' }
    })
Write-Host "conflict_exit=$($conflict.ExitCode) artifact=$conflictArtifact result=$($results[-1].result)"

$results | Format-Table -AutoSize | Out-String -Width 160 | Write-Output
$failed = @($results | Where-Object { $_.result -ne 'PASS' })
if ($failed.Count -gt 0) {
    exit 1
}
Write-Output 'RESULT PASS: reconstruction refused both deliberate failures'
exit 0
