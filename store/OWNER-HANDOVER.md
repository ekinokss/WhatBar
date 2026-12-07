# Owner submission handover

Status: final unsigned Store package and publication materials are prepared.
Nothing has been submitted. The owner must complete the remaining personal and
legal steps.

## Completed

- [x] Partner Center account and **WhatBar** name reservation.
- [x] Assigned identity: `ekinoks.WhatBar`, publisher
      `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`, publisher display name
      `ekinoks`.
- [x] Package family name verified: `ekinoks.WhatBar_02zscfqw94596`.
- [x] Store ID: `9NFQV9LL7GX1`.
- [x] Final unsigned x64 `.msixupload` built with version `1.0.1.0` for the
      Store version-collision correction.
- [x] Replacement original WhatBar W identity across the package, Store tile
      and Showcase icon.
- [x] MIT license, third-party notices, exact dependency texts and a local
      notices page embedded in the MSIX.
- [x] Standalone **Licenses** action implemented and exercised.
- [x] Development identity and production registration preserved.
- [x] Listing copy, privacy policy, certification notes, `runFullTrust`
      justification, logo and refreshed screenshots prepared.
- [x] Privacy policy live over HTTPS from `main` / `/docs`.
- [x] Unpublished backend release candidate and guarded attestation workflow
      prepared; no attestation has been issued.

## Final package

- File: `WhatBar-1.0.1.0-x64-store.msixupload`
- Size: 46,931,569 bytes
- SHA-256: `187E1EF93B21D1AC3F0F089243D1AAF40E6E1E64AE8D880AA4F17D9AE6F87623`
- Bundle SHA-256: `9E5E77EA25A2C7753383B38C14BFCBF074C2CE4A0DDE1748B0375BE8EA2C7E6A`
- Inner x64 MSIX SHA-256: `11AAAA65CDAA4E41697C100EE322A1A064B54A4BE97611FA02EF0BA109416219`
- Archived at
  `D:\Backups\WhatBar\m7f-g-store-1.0.1.0-2026-12-07\WhatBar-1.0.1.0-x64-store.msixupload`
  and the matching `Dev-Backups/WhatBar/releases/m7f-g-store-1.0.1.0-2026-12-07/`
  folder.
- This package supersedes the uploaded `1.0.0.0` package for Partner Center.
- Do not sign it with the development certificate.

## Remaining owner actions

1. **Review legal and policy items.**
   - Review the replacement mark and descriptive names; obtain advice if
     advised. See `ICON-REVIEW.md`.
   - Resolve the Microsoft end-user-terms and indemnity gap described in
     `REDISTRIBUTION-CHECKLIST.md`, or obtain legal advice.
   - Confirm the unofficial-integration and account-risk disclosures.
   - Complete the age-rating questionnaire honestly.

2. **Upload the package.**
   - Open the Partner Center submission for Store ID `9NFQV9LL7GX1`.
   - Upload `WhatBar-1.0.1.0-x64-store.msixupload`.
   - Resolve identity/dependency validation errors; do not invent values.

3. **Complete the listing.**
   - Paste the copy from `LISTING.md`.
   - Keep the WidBar/ZapFast dependency disclosure as the first paragraph.
   - Set the live privacy URL, support URL, category, pricing and markets.
   - Upload `assets/StoreLogo-300x300.png` and the four refreshed screenshots
     with the captions from `LISTING.md`.

4. **Certification.**
   - Paste the notes from `CERTIFICATION-NOTES.md`.
   - Use the account-free demo as the primary review path.
   - Provide a dedicated test account only if Microsoft requires live testing;
     never provide the primary account.
   - Add the `runFullTrust` justification from `RUNFULLTRUST.md`.

5. **After certification.**
   - Install the Store-signed package on a disposable device and repeat the
     standalone, demo, licenses and WidBar checks.
   - Confirm the Store listing is public before updating the WidBar Showcase
     catalog entry.
   - Update the Showcase with Store ID `9NFQV9LL7GX1`, publisher `ekinoks`, and
     the icon URL in `docs/public/WIDBAR-SHOWCASE.md`, then submit the catalog PR
     separately. The icon URL is live; the catalog PR is still gated on the
     public Store listing.

6. **Backend release (separate approval).**
   - Review `M7F-G-BACKEND-RELEASE.md` and
     `docs/public/RELEASE-NOTES-0.21.3.md`.
   - Proposed title `WhatBar Backend 0.21.3`, tag `backend-v0.21.3`.
   - Primary ordinary-user download:
     `WhatBar-Backend-0.21.3-m7f-f.zip`
     SHA-256 `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D`.
   - Install the official Microsoft .NET 10 Desktop Runtime 10.0.x (x64) first;
     the setup/CLI are framework-dependent and the ZIP does not redistribute
     the runtime.
   - Keep the backend and utilities unsigned and clearly disclosed.
   - Checksums are the primary guidance; no attestation exists for the archived
     asset, and do not claim that one does.
   - The GitHub Release is prepared as a draft only. Approve public distribution
     separately before publishing it.

## Recommended Partner Center settings

- Pricing: Free.
- Markets: all markets where the dependencies are lawful and supportable.
- Architecture: x64 only.
- Category: Personalization (or Productivity if the owner prefers).
- Age rating: complete the questionnaire; do not invent a rating.
- Privacy URL: `https://ekinokss.github.io/WhatBar/privacy/` (live).
- Support URL: `https://github.com/ekinokss/WhatBar/issues`.

## Remaining blockers

- The owner has accepted the Microsoft publisher indemnity exposure in
  principle; explicit adoption of the finalized Store terms in PR #8 is still
  required.
- Legal review of the replacement mark and descriptive names is outstanding.
- Certification and Store publication have not happened.
- Backend public release requires separate owner approval; the draft release is
  prepared only.
- WidBar catalog submission must wait until the Store listing is public.

Do not claim certification or public availability until Microsoft issues the
result.
