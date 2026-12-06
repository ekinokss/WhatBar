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

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,740,346 bytes
- SHA-256: `23035876931A5C864F618DB0160F070BEB03B758A17766C5C776C2194BDAC81F`
- Archived at
  `Dev-Backups/WhatBar/releases/m7f-a-store-1.0.0.0-2026-12-06/` and
  `D:\Backups\WhatBar\m7f-a-store-2026-12-06\`.
- Version: `1.0.0.0`
- Architecture: x64
- Signature: unsigned; no development certificate applied
- 290 files across the bundle and resource packages; 114,032,059 bytes unpacked
- No ONNX, DirectML, Windows ML or Tensors payload
- Only `runFullTrust` is declared
- Dependencies: Windows App Runtime 2.6.4, VCLibs UWPDesktop 14.0.33728.0,
  VCLibs 14.0.33519.0

Source: accepted main `d248bf94893cb10f435cbc2bdc2963bac9e5545b`, tree
`2bfa06e68ee44371beabebbb9183ae92e3c2f25e`. The Store identity was applied only
to the disposable build worktree; the tracked development manifest was restored
byte-for-byte and the registered production package was not modified.

## Contents

| File | Purpose |
| --- | --- |
| `LISTING.md` | Product name, descriptions, features, keywords and captions. |
| `PRIVACY-POLICY.md` | Store-ready privacy policy source. |
| `privacy-policy.html` | Ready-to-host HTML copy of the policy. |
| `GITHUB-PAGES.md` | Proposed GitHub Pages URL and deployment plan. |
| `CERTIFICATION-NOTES.md` | Notes for certification and account-free demo steps. |
| `RUNFULLTRUST.md` | Restricted-capability justification. |
| `PACKAGING-X64.md` | Final package build record and verification. |
| `PARTNER-CENTER-IDENTITY.md` | Assigned identity, PFN and development identity. |
| `BACKEND-GITHUB-RELEASE.md` | Exact unpublished backend release assets and guarded attestation plan. |
| `REDISTRIBUTION-CHECKLIST.md` | Final notices, Microsoft runtime, MPL and SBOM checklist. |
| `ICON-REVIEW.md` | Visual WhatsApp-resemblance review; no legal clearance. |
| `SUBMISSION-MANIFEST.json` | Machine-readable identity, package and blocker manifest. |
| `LEGAL-REVIEW.md` | Outstanding trademark, redistribution and privacy concerns. |
| `OWNER-HANDOVER.md` | Final owner submission checklist. |
| `ASSETS.md` | Listing logo and screenshot inventory and provenance. |
| `assets/StoreLogo-300x300.png` | 1:1 Store tile icon. |
| `assets/screenshots/*.png` | Four 1920x1080 Store screenshots. |
| `assets/SHA256SUMS.txt` | Checksums for the listing art. |

## Ready now

- Final unsigned `.msixupload` with the assigned identity and Store version.
- Verified PFN, plugin ID, capabilities, dependencies and trimmed payload.
- Listing copy with the WidBar/ZapFast dependency disclosure first.
- Privacy policy source and HTML; GitHub Pages path prepared.
- Certification notes, demo path and `runFullTrust` justification.
- Owner handover, exact package hash and source provenance.
- Unpublished backend release assets and a guarded attestation workflow; no
  attestation has been issued for the archived candidate.

## Remaining owner actions

- Merge the Store preparation branch and enable GitHub Pages for the privacy URL.
- Complete the age-rating questionnaire and legal/trademark review.
- Upload the `.msixupload`, complete the listing and submit for certification.
- Approve any public backend release separately.
- Update the WidBar Showcase entry only after the Store listing is public.

Do not claim Store certification or public availability until Microsoft issues
the result.
