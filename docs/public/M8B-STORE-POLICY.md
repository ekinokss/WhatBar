# M8B Store policy review: external backend installation

Date: 2026-12-09
Store policies reviewed: Microsoft Store Policies version 7.20 (published
2026-09-15, effective 2026-10-22).

## Decision

The Store app is the onboarding and status surface, not the backend installer.
Its "Install compatible ZapFast", "Migrate", "Update" and "Resume" actions open
the official GitHub release page or an already-installed WhatBar setup app. The
Store app does **not** download, extract or execute the unsigned backend or its
setup utility itself. The separately distributed WhatBar setup app performs the
authenticated download, digest/attestation verification, recovery preparation
and installation.

This keeps the Store app within a disclosed dependency model and avoids
bypassing the platform's executable-trust controls. If the user has not
installed the setup app yet, the Store app explains the one-time browser
handoff and never silently runs an unknown downloaded file.

## Relevant policies

- **10.2.2 Dynamic code:** a product must not extend its described
  functionality through dynamic inclusion of code. The backend is described
  Store-app-adjacent functionality, but it is a separate product with its own
  installer. Keeping the Store app out of the download/execute path avoids
  turning the Store app into a dynamic executable loader.
- **10.2.3 Secondary software:** a product must not offer to install secondary
  software that is not developed by the publisher and does not enhance the
  product. The compatible backend is developed by the same publisher and
  enhances WhatBar, but it remains separately distributed and is disclosed.
- **10.2.4 Non-integrated dependencies:** a product may depend on non-integrated
  software to deliver its primary functionality if the dependency is disclosed
  at the beginning of the Store description. The Store listing and terms must
  disclose the separate unsigned backend and the unofficial WhatsApp client
  risk.
- **10.2.9 External installer URL:** this optional mechanism requires an MSI or
  EXE installer, a code-signing certificate chaining to the Microsoft Trusted
  Root Program, a versioned URL submitted in Partner Center, a silent install
  and no downloader stub. The WhatBar backend and setup app are unsigned, so
  they are **not eligible** for 10.2.9. Do not submit an unsigned URL as if it
  were compliant.
- **10.4.1/10.4.2:** missing dependencies and unsupported runtime states must be
  detected at launch and explained. The onboarding window shows .NET 10 Desktop
  Runtime and Visual C++ x64 prerequisites with official Microsoft links and
  automatically refreshes.
- **10.2 Security / 10.5 Privacy:** the app must not disable SmartScreen, Smart
  App Control or certificate validation, and must disclose its data practices.
  The release metadata check is read-only; no account or conversation data is
  sent.

## User-facing wording

- The Store description must begin by disclosing that WhatBar requires a
  separately downloaded, unsigned compatible ZapFast backend and that ZapFast
  uses an unofficial WhatsApp client.
- The onboarding window states: the backend and setup app are unsigned; Windows
  may warn; Smart App Control may block them; WhatBar does not bypass those
  controls.
- A GitHub build attestation is described as build provenance for the exact
  artifact, never as an Authenticode publisher signature.
- The app never claims that opening the release page installs or endorses the
  backend.

## Material privacy/terms changes

- The onboarding window now performs a read-only GitHub release metadata request
  when it opens or regains focus. It sends standard HTTPS request data only.
- The external setup app downloads the selected backend release, verifies its
  digest and attestation, reads local installation/profile metadata for the
  recovery backup, and writes a local setup log.
- The privacy policy and application terms were updated accordingly. The Store
  app still has no telemetry, analytics or project-operated account.

## If Microsoft later requires the 10.2.9 path

A future signed installer could be submitted under 10.2.9 with a versioned URL
and silent install. That requires a code-signing certificate and a separate
owner decision. It is not part of M8B and the current unsigned backend must not
be presented as compliant with that path.
