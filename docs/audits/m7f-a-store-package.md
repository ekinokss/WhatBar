# M7F-A final Store package and publication preparation

Date: 2026-12-06

Status: final unsigned Store package prepared with the assigned identity; no
Store submission, public binary release, paid signing, production modification
or full VM qualification was performed.

## Store identity

| Field | Value |
| --- | --- |
| Identity name | `ekinoks.WhatBar` |
| Publisher | `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21` |
| Publisher display name | `ekinoks` |
| Package family name | `ekinoks.WhatBar_02zscfqw94596` |
| Store ID | `9NFQV9LL7GX1` |
| WidBar plugin ID | `com.ekin.whatbar` |

The PFN was independently derived from the identity name and publisher with the
Windows package-family algorithm and matches the assigned value.

## Final package

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,740,346 bytes
- SHA-256: `23035876931A5C864F618DB0160F070BEB03B758A17766C5C776C2194BDAC81F`
- Version: `1.0.0.0`, x64
- Bundle SHA-256:
  `C52F3F4DF228C42BBC0B2EB0F00BDCAC6602C4E3D456DE7EAC97BB0F623D412E`
- Inner application MSIX SHA-256:
  `79016623C109DE3CE0423BE22769A053C9C4BB413A98DAB366D9B1B9437E6CB8`
- 290 files across application/resource packages; 114,032,059 bytes unpacked
- No ONNX, DirectML, Windows ML or Tensors payload
- Only `runFullTrust`; Windows App Runtime 2.6.4 and VCLibs dependencies
- Unsigned; no `AppxSignature.p7x` and no development certificate

The package was built from accepted main
`d248bf94893cb10f435cbc2bdc2963bac9e5545b` (tree
`2bfa06e68ee44371beabebbb9183ae92e3c2f25e`). The Store identity was applied only
to the disposable build worktree. The tracked development manifest was restored
to its original SHA-256
`022C687967A1BB2C0049218213FCABED38E2A1D5B2B4A4E52041C2CDE82DC1FB`.
The registered production package remains `WhatBar.Widget` 0.1.0.0 at the
existing layout.

## Publication materials

- Listing copy updated with Store ID, Store URL, publisher `ekinoks`, package
  version and proposed privacy URL.
- Privacy policy updated with the Store publisher and Store ID; static page
  prepared at `docs/privacy/index.html`.
- Proposed public privacy URL:
  `https://ekinokss.github.io/WhatBar/privacy/`. GitHub Pages is not enabled;
  the deployment plan is in `store/GITHUB-PAGES.md`.
- Certification notes, `runFullTrust` justification, logo and four 1920x1080
  screenshots remain prepared.
- Outstanding trademark, redistribution and privacy concerns are recorded in
  `store/LEGAL-REVIEW.md`.
- The status screenshot still shows the qualified development package metadata
  (`WhatBar.Widget` 0.1.0.0); it can be recaptured after Store installation but
  was not edited.

## Backend GitHub release

The accepted unpublished M7E-E candidate is reused: exact ZapFast 0.21.3 binary, no
Rust rebuild, new installer utilities from accepted main, manifests, checksums,
SBOMs, notices and corresponding-source kit.

Exact GitHub release assets and hashes are recorded in
`store/BACKEND-GITHUB-RELEASE.md`. A manual-only
`.github/workflows/backend-release-attest.yml` builds and attests the
source-built setup/CLI binaries and uploads them as a short-retention repository
Actions artifact for owner assembly. On a public repository, Actions artifacts
are publicly downloadable. It does not create a release or rebuild the backend.
No attestation has been issued for the archived M7E-E candidate.

## Verification and limitations

- Package identity, PFN, version, plugin ID, architecture, dependencies,
  capability and trimmed contents were verified from the built bundle.
- The Store `.msixupload` was produced with the documented StoreUpload command.
- No Store submission, certification or WACK run occurred.
- No full VM qualification was repeated.
- No public backend release or catalog submission occurred.
- Store privacy URL, legal/trademark review, age rating, upload and certification
  remain owner actions.
