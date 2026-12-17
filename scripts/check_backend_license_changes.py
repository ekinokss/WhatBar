#!/usr/bin/env python3
"""Fail closed on backend dependency-license changes.

The accepted inventory is the committed ZapFast Rust dependency CSV. A
candidate may add packages whose license expression is already reviewed or
whose normalized expression is built only from the pre-approved permissive
licenses below; removing packages is allowed. A changed expression (same
package and version with a different license) or an expression containing an
unreviewed/restrictive license still stops the candidate.
"""
from __future__ import annotations

import argparse
import csv
import json
import re
import sys
from pathlib import Path

# Pre-approved permissive license atoms that may appear in an automatically
# accepted expression, including common SPDX exceptions. This is deliberately
# a closed list: any new or restrictive license still fails the gate for
# owner review.
PREAPPROVED_PERMISSIVE_ATOMS = {
    "0BSD",
    "Apache-2.0",
    "Apache-2.0 WITH LLVM-exception",
    "BSD-2-Clause",
    "BSD-3-Clause",
    "BSL-1.0",
    "CC0-1.0",
    "CDLA-Permissive-2.0",
    "ISC",
    "MIT",
    "MIT-0",
    "MPL-2.0",
    "OFL-1.1",
    "Ubuntu-font-1.0",
    "Unicode-3.0",
    "Unlicense",
    "Zlib",
}

_TOKEN_RE = re.compile(
    r"\(|\)|AND\b|OR\b|WITH\b|[A-Za-z0-9][A-Za-z0-9.+\-]*"
)
_SLASH_RE = re.compile(r"\s*/\s*")


def normalize_expression(value: str | None) -> str:
    return " ".join((value or "UNKNOWN").split())


class LicenseExpressionError(ValueError):
    pass


class _ExpressionParser:
    def __init__(self, expression: str) -> None:
        cleaned = _SLASH_RE.sub(" OR ", expression)
        self.tokens = _TOKEN_RE.findall(cleaned)
        if not self.tokens:
            raise LicenseExpressionError(f"empty license expression: {expression!r}")
        self.index = 0

    def parse(self):
        node = self.parse_or()
        if self.index != len(self.tokens):
            raise LicenseExpressionError(
                f"unexpected token {self.tokens[self.index]!r} in license expression"
            )
        return node

    def peek(self) -> str | None:
        return self.tokens[self.index] if self.index < len(self.tokens) else None

    def take(self) -> str:
        token = self.peek()
        if token is None:
            raise LicenseExpressionError("unexpected end of license expression")
        self.index += 1
        return token

    def parse_or(self):
        node = self.parse_and()
        while self.peek() == "OR":
            self.take()
            node = ("or", node, self.parse_and())
        return node

    def parse_and(self):
        node = self.parse_atom()
        while self.peek() == "AND":
            self.take()
            node = ("and", node, self.parse_atom())
        return node

    def parse_atom(self):
        token = self.take()
        if token == "(":
            node = self.parse_or()
            if self.take() != ")":
                raise LicenseExpressionError("missing closing parenthesis in license expression")
            return node
        if token in {"AND", "OR", "WITH", ")"}:
            raise LicenseExpressionError(f"unexpected token {token!r}")
        if self.peek() == "WITH":
            self.take()
            exception = self.take()
            if exception in {"AND", "OR", "WITH", "(", ")"}:
                raise LicenseExpressionError("missing exception after WITH")
            token = f"{token} WITH {exception}"
        return ("atom", token)


def parse_expression(expression: str):
    return _ExpressionParser(expression).parse()


def canonical_expression(expression: str) -> str:
    def walk(node) -> str:
        if node[0] == "atom":
            return node[1]
        left = walk(node[1])
        right = walk(node[2])
        parts = sorted([left, right])
        if node[0] == "or":
            # Flatten nested OR and canonicalize operand order.
            values = []
            for part in parts:
                if part.startswith("(") and part.endswith(")") and " OR " in part:
                    values.extend(part[1:-1].split(" OR "))
                else:
                    values.append(part)
            return "(" + " OR ".join(sorted(values)) + ")"
        values = []
        for part in parts:
            if part.startswith("(") and part.endswith(")") and " AND " in part:
                values.extend(part[1:-1].split(" AND "))
            else:
                values.append(part)
        return "(" + " AND ".join(sorted(values)) + ")"

    return walk(parse_expression(expression))


def expression_is_acceptable(expression: str, allowed: set[str]) -> bool:
    normalized = normalize_expression(expression)
    if normalized in allowed:
        return True
    try:
        node = parse_expression(normalized)
        canonical = canonical_expression(normalized)
    except LicenseExpressionError:
        return False
    if canonical in allowed:
        return True

    def evaluate(current) -> bool:
        kind = current[0]
        if kind == "atom":
            return current[1] in PREAPPROVED_PERMISSIVE_ATOMS
        if kind == "or":
            return evaluate(current[1]) or evaluate(current[2])
        return evaluate(current[1]) and evaluate(current[2])

    # Only expressions composed of pre-approved permissive atoms are eligible
    # for normalization; any restrictive or unknown token remains blocking.
    try:
        return evaluate(node)
    except Exception:  # noqa: BLE001 - defensive fail-closed boundary
        return False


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
    raw = {normalize_expression(item["license"]) for item in summary.get("license_expressions", [])}
    allowed = set(raw)
    for expression in raw:
        try:
            allowed.add(canonical_expression(expression))
        except LicenseExpressionError:
            continue
    return allowed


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
        if not expression_is_acceptable(candidate[key]["license"], allowed)
    })
    unknown_changed = sorted({
        item["after"] for item in changed
        if not expression_is_acceptable(item["after"], allowed)
    })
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
