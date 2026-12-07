# Final redistribution checklist

Status: review record for the exact M7F-G Store package (1.0.1.0) and M7F-F
backend release ZIP. This is not legal advice and does not claim clearance.

## Exact artifacts reviewed

- Store package: `WhatBar-1.0.1.0-x64-store.msixupload`
  - SHA-256 `187E1EF93B21D1AC3F0F089243D1AAF40E6E1E64AE8D880AA4F17D9AE6F87623`
  - Application payload is byte-identical to the accepted M7F-F 1.0.0.0
    package; only the package version changed.
- Backend release: `WhatBar-Backend-0.21.3-m7f-f.zip`
  - SHA-256 `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D`

## Store package contents

Verified from the exact `.msixupload`:

- [x] 323 files in the x64 application package; the bundle contains one x64
      application MSIX.
- [x] Contains WinUI, WebView2, .NET runtime, Windows App Runtime bootstrap and
      the WhatBar widget executable.
- [x] Only `runFullTrust`; Windows App Runtime 2.6.4 and VCLibs dependencies.
- [x] No ONNX, DirectML, Windows ML or Tensors payload.
- [x] `Licenses/LICENSE.txt`, `Licenses/THIRD-PARTY-NOTICES.md` and
      `Licenses/notices.html` are inside the MSIX.
- [x] 47 license, notice, SBOM and reference files are under `Licenses/`,
      including MPL-2.0, the Microsoft Windows App SDK/WebView2/.NET/Windows SDK
      texts, the WhatBar/ZapFast/WidBar texts and both release SBOMs.
- [x] The standalone window has a **Licenses** action that opens the bundled
      notices page; the action was exercised in the disposable guest.
- [x] Repository `THIRD-PARTY-NOTICES.md` and `licenses/` contain the Microsoft
      Windows App SDK, WebView2, .NET runtime and related notices, plus the
      WhatBar/ZapFast/WidBar license texts.
- [x] The WhatBar MSIX SBOM identifies the corrected 25-component package graph.
- [x] The M7F-F build emits non-fatal PRI249 warnings for license filenames that
      look like MRT qualifiers. The actual files are packaged and readable; this
      is not a certification result.

The package does not contain ZapFast or MPL-linked Rust code. MPL corresponding
source therefore applies to the separate backend, not the Store MSIX.

## Backend release contents

Verified from the exact 95-file release ZIP:

- [x] The backend-specific OSS/Rust/font/icon license set is present, including
      the .NET apphost MIT text and the runtime prerequisite notice.
- [x] `THIRD-PARTY-NOTICES.md` present.
- [x] Three SBOM files: WhatBar backend, ZapFast and MPL component inventory.
- [x] `corresponding-source/MPL/` contains 12 MPL `.crate` archives plus
      `MANIFEST.json`.
- [x] `corresponding-source/ZapFast/` contains the upstream lock, patch set,
      `Cargo.lock`, reconstruction script, source manifests and binary record.
- [x] `corresponding-source/WhatBar/` contains the exact source reference and
      `git ls-tree -r` manifest.
- [x] Exact ZapFast payload and schema-2 build provenance.
- [x] Setup/CLI are framework-dependent, unsigned, and the release notes
      disclose that. The official .NET 10 Desktop Runtime x64 is a separately
      installed prerequisite and is not in the ZIP.
- [x] No public attestation is claimed for these exact files. Checksums are the
      primary guidance; do not claim an attestation exists.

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
