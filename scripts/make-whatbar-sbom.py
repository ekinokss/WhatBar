#!/usr/bin/env python3
"""Generate the WhatBar MSIX CycloneDX SBOM from the restored assets.

This is a release-report input, not a byte-for-byte binary analysis. It never
installs, signs or uploads a package.
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import uuid
import zipfile
from datetime import datetime, timezone
from pathlib import Path

BUILD_ONLY = {
    "Microsoft.Windows.SDK.BuildTools",
    "Microsoft.Windows.SDK.BuildTools.MSIX",
}
MICROSOFT = {
    "Microsoft.Web.WebView2",
    "Microsoft.Windows.AI.MachineLearning",
    "Microsoft.WindowsAppSDK",
    "Microsoft.WindowsAppSDK.AI",
    "Microsoft.WindowsAppSDK.Base",
    "Microsoft.WindowsAppSDK.DWrite",
    "Microsoft.WindowsAppSDK.Foundation",
    "Microsoft.WindowsAppSDK.InteractiveExperiences",
    "Microsoft.WindowsAppSDK.ML",
    "Microsoft.WindowsAppSDK.Runtime",
    "Microsoft.WindowsAppSDK.Search",
    "Microsoft.WindowsAppSDK.Widgets",
    "Microsoft.WindowsAppSDK.WinUI",
}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--assets", required=True)
    parser.add_argument("--msix", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument("--version", default="0.1.0")
    args = parser.parse_args()

    assets = json.loads(Path(args.assets).read_text(encoding="utf-8"))
    target_name = next(name for name in assets["targets"] if name.endswith("/win-x64"))
    target = assets["targets"][target_name]
    msix = Path(args.msix)
    msix_bytes = msix.read_bytes()
    with zipfile.ZipFile(msix) as archive:
        files = [entry for entry in archive.infolist() if not entry.is_dir()]
        unpacked = sum(entry.file_size for entry in files)

    components = []
    refs = {}
    packages = {}
    for key, entry in assets["libraries"].items():
        if entry.get("type") != "package":
            continue
        name, version = key.split("/", 1)
        if name in BUILD_ONLY:
            continue
        packages[key] = (name, version, entry)
        ref = f"pkg:nuget/{name}@{version}"
        refs[key] = ref
        if name == "Microsoft.Web.WebView2":
            licenses = [{"expression": "BSD-3-Clause"}]
        elif name in MICROSOFT:
            licenses = [{"license": {"name": "Microsoft Software License Terms"}}]
        elif name in {"WidBar.SDK", "System.Numerics.Tensors"}:
            licenses = [{"expression": "MIT"}]
        else:
            licenses = [{"expression": "NOASSERTION"}]
        component = {
            "type": "library",
            "bom-ref": ref,
            "name": name,
            "version": version,
            "purl": ref,
            "licenses": licenses,
        }
        if name == "Microsoft.Web.WebView2":
            component["properties"] = [{
                "name": "whatbar:license-note",
                "value": "The committed WebView2 SDK/loader text is BSD-3-Clause; the WebView2 Runtime is a Windows/system component and is not included in the MSIX.",
            }]
        if entry.get("sha512"):
            component["hashes"] = [{
                "alg": "SHA-512",
                "content": base64.b64decode(entry["sha512"]).hex().upper(),
            }]
        components.append(component)

    for name, version, component_type, license_name in [
        ("WhatBar.Core", "1.0.0", "library", "MIT"),
        ("Microsoft.WindowsAppRuntime.2", "2.6.4", "framework", "Microsoft Software License Terms"),
        ("Microsoft.VCLibs.140.00", "14.0.33519.0", "framework", "Microsoft Software License Terms"),
        ("Microsoft.VCLibs.140.00.UWPDesktop", "14.0.33728.0", "framework", "Microsoft Software License Terms"),
        ("Microsoft.NETCore.App", "10.0.15", "framework", "MIT"),
        ("Microsoft.Windows.SDK.NET", "10.0.19041.57", "framework", "Microsoft Windows SDK License"),
    ]:
        ref = f"pkg:generic/{name}@{version}"
        component = {
            "type": component_type,
            "bom-ref": ref,
            "name": name,
            "version": version,
            "purl": ref,
            "licenses": [{"expression": license_name}]
            if license_name == "MIT"
            else [{"license": {"name": license_name}}],
        }
        if name == "Microsoft.NETCore.App":
            component["properties"] = [{
                "name": "whatbar:license-note",
                "value": "The Microsoft.NETCore.App runtime pack is MIT, but coreclr.dll and Microsoft.DiaSymReader.Native.amd64.dll are under the Microsoft .NET Library License. Other runtime files are MIT per dotnet/core license-information-windows.md.",
            }]
        elif name == "Microsoft.Windows.SDK.NET":
            component["properties"] = [{
                "name": "whatbar:license-note",
                "value": "Microsoft.Windows.SDK.NET.dll and WinRT.Runtime.dll come from Microsoft.Windows.SDK.NET.Ref 10.0.19041.57 and are under the Microsoft Windows SDK License; the Windows SDK REDIST list permits unmodified redistribution as part of the application.",
            }]
        components.append(component)

    for name, version, license_name, source_package in [
        ("coreclr.dll", "10.0.15", "Microsoft .NET Library License", "Microsoft.NETCore.App.Runtime.win-x64 10.0.15"),
        ("Microsoft.DiaSymReader.Native.amd64.dll", "10.0.15", "Microsoft .NET Library License", "Microsoft.NETCore.App.Runtime.win-x64 10.0.15"),
        ("Microsoft.Windows.SDK.NET.dll", "10.0.19041.57", "Microsoft Windows SDK License", "Microsoft.Windows.SDK.NET.Ref 10.0.19041.57"),
        ("WinRT.Runtime.dll", "10.0.19041.57", "Microsoft Windows SDK License", "Microsoft.Windows.SDK.NET.Ref 10.0.19041.57"),
    ]:
        ref = f"pkg:generic/{name}@{version}"
        component = {
            "type": "file",
            "bom-ref": ref,
            "name": name,
            "version": version,
            "purl": ref,
            "licenses": [{"license": {"name": license_name}}],
            "properties": [{
                "name": "whatbar:source-package",
                "value": source_package,
            }],
        }
        if name == "WinRT.Runtime.dll":
            component["properties"].append({
                "name": "whatbar:source-license",
                "value": "The C#/WinRT source repository is MIT; this shipped binary is in Microsoft.Windows.SDK.NET.Ref and listed in the Windows SDK REDIST list, so the Windows SDK terms are retained for the binary and the MIT attribution is retained for the source.",
            })
        components.append(component)

    edges = []
    for key, (name, version, _entry) in packages.items():
        depends = set()
        for dep_name in target.get(key, {}).get("dependencies", {}):
            for dep_key, ref in refs.items():
                if dep_key.split("/", 1)[0] == dep_name:
                    depends.add(ref)
        depends = sorted(depends)
        if depends:
            edges.append({"ref": refs[key], "dependsOn": depends})
    edges.insert(0, {
        "ref": f"pkg:generic/WhatBar.Widget@{args.version}",
        "dependsOn": sorted({
            "pkg:generic/WhatBar.Core@1.0.0",
            "pkg:nuget/WidBar.SDK@2.3.0",
            "pkg:nuget/Microsoft.WindowsAppSDK@2.6.4",
        }),
    })

    msix_hash = hashlib.sha256(msix_bytes).hexdigest().upper()
    serial = uuid.uuid5(
        uuid.NAMESPACE_URL,
        f"whatbar-{args.version}-windows-x64:{hashlib.sha256(msix_bytes).hexdigest()}",
    )
    bom = {
        "$schema": "http://cyclonedx.org/schema/bom-1.5.schema.json",
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "serialNumber": f"urn:uuid:{serial}",
        "version": 1,
        "metadata": {
            "timestamp": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
            "tools": [{"vendor": "WhatBar", "name": "make-whatbar-sbom.py", "version": "1"}],
            "component": {
                "type": "application",
                "bom-ref": f"pkg:generic/WhatBar.Widget@{args.version}",
                "name": "WhatBar.Widget",
                "version": args.version,
                "purl": f"pkg:generic/WhatBar.Widget@{args.version}",
                "licenses": [{"expression": "MIT"}],
                "externalReferences": [{"type": "vcs", "url": "https://github.com/ekinokss/WhatBar"}],
                "properties": [
                    {"name": "whatbar:msix-sha256", "value": msix_hash},
                    {"name": "whatbar:msix-size", "value": str(msix.stat().st_size)},
                    {"name": "whatbar:file-count", "value": str(len(files))},
                    {"name": "whatbar:unpacked-size", "value": str(unpacked)},
                    {"name": "whatbar:target", "value": "x64; net10.0-windows10.0.19041; self-contained .NET 10.0.15"},
                ],
            },
        },
        "components": components,
        "dependencies": edges,
    }
    Path(args.output).write_text(json.dumps(bom, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"SBOM: {len(components)} components, {len(edges)} edges, MSIX {msix_hash}")


if __name__ == "__main__":
    main()
