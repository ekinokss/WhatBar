#!/usr/bin/env python3
"""Assemble a WhatBar backend release candidate from exact qualified inputs.

This script packages; it does not build or test. Inputs must already have been
qualified by the evaluation workflow. It refuses to package without a
corresponding-source kit.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import stat
import sys
import tempfile
import zipfile
from datetime import datetime, timezone
from pathlib import Path

import backend_channel


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def write_json(path: Path, value: dict) -> None:
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def require_file(path: Path, label: str) -> None:
    if not path.is_file():
        raise SystemExit(f"missing {label}: {path}")


def store_compatibility(repo_root: Path) -> tuple[list[str], str, str]:
    path = repo_root / "config" / "store-compatibility.json"
    if not path.is_file():
        raise SystemExit(f"missing Store compatibility policy: {path}")
    data = json.loads(path.read_text(encoding="utf-8"))
    current = data.get("current_store_version")
    published = data.get("published_store_version")
    versions = data.get("supported_widget_versions")
    if not isinstance(current, str) or not isinstance(published, str):
        raise SystemExit("Store compatibility policy lacks current/published versions")
    if not isinstance(versions, list) or not versions:
        raise SystemExit("Store compatibility policy has no supported widget versions")
    for value in versions:
        backend_channel.widget_version(value)
    if current not in versions or published not in versions:
        raise SystemExit("Store compatibility policy must support both the current and published Store versions")
    return sorted(versions, key=lambda value: tuple(int(part) for part in value.split('.'))), current, published


def add_zip_file(archive: zipfile.ZipFile, path: Path, root: Path) -> None:
    """Add a file with a fixed valid timestamp.

    Vendored crate sources can carry pre-1980 modification times, which the ZIP
    format cannot represent. A fixed timestamp also keeps the candidate bytes
    reproducible between runners.
    """
    relative = path.relative_to(root).as_posix()
    info = zipfile.ZipInfo(relative, date_time=(1980, 1, 1, 0, 0, 0))
    info.compress_type = zipfile.ZIP_DEFLATED
    executable = path.suffix.lower() in {".exe", ".ps1", ".bat", ".cmd"}
    info.external_attr = (stat.S_IFREG | (0o755 if executable else 0o644)) << 16
    with path.open("rb") as source, archive.open(info, "w") as target:
        shutil.copyfileobj(source, target)


DOTNET_LICENSES = {
    "BouncyCastle.Cryptography": "MIT",
    "Google.Protobuf": "BSD-3-Clause",
    "Sigstore.Net": "Apache-2.0",
}


def dotnet_license(package: str) -> str:
    if package.startswith("Microsoft.Extensions."):
        return "MIT"
    if package.startswith("System."):
        return "MIT"
    return DOTNET_LICENSES.get(package, "UNKNOWN")


def read_dotnet_packages(path: Path | None) -> list[dict]:
    if path is None or not path.is_file():
        return []
    data = json.loads(path.read_text(encoding="utf-8"))
    found = {}
    for project in data.get("projects", []):
        for framework in project.get("frameworks", []):
            for group in ("topLevelPackages", "transitivePackages"):
                for package in framework.get(group, []):
                    name = package.get("id")
                    version = package.get("resolvedVersion")
                    if name and version:
                        found[(name, version)] = {
                            "name": name,
                            "version": version,
                            "license": dotnet_license(name),
                        }
    return [found[key] for key in sorted(found)]


def build_dotnet_sbom(packages: list[dict]) -> dict:
    return {
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "serialNumber": "urn:uuid:8e5f3d2a-9b40-4d18-9b2a-3f9a6d7c1e20",
        "version": 1,
        "metadata": {
            "timestamp": datetime.now(timezone.utc).isoformat(),
            "tools": [{"vendor": "WhatBar", "name": "package_backend_candidate.py", "version": "1"}],
            "component": {
                "type": "application",
                "bom-ref": "pkg:generic/WhatBar.Backend.Installer",
                "name": "WhatBar.Backend.Installer",
                "version": "1",
            },
        },
        "components": [
            {
                "type": "library",
                "bom-ref": f"pkg:nuget/{package['name']}@{package['version']}",
                "name": package["name"],
                "version": package["version"],
                "licenses": [{"expression": package["license"]}],
            }
            for package in packages
        ],
    }


def build_notices(root: Path, dotnet_packages: list[dict] | None = None) -> str:
    notices = """# Third-party notices - WhatBar backend

WhatBar-owned backend setup/CLI source is MIT-licensed. The compatible ZapFast
binary is built from the pinned upstream source and the WhatBar patch series
and is MIT-licensed. The binary links MPL-2.0 components whose exact source is
in `corresponding-source/MPL/`. The remaining Rust, font and icon dependencies
retain their own licenses; the exact texts are under `licenses/`.

## Microsoft .NET 10 Desktop Runtime

The setup and CLI are framework-dependent .NET 10 applications. The official
Microsoft .NET 10 Desktop Runtime 10.0.x (x64) is a separately installed
prerequisite and is **not** included in this ZIP or redistributed by WhatBar.
It remains under Microsoft's .NET Library terms. See
`licenses/PREREQUISITES.md`.

Framework-dependent deployment removes the Microsoft runtime binaries from this
ZIP, but it does not eliminate Microsoft's terms for the apphost or any other
Microsoft component. It is not a legal clearance.

## WhatBar and ZapFast

- WhatBar MIT: `LICENSE`.
- ZapFast MIT: `licenses/ZapFast-MIT.txt`.
- MPL-2.0: `licenses/MPL-2.0.txt` and `corresponding-source/MPL/`.
- Rust/font/icon notices: `licenses/` and `licenses/rust-dependencies.csv`.
- Update-helper Sigstore verification: `licenses/Sigstore.Net-NOTICE.txt` and
  `licenses/Apache-2.0.txt`; Bouncy Castle: `licenses/BouncyCastle-MIT.txt`.

This notice is not legal advice or a legal clearance.
"""
    if dotnet_packages:
        notices += "\n## Update-helper NuGet dependencies\n\n"
        notices += "| Package | Version | License |\n|---|---|---|\n"
        for package in dotnet_packages:
            notices += (
                f"| {package['name']} | {package['version']} | "
                f"{package['license']} |\n"
            )
    return notices


def build_sbom(name: str, version: str, binary: Path, metadata: Path | None) -> dict:
    components = [{
        "type": "application",
        "bom-ref": f"pkg:generic/ZapFast@{version}",
        "name": "ZapFast",
        "version": version,
        "licenses": [{"expression": "MIT"}],
        "hashes": [{"alg": "SHA-256", "content": sha256(binary)}],
    }]
    if metadata and metadata.is_file():
        data = json.loads(metadata.read_text(encoding="utf-8"))
        for package in data.get("packages", []):
            if package.get("source") is None:
                continue
            components.append({
                "type": "library",
                "bom-ref": f"pkg:cargo/{package.get('name')}@{package.get('version')}",
                "name": package.get("name"),
                "version": package.get("version"),
                "licenses": [{"expression": package.get("license") or "UNKNOWN"}],
            })
    return {
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "serialNumber": "urn:uuid:6f4a1c2e-2f3b-5c4d-8e9f-0a1b2c3d4e5f",
        "version": 1,
        "metadata": {
            "timestamp": datetime.now(timezone.utc).isoformat(),
            "tools": [{"vendor": "WhatBar", "name": "package_backend_candidate.py", "version": "1"}],
            "component": {
                "type": "application",
                "bom-ref": f"pkg:generic/WhatBar.Backend@{version}",
                "name": "WhatBar.Backend",
                "version": version,
            },
        },
        "components": components,
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--candidate-exe", required=True, type=Path)
    parser.add_argument("--setup-exe", required=True, type=Path)
    parser.add_argument("--cli-exe", required=True, type=Path)
    parser.add_argument("--upstream-version", required=True)
    parser.add_argument("--upstream-tag", required=True)
    parser.add_argument("--upstream-commit", required=True)
    parser.add_argument("--whatbar-commit", required=True)
    parser.add_argument("--patch-set", required=True, type=Path)
    parser.add_argument("--patch-set-sha256", required=True)
    parser.add_argument("--compatibility-revision", required=True, type=int)
    parser.add_argument("--channel", choices=("stable", "prerelease"), required=True)
    parser.add_argument("--supported-widget", action="append")
    parser.add_argument("--release-url", required=True)
    parser.add_argument("--source-kit", required=True, type=Path)
    parser.add_argument("--source-manifest", type=Path)
    parser.add_argument("--cargo-metadata", type=Path)
    parser.add_argument("--dotnet-packages", type=Path)
    parser.add_argument("--repo-root", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--toolchain", default="rustc 1.98.0 / cargo 1.98.0")
    parser.add_argument("--build-workflow")
    parser.add_argument("--build-run-id")
    parser.add_argument("--build-run-url")
    parser.add_argument("--built-at")
    args = parser.parse_args(argv)

    policy_versions, current_store, published_store = store_compatibility(args.repo_root)
    if args.supported_widget:
        if len(set(args.supported_widget)) != len(args.supported_widget):
            raise SystemExit("supported widget versions contain duplicates")
        missing = [value for value in (current_store, published_store) if value not in args.supported_widget]
        if missing:
            raise SystemExit(
                "supported widget versions must include the current and published Store versions: "
                + ", ".join(missing))
        args.supported_widget = sorted(
            args.supported_widget,
            key=lambda value: tuple(int(part) for part in value.split('.')))
    else:
        args.supported_widget = policy_versions

    for path, label in (
        (args.candidate_exe, "candidate executable"),
        (args.setup_exe, "setup executable"),
        (args.cli_exe, "CLI executable"),
        (args.patch_set, "patch set"),
    ):
        require_file(path, label)
    if not args.source_kit.is_dir():
        raise SystemExit(f"missing corresponding-source kit: {args.source_kit}")
    for required in ("MPL", "ZapFast", "WhatBar"):
        if not (args.source_kit / required).is_dir():
            raise SystemExit(f"source kit lacks {required}/")
    dotnet_packages = read_dotnet_packages(args.dotnet_packages)
    if args.dotnet_packages and not dotnet_packages:
        raise SystemExit("the dotnet package list is empty")
    unknown = [package["name"] for package in dotnet_packages if package["license"] == "UNKNOWN"]
    if unknown:
        raise SystemExit("unreviewed update-helper licenses: " + ", ".join(unknown))

    version = args.upstream_version
    tag = f"backend-v{version}"
    if args.compatibility_revision > 1:
        tag = f"{tag}-r{args.compatibility_revision}"
    output = args.output.resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="whatbar-backend-candidate-") as temp:
        root = Path(temp)
        payload = root / f"ZapFast-{version}-whatbar-compat"
        payload.mkdir()
        shutil.copy2(args.candidate_exe, payload / "zapfast.exe")
        binary_hash = sha256(payload / "zapfast.exe")
        write_json(payload / "whatbar-build.json", {
            "schema": 1,
            "component": "zapfast",
            "version": version,
            "source_tag": args.upstream_tag,
            "source_commit": args.upstream_commit,
            "upstream_tag": args.upstream_tag,
            "upstream_commit": args.upstream_commit,
            "whatbar_commit": args.whatbar_commit,
            "compatibility_revision": args.compatibility_revision,
            "toolchain": args.toolchain,
            "build_profile": "release",
            "patch_set_sha256": args.patch_set_sha256.upper(),
            "binary_sha256": binary_hash,
            "build_command": "cargo build --release --locked --bin zapfast",
            "build_context": {
                "kind": "github-actions" if args.build_workflow else "local",
                "repository": "ekinokss/WhatBar",
                "workflow": args.build_workflow,
                "run_id": args.build_run_id,
                "run_url": args.build_run_url,
                "built_at": args.built_at or datetime.now(timezone.utc).isoformat(timespec="seconds"),
            },
            **({"source_manifest_sha256": sha256(args.source_manifest)}
               if args.source_manifest and args.source_manifest.is_file() else {}),
        })
        declared = []
        for path in sorted(payload.rglob("*")):
            if not path.is_file() or path.name in {
                "whatbar-payload.json", "whatbar-compat.txt",
            }:
                continue
            declared.append({
                "path": path.relative_to(payload).as_posix(),
                "size": path.stat().st_size,
                "sha256": sha256(path),
            })
        write_json(payload / "whatbar-payload.json", {
            "schema": 2,
            "component": "zapfast",
            "version": version,
            "build_provenance": "whatbar-build.json",
            "files": declared,
        })
        shutil.copy2(args.setup_exe, root / "WhatBar-Backend-Setup.exe")
        shutil.copy2(args.cli_exe, root / "WhatBar-Installer.exe")
        shutil.copy2(args.repo_root / "LICENSE", root / "LICENSE")
        (root / "THIRD-PARTY-NOTICES.md").write_text(
            build_notices(args.repo_root, dotnet_packages), encoding="utf-8")
        licenses = root / "licenses"
        shutil.copytree(args.repo_root / "licenses", licenses, dirs_exist_ok=True)
        (licenses / "PREREQUISITES.md").write_text(
            "# Runtime prerequisite\n\n"
            "The WhatBar backend setup and CLI are framework-dependent .NET 10 applications.\n"
            "Install the official Microsoft .NET 10 Desktop Runtime 10.0.x (x64) before running them:\n\n"
            "- https://dotnet.microsoft.com/download/dotnet/10.0\n\n"
            "The runtime is not included in this ZIP and is not distributed by WhatBar. It is\n"
            "governed by Microsoft's .NET Library terms. Framework-dependent deployment does not\n"
            "eliminate Microsoft's terms for the apphost or any other Microsoft component.\n",
            encoding="utf-8",
        )
        shutil.copytree(args.source_kit, root / "corresponding-source", dirs_exist_ok=True)
        shutil.copy2(args.patch_set, root / "corresponding-source" / "ZapFast" / "patch-set.json")
        sbom = root / "SBOM"
        sbom.mkdir()
        write_json(sbom / f"zapfast-{version}-windows-x64.cdx.json",
                   build_sbom("zapfast", version, payload / "zapfast.exe", args.cargo_metadata))
        if dotnet_packages:
            write_json(sbom / "whatbar-installer.cdx.json", build_dotnet_sbom(dotnet_packages))
        write_json(sbom / "mpl-components.json", {
            "schema": 1,
            "note": "MPL source is under corresponding-source/MPL/",
        })
        (root / "README.md").write_text(
            f"# WhatBar backend {version}\n\n"
            "Unsigned framework-dependent backend candidate. Verify the release SHA-256 before\n"
            "running. Install the official Microsoft .NET 10 Desktop Runtime 10.0.x (x64) first.\n"
            "See `THIRD-PARTY-NOTICES.md`, `licenses/` and `corresponding-source/`.\n",
            encoding="utf-8",
        )
        sums = []
        for path in sorted(root.rglob("*")):
            if not path.is_file() or path.name == "SHA256SUMS.txt":
                continue
            sums.append(f"{sha256(path)}  {path.relative_to(root).as_posix()}")
        (root / "SHA256SUMS.txt").write_text("\n".join(sums) + "\n", encoding="utf-8")

        with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
            for path in sorted(root.rglob("*")):
                if path.is_file():
                    add_zip_file(archive, path, root)

    channel = {
        "schema": 1,
        "product": "WhatBar.Backend",
        "channel": args.channel,
        "status": "active",
        "tag": tag,
        "upstream_version": version,
        "compatibility_revision": args.compatibility_revision,
        "asset": {
            "name": output.name,
            "size": output.stat().st_size,
            "sha256": sha256(output),
        },
        "release_url": args.release_url,
        "notes_url": args.release_url,
        "published_at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "supported_widget_versions": args.supported_widget,
        "minimum_widget_version": args.supported_widget[0],
        "source": {
            "upstream_repository": "https://github.com/crmne/zapfast.git",
            "upstream_tag": args.upstream_tag,
            "upstream_commit": args.upstream_commit,
            "whatbar_commit": args.whatbar_commit,
            "patch_set_sha256": args.patch_set_sha256.upper(),
        },
        "runtime": {
            "name": "Microsoft.WindowsDesktop.App",
            "version": "10.0.15",
            "architecture": "x64",
            "redistributed": False,
            "download": "https://dotnet.microsoft.com/download/dotnet/10.0",
        },
        "attestation": {"status": "none"},
    }
    backend_channel.validate(channel)
    channel_path = output.with_suffix(".channel.json")
    write_json(channel_path, channel)
    backend_channel.verify_asset(output, channel)
    (output.with_suffix(".sha256.txt")).write_text(
        f"{channel['asset']['sha256']}  {output.name}\n", encoding="ascii"
    )
    print(json.dumps({
        "zip": str(output),
        "size": output.stat().st_size,
        "sha256": channel["asset"]["sha256"],
        "channel": str(channel_path),
    }, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
