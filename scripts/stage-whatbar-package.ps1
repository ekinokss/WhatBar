#requires -Version 7.0
<#
.SYNOPSIS
Stage a WhatBar packaging tree with an explicit MSIX publisher.

.DESCRIPTION
The committed Package.appxmanifest keeps the development publisher. A public
build must use the exact subject of its signing certificate, and that identity
is not approved yet. This script copies the tracked repository into a fresh
staging directory and changes only the staged manifest. The source tree is
never modified.

The caller supplies -Publisher from the signing pipeline. With no -Publisher,
the staged tree keeps the committed development identity, which is suitable for
local/CI inspection only.

This does not sign, install, launch or upload a package.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$OutputRoot,
    [string]$Publisher,
    [string]$Version,
    [string]$IdentityName,
    [string]$Configuration = 'Release',
    [string]$Platform = 'x64'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
$stage = [System.IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $stage) {
    throw "Staging directory already exists: $stage"
}
if ($stage.StartsWith($repo, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'Staging directory must be outside the source checkout.'
}

if ($Publisher) {
    if ($Publisher -notmatch '^CN=') {
        throw 'Publisher must be a full X.500 subject beginning with CN=.'
    }
    if ($Publisher -match '["<>]') {
        throw 'Publisher contains characters that are not valid in the manifest.'
    }
}
if ($Version -and $Version -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    throw 'Version must be a four-part numeric MSIX version.'
}
if ($IdentityName -and $IdentityName -notmatch '^[A-Za-z0-9._-]+$') {
    throw 'IdentityName contains characters that are not valid in the manifest.'
}

New-Item -ItemType Directory -Force -Path $stage | Out-Null
Push-Location $repo
try {
    # Copy tracked files only; never copy bin/obj, package layouts or a .git.
    $archive = Join-Path ([System.IO.Path]::GetTempPath()) ("whatbar-stage-" + [guid]::NewGuid().ToString('N') + '.tar')
    try {
        & git archive --format=tar --output=$archive HEAD
        if ($LASTEXITCODE -ne 0) { throw 'git archive failed' }
        & tar -xf $archive -C $stage
        if ($LASTEXITCODE -ne 0) { throw 'tar extraction failed' }
    } finally {
        if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
    }
} finally {
    Pop-Location
}

$manifest = Join-Path $stage 'src\WhatBar.Package\Package.appxmanifest'
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    throw "Staged manifest is missing: $manifest"
}
if ($Publisher -or $Version -or $IdentityName) {
    $text = Get-Content -LiteralPath $manifest -Raw
    $updated = $text
    if ($IdentityName) {
        $replaced = [regex]::Replace(
            $updated,
            '(<Identity\b[^>]*?\bName=")[^"]*(")',
            ('${1}' + $IdentityName + '${2}'),
            [System.Text.RegularExpressions.RegexOptions]::None)
        if ($replaced -eq $updated) {
            throw 'The staged manifest has no Identity Name attribute to replace.'
        }
        $updated = $replaced
    }
    if ($Publisher) {
        $replaced = [regex]::Replace(
            $updated,
            '(<Identity\b[^>]*?\bPublisher=")[^"]*(")',
            ('${1}' + $Publisher + '${2}'),
            [System.Text.RegularExpressions.RegexOptions]::None)
        if ($replaced -eq $updated) {
            throw 'The staged manifest has no Publisher attribute to replace.'
        }
        $updated = $replaced
    }
    if ($Version) {
        $replaced = [regex]::Replace(
            $updated,
            '(<Identity\b[^>]*?\bVersion=")[^"]*(")',
            ('${1}' + $Version + '${2}'),
            [System.Text.RegularExpressions.RegexOptions]::None)
        if ($replaced -eq $updated) {
            throw 'The staged manifest has no Version attribute to replace.'
        }
        $updated = $replaced
    }
    Set-Content -LiteralPath $manifest -Value $updated -Encoding utf8 -NoNewline
}

$hash = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
[pscustomobject]@{
    result = 'PASS'
    source = $repo
    staging = $stage
    publisher = if ($Publisher) { $Publisher } else { 'committed development identity' }
    identity_name = if ($IdentityName) { $IdentityName } else { 'committed manifest identity' }
    version = if ($Version) { $Version } else { 'committed manifest version' }
    manifest_sha256 = $hash
    configuration = $Configuration
    platform = $Platform
} | ConvertTo-Json -Depth 3
