#!/usr/bin/env python3
"""Validate and compare immutable WhatBar backend release-channel records.

The channel record is attached to each backend GitHub Release and is also
embedded in the release notes as a HTML comment block. There is no mutable
"latest" pointer: an updater lists published releases, reads the highest
compatible record, and ignores drafts, prereleases on the stable channel, and
withdrawn records.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from datetime import datetime
from pathlib import Path

SCHEMA = 1
PRODUCT = "WhatBar.Backend"
TAG_RE = re.compile(r"^backend-v(?P<version>\d+\.\d+\.\d+)(?:-r(?P<revision>\d+))?$")
SEMVER_RE = re.compile(r"^\d+\.\d+\.\d+$")
WIDGET_RE = re.compile(r"^\d+\.\d+\.\d+\.\d+$")
SHA_RE = re.compile(r"^[0-9A-Fa-f]{64}$")
COMMENT_START = "<!-- whatbar-channel"
COMMENT_END = "-->"


class ChannelError(ValueError):
    pass


def load(path: Path) -> dict:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as error:
        raise ChannelError(f"cannot read channel record {path}: {error}") from error


def semver(value: str) -> tuple[int, int, int]:
    if not isinstance(value, str) or not SEMVER_RE.match(value):
        raise ChannelError(f"invalid upstream version: {value!r}")
    return tuple(int(part) for part in value.split("."))  # type: ignore[return-value]


def widget_version(value: str) -> tuple[int, int, int, int]:
    if not isinstance(value, str) or not WIDGET_RE.match(value):
        raise ChannelError(f"invalid widget version: {value!r}")
    return tuple(int(part) for part in value.split("."))  # type: ignore[return-value]


def validate(record: dict) -> None:
    if not isinstance(record, dict):
        raise ChannelError("channel record must be a JSON object")
    required = {
        "schema", "product", "channel", "status", "tag", "upstream_version",
        "compatibility_revision", "asset", "release_url",
        "supported_widget_versions", "runtime",
    }
    missing = required - record.keys()
    if missing:
        raise ChannelError(f"missing field(s): {', '.join(sorted(missing))}")
    if record["schema"] != SCHEMA:
        raise ChannelError(f"unsupported schema: {record['schema']!r}")
    if record["product"] != PRODUCT:
        raise ChannelError(f"unexpected product: {record['product']!r}")
    if record["channel"] not in {"stable", "prerelease", "withdrawn"}:
        raise ChannelError(f"invalid channel: {record['channel']!r}")
    if record["status"] not in {"active", "withdrawn"}:
        raise ChannelError(f"invalid status: {record['status']!r}")
    tag = record["tag"]
    if not isinstance(tag, str) or not TAG_RE.match(tag):
        raise ChannelError(f"invalid tag: {tag!r}")
    version = semver(record["upstream_version"])
    tag_match = TAG_RE.match(tag)
    assert tag_match is not None
    if tuple(int(part) for part in tag_match.group("version").split(".")) != version:
        raise ChannelError("tag and upstream_version disagree")
    revision = record["compatibility_revision"]
    if not isinstance(revision, int) or isinstance(revision, bool) or revision < 1:
        raise ChannelError("compatibility_revision must be an integer >= 1")
    tag_revision = int(tag_match.group("revision") or 1)
    if revision != tag_revision:
        raise ChannelError("tag and compatibility_revision disagree")
    asset = record["asset"]
    if not isinstance(asset, dict):
        raise ChannelError("asset must be an object")
    for field in ("name", "size", "sha256"):
        if field not in asset:
            raise ChannelError(f"asset is missing {field}")
    if not isinstance(asset["name"], str) or not asset["name"]:
        raise ChannelError("asset.name must be a non-empty string")
    if not isinstance(asset["size"], int) or isinstance(asset["size"], bool) or asset["size"] < 1:
        raise ChannelError("asset.size must be a positive integer")
    if not isinstance(asset["sha256"], str) or not SHA_RE.match(asset["sha256"]):
        raise ChannelError("asset.sha256 must be 64 hex characters")
    for field in ("release_url", "notes_url"):
        if field in record and not isinstance(record[field], str):
            raise ChannelError(f"{field} must be a string")
    expected_release = f"https://github.com/ekinokss/WhatBar/releases/tag/{tag}"
    if record["release_url"] != expected_release:
        raise ChannelError("release_url must be the exact official WhatBar release URL")
    if not asset["name"].startswith("WhatBar-Backend-") or not asset["name"].endswith(".zip"):
        raise ChannelError("asset.name must be an official WhatBar backend ZIP")
    versions = record["supported_widget_versions"]
    if not isinstance(versions, list) or not versions:
        raise ChannelError("supported_widget_versions must be a non-empty array")
    for value in versions:
        widget_version(value)
    if len(set(versions)) != len(versions):
        raise ChannelError("supported_widget_versions contains duplicates")
    if "minimum_widget_version" in record:
        widget_version(record["minimum_widget_version"])
    if record["status"] == "withdrawn":
        withdrawn = record.get("withdrawn")
        if not isinstance(withdrawn, dict) or not withdrawn.get("reason"):
            raise ChannelError("withdrawn records need a reason")
    if record["channel"] == "withdrawn" and record["status"] != "withdrawn":
        raise ChannelError("channel 'withdrawn' requires status 'withdrawn'")
    runtime = record["runtime"]
    if not isinstance(runtime, dict):
        raise ChannelError("runtime must be an object")
    for field in ("name", "version", "architecture", "redistributed"):
        if field not in runtime:
            raise ChannelError(f"runtime is missing {field}")
    if runtime["name"] != "Microsoft.WindowsDesktop.App":
        raise ChannelError("unexpected runtime name")
    if not isinstance(runtime["version"], str) or not re.match(r"^10\.0\.\d+$", runtime["version"]):
        raise ChannelError("runtime.version must be a .NET 10 desktop runtime version")
    if runtime["architecture"] != "x64":
        raise ChannelError("runtime.architecture must be x64")
    if runtime["redistributed"] is not False:
        raise ChannelError("runtime.redistributed must be false")
    if "source" in record:
        source = record["source"]
        if not isinstance(source, dict):
            raise ChannelError("source must be an object")
        for field in ("upstream_repository", "upstream_tag", "upstream_commit", "patch_set_sha256"):
            if field not in source:
                raise ChannelError(f"source is missing {field}")
        if source["upstream_repository"] != "https://github.com/crmne/zapfast.git":
            raise ChannelError("source.upstream_repository must be the official ZapFast repository")
        if not re.match(r"^[0-9a-f]{40}$", source["upstream_commit"]):
            raise ChannelError("source.upstream_commit must be a 40-character lowercase SHA")
        if "whatbar_commit" in source and not re.match(r"^[0-9a-f]{40}$", source["whatbar_commit"]):
            raise ChannelError("source.whatbar_commit must be a 40-character lowercase SHA")
        if not SHA_RE.match(source["patch_set_sha256"]):
            raise ChannelError("source.patch_set_sha256 must be 64 hex characters")
    if "attestation" in record:
        attestation = record["attestation"]
        if not isinstance(attestation, dict) or attestation.get("status") not in {"none", "github"}:
            raise ChannelError("attestation.status must be 'none' or 'github'")
        if attestation["status"] == "github":
            subject = attestation.get("subject_sha256")
            if not isinstance(subject, str) or subject.upper() != asset["sha256"].upper():
                raise ChannelError("attestation.subject_sha256 must match the release asset")


def decision(record: dict, current_upstream: str, current_revision: int,
             widget: str | None, requested_channel: str) -> dict:
    validate(record)
    current = semver(current_upstream)
    if not isinstance(current_revision, int) or current_revision < 1:
        raise ChannelError("current compatibility revision must be >= 1")
    if widget is not None:
        widget_version(widget)
    available = False
    reason = "up_to_date"
    if record["status"] == "withdrawn" or record["channel"] == "withdrawn":
        reason = "withdrawn"
    elif record["channel"] == "prerelease" and requested_channel == "stable":
        reason = "prerelease_not_allowed"
    elif widget is not None and widget not in record["supported_widget_versions"]:
        reason = "widget_incompatible"
    else:
        candidate = semver(record["upstream_version"])
        candidate_revision = record["compatibility_revision"]
        if candidate > current or (candidate == current and candidate_revision > current_revision):
            available = True
            reason = "available"
        elif candidate == current and candidate_revision == current_revision:
            reason = "up_to_date"
        else:
            reason = "older_than_current"
    return {
        "schema": 1,
        "available": available,
        "reason": reason,
        "requested_channel": requested_channel,
        "current_upstream": current_upstream,
        "current_compatibility_revision": current_revision,
        "candidate_tag": record["tag"],
        "candidate_upstream": record["upstream_version"],
        "candidate_compatibility_revision": record["compatibility_revision"],
        "asset_name": record["asset"]["name"],
        "asset_size": record["asset"]["size"],
        "asset_sha256": record["asset"]["sha256"].upper(),
        "release_url": record["release_url"],
    }


def verify_asset(path: Path, record: dict) -> None:
    validate(record)
    data = path.read_bytes()
    if len(data) != record["asset"]["size"]:
        raise ChannelError("asset size does not match the channel record")
    if hashlib.sha256(data).hexdigest().upper() != record["asset"]["sha256"].upper():
        raise ChannelError("asset SHA-256 does not match the channel record")


def embed(record: dict) -> str:
    validate(record)
    return COMMENT_START + "\n" + json.dumps(record, indent=2) + "\n" + COMMENT_END


def extract(text: str) -> dict:
    start = text.find(COMMENT_START)
    if start < 0:
        raise ChannelError("release notes do not contain a whatbar-channel block")
    start += len(COMMENT_START)
    end = text.find(COMMENT_END, start)
    if end < 0:
        raise ChannelError("unterminated whatbar-channel block")
    payload = text[start:end].strip()
    try:
        record = json.loads(payload)
    except json.JSONDecodeError as error:
        raise ChannelError(f"invalid whatbar-channel JSON: {error}") from error
    validate(record)
    return record


def make(args: argparse.Namespace) -> dict:
    asset = Path(args.asset)
    digest = hashlib.sha256(asset.read_bytes()).hexdigest().upper()
    if args.asset_sha256 and digest != args.asset_sha256.upper():
        raise ChannelError("asset SHA-256 does not match --asset-sha256")
    record = {
        "schema": SCHEMA,
        "product": PRODUCT,
        "channel": args.channel,
        "status": "withdrawn" if args.channel == "withdrawn" else "active",
        "tag": args.tag,
        "upstream_version": args.upstream_version,
        "compatibility_revision": args.compatibility_revision,
        "asset": {
            "name": asset.name,
            "size": asset.stat().st_size,
            "sha256": digest,
        },
        "release_url": args.release_url,
        "notes_url": args.notes_url or args.release_url,
        "published_at": args.published_at or datetime.now(tz=None).astimezone().isoformat(timespec="seconds"),
        "supported_widget_versions": args.supported_widget,
        "minimum_widget_version": args.minimum_widget or args.supported_widget[0],
        "source": {
            "upstream_repository": args.upstream_repository,
            "upstream_tag": args.upstream_tag,
            "upstream_commit": args.upstream_commit,
            "whatbar_commit": args.whatbar_commit,
            "patch_set_sha256": args.patch_set_sha256,
        },
        "runtime": {
            "name": "Microsoft.WindowsDesktop.App",
            "version": args.runtime_version,
            "architecture": "x64",
            "redistributed": False,
            "download": "https://dotnet.microsoft.com/download/dotnet/10.0",
        },
        "attestation": {
            "status": args.attestation,
            **({"subject_sha256": digest} if args.attestation == "github" else {}),
        },
    }
    if args.channel == "withdrawn":
        record["withdrawn"] = {"reason": args.withdrawn_reason or "withdrawn by owner"}
    validate(record)
    return record


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)

    validate_p = sub.add_parser("validate")
    validate_p.add_argument("file", type=Path)

    compare_p = sub.add_parser("compare")
    compare_p.add_argument("file", type=Path)
    compare_p.add_argument("--current-upstream", required=True)
    compare_p.add_argument("--current-revision", type=int, required=True)
    compare_p.add_argument("--widget-version")
    compare_p.add_argument("--channel", choices=("stable", "prerelease"), default="stable")

    embed_p = sub.add_parser("embed")
    embed_p.add_argument("file", type=Path)
    embed_p.add_argument("--output", type=Path)

    extract_p = sub.add_parser("extract")
    extract_p.add_argument("file", type=Path)
    extract_p.add_argument("--output", type=Path)

    make_p = sub.add_parser("make")
    make_p.add_argument("--asset", required=True, type=Path)
    make_p.add_argument("--tag", required=True)
    make_p.add_argument("--upstream-version", required=True)
    make_p.add_argument("--compatibility-revision", type=int, required=True)
    make_p.add_argument("--channel", choices=("stable", "prerelease", "withdrawn"), required=True)
    make_p.add_argument("--release-url", required=True)
    make_p.add_argument("--notes-url")
    make_p.add_argument("--published-at")
    make_p.add_argument("--supported-widget", action="append", required=True)
    make_p.add_argument("--minimum-widget")
    make_p.add_argument("--upstream-repository", default="https://github.com/crmne/zapfast.git")
    make_p.add_argument("--upstream-tag", required=True)
    make_p.add_argument("--upstream-commit", required=True)
    make_p.add_argument("--whatbar-commit", required=True)
    make_p.add_argument("--patch-set-sha256", required=True)
    make_p.add_argument("--runtime-version", default="10.0.15")
    make_p.add_argument("--attestation", choices=("none", "github"), default="none")
    make_p.add_argument("--withdrawn-reason")
    make_p.add_argument("--asset-sha256")
    make_p.add_argument("--output", type=Path)

    verify_p = sub.add_parser("verify-asset")
    verify_p.add_argument("file", type=Path)
    verify_p.add_argument("record", type=Path)

    promote_p = sub.add_parser("promote")
    promote_p.add_argument("file", type=Path)
    promote_p.add_argument("--channel", choices=("stable", "prerelease", "withdrawn"), required=True)
    promote_p.add_argument("--reason")
    promote_p.add_argument("--attestation", choices=("none", "github"))
    promote_p.add_argument("--subject-sha256")
    promote_p.add_argument("--output", type=Path)

    args = parser.parse_args(argv)
    try:
        if args.command == "validate":
            record = load(args.file)
            validate(record)
            print("valid")
        elif args.command == "compare":
            record = load(args.file)
            print(json.dumps(decision(
                record, args.current_upstream, args.current_revision,
                args.widget_version, args.channel,
            ), indent=2))
        elif args.command == "embed":
            text = embed(load(args.file))
            if args.output:
                args.output.write_text(text + "\n", encoding="utf-8")
            else:
                print(text)
        elif args.command == "extract":
            record = extract(args.file.read_text(encoding="utf-8"))
            text = json.dumps(record, indent=2) + "\n"
            if args.output:
                args.output.write_text(text, encoding="utf-8")
            else:
                print(text, end="")
        elif args.command == "make":
            record = make(args)
            text = json.dumps(record, indent=2) + "\n"
            if args.output:
                args.output.write_text(text, encoding="utf-8")
            else:
                print(text, end="")
        elif args.command == "verify-asset":
            record = load(args.record)
            verify_asset(args.file, record)
            print("asset verified")
        elif args.command == "promote":
            record = load(args.file)
            record["channel"] = args.channel
            if args.channel == "withdrawn":
                record["status"] = "withdrawn"
                record["withdrawn"] = {"reason": args.reason or "withdrawn by owner"}
            else:
                record["status"] = "active"
                record.pop("withdrawn", None)
            if args.attestation:
                record["attestation"] = {"status": args.attestation}
                if args.attestation == "github":
                    subject = args.subject_sha256 or record["asset"]["sha256"]
                    record["attestation"]["subject_sha256"] = subject.upper()
            validate(record)
            text = json.dumps(record, indent=2) + "\n"
            if args.output:
                args.output.write_text(text, encoding="utf-8")
            else:
                print(text, end="")
        return 0
    except ChannelError as error:
        print(f"error: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
