#!/usr/bin/env python3
"""Fixture tests for MPL corresponding-source kit assembly."""
from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

import build_backend_source_kit as kit


class SourceKitTests(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.metadata = self.root / "metadata.json"
        self.metadata.write_text(json.dumps({"packages": [
            {"name": "mplcrate", "version": "1.0.0", "license": "MPL-2.0"},
            {"name": "mitcrate", "version": "2.0.0", "license": "MIT"},
        ]}), encoding="utf-8")
        self.vendor = self.root / "vendor"
        (self.vendor / "mplcrate-1.0.0").mkdir(parents=True)
        (self.vendor / "mplcrate-1.0.0" / "src.rs").write_text("mpl", encoding="utf-8")
        (self.vendor / "mitcrate-2.0.0").mkdir(parents=True)
        (self.vendor / "mitcrate-2.0.0" / "src.rs").write_text("mit", encoding="utf-8")
        self.kit = self.root / "kit"
        (self.kit / "patches").mkdir(parents=True)
        (self.kit / "scripts").mkdir(parents=True)
        (self.kit / "assets").mkdir(parents=True)
        for name in ("upstream.lock", "patch-set.json", "expected-source-manifest.json"):
            (self.kit / name).write_text("{}", encoding="utf-8")
        (self.kit / "patches" / "0001.patch").write_text("patch", encoding="utf-8")
        (self.kit / "scripts" / "reconstruct.ps1").write_text("script", encoding="utf-8")
        (self.kit / "assets" / "sound.wav").write_bytes(b"wav")
        self.output = self.root / "source-kit"

    def tearDown(self) -> None:
        self.tmp.cleanup()

    def test_selects_only_mpl_packages(self) -> None:
        code = kit.main([
            "--metadata", str(self.metadata),
            "--vendor-dir", str(self.vendor),
            "--output", str(self.output),
            "--kit-root", str(self.kit),
            "--whatbar-commit", "a" * 40,
        ])
        self.assertEqual(code, 0)
        self.assertTrue((self.output / "MPL" / "mplcrate-1.0.0" / "src.rs").is_file())
        self.assertFalse((self.output / "MPL" / "mitcrate-2.0.0").exists())
        manifest = json.loads((self.output / "MANIFEST.json").read_text(encoding="utf-8"))
        self.assertEqual(manifest["mpl_packages"][0]["name"], "mplcrate")

    def test_unique_package_may_be_vendored_by_bare_name(self) -> None:
        bare = self.root / "vendor-bare"
        (bare / "mplcrate").mkdir(parents=True)
        (bare / "mplcrate" / "src.rs").write_text("mpl", encoding="utf-8")
        code = kit.main([
            "--metadata", str(self.metadata),
            "--vendor-dir", str(bare),
            "--output", str(self.output),
            "--kit-root", str(self.kit),
            "--whatbar-commit", "a" * 40,
        ])
        self.assertEqual(code, 0)
        self.assertTrue((self.output / "MPL" / "mplcrate-1.0.0" / "src.rs").is_file())

    def test_candidate_files_and_revision_are_used(self) -> None:
        candidate = self.root / "candidate"
        candidate.mkdir()
        for source, name in (
            ("candidate-upstream.lock", "upstream.lock"),
            ("candidate-patch-set.json", "patch-set.json"),
            ("candidate-expected-source-manifest.json", "expected-source-manifest.json"),
        ):
            (candidate / source).write_text(name + "-candidate", encoding="utf-8")
        code = kit.main([
            "--metadata", str(self.metadata),
            "--vendor-dir", str(self.vendor),
            "--output", str(self.output),
            "--kit-root", str(self.kit),
            "--candidate-dir", str(candidate),
            "--compatibility-revision", "2",
            "--whatbar-commit", "a" * 40,
        ])
        self.assertEqual(code, 0)
        self.assertEqual(
            (self.output / "ZapFast" / "upstream.lock").read_text(encoding="utf-8"),
            "upstream.lock-candidate")
        self.assertEqual(
            (self.output / "ZapFast" / "patch-set.json").read_text(encoding="utf-8"),
            "patch-set.json-candidate")
        self.assertEqual(
            (self.output / "ZapFast" / "expected-source-manifest.json").read_text(
                encoding="utf-8"),
            "expected-source-manifest.json-candidate")
        self.assertEqual(
            (self.output / "ZapFast" / "COMPATIBILITY-REVISION.txt").read_text(
                encoding="ascii").strip(),
            "2")
        self.assertIn(
            "-CompatibilityRevision 2",
            (self.output / "ZapFast" / "RECONSTRUCT.md").read_text(encoding="utf-8"))

    def test_missing_mpl_source_fails(self) -> None:
        (self.vendor / "mplcrate-1.0.0" / "src.rs").unlink()
        (self.vendor / "mplcrate-1.0.0").rmdir()
        with self.assertRaises(SystemExit):
            kit.main([
                "--metadata", str(self.metadata),
                "--vendor-dir", str(self.vendor),
                "--output", str(self.output),
                "--kit-root", str(self.kit),
                "--whatbar-commit", "a" * 40,
            ])


if __name__ == "__main__":
    unittest.main()
