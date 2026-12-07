# Release SBOMs

Status: technical release input. No binary is published.

- `zapfast-v0.21.3-windows-x64.cdx.json` - 555 Rust components from the release
  graph (default features, Windows x64, normal+build edges, development/demo
  dependencies excluded). Source: Cargo tree/metadata for upstream
  `a6f0f62` plus the WhatBar patch series; crate hashes from `Cargo.lock`.
- `whatbar-1.0.0.0-windows-x64.cdx.json` - 25 components for the unsigned
  WhatBar 1.0.0.0 net10 Store MSIX. It records the exact runtime NuGet graph,
  WhatBar, WidBar.SDK, Windows App Runtime, VCLibs, .NET 10.0.15, Windows SDK
  .NET projections and the corrected per-file license mapping. Build-only
  SDK/BuildTools packages are excluded.

The WhatBar SBOM's `whatbar:msix-sha256` and size properties refer to the
pre-SBOM package used to generate the component inventory; embedding the SBOM
changes the final package hash. The final package hash is recorded in the
M7F-F release record. The component inventory and license labels are generated
from the actual net10 package, not carried forward from the old .NET 8 SBOM.

These are source-graph SBOMs, not byte-for-byte binary composition analysis.
Microsoft framework package contents and native DLL imports are not expanded.
They are suitable for release review and notice generation. Generate the final
SBOM against the exact package and attach it to the release record.

The corresponding-source plan is in `../README.md` and the M7D-B evidence:
the exact pinned source plus `cargo vendor` output or a written offer for the
MPL-covered crates.
