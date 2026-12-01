#requires -Version 7.0
<#
.SYNOPSIS
Run the Rust regression suites against a reconstructed ZapFast workspace.

.DESCRIPTION
Used by the public CI workflows after reconstruction. It does not build the
binary itself; the reconstruction/build step must succeed first. All tests are
synthetic; no live WhatsApp account is used.

The caller may supply -LogPath to retain the complete runner log for CI
diagnostics. A failed suite writes its tail to the log and exits non-zero.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$TargetDirectory,
    [string]$LogPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$sourcePath = (Get-Item -LiteralPath $Source).FullName
$targetPath = [System.IO.Path]::GetFullPath($TargetDirectory)
$logLines = New-Object System.Collections.Generic.List[string]

function Write-Log([string]$Text) {
    Write-Host $Text
    $logLines.Add($Text)
}

$checks = @(
    @{ name = 'rustfmt'; args = @('fmt', '--all', '--', '--check') },
    @{ name = 'whatbar-bridge'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, 'whatbar::', '--', '--test-threads=1') },
    @{ name = 'archive'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, 'archive::tests::', '--', '--test-threads=1') },
    @{ name = 'worker'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, 'backend::worker::tests::', '--', '--test-threads=1') },
    @{ name = 'app'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, 'app::tests::', '--', '--test-threads=1') },
    @{ name = 'call-actions'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, 'whatbar_call_actions_are_disabled_by_default', '--', '--test-threads=1') },
    @{ name = 'read-all'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, 'read_all', '--', '--test-threads=1') },
    # Every applicable upstream library test, not only the WhatBar-focused
    # filters above. This runs last so a diagnosis names the narrow suite first.
    @{ name = 'full-library'; args = @('test', '--release', '--lib', '--locked', '--target-dir', $targetPath, '--', '--test-threads=1') }
)

try {
    Push-Location $sourcePath
    try {
        foreach ($check in $checks) {
            Write-Log "==> $($check.name)"
            $output = & cargo @($check.args) 2>&1
            $code = $LASTEXITCODE
            $summary = @($output | Where-Object { $_ -match '^test result:' } | Select-Object -Last 1)
            if ($code -ne 0) {
                $output | Select-Object -Last 60 | ForEach-Object { Write-Log $_ }
                throw "Regression suite '$($check.name)' failed with exit $code"
            }
            if ($check.name -ne 'rustfmt') {
                if ($summary.Count -eq 0 -or $summary[0] -notmatch 'test result: ok\. (\d+) passed; (\d+) failed;') {
                    $output | Select-Object -Last 30 | ForEach-Object { Write-Log $_ }
                    throw "Regression suite '$($check.name)' produced no successful test summary"
                }
                if ([int]$Matches[1] -eq 0 -or [int]$Matches[2] -ne 0) {
                    $output | Select-Object -Last 30 | ForEach-Object { Write-Log $_ }
                    throw "Regression suite '$($check.name)' did not pass any tests"
                }
            }
            Write-Log "PASS $($check.name): $($summary -join ' ')"
        }
    } finally {
        Pop-Location
    }
    Write-Log 'RESULT PASS: Rust regression suites completed'
} finally {
    if ($LogPath) {
        $logFull = [System.IO.Path]::GetFullPath($LogPath)
        $logParent = Split-Path -Parent $logFull
        if ($logParent -and -not (Test-Path -LiteralPath $logParent)) {
            New-Item -ItemType Directory -Force -Path $logParent | Out-Null
        }
        $logLines | Set-Content -LiteralPath $logFull -Encoding utf8
    }
}
