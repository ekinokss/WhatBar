# M7E-E final integration and release preparation

Date: 2026-12-06

Status: final integration merged to `main`; Store submission package and private
backend release candidate prepared. No Store submission, public binary release,
merge of the preparation branch, signing, live-account test or production
deployment was performed.

## Final integration safeguard

PR #5 head `bea7474` was merged to `main` with linear history. The merged tree
is `2bfa06e68ee44371beabebbb9183ae92e3c2f25e`, identical to the qualified PR head tree.

`InstallationDetector` now captures the journal document once and carries it in
`DetectedState`. `InstallerPlanner` derives the recovery description, operation
identity, status, parsed authorization and authorization fingerprint from that
single snapshot instead of reading the journal again. A regression simulates a
different valid backend journal appearing between inventory and planning; the
plan stays bound to the reviewed snapshot and execution refuses the changed
document.

Verification on the PR head:

- `WhatBar.InstallerProbe`: PASS, 77/77 cases.
- `WhatBar.BridgeProbe selftest`: PASS.
- `whatbar-package`: PASS.
- `pinned-zapfast-reconstruction`: PASS.

## Microsoft Store preparation

Prepared under `store/`:

- listing title, short description and paste-ready full description with the
  WidBar/ZapFast dependency disclosure first;
- accurate privacy policy in Markdown and ready-to-host HTML;
- certification notes with an account-free demo path;
- `runFullTrust` justification;
- x64 MSIX/`.msixupload` packaging instructions;
- Partner Center identity field checklist;
- owner handover checklist;
- original 300x300 Store tile and four 1920x1080 screenshots.

The `.msixupload` command was exercised with the development identity. The
development `.msixupload` is not a Store submission package. The real Store
identity, Store ID, package family name and public privacy URL remain owner
actions and were not invented.

The trimmed Store-candidate MSIX from the merged tree contains 274 files
(114,021,076 bytes unpacked) and no ONNX, DirectML, Windows ML or Tensors
payload. It is unsigned and uses the development identity.

## Private backend release candidate

Built from merged `main`:

- new backend setup utility and CLI recovery utility (not reused from R1);
- exact accepted ZapFast 0.21.3 binary reused; no Rust rebuild;
- exact payload/build manifests, payload tree hash, SBOMs, licenses, notices
  and corresponding-source kit;
- checksums, provenance and machine-readable release manifest;
- artifact-attestation instructions and release-candidate ZIP.

## Release artifact hashes

- Backend setup: `331A6E5A4AE61D9A6CCA66DADEF2D89255BC8C496978EFBFA9D0A43E50F254D7` (161938067 bytes)
- Installer CLI: `AFB3CB7B52AC1BAE4F636198FBB3BD975A85614482130A4A83630647402CE013` (67699840 bytes)
- Store-candidate MSIX: `6213F68988C2DB33CFF9D7293664291BD444608BFA268BDFF02BC43EF70ECE17` (44661924 bytes)
- Store-candidate `.msixupload`: `8CAD96B2ACBC3B4F90729C688746B6352B2F5C92F6051645279C8AB6CC12B84A` (44740151 bytes)
- WhatBar SBOM: `C50FB5A4C0F991E24365787832913F561BC6A3B1BDA448C4C9B3E35E5993761E`

## Gates and limitations

- Store identity and submission: **blocked on owner**.
- Backend public release: **not approved**.
- Signing: **none**.
- Real WhatsApp account tested: **no**.
- WACK: **not repaired**; documented tooling blocker.
- No full VM qualification was repeated.
- 162 MB setup footprint remains deferred.
