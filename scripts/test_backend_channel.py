#!/usr/bin/env python3
"""Fixture tests for the immutable backend channel record."""
from __future__ import annotations

import copy
import json
import tempfile
import unittest
from pathlib import Path

import backend_channel as channel

EXAMPLE = Path(__file__).resolve().parents[1] / "docs" / "public" / "backend-channel.example.json"


class ChannelTests(unittest.TestCase):
    def setUp(self) -> None:
        self.record = json.loads(EXAMPLE.read_text(encoding="utf-8"))

    def test_example_is_valid(self) -> None:
        channel.validate(self.record)

    def test_no_update_available(self) -> None:
        result = channel.decision(self.record, "0.21.3", 1, "1.0.1.0", "prerelease")
        self.assertFalse(result["available"])
        self.assertEqual(result["reason"], "up_to_date")

    def test_newer_upstream_is_available(self) -> None:
        record = copy.deepcopy(self.record)
        record["tag"] = "backend-v0.22.0"
        record["release_url"] = "https://github.com/ekinokss/WhatBar/releases/tag/backend-v0.22.0"
        record["upstream_version"] = "0.22.0"
        record["compatibility_revision"] = 1
        result = channel.decision(record, "0.21.3", 1, "1.0.1.0", "prerelease")
        self.assertTrue(result["available"])
        self.assertEqual(result["candidate_upstream"], "0.22.0")

    def test_same_upstream_newer_revision_is_available(self) -> None:
        record = copy.deepcopy(self.record)
        record["tag"] = "backend-v0.21.3-r2"
        record["release_url"] = "https://github.com/ekinokss/WhatBar/releases/tag/backend-v0.21.3-r2"
        record["compatibility_revision"] = 2
        result = channel.decision(record, "0.21.3", 1, "1.0.1.0", "prerelease")
        self.assertTrue(result["available"])
        self.assertEqual(result["candidate_compatibility_revision"], 2)

    def test_stable_channel_refuses_prerelease(self) -> None:
        result = channel.decision(self.record, "0.21.0", 1, "1.0.1.0", "stable")
        self.assertFalse(result["available"])
        self.assertEqual(result["reason"], "prerelease_not_allowed")

    def test_stable_channel_accepts_stable_record(self) -> None:
        record = copy.deepcopy(self.record)
        record["channel"] = "stable"
        result = channel.decision(record, "0.21.0", 1, "1.0.1.0", "stable")
        self.assertTrue(result["available"])

    def test_withdrawn_record_is_never_offered(self) -> None:
        record = copy.deepcopy(self.record)
        record["channel"] = "withdrawn"
        record["status"] = "withdrawn"
        record["withdrawn"] = {"reason": "regression"}
        result = channel.decision(record, "0.21.0", 1, "1.0.1.0", "prerelease")
        self.assertFalse(result["available"])
        self.assertEqual(result["reason"], "withdrawn")

    def test_incompatible_widget_is_refused(self) -> None:
        result = channel.decision(self.record, "0.21.0", 1, "0.1.0.0", "prerelease")
        self.assertFalse(result["available"])
        self.assertEqual(result["reason"], "widget_incompatible")


    def test_non_official_release_url_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["release_url"] = "https://example.invalid/WhatBar/releases/tag/backend-v0.21.3"
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_non_official_asset_name_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["asset"]["name"] = "zapfast-official.exe"
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_unknown_channel_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["channel"] = "nightly"
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)


    def test_github_attestation_requires_matching_subject(self) -> None:
        record = copy.deepcopy(self.record)
        record["attestation"] = {"status": "github"}
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)
        record["attestation"]["subject_sha256"] = record["asset"]["sha256"]
        channel.validate(record)

    def test_promote_records_publication_attestation(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            source = Path(tmp) / "channel.json"
            output = Path(tmp) / "promoted.json"
            source.write_text(json.dumps(self.record), encoding="utf-8")
            code = channel.main([
                "promote", str(source),
                "--channel", "prerelease",
                "--attestation", "github",
                "--output", str(output),
            ])
            self.assertEqual(code, 0)
            promoted = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(promoted["attestation"]["status"], "github")
            self.assertEqual(
                promoted["attestation"]["subject_sha256"],
                promoted["asset"]["sha256"],
            )

    def test_malformed_tag_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["tag"] = "backend-v0.21.3-nope"
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_tag_version_mismatch_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["upstream_version"] = "0.22.0"
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_revision_mismatch_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["compatibility_revision"] = 2
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_missing_field_is_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        del record["asset"]
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_duplicate_widget_versions_are_rejected(self) -> None:
        record = copy.deepcopy(self.record)
        record["supported_widget_versions"] = ["1.0.1.0", "1.0.1.0"]
        with self.assertRaises(channel.ChannelError):
            channel.validate(record)

    def test_embed_extract_roundtrip(self) -> None:
        block = channel.embed(self.record)
        self.assertEqual(channel.extract("notes\n" + block + "\nend"), self.record)

    def test_corrupt_asset_is_rejected(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "asset.zip"
            path.write_bytes(b"corrupt")
            record = {
                **self.record,
                "asset": {"name": "asset.zip", "size": 7, "sha256": "0" * 64},
            }
            with self.assertRaises(channel.ChannelError):
                channel.verify_asset(path, record)
            path.write_bytes(b"corrupt")
            record["asset"]["sha256"] = "00" * 32
            with self.assertRaises(channel.ChannelError):
                channel.verify_asset(path, record)


if __name__ == "__main__":
    unittest.main()
