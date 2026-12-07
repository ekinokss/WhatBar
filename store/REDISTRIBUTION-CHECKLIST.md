# Final redistribution checklist

Status: review record for the exact M7F-C Store package and M7E-E backend
candidate. This is not legal advice and does not claim clearance.

## Exact artifacts reviewed

- Store package: `WhatBar-1.0.0.0-x64-store.msixupload`
  - SHA-256 `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`
- Backend release candidate:
  `WhatBar-Backend-0.21.3-m7e-e-rc.zip`
  - SHA-256 `17D9CBA745A8805045378B327CDCB5B3FD6EA2A0219F66601A66CF3B6B954035`

## Store package contents

Verified from the exact `.msixupload`:

- [x] 288 files in the x64 application package; 114,070,307 bytes unpacked.
      The bundle totals 332 files and 114,507,200 bytes across the application
      and four scale resource packages.
- [x] Contains WinUI, WebView2, .NET runtime, Windows App Runtime bootstrap and
      the WhatBar widget executable.
- [x] Only `runFullTrust`; Windows App Runtime 2.6.4 and VCLibs dependencies.
- [x] No ONNX, DirectML, Windows ML or Tensors payload.
- [x] `Licenses/LICENSE.txt`, `Licenses/THIRD-PARTY-NOTICES.md` and
      `Licenses/notices.html` are inside the MSIX.
- [x] 45 license, notice, SBOM and reference files are under `Licenses/`,
      including MPL-2.0, the Microsoft Windows App SDK/WebView2/.NET texts, the
      WhatBar/ZapFast/WidBar texts and both release SBOMs.
- [x] The standalone window has a **Licenses** action that opens the bundled
      notices page; the action was exercised in the disposable guest.
- [x] Repository `THIRD-PARTY-NOTICES.md` and `licenses/` contain the Microsoft
      Windows App SDK, WebView2, .NET runtime and related notices, plus the
      WhatBar/ZapFast/WidBar license texts.
- [x] The WhatBar MSIX SBOM identifies the 21-component package graph.
- [x] The build emits non-fatal PRI249 warnings for license filenames that look
      like MRT qualifiers. The actual files are packaged and readable; this is
      not a certification result.

The package does not contain ZapFast or MPL-linked Rust code. MPL corresponding
source therefore applies to the separate backend, not the Store MSIX.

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
- [x] No public attestation is claimed for these exact files. Checksums are the
      primary guidance; refer to an attestation only if one covers the exact
      hash.

## Microsoft runtime terms

The MSIX and backend release contain or depend on Microsoft components with
their own terms:

- Windows App SDK 2.6.4 / Windows App Runtime 2.6.4;
- Microsoft.VCLibs 14.0;
- WebView2 1.0.3719.77;
- .NET 10.0.15 runtime in the self-contained Store widget;
- .NET 10 Desktop Runtime as a separately installed prerequisite for the
  framework-dependent backend setup/CLI, not redistributed in the backend ZIP;
- Windows ML/ONNX Runtime and DirectML notices are retained in `licenses/`
  even though the final trimmed package does not carry their binaries.

The project provides the exact package texts in `licenses/`. Microsoft's terms
govern redistribution; this checklist is not a legal opinion. Store framework
dependencies remain supplied by the Store/runtime where applicable.

**Unresolved restriction:** Microsoft's redistributable-code terms require the
application to add significant primary functionality, to be licensed to end
users under terms at least as protective as Microsoft's, and to carry an
indemnity for Microsoft. WhatBar ships under MIT and has no separate end-user
licence or indemnity flow. The bundled notices do not by themselves grant
redistribution rights. This gap applies to the self-contained Store widget,
which redistributes Microsoft runtime/SDK binaries. A framework-dependent
backend removes the Microsoft runtime binaries from that ZIP, but it does not
eliminate Microsoft's terms for the apphost, SDK or any Microsoft component, and
it does not by itself satisfy the Store package's redistribution conditions.
Owner/legal review must resolve or accept this gap before public distribution;
do not claim it is cleared.

## MPL-2.0 corresponding source

The backend links MPL-2.0 components (Symphonia family and `option-ext`). MPL
2.0 §3.2 requires the corresponding source to be made available while the
executable is distributed, and §3.4 requires notices to be retained. The
license text does not impose a fixed retention period.

The release ZIP contains the exact crate archives, manifest, patch kit, upstream
lock, `Cargo.lock`, reconstruction script and retention instructions. Keep this
material available for as long as the binary is distributed and state on the
release page how recipients can obtain it. A public repository link alone is not
presented as the complete offer without owner/legal approval.

## Third-party notices and SBOM

The final Store MSIX now embeds `THIRD-PARTY-NOTICES.md`, `licenses/` and the
release SBOMs, and exposes them through the standalone **Licenses** action. The
backend release includes the same notice set and exact CycloneDX SBOMs.

## Remaining checklist items before publication

- [ ] Owner/legal decision on the Microsoft end-user terms and indemnity gap.
- [ ] Confirm the exact Microsoft runtime terms for the final binplaced files.
- [x] Confirm MPL corresponding-source availability and offer language.
- [x] Confirm no private evidence, tokens or credentials are attached.
- [x] Publish and verify the privacy policy.
- [ ] Complete the Store listing/certification.
- [x] Do not describe the backend as attested; no exact-hash attestation exists.
- [ ] Approve public binary distribution separately before any release.
