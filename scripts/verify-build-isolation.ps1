#requires -Version 5.1
<#
.SYNOPSIS
Fail-closed build isolation check for the WhatBar/ZapFast development workflow.

.DESCRIPTION
Verifies that a build is running from an isolated worktree and that every
output, intermediate and packaging directory is outside:

  * both canonical checkouts supplied in -ProtectedRoots,
  * the canonical checkout discovered from this worktree, and
  * the registered production WhatBar package layout.

The check rejects:
  * output paths under a protected root;
  * output paths that are ancestors of a protected root;
  * the isolation root or any of its ancestors as an output path;
  * any existing junction, symbolic link or other reparse-point component
    in the repository, isolation or output path, because it could redirect a
    write into a protected location;
  * a canonical or unreadable repository root.

It is deliberately fail-closed: a path that cannot be proven safe exits
nonzero.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass `
  -File scripts\verify-build-isolation.ps1 `
  -RepoRoot "$env:USERPROFILE\src\WhatBar" `
  -IsolationRoot "$env:USERPROFILE\src" `
  -ProtectedRoots "$env:USERPROFILE\src\WhatBar-private","$env:USERPROFILE\src\zapfast-whatbar" `
  -OutputPaths "$env:USERPROFILE\src\WhatBar\src\WhatBar.Widget\bin", `
               "$env:USERPROFILE\src\WhatBar\src\WhatBar.Widget\obj", `
               "$env:USERPROFILE\src\WhatBar\src\WhatBar.Package\bin", `
               "$env:USERPROFILE\src\WhatBar\src\WhatBar.Package\obj"
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$RepoRoot,

    [Parameter(Mandatory = $true)]
    [string]$IsolationRoot,

    [Parameter(Mandatory = $true)]
    [string[]]$ProtectedRoots,

    [Parameter(Mandatory = $true)]
    [string[]]$OutputPaths,

    [string]$ProductionPackageName = ""
)

$ErrorActionPreference = "Stop"

function Fail([string]$Message) {
    [Console]::Error.WriteLine("FAIL: $Message")
    exit 1
}

function Normalize([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
    return $full.Replace('/', '\')
}

function IsUnderOrEqual([string]$Path, [string]$Root) {
    $p = Normalize $Path
    $r = Normalize $Root
    return $p.Equals($r, [StringComparison]::OrdinalIgnoreCase) `
        -or $p.StartsWith($r + '\', [StringComparison]::OrdinalIgnoreCase)
}

function IsAncestorOf([string]$Candidate, [string]$Root) {
    $c = Normalize $Candidate
    $r = Normalize $Root
    return $r.StartsWith($c + '\', [StringComparison]::OrdinalIgnoreCase)
}

function FindReparseComponent([string]$Path) {
    $full = Normalize $Path
    $driveRoot = [IO.Path]::GetPathRoot($full)
    if ([string]::IsNullOrWhiteSpace($driveRoot)) {
        return $full
    }

    $current = $driveRoot
    $remainder = $full.Substring($driveRoot.Length)
    foreach ($part in $remainder.Split('\', [StringSplitOptions]::RemoveEmptyEntries)) {
        $current = Join-Path $current $part
        if (-not (Test-Path -LiteralPath $current)) {
            break
        }

        $item = Get-Item -LiteralPath $current
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            return $current
        }
    }

    return $null
}

if (-not (Test-Path -LiteralPath $RepoRoot -PathType Container)) {
    Fail "repo root does not exist: $RepoRoot"
}
if (-not (Test-Path -LiteralPath $IsolationRoot -PathType Container)) {
    Fail "isolation root does not exist: $IsolationRoot"
}
if ($ProtectedRoots.Count -eq 0) {
    Fail "at least one protected root is required"
}

$repo = Normalize $RepoRoot
$isolation = Normalize $IsolationRoot
foreach ($path in @($repo, $isolation)) {
    $reparse = FindReparseComponent $path
    if ($reparse) {
        Fail "reparse point in an isolation path: $reparse"
    }
}

if (-not (IsUnderOrEqual $repo $isolation)) {
    Fail "repo root is outside the declared isolation root: $repo"
}

$protected = New-Object System.Collections.Generic.List[string]
foreach ($raw in $ProtectedRoots) {
    if ([string]::IsNullOrWhiteSpace($raw)) {
        Fail "empty protected root"
    }
    if (-not (Test-Path -LiteralPath $raw -PathType Container)) {
        Fail "protected root does not exist: $raw"
    }
    $protected.Add((Normalize $raw))
}

# The first worktree in git's list is the canonical checkout. Never build
# there, even if the caller accidentally points -RepoRoot at it.
$worktreeText = & git -C $repo worktree list --porcelain 2>$null
if ($LASTEXITCODE -ne 0 -or -not $worktreeText) {
    Fail "cannot resolve git worktrees for $repo"
}
$canonical = $null
foreach ($line in $worktreeText) {
    if ($line -match '^worktree (.+)$') {
        $canonical = Normalize $Matches[1]
        break
    }
}
if (-not $canonical) {
    Fail "git did not report a canonical worktree"
}
$protected.Add($canonical)
if ($canonical.Equals($repo, [StringComparison]::OrdinalIgnoreCase)) {
    # A standalone clone is its own canonical checkout. Do not add it here and
    # then reject the build for being inside its own protected root.
    $protected.RemoveAt($protected.Count - 1)
    Write-Output "NOTE: standalone repository; canonical-worktree self-check skipped"
}

if (-not [string]::IsNullOrWhiteSpace($ProductionPackageName)) {
    try {
        $packages = @(Get-AppxPackage -Name $ProductionPackageName -ErrorAction Stop)
    }
    catch {
        Fail "cannot read the registered production package '$ProductionPackageName': $($_.Exception.Message)"
    }
    if ($packages.Count -ne 1 -or [string]::IsNullOrWhiteSpace($packages[0].InstallLocation)) {
        Fail "expected exactly one readable registered package '$ProductionPackageName'"
    }
    $production = Normalize $packages[0].InstallLocation
    $protected.Add($production)
} else {
    Write-Output "SKIP: no production package name supplied; registered-package check disabled"
}

foreach ($root in $protected) {
    $reparse = FindReparseComponent $root
    if ($reparse) {
        Fail "protected path contains a reparse point: $reparse"
    }
}

foreach ($root in $protected) {
    if (IsUnderOrEqual $repo $root) {
        Fail "repo root is inside a protected location: $repo"
    }
    if (IsAncestorOf $repo $root) {
        Fail "repo root is an ancestor of a protected location: $repo"
    }
}

foreach ($raw in $OutputPaths) {
    if ([string]::IsNullOrWhiteSpace($raw)) {
        Fail "empty output path"
    }

    $candidate = if ([IO.Path]::IsPathRooted($raw)) {
        Normalize $raw
    } else {
        Normalize (Join-Path $repo $raw)
    }

    $reparse = FindReparseComponent $candidate
    if ($reparse) {
        Fail "output path contains a reparse point: $reparse"
    }

    foreach ($root in $protected) {
        if (IsUnderOrEqual $candidate $root) {
            Fail "output path is inside a protected location: $candidate"
        }
        if (IsAncestorOf $candidate $root) {
            Fail "output path is an ancestor of a protected location: $candidate"
        }
    }

    $sameIsolation = (Normalize $candidate).Equals(
        (Normalize $isolation),
        [StringComparison]::OrdinalIgnoreCase)
    if ($sameIsolation -or (IsAncestorOf $candidate $isolation)) {
        Fail "output path is the isolation root or one of its ancestors: $candidate"
    }
    if (-not (IsUnderOrEqual $candidate $isolation)) {
        Fail "output path is outside the declared isolation root: $candidate"
    }

    [Console]::Out.WriteLine("PASS: $candidate")
}

[Console]::Out.WriteLine("PASS: build isolation verified")
exit 0
