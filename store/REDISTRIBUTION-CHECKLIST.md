# Final redistribution checklist

Status: review record for the exact M7F-A Store package and M7E-E backend
candidate. This is not legal advice and does not claim clearance.

## Exact artifacts reviewed

- Store package: `WhatBar-1.0.0.0-x64-store.msixupload`
  - SHA-256 `23035876931A5C864F618DB0160F070BEB03B758A17766C5C776C2194BDAC81F`
- Backend release candidate:
  `WhatBar-Backend-0.21.3-m7e-e-rc.zip`
  - SHA-256 `17D9CBA745A8805045378B327CDCB5B3FD6EA2A0219F66601A66CF3B6B954035`

## Store package contents

Verified from the exact `.msixupload`:

- [x] 290 files across the x64 application and scale resource packages;
      114,032,059 bytes unpacked.
- [x] Contains WinUI, WebView2, .NET runtime, Windows App Runtime bootstrap and
      the WhatBar widget executable.
- [x] Only `runFullTrust`; Windows App Runtime 2.6.4 and VCLibs dependencies.
- [x] No ONNX, DirectML, Windows ML or Tensors payload.
- [ ] **No license or notice files are inside the MSIX.**
- [ ] **No in-app About/third-party-notices surface or link was found in the
      packaged widget.**
- [x] Repository `THIRD-PARTY-NOTICES.md` and `licenses/` contain the Microsoft
      Windows App SDK, WebView2, .NET runtime and related notices, plus the
      WhatBar/ZapFast/WidBar license texts.
- [x] The WhatBar MSIX SBOM identifies the 21-component package graph.

The package does not contain ZapFast or MPL-linked Rust code. MPL corresponding
source therefore applies to the separate backend, not the Store MSIX.

**Outstanding Store-side issue:** the exact accepted MSIX was not rebuilt in
M7F-B, and it does not carry notices or an in-app notices link. The owner/legal
review must decide whether the Store distribution terms require an in-package
notice or an About surface in a future package. Do not claim this obligation is
cleared.

## Backend release contents

Verified from the exact 103-file release ZIP:

- [x] 39 files under `licenses/`, including Microsoft Windows App SDK, WebView2,
      .NET runtime, Rust dependency, font and icon texts.
- [x] `THIRD-PARTY-NOTICES.md` present.
- [x] Three SBOM files: WhatBar, ZapFast and MPL component inventory.
- [x] `corresponding-source/MPL/` contains 12 MPL `.crate` archives plus
      `MANIFEST.json`.
- [x] `corresponding-source/ZapFast/` contains the upstream lock, patch set,
      `Cargo.lock`, reconstruction script, source manifests and binary record.
- [x] `corresponding-source/WhatBar/` contains the exact source reference and
      `git ls-tree -r` manifest.
- [x] Exact ZapFast payload and schema-2 build provenance.
- [x] Setup/CLI are unsigned and the release notes disclose that.
- [x] No public attestation is claimed for these exact files.

## Microsoft runtime terms

The MSIX and backend release contain or depend on Microsoft components with
their own terms:

- Windows App SDK 2.6.4 / Windows App Runtime 2.6.4;
- Microsoft.VCLibs 14.0;
- WebView2 1.0.3719.77;
- .NET 8 runtime;
- Windows ML/ONNX Runtime and DirectML notices are retained in `licenses/`
  even though the accepted trimmed package does not carry their binaries.

The project provides the exact package texts in `licenses/`. Microsoft's terms
govern redistribution; this checklist is not a legal opinion. Store framework
dependencies remain supplied by the Store/runtime where applicable.

## MPL-2.0 corresponding source

The backend links MPL-2.0 components (Symphonia family and `option-ext`). The
release ZIP contains the exact crate archives, manifest, patch kit, upstream
lock, `Cargo.lock`, reconstruction script and retention instructions. Keep this
material available for the required retention period and state on the release
page how recipients can obtain it. A public repository link alone is not
presented as the complete offer without owner/legal approval.

## Third-party notices and SBOM

The backend release includes `THIRD-PARTY-NOTICES.md`, `licenses/` and exact
CycloneDX SBOMs. The Store submission archive includes the repository notices
and licenses for owner review, but the MSIX itself does not embed them (see the
outstanding Store-side issue above).

## Remaining checklist items before publication

- [ ] Owner/legal decision on notices/About surface for the Store MSIX.
- [ ] Confirm Microsoft runtime terms for the exact binplaced files.
- [ ] Confirm MPL corresponding-source retention and offer language.
- [ ] Confirm no private evidence, tokens or credentials are attached.
- [ ] Publish the privacy policy and complete the Store listing/certification.
- [ ] Do not describe the backend as attested until exact-hash attestations
      exist.
- [ ] Approve public binary distribution separately before any release.
