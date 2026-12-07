# Outstanding legal, trademark, redistribution and privacy review

Status: review items, not legal advice. No clearance is claimed.

## Trademark and naming

- WhatsApp and Meta are third-party trademarks. The listing uses **WhatsApp**
  only descriptively to identify the service the user connects through ZapFast.
  It does not use a WhatsApp or Meta logo in the listing art.
- The product is named **WhatBar**, and the Store publisher is **ekinoks**. The
  listing must not imply affiliation, endorsement or sponsorship by WhatsApp,
  Meta, ZapFast or WidBar.
- The M7F-C identity is an original blue/teal rounded square with a white W and
  an amber unread dot. It has no speech bubble, handset, WhatsApp/Meta green or
  third-party artwork. The visual review found no material resemblance; see
  `ICON-REVIEW.md`. Trademark clearance is still not claimed, and the owner
  should obtain advice before submission if advised.
- WidBar and ZapFast names are used descriptively for dependency disclosure.
  Do not use their logos or imply endorsement.

## Redistribution

- The Store widget is distributed by Microsoft Store and re-signed by Microsoft
  after certification. The project does not apply the development certificate.
- The final M7F-G net10 MSIX (version 1.0.1.0) carries the accepted M7F-F
  application payload and embeds the WhatBar MIT license,
  `THIRD-PARTY-NOTICES.md`, the exact dependency license texts under
  `Licenses/`, the corrected 25-component release SBOM and a local
  `Licenses/notices.html`. The standalone window has a **Licenses** action that
  opens the bundled page. The package adds the Microsoft Windows SDK license for
  `Microsoft.Windows.SDK.NET.dll`/`WinRT.Runtime.dll` and the .NET 10.0.15 MIT
  attribution; the earlier M7F-C and M7F-F 1.0.0.0 packages are superseded for
  submission.
- The compatible ZapFast backend and its setup/CLI utilities are distributed
  separately and remain **unsigned**. The listing, window and release notes
  disclose this. Checksums are the primary integrity guidance; a GitHub
  attestation is mentioned only conditionally, when it covers the exact
  artifact hash. Neither is Authenticode or a verified publisher identity.
- The M7F-F backend setup/CLI are framework-dependent .NET 10 apphosts. They do
  not redistribute `coreclr.dll`, `hostfxr.dll`, `hostpolicy.dll`, the WPF
  native files or the Windows SDK projections, so the backend ZIP carries no
  Microsoft runtime binary. The official .NET 10 Desktop Runtime is a
  separately installed Microsoft-licensed prerequisite. Framework dependence
  reduces the backend's redistribution footprint but is not a legal clearance
  and does not remove Microsoft's terms for the apphost or any other Microsoft
  component.
- The backend links MPL-2.0 components. MPL 2.0 section 3.2 requires the
  corresponding source to be made available while the executable is
  distributed, and section 3.4 requires notices to be retained. The license text does not impose a fixed
  retention period. The release candidate includes the source kit, crate
  archives and instructions; keep them available for as long as the binary is
  distributed and state how recipients can obtain them.
- Microsoft Windows App SDK, Windows App Runtime, VCLibs, WebView2 and .NET
  runtime files retain their own terms. The package includes the exact license
  and notice texts, but **notices alone do not establish redistribution
  rights**. The Microsoft redistributable-code terms require the application to
  add significant primary functionality, to be licensed to end users under
  terms at least as protective as Microsoft's, and to carry an indemnity for
  Microsoft. WhatBar currently ships under MIT with no separate end-user
  licence or indemnity flow. This is an **unresolved restriction** for the
  owner/legal review; do not claim it is cleared.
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
- The Store privacy URL is live and verified over HTTPS at
  `https://ekinokss.github.io/WhatBar/privacy/` from `main` / `/docs`. Keep it
  available for as long as the Store listing is live.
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
- The package build emits non-fatal PRI249 warnings because license filenames
  contain numeric/hyphenated tokens that MakePri treats as qualifiers. The files
  are present and readable in the MSIX; this is recorded for transparency, not
  presented as a certification result.

## Open decisions

- [ ] Owner/legal review of the replacement mark and descriptive names.
- [ ] Owner/legal decision on the Microsoft end-user terms and indemnity gap.
- [ ] Final legal review of the unofficial integration and account-risk wording.
- [x] Publish and verify the privacy-policy URL.
- [ ] Complete the age-rating questionnaire.
- [ ] Owner approves the unsigned backend distribution separately.
