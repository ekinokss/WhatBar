# M8B-R1 legal changes for owner approval

Status: **SUPERSEDED — ADOPTED 2026-12-11.** See `docs/legal/M8C-ADOPTION.md`.
This file remains as the historical R1 review record.

The currently live/adopted pages remain:

- `docs/privacy/index.html`
- `docs/terms/index.html`
- `docs/public/PRIVACY.md` content as previously published
- `docs/terms/APPLICATION-TERMS.md` content as previously adopted

Proposed synchronized artifacts:

- Markdown: `docs/public/PRIVACY.md`, `docs/terms/APPLICATION-TERMS.md`
- HTML: `docs/privacy/proposed.html`, `docs/terms/proposed.html`
- Store copy: `store/PRIVACY-POLICY.md`, `store/privacy-policy.html`, `store/LISTING.md`, `store/CERTIFICATION-NOTES.md`

## Material changes

1. The WhatBar onboarding window makes a read-only HTTPS request to the public
   GitHub release list when it opens or regains focus. It sends standard request
   data only and does not send account, conversation, credential or profile data.
   It never downloads or executes the backend itself.
2. The separately installed WhatBar setup app accesses GitHub Releases only on an
   explicit install, migration, update or resume action. It downloads and
   verifies the selected backend, prepares a local recovery backup and writes a
   local setup log.
3. The Store app is described as an onboarding/status surface. Install,
   migration, update and resume actions open the official release page or the
   already-installed setup app.
4. The unsigned-backend and build-attestation language now distinguishes build
   provenance from Authenticode publisher identity.
5. The terms identify the Microsoft Visual C++ 2015-2022 x64 redistributable in
   addition to the .NET 10 Desktop Runtime.
6. No MIT rights, license grants, disclaimers or other existing legal
   provisions are removed or narrowed.

## Approval checklist

- [ ] Owner approves the privacy-policy changes.
- [ ] Owner approves the application-terms section 6 changes.
- [ ] Owner approves the Store listing disclosure and certification notes.
- [ ] After approval, replace the adopted `index.html` files and update the
      published Store privacy page. Do not publish `proposed.html` directly.
- [ ] Do not publish a new release or submit to the Store before this approval.

The proposed HTML pages carry a visible `PROPOSED — NOT ADOPTED` banner.
