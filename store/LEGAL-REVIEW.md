# Outstanding legal, trademark, redistribution and privacy review

Status: review items, not legal advice. No clearance is claimed.

## Trademark and naming

- WhatsApp and Meta are third-party trademarks. The listing uses **WhatsApp**
  only descriptively to identify the service the user connects through ZapFast.
  It does not use a WhatsApp or Meta logo in the listing art.
- The product is named **WhatBar**, and the Store publisher is **ekinoks**. The
  listing must not imply affiliation, endorsement or sponsorship by WhatsApp,
  Meta, ZapFast or WidBar.
- The green speech-bubble icon is project artwork, but it could be perceived as
  similar to WhatsApp/Meta marks. The M7F-B visual review found a material
  resemblance in colour and motif; see `ICON-REVIEW.md`. The owner should obtain
  a trademark distinctness review or replace the mark before submission if
  advised. No legal clearance is claimed.
- WidBar and ZapFast names are used descriptively for dependency disclosure.
  Do not use their logos or imply endorsement.

## Redistribution

- The Store widget is distributed by Microsoft Store and re-signed by Microsoft
  after certification. The project does not apply the development certificate.
- The compatible ZapFast backend and its setup/CLI utilities are distributed
  separately and remain **unsigned**. The listing and release notes disclose
  this and do not describe checksums or GitHub attestations as Authenticode.
- The backend links MPL-2.0 components. The release candidate includes the
  corresponding-source kit and the 12 MPL `.crate` archives. Keep them available
  for the MPL retention period and state how recipients can obtain them.
- Microsoft Windows App SDK, Windows App Runtime, VCLibs, WebView2 and .NET
  runtime files retain their own terms. The package includes notices/license
  texts; this is not a legal clearance.
- No public binary release is approved by this preparation.

## Privacy

- WhatBar displays conversation names, previews, unread counts and call state
  from the local ZapFast bridge. This is personal data even though it stays
  local. The privacy policy must remain accurate and publicly reachable.
- WhatBar has no telemetry and does not transmit conversation data to the
  project. The only network activity is the user's ZapFast/WhatsApp connection.
- Settings, pins and diagnostic logs are local. The standalone lifecycle log
  contains launch/refresh phase markers and, on failure, exception text that may
  include local paths or technical diagnostics; it does not intentionally
  contain message content, names, identifiers, tokens or raw payloads.
- The Store privacy URL is not live yet. Do not submit until the public HTTPS
  page is verified.
- The app may display user-generated message content. Complete the age-rating
  and content questionnaires honestly; do not claim a rating or certification
  result that Microsoft has not issued.

## Store policy and certification

- The WidBar/ZapFast dependency disclosure is the first paragraph of the full
  description. Do not bury it.
- `runFullTrust` is the only restricted capability. The justification explains
  the packaged desktop host, WidBar AppExtension/COM integration and user-local
  named pipe. Approval is not guaranteed.
- The product depends on a separately distributed unsigned backend. Reviewers
  may be unable to test live functionality; the account-free demo is provided.
- Microsoft may reject the product for the unofficial integration, dependency
  model, trademark presentation, privacy presentation or testability.
- WACK was not available in the offline environment. No Store certification has
  been run.

## Open decisions

- [ ] Trademark distinctness review or icon replacement.
- [ ] Final legal review of the unofficial integration and account-risk wording.
- [ ] Publish and verify the privacy-policy URL.
- [ ] Complete the age-rating questionnaire.
- [ ] Owner approves the unsigned backend distribution separately.
