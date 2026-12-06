# Owner handover

Short checklist for the actions only the owner can complete. Stop when a real
Partner Center value or legal decision is required. The agent has not created an
account, reserved a name, submitted a package or published a binary.

## 1. Partner Center account and reservation

- [ ] Sign in to Partner Center with the owner's Microsoft account.
- [ ] Complete account verification, legal/tax details and payout settings if
      required for a free app.
- [ ] Reserve the product name **WhatBar** (or a legally cleared alternative).
- [ ] If the name is unavailable, stop and choose the replacement before any
      package or listing work.
- [ ] Copy the real values from **Product management → Product identity**:
      identity name, publisher, publisher display name, Store ID and package
      family name later.

Record the values in `PARTNER-CENTER-IDENTITY.md`; do not paste account secrets.

## 2. Legal and policy review

- [ ] Review the unofficial WhatsApp/ZapFast integration and account-risk
      disclosure with the owner/legal reviewer.
- [ ] Confirm the current green speech-bubble mark is sufficiently distinct
      from WhatsApp/Meta trademarks, or replace it before submission.
- [ ] Confirm the WidBar and Microsoft dependency disclosures.
- [ ] Confirm the privacy policy is accurate for the exact package. Publish it
      at a stable public HTTPS URL.
- [ ] Decide the age-rating questionnaire answers honestly.

## 3. Package identity and build

- [ ] Put the real identity values into `Package.appxmanifest` in a clean
      merged-main worktree; do not commit the Store identity to development.
- [ ] Build the x64 `.msixupload` using `PACKAGING-X64.md`.
- [ ] Verify identity, `runFullTrust`, dependencies, trimmed payload and file
      count.
- [ ] Do not sign with `CN=WhatBar-Dev`; the Store signs accepted packages.
- [ ] Record the exact package hash and build commit.

## 4. Store listing and submission

- [ ] Paste the listing copy from `LISTING.md`.
- [ ] Keep the WidBar/ZapFast dependency disclosure as the first paragraph.
- [ ] Upload `assets/StoreLogo-300x300.png` and the four screenshots.
- [ ] Add the screenshot captions from `LISTING.md`.
- [ ] Set the privacy policy URL, support URL, category, pricing and markets.
- [ ] Complete the age-rating questionnaire.
- [ ] Paste the certification notes from `CERTIFICATION-NOTES.md`.
- [ ] Add the `runFullTrust` justification from `RUNFULLTRUST.md`.
- [ ] Submit only after reviewing the package and listing.

## 5. Certification

- [ ] Use the account-free demo as the primary review path.
- [ ] Provide a dedicated test account only if Microsoft requires live testing;
      never provide the owner's primary account.
- [ ] Respond to certification findings with facts, not claims of guaranteed
      acceptance.
- [ ] After certification, install the Store-signed package on a disposable
      device and repeat the standalone, demo and WidBar checks.
- [ ] Do not claim certification until Microsoft issues the result.

## 6. Backend release (separate from Store)

- [ ] Review the private release candidate from merged `main`.
- [ ] Verify the exact qualified ZapFast 0.21.3 binary and corresponding-source
      material; do not rebuild the unchanged Rust backend.
- [ ] Verify the new installer CLI and backend setup utility are built from
      merged `main`, not reused from R1.
- [ ] Keep the backend and setup utility unsigned and clearly disclosed.
- [ ] Enable/verify GitHub artifact attestation and immutable-release settings
      before publishing.
- [ ] Publish only after a separate owner approval; the agent did not publish.

## Stop conditions

Stop and ask the owner if:

- a real identity value, Store ID, package family name or Publisher ID is
  needed;
- the name reservation or trademark review is unresolved;
- the privacy policy URL is not live;
- WACK or Store certification requests a tool/runtime that is unavailable;
- a package identity or publisher mismatch appears;
- publishing binaries or accepting a new legal obligation is required.
