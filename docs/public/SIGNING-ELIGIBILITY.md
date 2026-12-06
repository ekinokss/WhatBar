# Distribution and signing decision

Status: current distribution decision after M7E-C/M7E-D review. This document
supersedes the earlier SignPath inquiry draft.

## Decision

WhatBar uses two independent distribution channels:

| Component | Channel | Signing |
| --- | --- | --- |
| WhatBar widget (MSIX) | Microsoft Store | Microsoft Store re-signs the package after certification |
| Compatible ZapFast backend | GitHub Releases | Unsigned; integrity and build provenance only |

The project does not purchase a code-signing certificate, does not use
SignPath, and does not maintain a separate ZapFast fork. The public pinned
patch kit remains the source of truth for the compatible backend.

No public Store listing, GitHub Release or catalog entry exists yet. The
development publisher `CN=WhatBar-Dev` remains unchanged until the owner
provides real Partner Center identity values.

## Corrected reading of Microsoft Store policy

### 10.1.6 is not a blanket ban on external services

Microsoft Store policy 10.1.6 appears under the *standalone digital storefronts*
policy and is scoped to products whose primary purpose is enabling acquisition
of digital goods. It is not a general prohibition on every product that
displays data from an external service. It should not be presented as a direct
prohibition on WhatBar.

This does not remove the underlying risk. Microsoft can still assess whether
WhatBar accurately represents its relationship to WhatsApp, Meta and ZapFast,
whether it complies with applicable third-party terms, and whether it is a
useful, testable product. The outcome of Store certification is not guaranteed.

### 10.2.4 permits disclosed external dependencies

Store policy 10.2.4 allows a product to depend on non-integrated software to
deliver its primary functionality **if the dependency is disclosed at the
beginning of the Store description**. WhatBar therefore discloses, first:

- WidBar from the Microsoft Store is required.
- The separate ZapFast compatibility backend from GitHub Releases is required
  for live data.
- A built-in demo mode is available without an account or backend.

The Store package cannot declare WidBar or ZapFast as MSIX package
dependencies; MSIX package dependencies are limited to framework/resource
packages. The app detects them at runtime and guides the user.

### Remaining genuine risks

The correction above does not make Store acceptance automatic. The remaining
risks are:

- **Unofficial WhatsApp integration.** WhatsApp states that it does not support
  unofficial apps. Microsoft may still reject the product or require changes.
- **Privacy.** WhatBar displays message previews, conversation names and unread
  counts obtained from a local ZapFast bridge. A Store privacy policy is
  required.
- **Intellectual property.** WhatsApp, Meta, WidBar and ZapFast names and marks
  must not be used in a way that implies affiliation or endorsement.
- **Product testability.** The app must be testable without a real WhatsApp
  account. The account-free demo is the intended review path, but Microsoft is
  not obliged to accept demo-only evidence.
- **Restricted capability approval.** The package uses `runFullTrust`; the
  Store submission must justify it.
- **Backend trust.** The GitHub backend is unsigned. SmartScreen and Smart App
  Control may warn or block it. Checksums and GitHub attestations are not
  Authenticode.

## Corrected bridge description

The bridge is not wholly read-only.

- Snapshot delivery is read-only: WhatBar receives a bounded, authenticated
  snapshot over a user-local named pipe.
- WhatBar does not create a WhatsApp session, log in, pair a device, send
  messages or read the ZapFast archive directly.
- Two explicit, user-initiated authenticated commands exist:
  - exact-chat navigation in ZapFast when the user clicks a conversation row;
  - account-wide mark-all-read when the user explicitly activates and confirms
    that control.
- The backend remains the authority for both commands.

Documentation and release material must not describe the complete bridge as
read-only. The authenticated command boundary and the user-click requirement
are part of the privacy and account-safety story.

## Verification and trust claims

- Store-installed WhatBar is signed by Microsoft. Users should not see
  SmartScreen warnings for the Store package.
- The GitHub backend and backend setup utility are unsigned. Users may see
  "Windows protected your PC"; Smart App Control may block them.
- SHA-256 checksums and GitHub artifact attestations provide integrity and
  build provenance. They do not provide a publicly trusted Authenticode
  publisher identity.
- Never instruct users to disable SmartScreen, Smart App Control, certificate
  validation or execution policy, and never ask them to install a self-signed
  root certificate.

See [`HYBRID-DISTRIBUTION.md`](HYBRID-DISTRIBUTION.md),
[`STORE-SUBMISSION.md`](STORE-SUBMISSION.md) and
[`BACKEND-RELEASE.md`](BACKEND-RELEASE.md).
