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
- Size: 44,934,561 bytes
- SHA-256: `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`
- Bundle SHA-256:
  `401A5605DB1E23F1DE35372F6825ABA05F46D17B0DA6FCD4D2ADCE4E05509662`
- Inner x64 application MSIX SHA-256:
  `16CC6C7C173BCE8DF7222008FA707408C91A41EA40ADAC4704860132D1D79B16`
- Archived at
  `Dev-Backups/WhatBar/releases/m7f-c-branding-1.0.0.0-2026-12-07/` and
  `D:\Backups\WhatBar\m7f-c-branding-2026-12-07\`.
- Version: `1.0.0.0`
- Architecture: x64
- Signature: unsigned; no development certificate applied
- 288 files in the x64 application package, 114,070,307 bytes unpacked; the
  bundle totals 332 files and 114,507,200 bytes across the application and four
  scale resource packages
- No ONNX, DirectML, Windows ML or Tensors payload
- Only `runFullTrust` is declared
- Dependencies: Windows App Runtime 2.6.4, VCLibs UWPDesktop 14.0.33728.0,
  VCLibs 14.0.33519.0
- 45 license, notice, SBOM and reference files under `Licenses/`, including the
  local `notices.html` opened by the standalone **Licenses** action

Source: M7F-C branch `m7f-c/branding-closeout`, based on main
`82e07121d3c641fc70953e272043c491f3561d97`. The Store identity was applied only
to the disposable build worktree; the tracked development manifest was restored
byte-for-byte and the registered production package was not modified.

## Contents

| File | Purpose |
| --- | --- |
| `LISTING.md` | Product name, descriptions, features, keywords and captions. |
| `PRIVACY-POLICY.md` | Store-ready privacy policy source. |
| `privacy-policy.html` | Ready-to-host HTML copy of the policy. |
| `GITHUB-PAGES.md` | Live GitHub Pages URL and verification record. |
| `CERTIFICATION-NOTES.md` | Notes for certification and account-free demo steps. |
| `RUNFULLTRUST.md` | Restricted-capability justification. |
| `PACKAGING-X64.md` | Final package build record and verification. |
| `PARTNER-CENTER-IDENTITY.md` | Assigned identity, PFN and development identity. |
| `BACKEND-GITHUB-RELEASE.md` | Exact unpublished backend release assets and guarded attestation plan. |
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
- Unpublished backend release assets and a guarded attestation workflow; no
  attestation has been issued for the archived candidate.

## Remaining owner actions

- Resolve the Microsoft end-user-terms/indemnity gap identified in
  `REDISTRIBUTION-CHECKLIST.md`, or obtain legal advice.
- Complete the age-rating questionnaire and legal/trademark review.
- Upload the `.msixupload`, complete the listing and submit for certification.
- Approve any public backend release separately.
- Update the WidBar Showcase entry only after the Store listing is public.

Do not claim Store certification or public availability until Microsoft issues
the result.
