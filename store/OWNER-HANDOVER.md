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
- [x] Development identity and production registration preserved.
- [x] Listing copy, privacy policy, certification notes, `runFullTrust`
      justification, logo and screenshots prepared.
- [x] Unpublished backend release candidate and guarded attestation workflow
      prepared; no attestation has been issued.

## Final package

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,740,346 bytes
- SHA-256: `23035876931A5C864F618DB0160F070BEB03B758A17766C5C776C2194BDAC81F`
- Archived at
  `D:\Backups\WhatBar\m7f-a-store-2026-12-06\WhatBar-1.0.0.0-x64-store.msixupload`
  and
  `Dev-Backups/WhatBar/releases/m7f-a-store-1.0.0.0-2026-12-06/WhatBar-1.0.0.0-x64-store.msixupload`
- Do not sign it with the development certificate.

## Remaining owner actions

1. **Publish the privacy policy.**
   - Merge the Store preparation branch to `main`.
   - Enable GitHub Pages from `main` / `/docs`.
   - Verify `https://ekinokss.github.io/WhatBar/privacy/` is public over HTTPS.
   - See `GITHUB-PAGES.md`.

2. **Review legal and policy items.**
   - Confirm the green speech-bubble mark is sufficiently distinct from
     WhatsApp/Meta branding, or replace it.
   - Confirm descriptive use of WhatsApp, WidBar and ZapFast is acceptable.
   - Confirm the unofficial-integration and account-risk disclosures.
   - Review `REDISTRIBUTION-CHECKLIST.md`; the accepted Store MSIX does not
     embed license/notice files or an About surface.
   - Complete the age-rating questionnaire honestly.

3. **Upload the package.**
   - Open the Partner Center submission for Store ID `9NFQV9LL7GX1`.
   - Upload `WhatBar-1.0.0.0-x64-store.msixupload`.
   - Resolve identity/dependency validation errors; do not invent values.

4. **Complete the listing.**
   - Paste the copy from `LISTING.md`.
   - Keep the WidBar/ZapFast dependency disclosure as the first paragraph.
   - Set privacy URL, support URL, category, pricing and markets.
   - Upload `assets/StoreLogo-300x300.png` and the four screenshots with the
     captions from `LISTING.md`.

5. **Certification.**
   - Paste the notes from `CERTIFICATION-NOTES.md`.
   - Use the account-free demo as the primary review path.
   - Provide a dedicated test account only if Microsoft requires live testing;
     never provide the primary account.
   - Add the `runFullTrust` justification from `RUNFULLTRUST.md`.

6. **After certification.**
   - Install the Store-signed package on a disposable device and repeat the
     standalone, demo and WidBar checks.
   - Confirm the Store listing is public before updating the WidBar Showcase
     catalog entry.
   - Update the Showcase with Store ID `9NFQV9LL7GX1`, publisher `ekinoks`, and
     the prepared icon URL in `docs/public/WIDBAR-SHOWCASE.md`, then submit the
     catalog PR separately.

7. **Backend release (separate approval).**
   - Review `BACKEND-GITHUB-RELEASE.md`.
   - Proposed title `WhatBar Backend 0.21.3`, tag `backend-v0.21.3`.
   - Recommended ordinary-user download:
     `WhatBar-Backend-0.21.3-m7e-e-rc.zip`.
   - Verify the exact M7E-E assets and hashes.
   - Keep the backend and utilities unsigned and clearly disclosed.
   - No attestation exists for the archived assets; do not claim one.
   - Approve public distribution separately before creating a GitHub Release.

## Recommended Partner Center settings

- Pricing: Free.
- Markets: all markets where the dependencies are lawful and supportable.
- Architecture: x64 only.
- Category: Personalization (or Productivity if the owner prefers).
- Age rating: complete the questionnaire; do not invent a rating.
- Privacy URL: the GitHub Pages URL after it is live.
- Support URL: `https://github.com/ekinokss/WhatBar/issues`.

## Remaining blockers

- Privacy policy is not live until Pages is enabled.
- Trademark/legal review of the icon and descriptive names is outstanding.
- Certification and Store publication have not happened.
- Backend public release requires separate owner approval.
- WidBar catalog submission must wait until the Store listing is public.

Do not claim certification or public availability until Microsoft issues the
result.
