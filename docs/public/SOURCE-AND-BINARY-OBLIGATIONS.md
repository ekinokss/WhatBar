# Source publication and binary distribution

This document separates the obligations that apply when the **source
repository** is published from those that apply when a **compiled package or
ZapFast binary** is distributed. It is a review checklist, not legal advice and
not a claim of legal clearance.

## Source publication

Publishing the public snapshot does not distribute the compiled Microsoft,
NuGet, or Rust binaries. It does distribute:

- WhatBar-owned source under the MIT License;
- the WhatBar ZapFast patch kit under the MIT License, modifying MIT-licensed
  upstream ZapFast source;
- original procedural notification WAVs under the MIT License;
- third-party license and notice texts quoted or reproduced for attribution;
- package artwork and specification text owned by the project.

Source-publication checks:

1. The WhatBar `LICENSE`, upstream ZapFast MIT notice and patch attribution are
   present and accurate.
2. `THIRD-PARTY-NOTICES.md` and `licenses/` cover the material actually present
   in the source tree. The Rust CSV and summary describe the upstream
   dependency graph; they are not a substitute for a release SBOM.
3. No original Pidgin GPLv2 recording is present in the source assets, patch
   payloads or public Git history. Patch `0004` contains the upstream GPLv2
   notice text only as deletion context for the notice replacement; it contains
   no audio data.
4. No private verification records, machine paths, account material, private
   repository references or private history are included.
5. The exact snapshot commit, tree and tracked-file manifest are reviewed
   before the repository is created or made public.
6. Source publication does not grant permission to redistribute Microsoft
   runtime files, NuGet packages, Cargo crates or fonts as standalone binaries;
   their own terms continue to apply.

## Binary distribution

A compiled WhatBar MSIX or ZapFast compatibility binary adds obligations that
do not arise merely from publishing source. These include, at minimum:

- Microsoft Windows App SDK, Windows App Runtime, VCLibs, WebView2, DirectML,
  WinUI and related runtime terms, including notices, end-user terms and
  framework-dependency conditions;
- .NET runtime license and third-party notices;
- MPL-2.0 notice and corresponding-source availability for the Rust crates
  that are actually linked into the binary;
- CDLA-Permissive-2.0 and other data-license terms where applicable;
- SIL Open Font License notices for bundled fonts;
- accurate SBOM and dependency versions for the exact binary;
- code signing with a publisher matching the MSIX identity, trusted
  timestamping and signature verification;
- release checksums, provenance, rollback material and support statements.

The public CI workflows in this repository currently build and test candidates
on hosted runners but upload only sanitized reports, checksums and provenance
manifests. They do not upload executables, MSIX packages, runtime files or
dependency binaries, and they do not create GitHub Releases. That boundary is a
technical control, not a redistribution approval. Enabling binary uploads
requires a separate owner/legal decision and a new compliance review.

## Gate summary

| Gate | Source publication | Binary distribution |
| --- | --- | --- |
| MIT/upstream attribution | Required | Required |
| Third-party notice texts | Required for included text | Required for linked components |
| Microsoft runtime terms | Not triggered by source alone | Required review |
| MPL-2.0 source availability | Not triggered by source alone | Required if linked |
| Original sound provenance | Required | Required |
| SBOM | Inventory review | Exact release SBOM |
| Code signing | Not applicable | Required for stable MSIX |
| Public CI artifact upload | Reports only | Blocked pending review |

## Current status

The source snapshot is prepared for final owner review. The binary-release path
remains blocked by Microsoft/MPL/legal review, signing, SBOM generation and
hosted-CI validation. A clean license scan is not a legal clearance.
