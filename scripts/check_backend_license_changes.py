#!/usr/bin/env python3
"""Fail closed on backend dependency-license changes.

The accepted inventory is the committed ZapFast Rust dependency CSV. A
candidate may add packages with an already-reviewed license expression or
remove packages, but a changed expression or an unreviewed expression stops the
candidate until an owner reviews it.
"""
from __future__ import annotations

import argparse
import csv
import json
import sys
from pathlib import Path


def normalize_expression(value: str | None) -> str:
    return " ".join((value or "UNKNOWN").split())


def load_candidate(metadata_path: Path) -> dict[tuple[str, str], dict]:
    metadata = json.loads(metadata_path.read_text(encoding="utf-8"))
    packages: dict[tuple[str, str], dict] = {}
    for package in metadata.get("packages", []):
        name = package.get("name")
        version = package.get("version")
        if not name or not version:
            continue
        if package.get("source") is None:
            # Workspace member: WhatBar/ZapFast-owned, not a third-party crate.
            continue
        packages[(name, version)] = {
            "name": name,
            "version": version,
            "license": normalize_expression(package.get("license")),
            "repository": package.get("repository") or "",
            "source": package.get("source") or "",
        }
    return packages


def load_baseline(csv_path: Path) -> dict[tuple[str, str], dict]:
    packages: dict[tuple[str, str], dict] = {}
    with csv_path.open("r", encoding="utf-8", newline="") as handle:
        for row in csv.DictReader(handle):
            name = row.get("name")
            version = row.get("version")
            if not name or not version:
                continue
            packages[(name, version)] = {
                "name": name,
                "version": version,
                "license": normalize_expression(row.get("license")),
                "repository": row.get("repository") or "",
                "source": row.get("source") or "",
            }
    return packages


def load_allowed(summary_path: Path) -> set[str]:
    summary = json.loads(summary_path.read_text(encoding="utf-8"))
    return {normalize_expression(item["license"]) for item in summary.get("license_expressions", [])}


def compare(candidate: dict[tuple[str, str], dict], baseline: dict[tuple[str, str], dict],
            allowed: set[str]) -> dict:
    added = sorted(set(candidate) - set(baseline))
    removed = sorted(set(baseline) - set(candidate))
    changed = []
    for key in sorted(set(candidate) & set(baseline)):
        before = baseline[key]["license"]
        after = candidate[key]["license"]
        if before != after:
            changed.append({
                "name": key[0],
                "version": key[1],
                "before": before,
                "after": after,
            })
    unknown = sorted({
        candidate[key]["license"] for key in added
        if candidate[key]["license"] not in allowed
    })
    unknown_changed = sorted({item["after"] for item in changed if item["after"] not in allowed})
    blocking = bool(changed or unknown or unknown_changed)
    return {
        "schema": 1,
        "result": "FAIL" if blocking else "PASS",
        "candidate_package_count": len(candidate),
        "baseline_package_count": len(baseline),
        "added": [candidate[key] for key in added],
        "removed": [baseline[key] for key in removed],
        "changed": changed,
        "unknown_license_expressions": sorted(set(unknown) | set(unknown_changed)),
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--metadata", required=True, type=Path)
    parser.add_argument("--baseline", required=True, type=Path)
    parser.add_argument("--allowed", required=True, type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args(argv)
    try:
        result = compare(
            load_candidate(args.metadata),
            load_baseline(args.baseline),
            load_allowed(args.allowed),
        )
    except (OSError, ValueError, json.JSONDecodeError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 2
    text = json.dumps(result, indent=2) + "\n"
    if args.output:
        args.output.write_text(text, encoding="utf-8")
    else:
        print(text, end="")
    return 0 if result["result"] == "PASS" else 1


if __name__ == "__main__":
    raise SystemExit(main())
