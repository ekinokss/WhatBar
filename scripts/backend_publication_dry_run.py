#!/usr/bin/env python3
"""Offline dry-run check for a packaged backend candidate.

This mirrors the publication workflow's read-only verification: channel
schema, exact asset hash/size, license diff and outer checksum. It prints the
planned tag and assets without creating a tag or release.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import backend_channel


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--zip", required=True, type=Path)
    parser.add_argument("--channel", required=True, type=Path)
    parser.add_argument("--license-diff", required=True, type=Path)
    parser.add_argument("--checksum", required=True, type=Path)
    args = parser.parse_args(argv)
    try:
        record = backend_channel.load(args.channel)
        backend_channel.verify_asset(args.zip, record)
        license_diff = json.loads(args.license_diff.read_text(encoding="utf-8"))
        if license_diff.get("result") != "PASS":
            raise backend_channel.ChannelError("license diff did not pass")
        checksum_text = args.checksum.read_text(encoding="ascii").strip()
        checksum = checksum_text.split()[0].upper()
        actual = hashlib.sha256(args.zip.read_bytes()).hexdigest().upper()
        if checksum != actual:
            raise backend_channel.ChannelError("outer checksum does not match")
        plan = {
            "result": "DRY_RUN_PASS",
            "tag": record["tag"],
            "channel": record["channel"],
            "upstream_version": record["upstream_version"],
            "compatibility_revision": record["compatibility_revision"],
            "asset": record["asset"],
            "release_url": record["release_url"],
            "source_commit": record.get("source", {}).get("whatbar_commit"),
            "would_create_tag": True,
            "would_create_release": True,
            "attestation": record.get("attestation", {}).get("status", "none"),
        }
        print(json.dumps(plan, indent=2))
        return 0
    except (backend_channel.ChannelError, OSError, json.JSONDecodeError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
