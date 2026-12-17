#!/usr/bin/env python3
"""Fixture tests for the fail-closed backend license-diff gate."""
from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

import check_backend_license_changes as licenses


class LicenseDiffTests(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.baseline = self.root / "baseline.csv"
        self.baseline.write_text(
            '"name","version","license","repository","source"\n'
            '"alpha","1.0.0","MIT","https://example/alpha","registry+https://crates.io"\n'
            '"beta","2.0.0","MIT OR Apache-2.0","https://example/beta","registry+https://crates.io"\n',
            encoding="utf-8",
        )
        self.allowed = self.root / "allowed.json"
        self.allowed.write_text(json.dumps({
            "package_count": 2,
            "license_expressions": [
                {"license": "MIT", "count": 1},
                {"license": "MIT OR Apache-2.0", "count": 1},
            ],
        }), encoding="utf-8")

    def tearDown(self) -> None:
        self.tmp.cleanup()

    def metadata(self, packages: list[dict]) -> Path:
        path = self.root / "metadata.json"
        path.write_text(json.dumps({"packages": packages}), encoding="utf-8")
        return path

    def pkg(self, name: str, version: str, license_text: str) -> dict:
        return {
            "name": name,
            "version": version,
            "license": license_text,
            "repository": f"https://example/{name}",
            "source": "registry+https://github.com/rust-lang/crates.io-index",
        }

    def test_unchanged_is_pass(self) -> None:
        result = licenses.compare(
            licenses.load_candidate(self.metadata([self.pkg("alpha", "1.0.0", "MIT"), self.pkg("beta", "2.0.0", "MIT OR Apache-2.0")])),
            licenses.load_baseline(self.baseline),
            licenses.load_allowed(self.allowed),
        )
        self.assertEqual(result["result"], "PASS")

    def test_added_known_license_is_pass(self) -> None:
        result = licenses.compare(
            licenses.load_candidate(self.metadata([self.pkg("alpha", "1.0.0", "MIT"), self.pkg("beta", "2.0.0", "MIT OR Apache-2.0"), self.pkg("gamma", "3.0.0", "MIT")])),
            licenses.load_baseline(self.baseline),
            licenses.load_allowed(self.allowed),
        )
        self.assertEqual(result["result"], "PASS")
        self.assertEqual([item["name"] for item in result["added"]], ["gamma"])

    def test_added_unknown_license_fails(self) -> None:
        result = licenses.compare(
            licenses.load_candidate(self.metadata([self.pkg("alpha", "1.0.0", "MIT"), self.pkg("gamma", "3.0.0", "GPL-3.0")])),
            licenses.load_baseline(self.baseline),
            licenses.load_allowed(self.allowed),
        )
        self.assertEqual(result["result"], "FAIL")
        self.assertIn("GPL-3.0", result["unknown_license_expressions"])

    def test_changed_expression_fails(self) -> None:
        result = licenses.compare(
            licenses.load_candidate(self.metadata([self.pkg("alpha", "1.0.0", "Apache-2.0")])),
            licenses.load_baseline(self.baseline),
            licenses.load_allowed(self.allowed),
        )
        self.assertEqual(result["result"], "FAIL")
        self.assertEqual(result["changed"][0]["name"], "alpha")

    def test_removed_package_is_reported(self) -> None:
        result = licenses.compare(
            licenses.load_candidate(self.metadata([self.pkg("alpha", "1.0.0", "MIT")])),
            licenses.load_baseline(self.baseline),
            licenses.load_allowed(self.allowed),
        )
        self.assertEqual(result["result"], "PASS")
        self.assertEqual([item["name"] for item in result["removed"]], ["beta"])

    def test_added_equivalent_permissive_spellings_pass_automatically(self) -> None:
        variants = [
            "MIT / Apache-2.0",
            "Apache-2.0 AND MIT",
            "MIT AND Apache-2.0 AND ISC",
            "Apache-2.0 WITH LLVM-exception OR MIT",
        ]
        for index, expression in enumerate(variants):
            result = licenses.compare(
                licenses.load_candidate(
                    self.metadata([
                        self.pkg("alpha", "1.0.0", "MIT"),
                        self.pkg("beta", "2.0.0", "MIT OR Apache-2.0"),
                        self.pkg(f"gamma{index}", "3.0.0", expression),
                    ])
                ),
                licenses.load_baseline(self.baseline),
                licenses.load_allowed(self.allowed),
            )
            self.assertEqual(result["result"], "PASS", expression)
            self.assertEqual(result["unknown_license_expressions"], [], expression)

    def test_new_restrictive_license_still_fails(self) -> None:
        for expression in ("GPL-2.0-only", "MIT AND GPL-2.0-only", "AGPL-3.0-only"):
            result = licenses.compare(
                licenses.load_candidate(
                    self.metadata([
                        self.pkg("alpha", "1.0.0", "MIT"),
                        self.pkg("beta", "2.0.0", "MIT OR Apache-2.0"),
                        self.pkg("restricted", "1.0.0", expression),
                    ])
                ),
                licenses.load_baseline(self.baseline),
                licenses.load_allowed(self.allowed),
            )
            self.assertEqual(result["result"], "FAIL", expression)
            self.assertIn(expression, result["unknown_license_expressions"])


if __name__ == "__main__":
    unittest.main()
