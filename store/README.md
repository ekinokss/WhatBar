# Microsoft Store submission package

Status: prepared offline. No Store account, name reservation, product ID,
publisher identity or certification result exists in this repository. Nothing
has been submitted.

Qualified code candidate: merged `main` after PR #5, commit
`d248bf94893cb10f435cbc2bdc2963bac9e5545b`, tree `2bfa06e68ee44371beabebbb9183ae92e3c2f25e`.

The widget package is the trimmed x64 MSIX built from that commit. The Store
must issue the real package identity after the owner reserves the product name.
The development identity `WhatBar.Widget` / `CN=WhatBar-Dev` is not a Store
identity and must not be submitted.

The development-identity candidate used for review is 44,661,924 bytes with 274
files (114,021,076 bytes unpacked). It declares only `runFullTrust` and contains
no ONNX, DirectML, Windows ML or Tensors payload. The corresponding
`.msixupload` command was exercised successfully; both development-identity
files are kept outside Git and are **not** Store submission packages.

## Contents

| File | Purpose |
| --- | --- |
| `LISTING.md` | Product name, descriptions, features, keywords and captions. |
| `PRIVACY-POLICY.md` | Store-ready privacy policy source. |
| `privacy-policy.html` | Ready-to-host HTML copy of the policy. |
| `CERTIFICATION-NOTES.md` | Notes for certification and account-free demo steps. |
| `RUNFULLTRUST.md` | Restricted-capability justification. |
| `PACKAGING-X64.md` | Exact Store package build and verification steps. |
| `PARTNER-CENTER-IDENTITY.md` | Identity fields the owner must supply. |
| `OWNER-HANDOVER.md` | Short personal checklist. |
| `ASSETS.md` | Listing logo and screenshot inventory and provenance. |
| `assets/StoreLogo-300x300.png` | 1:1 Store tile icon. |
| `assets/screenshots/*.png` | Four 1920x1080 Store screenshots. |
| `assets/SHA256SUMS.txt` | Checksums for the listing art. |

## Ready now

- Original listing title, short description and full description.
- Dependency disclosure as the first paragraph of the full description.
- Privacy policy text and an HTML copy.
- Certification notes with an account-free demo path.
- `runFullTrust` justification.
- x64 Store packaging and verification instructions.
- Original 300x300 tile and four 1920x1080 screenshots.
- A complete list of identity values the owner must obtain.

## Blocked on the owner

- Partner Center account and name reservation.
- Real identity name, publisher, publisher display name, Store ID, package
  family name and package SID.
- Public HTTPS privacy-policy URL.
- Age-rating questionnaire and final legal/trademark review.
- Package build with the real identity, upload, certification and submission.

Do not guess any Store identity value or claim that the product is certified.
