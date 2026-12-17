#!/usr/bin/env python3
"""Fixture tests for the automatic upstream rebase and conflict resolver."""
from __future__ import annotations

import hashlib
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

import auto_rebase_upstream as rebase


def run_git(repo: Path, *arguments: str) -> str:
    result = subprocess.run(
        ["git", "-C", str(repo), *arguments],
        capture_output=True,
        text=True,
        encoding="utf-8",
        check=True,
    )
    return result.stdout.strip()


class ResolverTests(unittest.TestCase):
    def test_cargo_feature_union_merges_both_sides(self) -> None:
        text = (
            "[target.'cfg(windows)'.dependencies]\n"
            "<<<<<<< HEAD\n"
            "# upstream comment\n"
            'windows-sys = { version = "0.60", features = ["A", "B"] }\n'
            "||||||| base\n"
            "# base comment\n"
            'windows-sys = { version = "0.60", features = ["A"] }\n'
            "=======\n"
            "# WhatBar comment\n"
            'windows-sys = { version = "0.60", features = ["A", "C"] }\n'
            ">>>>>>> whatbar-patched\n"
        )
        resolved, rules = rebase.resolve_file_conflicts("Cargo.toml", text)
        self.assertEqual(rules[0]["rule"], "cargo-feature-union")
        self.assertIn('"A", "B", "C"', resolved)
        cargo_line = next(line for line in resolved.splitlines() if line.startswith("windows-sys"))
        self.assertTrue(cargo_line.rstrip().endswith("] }"))
        self.assertNotIn("<<<<<<<", resolved)

    def test_whatbar_updater_guard_stays_first(self) -> None:
        text = (
            "pub fn updater() -> anyhow::Result<Updater> {\n"
            "<<<<<<< HEAD\n"
            "    crate::proxy::https_ready();\n"
            "||||||| base\n"
            "=======\n"
            "    if MANAGED_BY_WHATBAR {\n"
            '        anyhow::bail!("managed");\n'
            "    }\n"
            ">>>>>>> whatbar-patched\n"
            "    let mut builder = reqwest::blocking::Client::builder();\n"
        )
        resolved, rules = rebase.resolve_file_conflicts("src/updates.rs", text)
        self.assertEqual(rules[0]["rule"], "whatbar-updater-guard")
        lines = resolved.splitlines()
        self.assertIn("if MANAGED_BY_WHATBAR", lines[1])
        self.assertIn("https_ready", lines[4])

    def test_test_functions_are_unioned_and_keep_attributes(self) -> None:
        text = (
            "    #[test]\n"
            "<<<<<<< HEAD\n"
            "    fn upstream_a() {\n"
            "        assert!(true);\n"
            "    }\n"
            "\n"
            "    #[test]\n"
            "||||||| base\n"
            "=======\n"
            "    fn whatbar_b() {\n"
            "        assert!(true);\n"
            "    }\n"
            "\n"
            "    #[test]\n"
            ">>>>>>> whatbar-patched\n"
            "    fn next_test() {\n"
            "        assert!(true);\n"
            "    }\n"
        )
        resolved, rules = rebase.resolve_file_conflicts("src/example.rs", text)
        self.assertEqual(rules[0]["rule"], "test-function-union")
        self.assertIn("fn upstream_a()", resolved)
        self.assertIn("fn whatbar_b()", resolved)
        self.assertIn("fn next_test()", resolved)
        self.assertEqual(resolved.count("#[test]"), 3)

    def test_unmatched_conflict_fails_closed(self) -> None:
        text = (
            "<<<<<<< HEAD\n"
            "fn upstream() -> i32 { 1 }\n"
            "||||||| base\n"
            "fn base() -> i32 { 0 }\n"
            "=======\n"
            "fn whatbar() -> i32 { 2 }\n"
            ">>>>>>> whatbar-patched\n"
        )
        with self.assertRaises(rebase.RebaseError):
            rebase.resolve_file_conflicts("src/unknown.rs", text)


class PostMergeAdjustmentTests(unittest.TestCase):
    def test_removes_obsolete_wants_attention_assertion_when_upstream_removed_field(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            repo = Path(temporary)
            (repo / "src").mkdir()
            run_git(repo, "init", "-q")
            run_git(repo, "config", "user.name", "Test")
            run_git(repo, "config", "user.email", "test@example.com")
            (repo / "src" / "app.rs").write_text(
                "fn test() {\n    assert!(true);\n}\n",
                encoding="utf-8",
                newline="\n",
            )
            run_git(repo, "add", "-A")
            run_git(repo, "commit", "-q", "-m", "candidate")
            candidate = run_git(repo, "rev-parse", "HEAD")
            (repo / "src" / "app.rs").write_text(
                "fn test() {\n    assert!(true);\n    assert!(!app.wants_attention);\n}\n",
                encoding="utf-8",
                newline="\n",
            )
            report: dict = {}
            rebase.apply_post_merge_adjustments(repo, candidate, report)
            self.assertNotIn("wants_attention", (repo / "src" / "app.rs").read_text(encoding="utf-8"))
            self.assertEqual(report["post_merge_adjustments"][0]["rule"], "remove-obsolete-wants-attention-assertion")


    def test_synchronizes_rapid_handshake_reservation_test(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            repo = Path(temporary)
            (repo / "src").mkdir()
            run_git(repo, "init", "-q")
            run_git(repo, "config", "user.name", "Test")
            run_git(repo, "config", "user.email", "test@example.com")
            (repo / "src" / "whatbar.rs").write_text(
                "fn test() {\n"
                "            match lines.next() {\n"
                "                None | Some(Err(_)) => {}\n"
                '                Some(Ok(line)) => panic!("a rejected handshake received {line}"),\n'
                "            }\n"
                "            assert_eq!(bridge.pending_count(), 0);\n"
                "}\n",
                encoding="utf-8",
                newline="\n",
            )
            run_git(repo, "add", "-A")
            run_git(repo, "commit", "-q", "-m", "candidate")
            candidate = run_git(repo, "rev-parse", "HEAD")
            report: dict = {}
            rebase.apply_post_merge_adjustments(repo, candidate, report)
            text = (repo / "src" / "whatbar.rs").read_text(encoding="utf-8")
            self.assertIn("wait_for_pending(&bridge, 0);\n            assert_eq!", text)
            self.assertEqual(report["post_merge_adjustments"][0]["rule"], "synchronize-rapid-handshake-reservation-test")


    def test_installs_rustls_provider_before_update_check_client(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            repo = Path(temporary)
            (repo / "src").mkdir()
            run_git(repo, "init", "-q")
            run_git(repo, "config", "user.name", "Test")
            run_git(repo, "config", "user.email", "test@example.com")
            (repo / "src" / "proxy.rs").write_text(
                "pub fn https_ready() {}\n", encoding="utf-8", newline="\n"
            )
            (repo / "src" / "whatbar_update.rs").write_text(
                "fn fetch() -> Result<Option<Available>, String> {\n"
                "    let Some(widget) = installed_widget_version() else {\n"
                "        return Ok(None);\n"
                "    };\n"
                "    let mut builder = reqwest::blocking::Client::builder()\n"
                "        .timeout(Duration::from_secs(10));\n"
                "}\n",
                encoding="utf-8",
                newline="\n",
            )
            run_git(repo, "add", "-A")
            run_git(repo, "commit", "-q", "-m", "candidate")
            candidate = run_git(repo, "rev-parse", "HEAD")
            report: dict = {}
            rebase.apply_post_merge_adjustments(repo, candidate, report)
            text = (repo / "src" / "whatbar_update.rs").read_text(encoding="utf-8")
            self.assertIn(
                "    crate::proxy::https_ready();\n    let mut builder = reqwest::blocking::Client::builder()",
                text,
            )
            self.assertEqual(
                report["post_merge_adjustments"][0]["rule"],
                "install-rustls-provider-before-update-check-client",
            )


class IntegrationTests(unittest.TestCase):
    def test_cli_rebases_patch_kit_and_emits_installable_candidate_kit(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            upstream = root / "upstream"
            upstream.mkdir()
            run_git(upstream, "init", "-q")
            run_git(upstream, "config", "core.autocrlf", "false")
            run_git(upstream, "config", "user.name", "Test")
            run_git(upstream, "config", "user.email", "test@example.com")
            (upstream / "Cargo.toml").write_text(
                "[package]\nname = \"fixture\"\nversion = \"0.1.0\"\n\n"
                "[target.'cfg(windows)'.dependencies]\n"
                'windows-sys = { version = "0.60", features = ["Win32_Foundation"] }\n',
                encoding="utf-8",
                newline="\n",
            )
            (upstream / "Cargo.lock").write_text(
                "version = 4\n\n[[package]]\nname = \"fixture\"\nversion = \"0.1.0\"\n",
                encoding="utf-8",
                newline="\n",
            )
            (upstream / "src").mkdir()
            (upstream / "src" / "lib.rs").write_text("pub fn value() -> u32 { 1 }\n", encoding="utf-8", newline="\n")
            run_git(upstream, "add", "-A")
            run_git(upstream, "commit", "-q", "-m", "base")
            base_commit = run_git(upstream, "rev-parse", "HEAD")
            run_git(upstream, "tag", "v0.1.0")

            # Build a baseline patch kit that adds one Windows feature.
            (upstream / "Cargo.toml").write_text(
                "[package]\nname = \"fixture\"\nversion = \"0.1.0\"\n\n"
                "[target.'cfg(windows)'.dependencies]\n"
                'windows-sys = { version = "0.60", features = ["Win32_Foundation", "Win32_Security"] }\n',
                encoding="utf-8",
                newline="\n",
            )
            baseline_patch = subprocess.run(
                ["git", "-C", str(upstream), "diff", "--no-color", "HEAD", "--", "Cargo.toml"],
                capture_output=True,
                text=True,
                encoding="utf-8",
                check=True,
            ).stdout
            run_git(upstream, "reset", "--hard", "-q", base_commit)

            # Candidate changes the same dependency feature list.
            (upstream / "Cargo.toml").write_text(
                "[package]\nname = \"fixture\"\nversion = \"0.1.0\"\n\n"
                "[target.'cfg(windows)'.dependencies]\n"
                'windows-sys = { version = "0.60", features = ["Win32_Foundation", "Win32_Globalization"] }\n',
                encoding="utf-8",
                newline="\n",
            )
            run_git(upstream, "add", "-A")
            run_git(upstream, "commit", "-q", "-m", "candidate")
            candidate_commit = run_git(upstream, "rev-parse", "HEAD")
            run_git(upstream, "tag", "v0.2.0")
            run_git(upstream, "reset", "--hard", "-q", base_commit)

            kit = root / "kit"
            (kit / "patches").mkdir(parents=True)
            (kit / "assets").mkdir()
            (kit / "scripts").mkdir()
            (kit / "scripts" / "reconstruct.ps1").write_text("# fixture\n", encoding="utf-8")
            patch_path = kit / "patches" / "0001-test.patch"
            patch_path.write_text(baseline_patch, encoding="utf-8", newline="")
            patch_sha = hashlib.sha256(patch_path.read_bytes()).hexdigest().upper()
            series_sha = hashlib.sha256(
                f"0001-test.patch:{patch_sha}\n".encode("utf-8")
            ).hexdigest().upper()
            (kit / "patch-set.json").write_text(
                json.dumps({
                    "schema": 1,
                    "upstream_commit": base_commit,
                    "patches": [{
                        "file": "0001-test.patch",
                        "sha256": patch_sha,
                        "size": patch_path.stat().st_size,
                    }],
                    "series_sha256": series_sha,
                }),
                encoding="utf-8",
            )
            (kit / "upstream.lock").write_text(
                json.dumps({
                    "schema": 1,
                    "repository": upstream.as_uri(),
                    "tag": "v0.1.0",
                    "commit": base_commit,
                    "minimum_rust_version": "1.98",
                    "rust_toolchain": "1.98.0",
                    "patch_set": "patch-set.json",
                    "expected_source_manifest": "expected-source-manifest.json",
                    "accepted_source_commit": base_commit,
                    "accepted_production_binary_sha256": "0" * 64,
                    "build": {"command": "cargo build", "features": []},
                    "asset_overlay": {"source_directory": "assets", "files": []},
                    "compatibility_revision": 1,
                }),
                encoding="utf-8",
            )
            base_hash = hashlib.sha256(
                (upstream / "Cargo.toml").read_bytes()
            ).hexdigest().upper()
            (kit / "expected-source-manifest.json").write_text(
                json.dumps({
                    "schema": 1,
                    "upstream_commit": base_commit,
                    "accepted_source_commit": base_commit,
                    "files": {"Cargo.toml": {"sha256": base_hash, "size": (upstream / "Cargo.toml").stat().st_size}},
                }),
                encoding="utf-8",
            )

            report_dir = root / "report"
            workspace = root / "workspace"
            report = rebase.auto_rebase(rebase.argparse.Namespace(
                kit_root=kit,
                candidate_tag="v0.2.0",
                candidate_commit="",
                workspace=workspace,
                output=report_dir,
                prefer_published_kit=False,
                published_repository="unused",
            ))
            self.assertEqual(report["result"], "PASS")
            self.assertEqual(report["candidate_commit"], candidate_commit)
            self.assertTrue(any(item["rule"] == "cargo-feature-union" for item in report["resolved_conflicts"]))
            candidate_kit = Path(report["candidate_kit"])
            patch_set = json.loads((candidate_kit / "patch-set.json").read_text(encoding="utf-8"))
            self.assertEqual(patch_set["upstream_commit"], candidate_commit)
            generated = candidate_kit / "patches" / patch_set["patches"][0]["file"]
            self.assertTrue(generated.is_file())
            # Verify the generated patch applies cleanly to the candidate tree.
            check = root / "check"
            run_git(root, "clone", "-q", "--no-checkout", str(upstream), str(check))
            run_git(check, "checkout", "-q", candidate_commit)
            apply_result = subprocess.run(
                ["git", "-C", str(check), "apply", "--check", str(generated)],
                capture_output=True,
                text=True,
                encoding="utf-8",
            )
            self.assertEqual(apply_result.returncode, 0, apply_result.stderr)
            manifest = json.loads((candidate_kit / "expected-source-manifest.json").read_text(encoding="utf-8"))
            self.assertEqual(manifest["upstream_commit"], candidate_commit)
            self.assertIn("Cargo.toml", manifest["files"])


if __name__ == "__main__":
    unittest.main()
