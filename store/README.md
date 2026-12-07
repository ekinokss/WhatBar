# Microsoft Store submission package

Status: **final unsigned Store package prepared; not submitted.**

## Assigned Store identity

| Field | Value |
| --- | --- |
| Product name | WhatBar |
| Store ID | `9NFQV9LL7GX1` |
| Identity name | `ekinoks.WhatBar` |
| Publisher | `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21` |
| Publisher display name | `ekinoks` |
| Package family name | `ekinoks.WhatBar_02zscfqw94596` |
| Store URL | https://apps.microsoft.com/detail/9NFQV9LL7GX1 |
| Store protocol | `ms-windows-store://pdp/?productid=9NFQV9LL7GX1` |
| WidBar plugin ID | `com.ekin.whatbar` |

## Final package

- File: `WhatBar-1.0.1.0-x64-store.msixupload`
- Size: 46,931,569 bytes
- SHA-256: `187E1EF93B21D1AC3F0F089243D1AAF40E6E1E64AE8D880AA4F17D9AE6F87623`
- Bundle SHA-256:
  `9E5E77EA25A2C7753383B38C14BFCBF074C2CE4A0DDE1748B0375BE8EA2C7E6A`
- Inner x64 application MSIX SHA-256:
  `11AAAA65CDAA4E41697C100EE322A1A064B54A4BE97611FA02EF0BA109416219`
- Archived at
  `D:\Backups\WhatBar\m7f-g-store-1.0.1.0-2026-12-07\` and the matching
  `Dev-Backups/WhatBar/releases/m7f-g-store-1.0.1.0-2026-12-07/` folder.
- Version: `1.0.1.0`
- Architecture: x64
- Signature: unsigned; no development certificate applied
- 323 files in the x64 application package; 47 license/notice/SBOM files
- No ONNX, DirectML, Windows ML or Tensors payload
- Only `runFullTrust` is declared
- Dependencies: Windows App Runtime 2.6.4, VCLibs UWPDesktop 14.0.33728.0,
  VCLibs 14.0.33519.0
- The application payload is byte-identical to the accepted M7F-F net10
  package; only the package version changed for the Store version collision.

Source: M7F-F source commit
`8bc199cab0b9c450ca4beb0036155bbed2b82c78`, repackaged as `1.0.1.0` by
M7F-G. The Store identity was applied only to isolated packaging layouts; the
tracked development manifest remains unchanged and the registered production
package was not modified. See
[`M7F-G-STORE-1.0.1.0.md`](M7F-G-STORE-1.0.1.0.md).

## Contents

| File | Purpose |
| --- | --- |
| `LISTING.md` | Product name, descriptions, features, keywords and captions. |
| `PRIVACY-POLICY.md` | Store-ready privacy policy source. |
| `privacy-policy.html` | Ready-to-host HTML copy of the policy. |
| `GITHUB-PAGES.md` | Live GitHub Pages URL and verification record. |
| `CERTIFICATION-NOTES.md` | Notes for certification and account-free demo steps. |
| `RUNFULLTRUST.md` | Restricted-capability justification. |
| `PACKAGING-X64.md` | Historical M7F-C package build record. |
| `M7F-G-STORE-1.0.1.0.md` | Current 1.0.1.0 metadata repackage and payload verification. |
| `PARTNER-CENTER-IDENTITY.md` | Assigned identity, PFN and development identity. |
| `M7F-G-BACKEND-RELEASE.md` | Exact draft backend release, tag target and checksums. |
| `M8A-CERTIFICATION-BASELINE.md` | Submitted 1.0.1.0 package tag and provenance. |
| `M8A-AUTOMATION.md` | Daily evaluation, channel format, gated publication and runbook. |
| `M8A-TEST-EVIDENCE.md` | Fixture, Rust notification and dry-run evidence. |
| `BACKEND-GITHUB-RELEASE.md` | Historical M7E-E backend asset record. |
| `REDISTRIBUTION-CHECKLIST.md` | Final notices, Microsoft runtime, MPL and SBOM checklist. |
| `ICON-REVIEW.md` | Replacement identity review; no legal clearance. |
| `SUBMISSION-MANIFEST.json` | Machine-readable identity, package and blocker manifest. |
| `LEGAL-REVIEW.md` | Outstanding trademark, redistribution and privacy concerns. |
| `OWNER-HANDOVER.md` | Final owner submission checklist. |
| `ASSETS.md` | Listing logo and screenshot inventory and provenance. |
| `assets/StoreLogo-300x300.png` | 1:1 Store tile icon. |
| `assets/screenshots/*.png` | Four 1920x1080 Store screenshots. |
| `assets/SHA256SUMS.txt` | Checksums for the listing art. |

## Ready now

- Final unsigned `.msixupload` with the assigned identity and Store version.
- Replacement blue/teal W identity across all package images, Store tile and
  Showcase icon.
- Verified PFN, plugin ID, capabilities, dependencies and trimmed payload.
- Bundled MIT license, third-party notices, exact dependency texts and the
  in-app Licenses action.
- Refreshed screenshots from the final Store-identity package.
- Listing copy with the WidBar/ZapFast dependency disclosure first.
- Privacy policy source, HTML and a live verified HTTPS URL.
- Certification notes, demo path and `runFullTrust` justification.
- Owner handover, exact package hash and source provenance.
- Exact M7F-F backend release ZIP and draft release preparation; no attestation
  has been issued for the candidate.

## Remaining owner actions

- Adopt the finalized proposed Store distribution terms in draft PR #8. The
  owner accepted the Microsoft publisher indemnity exposure in principle; this
  record does not adopt the terms on the owner's behalf.
- Complete the age-rating questionnaire and legal/trademark review.
- Upload `WhatBar-1.0.1.0-x64-store.msixupload`, complete the listing and submit
  for certification.
- Review and publish the draft backend release separately.
- Update the WidBar Showcase entry only after the Store listing is public.

Do not claim Store certification or public availability until Microsoft issues
the result.
