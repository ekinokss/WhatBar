#!/usr/bin/env python3
"""Build the corresponding-source kit for a backend candidate.

The source kit contains the exact ZapFast patch kit, the candidate Cargo lock
and the MPL-licensed crate sources selected from a `cargo vendor` directory.
The packaging step refuses to run without this kit.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path

MPL = "MPL-2.0"


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def copy_tree(source: Path, destination: Path) -> None:
    shutil.copytree(source, destination, dirs_exist_ok=True)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--metadata", required=True, type=Path)
    parser.add_argument("--vendor-dir", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--kit-root", required=True, type=Path)
    parser.add_argument("--candidate-dir", type=Path)
    parser.add_argument("--compatibility-revision", type=int, default=1)
    parser.add_argument("--whatbar-commit", required=True)
    parser.add_argument("--source-manifest", type=Path)
    args = parser.parse_args(argv)
    if not args.vendor_dir.is_dir():
        raise SystemExit(f"missing cargo vendor directory: {args.vendor_dir}")
    metadata = json.loads(args.metadata.read_text(encoding="utf-8"))
    output = args.output.resolve()
    if output.exists():
        shutil.rmtree(output)
    (output / "MPL").mkdir(parents=True)
    (output / "ZapFast").mkdir()
    (output / "WhatBar").mkdir()

    selected = []
    missing = []
    for package in metadata.get("packages", []):
        license_text = package.get("license") or ""
        if MPL not in license_text:
            continue
        name = package.get("name")
        version = package.get("version")
        if not name or not version:
            continue
        candidate = args.vendor_dir / f"{name}-{version}"
        if not candidate.is_dir():
            # A unique package is vendored as its bare name; duplicate names
            # get a version suffix, and some cargo versions add a source suffix.
            candidate = args.vendor_dir / name
        if not candidate.is_dir():
            matches = sorted(args.vendor_dir.glob(f"{name}-{version}-*"))
            candidate = matches[0] if matches else candidate
        if not candidate.is_dir():
            missing.append(f"{name}-{version}")
            continue
        destination = output / "MPL" / f"{name}-{version}"
        copy_tree(candidate, destination)
        selected.append({
            "name": name,
            "version": version,
            "license": license_text,
            "directory": f"MPL/{name}-{version}",
        })
    if missing:
        raise SystemExit("cargo vendor is missing MPL package(s): " + ", ".join(missing))
    if not selected:
        raise SystemExit("no MPL-licensed packages were found; refusing to claim MPL source availability")

    if args.candidate_dir:
        candidate_files = {
            "candidate-upstream.lock": "upstream.lock",
            "candidate-patch-set.json": "patch-set.json",
            "candidate-expected-source-manifest.json": "expected-source-manifest.json",
        }
        for source_name, destination_name in candidate_files.items():
            source = args.candidate_dir / source_name
            if not source.is_file():
                raise SystemExit(f"candidate source kit file is missing: {source}")
            shutil.copy2(source, output / "ZapFast" / destination_name)
    else:
        for name in ("upstream.lock", "patch-set.json", "expected-source-manifest.json"):
            shutil.copy2(args.kit_root / name, output / "ZapFast" / name)
    if args.compatibility_revision < 1:
        raise SystemExit("compatibility revision must be >= 1")
    (output / "ZapFast" / "COMPATIBILITY-REVISION.txt").write_text(
        str(args.compatibility_revision) + "\n", encoding="ascii"
    )
    (output / "ZapFast" / "RECONSTRUCT.md").write_text(
        "# Exact candidate reconstruction\n\n"
        "Use the bundled pin, patch set, source manifest and patches:\n\n"
        "```powershell\n"
        "pwsh -NoProfile -File .\\reconstruct.ps1 `\n"
        f"  -WorkspacePath <new-directory> -CompatibilityRevision {args.compatibility_revision}\n"
        "```\n\n"
        "This writes the compatibility revision into the build before the source\n"
        "manifest is verified. Do not fuzzy-apply a patch; a conflict is a failure.\n",
        encoding="utf-8",
    )
    copy_tree(args.kit_root / "patches", output / "ZapFast" / "patches")
    shutil.copy2(args.kit_root / "scripts" / "reconstruct.ps1", output / "ZapFast" / "reconstruct.ps1")
    copy_tree(args.kit_root / "assets", output / "ZapFast" / "assets")
    if args.source_manifest and args.source_manifest.is_file():
        shutil.copy2(args.source_manifest, output / "WhatBar" / "SOURCE-MANIFEST.txt")
    (output / "WhatBar" / "README.md").write_text(
        "# WhatBar source reference\n\n"
        f"- Repository: https://github.com/ekinokss/WhatBar\n"
        f"- Commit: `{args.whatbar_commit}`\n"
        "- The WhatBar backend setup/CLI are MIT-licensed.\n",
        encoding="utf-8",
    )
    manifest = {
        "schema": 1,
        "mpl_packages": selected,
        "files": {
            path.relative_to(output).as_posix(): {
                "sha256": sha256(path),
                "size": path.stat().st_size,
            }
            for path in sorted(output.rglob("*")) if path.is_file()
        },
    }
    (output / "MANIFEST.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"output": str(output), "mpl_packages": len(selected)}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
