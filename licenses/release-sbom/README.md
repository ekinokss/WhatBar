# Release SBOMs

Status: technical release input. No binary is released.

- `zapfast-v0.21.3-windows-x64.cdx.json` — 555 Rust components from the release
  graph (default features, Windows x64, normal+build edges, development/demo
  dependencies excluded). Source: Cargo tree/metadata for upstream
  `a6f0f62` plus the WhatBar patch series; crate hashes from `Cargo.lock`.
- `whatbar-0.1.0-windows-x64.cdx.json` — 21 components for the unsigned
  WhatBar 0.1.0 MSIX built from merged main `64e0a1a`; 15 runtime NuGet
  packages plus WhatBar, WidBar.SDK, Windows App Runtime, VCLibs, .NET 8.0.33
  and Windows SDK .NET projections. Build-only SDK/BuildTools packages are
  excluded.

The WhatBar SBOM records the current baseline MSIX SHA-256
`6C4ACE44C41D8ABECEE992EAE78F86C240EF19C08EF7E0653ED31CC3AE6F6353` (62,911,549
bytes, 289 files). A trimmed package, if adopted, needs a regenerated SBOM and
new checksum.

These are source-graph SBOMs, not byte-for-byte binary composition analysis.
Microsoft framework package contents and native DLL imports are not expanded.
They are suitable for release review and notice generation; generate the final
SBOM against the signed artifact and attach it to the release.

The corresponding-source plan is in `../README.md` and the M7D-B evidence:
the exact pinned source plus `cargo vendor` output or a written offer for the
MPL-covered crates.
