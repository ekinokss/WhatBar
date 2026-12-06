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
- [x] Final unsigned x64 `.msixupload` built with version `1.0.0.0`.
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

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,934,561 bytes
- SHA-256: `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`
- Archived at
  `D:\Backups\WhatBar\m7f-c-branding-2026-12-07\WhatBar-1.0.0.0-x64-store.msixupload`
  and
  `Dev-Backups/WhatBar/releases/m7f-c-branding-1.0.0.0-2026-12-07/WhatBar-1.0.0.0-x64-store.msixupload`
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
   - Upload `WhatBar-1.0.0.0-x64-store.msixupload`.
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
   - Review `BACKEND-GITHUB-RELEASE.md`.
   - Proposed title `WhatBar Backend 0.21.3`, tag `backend-v0.21.3`.
   - Recommended ordinary-user download:
     `WhatBar-Backend-0.21.3-m7e-e-rc.zip`.
   - Verify the exact M7E-E assets and hashes.
   - Keep the backend and utilities unsigned and clearly disclosed.
   - Checksums are the primary guidance; no attestation exists for the archived
     assets, and an attestation applies only to an exact attested hash.
   - Approve public distribution separately before creating a GitHub Release.

## Recommended Partner Center settings

- Pricing: Free.
- Markets: all markets where the dependencies are lawful and supportable.
- Architecture: x64 only.
- Category: Personalization (or Productivity if the owner prefers).
- Age rating: complete the questionnaire; do not invent a rating.
- Privacy URL: `https://ekinokss.github.io/WhatBar/privacy/` (live).
- Support URL: `https://github.com/ekinokss/WhatBar/issues`.

## Remaining blockers

- Legal review of the replacement mark, descriptive names and Microsoft terms
  is outstanding.
- Certification and Store publication have not happened.
- Backend public release requires separate owner approval.
- WidBar catalog submission must wait until the Store listing is public.

Do not claim certification or public availability until Microsoft issues the
result.
