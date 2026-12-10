#!/usr/bin/env python3
"""Fixture tests for backend candidate assembly."""
from __future__ import annotations

import hashlib
import json
import os
import tempfile
import unittest
import zipfile
from pathlib import Path

import package_backend_candidate as package


class PackageTests(unittest.TestCase):
    def setUp(self) -> None:
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.repo = self.root / "repo"
        (self.repo / "licenses").mkdir(parents=True)
        (self.repo / "config").mkdir(parents=True)
        (self.repo / "config" / "store-compatibility.json").write_text(json.dumps({
            "schema": 1,
            "current_store_version": "1.1.0.0",
            "published_store_version": "1.0.1.0",
            "supported_widget_versions": ["1.0.1.0", "1.1.0.0"],
        }), encoding="utf-8")
        (self.repo / "LICENSE").write_text("MIT\n", encoding="utf-8")
        (self.repo / "licenses" / "MIT.txt").write_text("MIT\n", encoding="utf-8")
        (self.repo / "licenses" / "MPL-2.0.txt").write_text("MPL\n", encoding="utf-8")
        self.exe = self.root / "zapfast.exe"
        self.exe.write_bytes(b"candidate")
        self.setup = self.root / "setup.exe"
        self.setup.write_bytes(b"setup")
        self.cli = self.root / "cli.exe"
        self.cli.write_bytes(b"cli")
        self.patch_set = self.root / "patch-set.json"
        self.patch_set.write_text("{}", encoding="utf-8")
        self.source = self.root / "source-kit"
        for name in ("MPL", "ZapFast", "WhatBar"):
            (self.source / name).mkdir(parents=True)
            (self.source / name / "README.md").write_text(name, encoding="utf-8")
        self.metadata = self.root / "metadata.json"
        self.metadata.write_text(json.dumps({"packages": [
            {"name": "alpha", "version": "1.0.0", "license": "MIT",
             "source": "registry+https://crates.io"},
        ]}), encoding="utf-8")
        self.output = self.root / "WhatBar-Backend-0.22.0-r1.zip"

    def tearDown(self) -> None:
        self.tmp.cleanup()

    def run_package(self, source: Path | None = None, extra: list[str] | None = None) -> int:
        arguments = [
            "--candidate-exe", str(self.exe),
            "--setup-exe", str(self.setup),
            "--cli-exe", str(self.cli),
            "--upstream-version", "0.22.0",
            "--upstream-tag", "v0.22.0",
            "--upstream-commit", "a" * 40,
            "--whatbar-commit", "b" * 40,
            "--patch-set", str(self.patch_set),
            "--patch-set-sha256", "C" * 64,
            "--compatibility-revision", "1",
            "--channel", "stable",
            "--release-url", "https://github.com/ekinokss/WhatBar/releases/tag/backend-v0.22.0",
            "--source-kit", str(source or self.source),
            "--cargo-metadata", str(self.metadata),
            "--repo-root", str(self.repo),
            "--output", str(self.output),
        ]
        if extra:
            arguments.extend(extra)
        return package.main(arguments)

    def test_packages_exact_inputs_and_channel(self) -> None:
        self.assertEqual(self.run_package(), 0)
        self.assertTrue(self.output.is_file())
        with zipfile.ZipFile(self.output) as archive:
            names = set(archive.namelist())
            self.assertIn("WhatBar-Backend-Setup.exe", names)
            self.assertIn("WhatBar-Installer.exe", names)
            self.assertIn("ZapFast-0.22.0-whatbar-compat/zapfast.exe", names)
            self.assertNotIn("backend-channel.json", names,
                             "the channel record is external because it hashes the ZIP")
            self.assertIn("corresponding-source/MPL/README.md", names)
            self.assertIn("SBOM/zapfast-0.22.0-windows-x64.cdx.json", names)
            self.assertIn("SHA256SUMS.txt", names)
            payload = json.loads(archive.read("ZapFast-0.22.0-whatbar-compat/whatbar-payload.json"))
            self.assertEqual(payload["schema"], 2)
            self.assertEqual(payload["build_provenance"], "whatbar-build.json")
            paths = {item["path"] for item in payload["files"]}
            self.assertEqual(paths, {"zapfast.exe", "whatbar-build.json"})
            build = json.loads(archive.read("ZapFast-0.22.0-whatbar-compat/whatbar-build.json"))
            self.assertEqual(build["source_tag"], "v0.22.0")
            self.assertEqual(build["source_commit"], "a" * 40)
            self.assertEqual(build["binary_sha256"],
                             hashlib.sha256(self.exe.read_bytes()).hexdigest().upper())
        channel_path = self.output.with_suffix(".channel.json")
        channel = json.loads(channel_path.read_text(encoding="utf-8"))
        self.assertEqual(channel["asset"]["sha256"],
                         hashlib.sha256(self.output.read_bytes()).hexdigest().upper())
        self.assertEqual(channel["tag"], "backend-v0.22.0")
        self.assertEqual(channel["supported_widget_versions"], ["1.0.1.0", "1.1.0.0"])
        self.assertEqual(channel["minimum_widget_version"], "1.0.1.0")

    def test_dotnet_dependency_notices_and_sbom_are_complete(self) -> None:
        packages = self.root / "dotnet-packages.json"
        packages.write_text(json.dumps({
            "version": 1,
            "projects": [{
                "frameworks": [{
                    "topLevelPackages": [
                        {"id": "Sigstore.Net", "resolvedVersion": "1.0.3"},
                        {"id": "BouncyCastle.Cryptography", "resolvedVersion": "2.6.2"},
                    ],
                    "transitivePackages": [
                        {"id": "Google.Protobuf", "resolvedVersion": "3.29.3"},
                    ],
                }],
            }],
        }), encoding="utf-8")
        self.assertEqual(self.run_package(extra=[
            "--dotnet-packages", str(packages),
        ]), 0)
        with zipfile.ZipFile(self.output) as archive:
            notices = archive.read("THIRD-PARTY-NOTICES.md").decode("utf-8")
            self.assertIn("Update-helper NuGet dependencies", notices)
            self.assertIn("Sigstore.Net", notices)
            sbom = json.loads(archive.read("SBOM/whatbar-installer.cdx.json"))
            names = {item["name"] for item in sbom["components"]}
            self.assertEqual(names, {
                "Sigstore.Net", "BouncyCastle.Cryptography", "Google.Protobuf",
            })
            licenses = {item["name"]: item["licenses"][0]["expression"]
                        for item in sbom["components"]}
            self.assertEqual(licenses["Sigstore.Net"], "Apache-2.0")
            self.assertEqual(licenses["BouncyCastle.Cryptography"], "MIT")
            self.assertEqual(licenses["Google.Protobuf"], "BSD-3-Clause")

    def test_build_context_is_recorded_truthfully(self) -> None:
        self.assertEqual(self.run_package(extra=[
            "--toolchain", "rustc 1.98.0 / cargo 1.98.0",
            "--build-workflow", "upstream-compatibility-evaluation",
            "--build-run-id", "12345",
            "--build-run-url", "https://github.com/ekinokss/WhatBar/actions/runs/12345",
            "--built-at", "2026-12-08T00:00:00+00:00",
        ]), 0)
        with zipfile.ZipFile(self.output) as archive:
            build = json.loads(archive.read(
                "ZapFast-0.22.0-whatbar-compat/whatbar-build.json"))
            self.assertEqual(build["build_context"]["kind"], "github-actions")
            self.assertEqual(build["build_context"]["workflow"],
                             "upstream-compatibility-evaluation")
            self.assertEqual(build["build_context"]["run_id"], "12345")
            self.assertEqual(build["build_context"]["run_url"],
                             "https://github.com/ekinokss/WhatBar/actions/runs/12345")
            self.assertEqual(build["toolchain"], "rustc 1.98.0 / cargo 1.98.0")

    def test_pre_1980_source_timestamp_is_normalized(self) -> None:
        old = self.source / "MPL" / "README.md"
        os.utime(old, (0, 0))
        self.assertEqual(self.run_package(), 0)
        with zipfile.ZipFile(self.output) as archive:
            info = archive.getinfo("corresponding-source/MPL/README.md")
            self.assertEqual(info.date_time, (1980, 1, 1, 0, 0, 0))

    def test_missing_source_kit_fails(self) -> None:
        empty = self.root / "empty"
        empty.mkdir()
        with self.assertRaises(SystemExit):
            self.run_package(empty)


if __name__ == "__main__":
    unittest.main()
