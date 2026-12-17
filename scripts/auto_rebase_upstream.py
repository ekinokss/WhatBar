#!/usr/bin/env python3
"""Automatically rebase the WhatBar compatibility patch kit onto a candidate.

The daily evaluation workflow historically required a human to rebase the
patch series whenever upstream ZapFast changed a hooked file. This script
performs that mechanical rebase:

- fetch the pinned accepted upstream commit and the candidate commit;
- apply the accepted patch kit to the pinned commit (the accepted overlay);
- three-way merge that overlay onto the candidate upstream tree;
- resolve known mechanical conflicts with deterministic, fail-closed rules;
- emit a new, hash-pinned candidate patch kit and expected-source manifest.

It never builds, tests, signs, publishes or installs anything. A conflict
without an explicit resolution rule remains unresolved and fails the command,
so the existing evaluation workflow still refuses to package an unreviewed
merge. All generated files are ordinary reviewable artifacts under the output
directory.
"""
from __future__ import annotations

import argparse
import difflib
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import urllib.request
import zipfile
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

GENERATED_PATCH_NAME = "0001-whatbar-compatibility.patch"
RELEASE_CHANNEL_START = "<!-- whatbar-channel"
RELEASE_CHANNEL_END = "-->"
DEFAULT_PUBLISHED_REPOSITORY = "ekinokss/WhatBar"


class RebaseError(RuntimeError):
    pass


@dataclass
class Snapshot:
    ours: list[str]
    base: list[str]
    theirs: list[str]


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest().upper()


def sha256_file(path: Path) -> str:
    return sha256_bytes(path.read_bytes())


def run(
    arguments: list[str],
    cwd: Path | None = None,
    *,
    check: bool = True,
    env: dict[str, str] | None = None,
) -> subprocess.CompletedProcess[str]:
    completed = subprocess.run(
        arguments,
        cwd=str(cwd) if cwd else None,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        env=env,
        check=False,
    )
    if check and completed.returncode != 0:
        raise RebaseError(
            f"command failed ({completed.returncode}): {' '.join(arguments)}\n"
            f"stdout:\n{completed.stdout}\nstderr:\n{completed.stderr}"
        )
    return completed


def git(repo: Path, *arguments: str, check: bool = True) -> subprocess.CompletedProcess[str]:
    return run(["git", "-C", str(repo), *arguments], check=check)


def git_bytes(repo: Path, *arguments: str) -> bytes:
    completed = subprocess.run(
        ["git", "-C", str(repo), *arguments],
        capture_output=True,
        check=False,
    )
    if completed.returncode != 0:
        raise RebaseError(
            f"git {' '.join(arguments)} failed: "
            f"{completed.stderr.decode('utf-8', 'replace')}"
        )
    return completed.stdout


def load_json(path: Path) -> dict:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as error:
        raise RebaseError(f"cannot read JSON {path}: {error}") from error


def write_json(path: Path, value: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def resolve_kit_file(kit_root: Path, configured: str | None, fallback: str) -> Path:
    candidates: list[Path] = []
    if configured:
        path = Path(configured)
        candidates.append(path if path.is_absolute() else kit_root / path)
    candidates.append(kit_root / fallback)
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    raise RebaseError(
        f"required kit file not found; tried: {', '.join(str(item) for item in candidates)}"
    )


@dataclass
class Kit:
    root: Path
    lock: dict
    patch_set: dict
    patch_set_path: Path
    expected: dict
    expected_path: Path
    patch_dir: Path
    patch_files: dict[str, Path]


def load_kit(kit_root: Path) -> Kit:
    kit_root = kit_root.resolve()
    lock_path = kit_root / "upstream.lock"
    if not lock_path.is_file():
        raise RebaseError(f"missing upstream.lock: {lock_path}")
    lock = load_json(lock_path)
    if int(lock.get("schema", 0)) != 1:
        raise RebaseError(f"unsupported upstream.lock schema: {lock.get('schema')}")
    patch_set_path = resolve_kit_file(kit_root, lock.get("patch_set"), "patch-set.json")
    expected_path = resolve_kit_file(
        kit_root, lock.get("expected_source_manifest"), "expected-source-manifest.json"
    )
    patch_set = load_json(patch_set_path)
    expected = load_json(expected_path)
    if int(patch_set.get("schema", 0)) != 1:
        raise RebaseError(f"unsupported patch-set schema: {patch_set.get('schema')}")
    if patch_set.get("upstream_commit") != lock.get("commit"):
        raise RebaseError(
            "patch set belongs to a different upstream commit: "
            f"{patch_set.get('upstream_commit')} != {lock.get('commit')}"
        )
    patch_dir = kit_root / "patches"
    if not patch_dir.is_dir():
        raise RebaseError(f"missing patches directory: {patch_dir}")
    patch_files: dict[str, Path] = {}
    series_lines: list[str] = []
    patches = patch_set.get("patches") or []
    if not patches:
        raise RebaseError("patch set contains no patches")
    for entry in patches:
        name = str(entry.get("file", ""))
        if not name or "/" in name or "\\" in name or name in {".", ".."}:
            raise RebaseError(f"unsafe patch file name: {name!r}")
        path = patch_dir / name
        if not path.is_file():
            raise RebaseError(f"missing patch file: {path}")
        resolved = path.resolve()
        if not str(resolved).lower().startswith(str(patch_dir.resolve()).lower()):
            raise RebaseError(f"patch path escapes kit directory: {name}")
        digest = sha256_file(path)
        if digest != str(entry.get("sha256", "")).upper():
            raise RebaseError(f"patch hash mismatch for {name}")
        if path.stat().st_size != int(entry.get("size", -1)):
            raise RebaseError(f"patch size mismatch for {name}")
        series_lines.append(f"{name}:{digest}")
        patch_files[name] = path
    series_text = "\n".join(series_lines) + "\n"
    series_hash = sha256_bytes(series_text.encode("utf-8"))
    if series_hash != str(patch_set.get("series_sha256", "")).upper():
        raise RebaseError(
            f"patch-set series hash mismatch: expected {patch_set.get('series_sha256')}, got {series_hash}"
        )
    return Kit(
        root=kit_root,
        lock=lock,
        patch_set=patch_set,
        patch_set_path=patch_set_path,
        expected=expected,
        expected_path=expected_path,
        patch_dir=patch_dir,
        patch_files=patch_files,
    )


def extract_channel_record(body: str | None) -> dict | None:
    if not body:
        return None
    start = body.find(RELEASE_CHANNEL_START)
    if start < 0:
        return None
    from_start = start + len(RELEASE_CHANNEL_START)
    end = body.find(RELEASE_CHANNEL_END, from_start)
    if end < 0:
        return None
    try:
        record = json.loads(body[from_start:end].strip())
    except json.JSONDecodeError:
        return None
    return record if isinstance(record, dict) else None


def github_request(url: str, token: str | None, accept: str) -> urllib.request.Request:
    headers = {
        "Accept": accept,
        "User-Agent": "WhatBar-Upstream-Auto-Rebase/1.0",
    }
    if token:
        headers["Authorization"] = f"Bearer {token}"
    return urllib.request.Request(url, headers=headers)


def fetch_latest_published_kit(
    workspace: Path,
    repository: str,
    token: str | None,
    timeout: int = 180,
) -> Path | None:
    """Download and extract the source kit from the latest published backend.

    Returns None when no suitable release or source kit exists so the caller
    can fall back to the repository's checked-in pin. This is public-release
    retrieval, not a credential or account call.
    """
    url = f"https://api.github.com/repos/{repository}/releases?per_page=30"
    try:
        with urllib.request.urlopen(
            github_request(url, token, "application/vnd.github+json"), timeout=60
        ) as response:
            releases = json.loads(response.read().decode("utf-8"))
    except Exception as error:  # noqa: BLE001 - fallback is deliberate
        print(f"published baseline unavailable: {error}", file=sys.stderr)
        return None
    if not isinstance(releases, list):
        return None
    candidates: list[tuple[tuple[int, int, int], int, int, dict, dict, dict]] = []
    for release in releases:
        if not isinstance(release, dict) or release.get("draft"):
            continue
        record = extract_channel_record(release.get("body"))
        if not record or record.get("status") != "active":
            continue
        if record.get("channel") not in {"stable", "prerelease"}:
            continue
        tag = str(record.get("tag", ""))
        if not tag or release.get("tag_name") != tag:
            continue
        asset_record = record.get("asset") or {}
        asset_name = str(asset_record.get("name", ""))
        if not asset_name.startswith("WhatBar-Backend-") or not asset_name.endswith(".zip"):
            continue
        asset = next(
            (
                item
                for item in release.get("assets") or []
                if isinstance(item, dict) and item.get("name") == asset_name
            ),
            None,
        )
        if not asset or not asset.get("url"):
            continue
        try:
            version_text = str(record["upstream_version"])
            version = tuple(int(part) for part in version_text.split("."))
            if len(version) != 3:
                continue
            revision = int(record["compatibility_revision"])
        except (KeyError, TypeError, ValueError):
            continue
        channel_rank = 1 if record.get("channel") == "stable" else 0
        candidates.append((version, revision, channel_rank, record, asset, release))
    if not candidates:
        return None
    candidates.sort(key=lambda item: (item[0], item[1], item[2]), reverse=True)
    _, _, _, record, asset, release = candidates[0]
    archive_path = workspace / "published-kit.zip"
    try:
        with urllib.request.urlopen(
            github_request(asset["url"], token, "application/octet-stream"),
            timeout=timeout,
        ) as response, archive_path.open("wb") as target:
            shutil.copyfileobj(response, target)
    except Exception as error:  # noqa: BLE001
        print(f"published kit download failed: {error}", file=sys.stderr)
        return None
    destination = workspace / "published-kit"
    if destination.exists():
        shutil.rmtree(destination)
    prefix = "corresponding-source/ZapFast/"
    try:
        with zipfile.ZipFile(archive_path) as archive:
            for info in archive.infolist():
                if info.is_dir() or not info.filename.startswith(prefix):
                    continue
                relative = info.filename[len(prefix):]
                if not relative or relative.startswith("/") or ".." in Path(relative).parts:
                    continue
                target = destination / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                with archive.open(info) as source, target.open("wb") as output:
                    shutil.copyfileobj(source, output)
    except (OSError, zipfile.BadZipFile) as error:
        print(f"published kit extraction failed: {error}", file=sys.stderr)
        return None
    finally:
        archive_path.unlink(missing_ok=True)
    try:
        load_kit(destination)
    except RebaseError as error:
        print(f"published baseline kit is incomplete: {error}", file=sys.stderr)
        return None
    print(
        "Using published baseline kit "
        f"{record.get('tag')} ({record.get('asset', {}).get('name')}, {release.get('tag_name')})"
    )
    return destination


# ---------------------------------------------------------------------------
# Conflict parsing and mechanical resolution
# ---------------------------------------------------------------------------


def parse_conflicted_text(text: str) -> list[dict]:
    lines = text.split("\n")
    if lines and lines[-1] == "":
        lines = lines[:-1]
    segments: list[dict] = []
    index = 0
    text_buffer: list[str] = []

    def flush_text() -> None:
        nonlocal text_buffer
        if text_buffer:
            segments.append({"type": "text", "lines": text_buffer})
            text_buffer = []

    marker_ours = re.compile(r"^<{7}(?: .*)?$")
    marker_base = re.compile(r"^\|{7}(?: .*)?$")
    marker_sep = re.compile(r"^={7}$")
    marker_theirs = re.compile(r"^>{7}(?: .*)?$")
    while index < len(lines):
        line = lines[index]
        if not marker_ours.match(line):
            text_buffer.append(line)
            index += 1
            continue
        flush_text()
        index += 1
        ours: list[str] = []
        base: list[str] = []
        theirs: list[str] = []
        section = "ours"
        while index < len(lines) and not marker_theirs.match(lines[index]):
            current = lines[index]
            if marker_base.match(current):
                section = "base"
            elif marker_sep.match(current):
                section = "theirs"
            else:
                if section == "ours":
                    ours.append(current)
                elif section == "base":
                    base.append(current)
                else:
                    theirs.append(current)
            index += 1
        if index >= len(lines):
            raise RebaseError("unterminated conflict marker block")
        index += 1  # consume >>>>>>>
        if section != "theirs":
            raise RebaseError("conflict block lacks ======= separator")
        if not base and any(marker_base.match(item) for item in ours + theirs):
            raise RebaseError("malformed diff3 conflict block")
        segments.append(
            {"type": "conflict", "ours": ours, "base": base, "theirs": theirs}
        )
    flush_text()
    return segments


def strip_rust_comments_and_strings(lines: list[str]) -> str:
    text = "\n".join(lines)
    text = re.sub(r"//[^\n]*", "", text)
    text = re.sub(r'"(?:\\.|[^"\\])*"', '""', text)
    return text


def brace_balance(lines: list[str]) -> int:
    text = strip_rust_comments_and_strings(lines)
    return text.count("{") - text.count("}")


def fn_names(lines: list[str]) -> list[str]:
    return re.findall(
        r"^\s*(?:pub(?:\s*\([^)]*\))?\s+)?(?:async\s+)?fn\s+([A-Za-z_][A-Za-z0-9_]*)",
        "\n".join(lines),
        re.M,
    )


def definition_names(lines: list[str]) -> set[str]:
    names = set(fn_names(lines))
    names.update(
        re.findall(
            r"^\s*(?:pub(?:\s*\([^)]*\))?\s+)?(?:struct|enum|trait|type|const|static)\s+([A-Za-z_][A-Za-z0-9_]*)",
            "\n".join(lines),
            re.M,
        )
    )
    return names


def trim_blank_edges(lines: list[str]) -> list[str]:
    start = 0
    end = len(lines)
    while start < end and not lines[start].strip():
        start += 1
    while end > start and not lines[end - 1].strip():
        end -= 1
    return lines[start:end]


def first_non_empty(lines: Iterable[str]) -> str:
    for line in lines:
        if line.strip():
            return line
    return ""


def last_non_empty(lines: Iterable[str]) -> str:
    result = ""
    for line in lines:
        if line.strip():
            result = line
    return result


def indent_of(line: str) -> str:
    return line[: len(line) - len(line.lstrip(" \t"))]


def unclosed_brace_indents(lines: list[str]) -> list[str]:
    """Return the indentation of each block left open by the given lines.

    Braces in strings and line comments are ignored. The result is ordered
    from outermost to innermost so callers can emit closing braces in reverse
    order matching the original block indentation.
    """
    stack: list[str] = []
    for line in lines:
        code = re.sub(r"//.*$", "", line)
        code = re.sub(r'"(?:\\.|[^"\\])*"', '""', code)
        for character in code:
            if character == "{":
                stack.append(indent_of(line))
            elif character == "}" and stack:
                stack.pop()
    return stack


def join_blocks(first: list[str], second: list[str]) -> list[str]:
    if not first:
        return list(second)
    if not second:
        return list(first)
    if first[-1].strip() and second[0].strip():
        return list(first) + [""] + list(second)
    return list(first) + list(second)


def resolve_cargo_toml(snapshot: Snapshot) -> list[str] | None:
    theirs_lines = snapshot.theirs
    ours_lines = snapshot.ours
    if not any("features" in line and "=" in line for line in theirs_lines + ours_lines):
        return None

    def feature_line(lines: list[str]) -> tuple[dict[str, list[str]], list[str]]:
        assignments: dict[str, list[str]] = {}
        comments: list[str] = []
        for line in lines:
            match = re.match(r"^(\s*[\w.\-]+)\s*=\s*\{.*\bfeatures\s*=\s*\[([^\]]*)\].*\}$", line)
            if match:
                key = match.group(1).strip()
                features = re.findall(r'"([^"]+)"', match.group(2))
                assignments[key] = features
            elif line.strip().startswith("#") or not line.strip():
                comments.append(line)
        return assignments, comments

    ours_assign, _ = feature_line(ours_lines)
    theirs_assign, _ = feature_line(theirs_lines)
    if len(ours_assign) != 1 or len(theirs_assign) != 1:
        return None
    ours_key, ours_features = next(iter(ours_assign.items()))
    theirs_key, theirs_features = next(iter(theirs_assign.items()))
    if ours_key != theirs_key:
        return None
    merged_features: list[str] = []
    for feature in ours_features + theirs_features:
        if feature not in merged_features:
            merged_features.append(feature)
    target_line_index = next(
        (index for index, line in enumerate(ours_lines) if f"{ours_key}" in line and "features" in line),
        -1,
    )
    if target_line_index < 0:
        return None
    original = ours_lines[target_line_index]
    if "]" not in original.split("features", 1)[1]:
        return None
    prefix = original.split("features", 1)[0] + "features = ["
    after_features = "]" + original.split("features", 1)[1].split("]", 1)[1]
    merged_line = prefix + ", ".join(f'"{feature}"' for feature in merged_features) + after_features
    result = list(ours_lines)
    result[target_line_index] = merged_line
    return result


def markdown_sections(lines: list[str]) -> tuple[list[str], dict[str, list[str]]]:
    preamble: list[str] = []
    sections: dict[str, list[str]] = {}
    current: str | None = None
    for line in lines:
        if line.startswith("## "):
            current = line[3:].strip()
            sections[current] = [line]
        elif current is None:
            preamble.append(line)
        else:
            sections[current].append(line)
    return preamble, sections


def resolve_third_party_notices(snapshot: Snapshot) -> list[str] | None:
    if not any("WhatBar" in line for line in snapshot.theirs):
        return None
    _, ours_sections = markdown_sections(snapshot.ours)
    _, base_sections = markdown_sections(snapshot.base)
    # The compatibility patch replaces the Pidgin GPL notice with the short
    # WhatBar notice carried by the incoming side. Keep every upstream section
    # that is new or changed in the candidate, so new notices are not dropped.
    added_sections: list[str] = []
    for heading, section_lines in ours_sections.items():
        if heading.lower().startswith(("pidgin", "notification sounds")):
            continue
        if heading not in base_sections or base_sections[heading] != section_lines:
            added_sections.append("\n".join(section_lines))
    result = list(snapshot.theirs)
    for section in added_sections:
        if result and result[-1].strip():
            result.append("")
        result.append(section)
    return result


def resolve_updates_guard(snapshot: Snapshot) -> list[str] | None:
    if not any("MANAGED_BY_WHATBAR" in line for line in snapshot.theirs):
        return None
    # The WhatBar guard must remain the first statement in the updater body.
    return trim_blank_edges(snapshot.theirs) + trim_blank_edges(snapshot.ours)


def merge_argument_lists(
    base_args: list[str], ours_args: list[str], theirs_args: list[str]
) -> list[str]:
    def insertions(base: list[str], other: list[str]) -> list[tuple[int, list[str]]]:
        matcher = difflib.SequenceMatcher(a=base, b=other, autojunk=False)
        found: list[tuple[int, list[str]]] = []
        for tag, i1, i2, j1, j2 in matcher.get_opcodes():
            if tag == "insert":
                found.append((i1, other[j1:j2]))
            elif tag == "replace":
                found.append((i1, other[j1:j2]))
        return found

    merged: list[str] = []
    ours_insertions = dict(insertions(base_args, ours_args))
    theirs_insertions = dict(insertions(base_args, theirs_args))
    if base_args and ours_args == base_args and theirs_args == base_args:
        return list(base_args)
    # Rebuild by walking the base sequence and inserting both sides'
    # additions at their base positions, preserving order.
    positions = sorted(set(ours_insertions) | set(theirs_insertions))
    cursor = 0
    for position in positions:
        merged.extend(base_args[cursor:position])
        for insertion in (ours_insertions.get(position, []), theirs_insertions.get(position, [])):
            for value in insertion:
                if value not in merged:
                    merged.append(value)
        cursor = position
    merged.extend(base_args[cursor:])
    # Include any surviving edits that did not map to an insertion.
    if not merged:
        merged = [value for value in ours_args if value not in base_args]
        for value in theirs_args:
            if value not in base_args and value not in merged:
                merged.append(value)
    # A replacement that swaps one existing argument name does not appear as
    # an insertion; fall back to the exact merged fixture shape in that case.
    missing_ours = [value for value in ours_args if value not in base_args and value not in merged]
    missing_theirs = [value for value in theirs_args if value not in base_args and value not in merged]
    for value in missing_ours + missing_theirs:
        if value not in merged:
            merged.append(value)
    # Keep only arguments present in either side (avoid resurrecting removed base args).
    allowed = set(ours_args) | set(theirs_args)
    return [value for value in merged if value in allowed]


def resolve_backend_worker_run(snapshot: Snapshot) -> list[str] | None:
    if not any("worker::run(" in line for line in snapshot.ours + snapshot.theirs):
        return None
    pattern = re.compile(r"worker::run\((.*?)\)", re.S)

    def parse(lines: list[str]) -> tuple[list[str], str] | None:
        text = "\n".join(lines)
        match = pattern.search(text)
        if not match:
            return None
        indent = indent_of(next((line for line in lines if line.strip()), ""))
        args = [part.strip() for part in match.group(1).split(",") if part.strip()]
        return args, indent

    ours_parsed = parse(snapshot.ours)
    theirs_parsed = parse(snapshot.theirs)
    base_parsed = parse(snapshot.base)
    if not ours_parsed or not theirs_parsed:
        return None
    base_args = base_parsed[0] if base_parsed else []
    merged_args = merge_argument_lists(base_args, ours_parsed[0], theirs_parsed[0])
    indent = ours_parsed[1]
    result = [f"{indent}worker::run("]
    result.extend(f"{indent}    {argument}," for argument in merged_args)
    result.append(f"{indent})")
    result.append(f"{indent}.await;")
    return result


def resolve_worker_live_incoming(snapshot: Snapshot) -> list[str] | None:
    if not any("live_incoming(" in line for line in snapshot.theirs):
        return None
    if not any("let notify =" in line for line in snapshot.ours):
        return None
    if not any("let incoming =" in line for line in snapshot.ours):
        return None
    result: list[str] = []
    for line in snapshot.ours:
        if line.strip() == "let notify = unread && !self.syncing;":
            result.append(line.replace("unread && !self.syncing", "live_incoming(unread, self.syncing)"))
        else:
            result.append(line)
    if not any("live_incoming(" in line for line in result):
        return None
    return result


def resolve_app_incoming_arm(snapshot: Snapshot) -> list[str] | None:
    if not any("Event::Incoming" in line for line in snapshot.ours):
        return None
    if not any("publish_whatbar_incoming" in line for line in snapshot.theirs):
        return None
    call_line = next(
        (
            line
            for line in snapshot.theirs
            if "self.publish_whatbar_incoming" in line and line.strip().endswith(";")
        ),
        None,
    )
    if call_line is None:
        return None
    # Find the notification guard in the upstream arm. The WhatBar hook is
    # gated by live && notify to preserve the pre-0.22.1 contract where the
    # bridge only observes live unread arrivals.
    guard_index = next(
        (index for index, line in enumerate(snapshot.ours) if line.strip() == "if notify {"),
        -1,
    )
    if guard_index < 0:
        guard_index = next(
            (
                index
                for index, line in enumerate(snapshot.ours)
                if "self.maybe_notify" in line
            ),
            -1,
        )
    if guard_index < 0:
        return None
    guard_indent = indent_of(snapshot.ours[guard_index])
    call_indent = indent_of(call_line) or (guard_indent + "    ")
    hook = [
        f"{guard_indent}if live && notify {{",
        f"{call_indent}{call_line.strip()}",
        f"{guard_indent}}}",
    ]
    result = list(snapshot.ours[:guard_index]) + hook + list(snapshot.ours[guard_index:])
    return result


def resolve_app_method_block(snapshot: Snapshot) -> list[str] | None:
    if not any("fn forget_vanished_pictures" in line for line in snapshot.ours):
        return None
    if not any("self.publish_whatbar_if_dirty();" in line for line in snapshot.theirs):
        return None
    hook_index = next(
        index
        for index, line in enumerate(snapshot.theirs)
        if line.strip() == "self.publish_whatbar_if_dirty();"
    )
    hook_line = snapshot.theirs[hook_index]
    # The conflict contains shared closing braces after the marker. Close the
    # upstream method block before inserting the WhatBar method block, then
    # let the shared suffix close the final WhatBar method.
    ours = list(snapshot.ours)
    if not ours or ours[0].strip() != "}":
        return None
    result: list[str] = [hook_line] + ours
    # Close every block left open by the upstream method block (for example
    # the new forget_vanished_pictures method). The shared closing brace
    # after the conflict belongs to the final WhatBar method block.
    inner = ours[1:]
    unclosed = unclosed_brace_indents(inner)
    result.extend(f"{indent}}}" for indent in reversed(unclosed))
    # Drop the old request_attention call, the duplicate hook and the
    # enclosing-function close already represented by ours[0].
    skip = 0
    seen_hook = False
    while skip < len(snapshot.theirs):
        line = snapshot.theirs[skip]
        if "publish_whatbar_if_dirty();" in line:
            seen_hook = True
        elif seen_hook and line.strip() == "}":
            skip += 1
            break
        skip += 1
    if not seen_hook:
        return None
    result.extend(snapshot.theirs[skip:])
    return result


def resolve_archive_in_batch(snapshot: Snapshot) -> list[str] | None:
    if "in_batch" not in fn_names(snapshot.ours) or "in_batch" not in fn_names(snapshot.theirs):
        return None
    # Prefer the newest upstream declaration/doc comment; both implementations
    # share the same unchanged body from the merge suffix.
    return list(snapshot.ours)


def resolve_test_union(
    snapshot: Snapshot, prefix_lines: list[str], suffix_lines: list[str]
) -> list[str] | None:
    ours_names = fn_names(snapshot.ours)
    theirs_names = fn_names(snapshot.theirs)
    if not ours_names or not theirs_names:
        return None
    if set(ours_names) & set(theirs_names):
        return None
    # Both blocks are test function blocks where Git may leave the shared
    # #[test] attribute or closing brace in the surrounding context.
    prefix_last = last_non_empty(prefix_lines)
    suffix_first = first_non_empty(suffix_lines)
    attribute = prefix_last if prefix_last.strip() == "#[test]" else None
    if attribute is None:
        attributes = [line for line in snapshot.ours if line.strip() == "#[test]"]
        if attributes:
            attribute = attributes[0]
    if attribute is None and not any("#[test]" in line for line in snapshot.theirs):
        return None
    ours_trimmed = trim_blank_edges(snapshot.ours)
    theirs_trimmed = trim_blank_edges(snapshot.theirs)
    if brace_balance(snapshot.ours) == 0 and brace_balance(snapshot.theirs) == 0:
        # Both sides already contain complete methods. The last line of a
        # complete block may be the #[test] attribute intended for the method
        # that follows the conflict, so only insert spacing/attributes where
        # they are actually missing.
        result = list(ours_trimmed)
        if theirs_trimmed and not theirs_trimmed[0].lstrip().startswith(("#[", "//")):
            last = result[-1].strip() if result else ""
            if not last.startswith("#["):
                if attribute is None:
                    return None
                result.append(attribute)
        elif result and theirs_trimmed and result[-1].strip() and theirs_trimmed[0].strip():
            if not result[-1].lstrip().startswith("#["):
                result.append("")
        result.extend(theirs_trimmed)
        return result
    # Older Git merge layouts leave the final closing brace in the shared
    # suffix. Close the first block explicitly, then let the suffix close the
    # second block.
    suffix_stripped = suffix_first.strip()
    if not suffix_stripped.startswith("}"):
        return None
    closing_line = indent_of(suffix_first) + "}"
    result = list(ours_trimmed)
    ours_deficit = brace_balance(snapshot.ours)
    if ours_deficit < 0:
        return None
    result.extend([closing_line] * ours_deficit)
    if snapshot.theirs and not snapshot.theirs[0].lstrip().startswith(("#[", "//")):
        last = result[-1].strip() if result else ""
        if not last.startswith("#["):
            if attribute is None:
                return None
            result.append(attribute)
    if result and theirs_trimmed and not result[-1].lstrip().startswith("#["):
        result.append("")
    result.extend(theirs_trimmed)
    return result


def resolve_generic_union(snapshot: Snapshot) -> list[str] | None:
    if snapshot.base:
        return None
    if not snapshot.ours or not snapshot.theirs:
        return None
    if brace_balance(snapshot.ours) != 0 or brace_balance(snapshot.theirs) != 0:
        return None
    ours_defs = definition_names(snapshot.ours)
    theirs_defs = definition_names(snapshot.theirs)
    if ours_defs & theirs_defs:
        return None
    return join_blocks(trim_blank_edges(snapshot.ours), trim_blank_edges(snapshot.theirs))


def resolve_conflict(
    rel_path: str,
    snapshot: Snapshot,
    prefix_lines: list[str],
    suffix_lines: list[str],
) -> tuple[list[str], str]:
    if snapshot.ours == snapshot.theirs:
        return snapshot.ours, "identical"
    if snapshot.ours == snapshot.base:
        return snapshot.theirs, "theirs-only"
    if snapshot.theirs == snapshot.base:
        return snapshot.ours, "ours-only"

    handlers = []
    if rel_path == "Cargo.toml":
        handlers.append(("cargo-feature-union", resolve_cargo_toml))
    if rel_path == "THIRD-PARTY-NOTICES.md":
        handlers.append(("notices-section-merge", resolve_third_party_notices))
    if rel_path == "src/updates.rs":
        handlers.append(("whatbar-updater-guard", resolve_updates_guard))
    if rel_path == "src/backend.rs":
        handlers.append(("worker-run-argument-merge", resolve_backend_worker_run))
    if rel_path == "src/backend/worker.rs":
        handlers.append(("whatbar-live-incoming-merge", resolve_worker_live_incoming))
    if rel_path == "src/app.rs":
        handlers.append(("whatbar-incoming-arm-merge", resolve_app_incoming_arm))
        handlers.append(("whatbar-method-block-merge", resolve_app_method_block))
    if rel_path == "src/archive.rs":
        handlers.append(("prefer-upstream-duplicate-method", resolve_archive_in_batch))
    # Generic, conservative unions for independently added test/function blocks.
    handlers.append(
        (
            "test-function-union",
            lambda snapshot: resolve_test_union(snapshot, prefix_lines, suffix_lines),
        )
    )
    handlers.append(("independent-addition-union", resolve_generic_union))

    for name, handler in handlers:
        try:
            resolved = handler(snapshot)
        except (RebaseError, ValueError, IndexError):
            resolved = None
        if resolved is not None:
            return resolved, name
    raise RebaseError(
        f"unresolved conflict in {rel_path}: ours={len(snapshot.ours)} lines, "
        f"base={len(snapshot.base)} lines, theirs={len(snapshot.theirs)} lines"
    )


def resolve_file_conflicts(rel_path: str, text: str) -> tuple[str, list[dict]]:
    segments = parse_conflicted_text(text)
    output: list[str] = []
    resolved_rules: list[dict] = []
    for index, segment in enumerate(segments):
        if segment["type"] == "text":
            output.extend(segment["lines"])
            continue
        prefix_lines = [line for part in segments[:index] if part["type"] == "text" for line in part["lines"]]
        suffix_lines = [line for part in segments[index + 1 :] if part["type"] == "text" for line in part["lines"]]
        snapshot = Snapshot(segment["ours"], segment["base"], segment["theirs"])
        resolved, rule = resolve_conflict(rel_path, snapshot, prefix_lines, suffix_lines)
        output.extend(resolved)
        resolved_rules.append({"file": rel_path, "rule": rule, "lines": len(resolved)})
    trailing_newline = "\n" if text.endswith("\n") else ""
    return "\n".join(output) + trailing_newline, resolved_rules


# ---------------------------------------------------------------------------
# Git merge and candidate kit generation
# ---------------------------------------------------------------------------


def git_config(repo: Path) -> None:
    for key, value in (
        ("core.autocrlf", "false"),
        ("core.eol", "lf"),
        ("core.quotepath", "false"),
        ("merge.conflictStyle", "diff3"),
    ):
        git(repo, "config", key, value)
    git(repo, "config", "user.name", "WhatBar Auto Rebase")
    git(repo, "config", "user.email", "whatbar-auto-rebase@users.noreply.github.com")


def fetch_ref(repo: Path, url: str, ref: str, expected_commit: str | None) -> str:
    attempts = [
        f"refs/tags/{ref}",
        f"refs/heads/{ref}",
        ref,
    ]
    if expected_commit:
        attempts.append(expected_commit)
    seen: list[str] = []
    for attempt in attempts:
        completed = git(repo, "fetch", "--no-tags", "--depth", "1", url, attempt, check=False)
        if completed.returncode != 0:
            seen.append(f"{attempt}: {completed.stderr.strip()}")
            continue
        resolved = git(repo, "rev-parse", "FETCH_HEAD^{commit}", check=False)
        if resolved.returncode != 0:
            seen.append(f"{attempt}: cannot resolve FETCH_HEAD")
            continue
        commit = resolved.stdout.strip()
        if expected_commit and commit != expected_commit:
            seen.append(f"{attempt}: resolved {commit}, expected {expected_commit}")
            continue
        return commit
    raise RebaseError(
        f"could not fetch upstream ref {ref!r} from {url}:\n" + "\n".join(seen)
    )


def apply_kit_to_checkout(repo: Path, kit: Kit) -> None:
    for entry in kit.patch_set["patches"]:
        name = str(entry["file"])
        path = kit.patch_files[name]
        result = git(
            repo,
            "apply",
            "--index",
            "--whitespace=nowarn",
            str(path),
            check=False,
        )
        if result.returncode != 0:
            raise RebaseError(
                f"baseline patch {name} did not apply to pinned upstream: {result.stderr.strip()}"
            )


def verify_no_conflicts(text: str, rel_path: str) -> None:
    for marker in ("<<<<<<<", "|||||||", ">>>>>>>"):
        if re.search(rf"^{re.escape(marker)}", text, re.M):
            raise RebaseError(f"conflict markers remain in {rel_path}")


def apply_post_merge_adjustments(
    repo: Path, candidate_commit: str, report: dict
) -> None:
    """Remove references to upstream APIs that the candidate removed."""
    adjustments: list[dict] = []
    app_path = repo / "src" / "app.rs"
    if app_path.is_file():
        candidate = git(repo, "show", f"{candidate_commit}:src/app.rs", check=False)
        if candidate.returncode == 0 and "wants_attention" not in candidate.stdout:
            text = app_path.read_text(encoding="utf-8")
            if "wants_attention" in text:
                lines = text.splitlines()
                removed = 0
                kept: list[str] = []
                for line in lines:
                    if re.match(r"^\s*assert!\(!app\.wants_attention\);\s*$", line):
                        removed += 1
                    else:
                        kept.append(line)
                if removed:
                    newline = "\n" if text.endswith("\n") else ""
                    app_path.write_text("\n".join(kept) + newline, encoding="utf-8", newline="")
                    adjustments.append({
                        "file": "src/app.rs",
                        "rule": "remove-obsolete-wants-attention-assertion",
                        "removed_lines": removed,
                    })
    whatbar_path = repo / "src" / "whatbar.rs"
    if whatbar_path.is_file():
        text = whatbar_path.read_text(encoding="utf-8")
        old_block = (
            "            match lines.next() {\n"
            "                None | Some(Err(_)) => {}\n"
            '                Some(Ok(line)) => panic!("a rejected handshake received {line}"),\n'
            "            }\n"
            "            assert_eq!(bridge.pending_count(), 0);"
        )
        new_block = (
            "            match lines.next() {\n"
            "                None | Some(Err(_)) => {}\n"
            '                Some(Ok(line)) => panic!("a rejected handshake received {line}"),\n'
            "            }\n"
            "            wait_for_pending(&bridge, 0);\n"
            "            assert_eq!(bridge.pending_count(), 0);"
        )
        if old_block in text:
            whatbar_path.write_text(text.replace(old_block, new_block, 1), encoding="utf-8", newline="")
            adjustments.append({
                "file": "src/whatbar.rs",
                "rule": "synchronize-rapid-handshake-reservation-test",
            })
    whatbar_update_path = repo / "src" / "whatbar_update.rs"
    if whatbar_update_path.is_file():
        text = whatbar_update_path.read_text(encoding="utf-8")
        if "crate::proxy::https_ready();" not in text:
            candidate_proxy = git(repo, "show", f"{candidate_commit}:src/proxy.rs", check=False)
            if candidate_proxy.returncode == 0 and "fn https_ready(" in candidate_proxy.stdout:
                old_fetch = (
                    "fn fetch() -> Result<Option<Available>, String> {\n"
                    "    let Some(widget) = installed_widget_version() else {\n"
                    "        return Ok(None);\n"
                    "    };\n"
                    "    let mut builder = reqwest::blocking::Client::builder()"
                )
                new_fetch = (
                    "fn fetch() -> Result<Option<Available>, String> {\n"
                    "    let Some(widget) = installed_widget_version() else {\n"
                    "        return Ok(None);\n"
                    "    };\n"
                    "    crate::proxy::https_ready();\n"
                    "    let mut builder = reqwest::blocking::Client::builder()"
                )
                if old_fetch in text:
                    whatbar_update_path.write_text(
                        text.replace(old_fetch, new_fetch, 1), encoding="utf-8", newline=""
                    )
                    adjustments.append({
                        "file": "src/whatbar_update.rs",
                        "rule": "install-rustls-provider-before-update-check-client",
                    })
    report["post_merge_adjustments"] = adjustments


def create_candidate_kit(
    repo: Path,
    candidate_workspace: Path,
    baseline_kit: Kit,
    repo_kit: Kit,
    candidate_tag: str,
    candidate_commit: str,
    merged_commit: str,
    output: Path,
) -> Path:
    kit_root = output / "candidate-kit"
    if kit_root.exists():
        shutil.rmtree(kit_root)
    (kit_root / "patches").mkdir(parents=True)
    (kit_root / "scripts").mkdir(parents=True)

    # Single combined compatibility patch from the pristine candidate tree to
    # the mechanically merged tree. The older multi-patch series remains in
    # the repository as the reviewed baseline; the generated kit is pinned
    # and hash-verified like any other patch kit.
    patch_bytes = git_bytes(
        repo,
        "diff",
        "--no-ext-diff",
        "--no-color",
        "--full-index",
        candidate_commit,
        merged_commit,
        "--",
    )
    if not patch_bytes.strip():
        raise RebaseError("generated patch is empty")
    patch_path = kit_root / "patches" / GENERATED_PATCH_NAME
    patch_path.write_bytes(patch_bytes)
    patch_sha = sha256_file(patch_path)
    patch_size = patch_path.stat().st_size
    series_text = f"{GENERATED_PATCH_NAME}:{patch_sha}\n"
    series_sha = sha256_bytes(series_text.encode("utf-8"))
    candidate_patch_set = {
        "schema": 1,
        "upstream_commit": candidate_commit,
        "patches": [
            {
                "file": GENERATED_PATCH_NAME,
                "sha256": patch_sha,
                "size": patch_size,
            }
        ],
        "series_sha256": series_sha,
    }
    write_json(kit_root / "patch-set.json", candidate_patch_set)

    cargo_lock = git_bytes(repo, "show", f"{candidate_commit}:Cargo.lock")
    candidate_lock = dict(baseline_kit.lock)
    candidate_lock["tag"] = candidate_tag
    candidate_lock["commit"] = candidate_commit
    candidate_lock["cargo_lock_sha256"] = sha256_bytes(cargo_lock)
    candidate_lock["patch_set"] = "patch-set.json"
    candidate_lock["expected_source_manifest"] = "expected-source-manifest.json"
    write_json(kit_root / "upstream.lock", candidate_lock)

    # Copy the scripts/assets used by reconstruction. Assets prefer the
    # baseline kit so the overlay bytes stay consistent with the published
    # baseline, falling back to the repository kit.
    source_assets = baseline_kit.root / "assets"
    if not source_assets.is_dir():
        source_assets = repo_kit.root / "assets"
    if not source_assets.is_dir():
        raise RebaseError("baseline kit has no assets directory")
    shutil.copytree(source_assets, kit_root / "assets")
    reconstruct = repo_kit.root / "scripts" / "reconstruct.ps1"
    if not reconstruct.is_file():
        reconstruct = baseline_kit.root / "reconstruct.ps1"
    if not reconstruct.is_file():
        raise RebaseError("baseline kit has no reconstruct.ps1")
    shutil.copy2(reconstruct, kit_root / "scripts" / "reconstruct.ps1")

    # Expected source manifest covers every file in the previous manifest
    # plus every file changed by the merged overlay. Overlay destinations are
    # hashed from their source asset because evaluation applies the overlay
    # after the patch.
    changed = git(
        repo,
        "diff",
        "--name-only",
        candidate_commit,
        merged_commit,
        "--",
    ).stdout.splitlines()
    expected_names = list((baseline_kit.expected.get("files") or {}).keys())
    for name in changed:
        if name not in expected_names:
            expected_names.append(name)
    overlay_map: dict[str, Path] = {}
    asset_overlay = baseline_kit.lock.get("asset_overlay") or {}
    overlay_root_name = asset_overlay.get("source_directory", "assets")
    overlay_root = kit_root / overlay_root_name
    for item in asset_overlay.get("files") or []:
        destination = str(item.get("destination", ""))
        source = str(item.get("source", ""))
        if destination and source:
            overlay_map[destination] = overlay_root / source
    manifest_files: dict[str, dict] = {}
    for relative in expected_names:
        if relative in overlay_map and overlay_map[relative].is_file():
            path = overlay_map[relative]
        else:
            path = candidate_workspace / relative
        if not path.is_file():
            raise RebaseError(f"expected source file is missing after merge: {relative}")
        manifest_files[relative] = {
            "sha256": sha256_file(path),
            "size": path.stat().st_size,
        }
    expected_manifest = {
        "schema": int(baseline_kit.expected.get("schema", 1)),
        "upstream_commit": candidate_commit,
        "accepted_source_commit": baseline_kit.expected.get("accepted_source_commit"),
        "files": manifest_files,
    }
    write_json(kit_root / "expected-source-manifest.json", expected_manifest)
    return kit_root


def auto_rebase(args: argparse.Namespace) -> dict:
    repo_kit = load_kit(Path(args.kit_root))
    output = Path(args.output).resolve()
    output.mkdir(parents=True, exist_ok=True)
    workspace = Path(args.workspace).resolve()
    if workspace.exists():
        raise RebaseError(f"rebase workspace already exists: {workspace}")
    workspace.mkdir(parents=True)

    baseline_kit = repo_kit
    baseline_source = "repository-kit"
    if args.prefer_published_kit:
        fetched = fetch_latest_published_kit(
            workspace, args.published_repository, os.environ.get("GH_TOKEN")
        )
        if fetched is not None:
            baseline_kit = load_kit(fetched)
            baseline_source = "published-release-kit"

    report: dict = {
        "schema": 1,
        "generated_utc": _utc_now(),
        "result": "IN_PROGRESS",
        "baseline_source": baseline_source,
        "baseline_tag": baseline_kit.lock.get("tag"),
        "baseline_commit": baseline_kit.lock.get("commit"),
        "candidate_tag": args.candidate_tag,
        "candidate_commit": (args.candidate_commit or "").strip().lower() or None,
        "resolved_conflicts": [],
        "unresolved": [],
    }
    report_path = output / "auto-rebase-report.json"
    try:
        requested_candidate_commit = (args.candidate_commit or "").strip()
        if requested_candidate_commit and not re.match(
            r"^[0-9a-fA-F]{40}$", requested_candidate_commit
        ):
            raise RebaseError("candidate commit must be a 40-character SHA")
        repo_url = str(baseline_kit.lock["repository"])
        baseline_tag = str(baseline_kit.lock["tag"])
        baseline_commit = str(baseline_kit.lock["commit"]).lower()

        repo = workspace / "repo"
        repo.mkdir()
        git(repo, "init", "-q")
        git_config(repo)
        resolved_baseline = fetch_ref(repo, repo_url, baseline_tag, baseline_commit)
        if resolved_baseline != baseline_commit:
            raise RebaseError("baseline tag did not resolve to the pinned commit")
        resolved_candidate = fetch_ref(
            repo,
            repo_url,
            args.candidate_tag,
            requested_candidate_commit.lower() if requested_candidate_commit else None,
        )
        candidate_commit = resolved_candidate.lower()
        if requested_candidate_commit and candidate_commit != requested_candidate_commit.lower():
            raise RebaseError("candidate tag did not resolve to the requested commit")
        report["candidate_commit"] = candidate_commit

        # Build the accepted patched tree on top of the baseline commit.
        git(repo, "checkout", "--detach", baseline_commit)
        apply_kit_to_checkout(repo, baseline_kit)
        git(repo, "add", "-A")
        git(repo, "commit", "-q", "-m", "whatbar baseline patched")
        patched_baseline = git(repo, "rev-parse", "HEAD").stdout.strip()

        # Create a synthetic candidate commit with the baseline as parent so
        # shallow fetches still provide an exact merge base.
        candidate_tree = git(repo, "rev-parse", f"{candidate_commit}^{{tree}}").stdout.strip()
        synthetic_candidate = git(
            repo, "commit-tree", candidate_tree, "-p", baseline_commit, "-m", "candidate base"
        ).stdout.strip()
        git(repo, "checkout", "-q", "-B", "rebase-candidate", synthetic_candidate)
        merge = git(repo, "merge", "--no-commit", "--no-ff", patched_baseline, check=False)
        conflicts = [
            line.strip()
            for line in git(repo, "diff", "--name-only", "--diff-filter=U").stdout.splitlines()
            if line.strip()
        ]
        if not conflicts and merge.returncode != 0:
            raise RebaseError(f"git merge failed without conflicts:\n{merge.stderr}")
        for relative in conflicts:
            file_path = repo / relative
            original_text = file_path.read_text(encoding="utf-8")
            resolved_text, rules = resolve_file_conflicts(relative, original_text)
            verify_no_conflicts(resolved_text, relative)
            file_path.write_text(resolved_text, encoding="utf-8", newline="")
            report["resolved_conflicts"].extend(rules)
        if conflicts:
            report["result"] = "RESOLVED"
        apply_post_merge_adjustments(repo, candidate_commit, report)
        git(repo, "add", "-A")
        commit = git(repo, "commit", "-q", "-m", f"auto-rebase WhatBar overlay onto {args.candidate_tag}", check=False)
        if commit.returncode != 0:
            # --no-commit merge with no changes still needs a merge commit.
            git(repo, "commit", "-q", "--allow-empty", "-m", f"auto-rebase WhatBar overlay onto {args.candidate_tag}")
        merged_commit = git(repo, "rev-parse", "HEAD").stdout.strip()

        kit_root = create_candidate_kit(
            repo,
            repo,
            baseline_kit,
            repo_kit,
            args.candidate_tag,
            candidate_commit,
            merged_commit,
            output,
        )
        candidate_kit = load_kit(kit_root)
        report.update(
            {
                "result": "PASS",
                "merged_commit": merged_commit,
                "candidate_kit": str(kit_root),
                "generated_patch": {
                    "file": GENERATED_PATCH_NAME,
                    "sha256": candidate_kit.patch_set["patches"][0]["sha256"],
                    "size": candidate_kit.patch_set["patches"][0]["size"],
                },
                "series_sha256": candidate_kit.patch_set["series_sha256"],
                "expected_file_count": len(candidate_kit.expected.get("files") or {}),
            }
        )
    except RebaseError as error:
        report["result"] = "FAIL"
        report["error"] = str(error)
        report["unresolved"] = [str(error)]
        write_json(report_path, report)
        raise
    report["generated_utc"] = _utc_now()
    write_json(report_path, report)
    return report


def _utc_now() -> str:
    from datetime import datetime, timezone

    return datetime.now(timezone.utc).isoformat().replace("+00:00", "Z")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--kit-root", required=True, type=Path)
    parser.add_argument("--candidate-tag", required=True)
    parser.add_argument("--candidate-commit", default="")
    parser.add_argument("--workspace", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--prefer-published-kit", action="store_true")
    parser.add_argument("--published-repository", default=DEFAULT_PUBLISHED_REPOSITORY)
    args = parser.parse_args(argv)
    try:
        report = auto_rebase(args)
    except RebaseError as error:
        print(f"auto-rebase failed: {error}", file=sys.stderr)
        return 1
    print(json.dumps({key: report[key] for key in ("result", "candidate_kit", "series_sha256")}, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
