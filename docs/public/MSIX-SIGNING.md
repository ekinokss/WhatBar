# MSIX signing and distribution

**Status:** planning only. The current build is unsigned and is not a public
release.

WhatBar retains the package identity `WhatBar.Widget` and plugin identity
`com.ekin.whatbar` to preserve WidBar integration and existing settings. No
settings migration is introduced for public preparation.

## Signing

A publicly distributed MSIX must be signed with a certificate whose subject
matches the package publisher (`CN=...`). The current development publisher
`CN=WhatBar-Dev` is suitable only for local development.

- Do not purchase a certificate as part of this repository's build.
- Do not instruct users to disable certificate validation, install a
  trusted-root workaround, weaken Windows security policy or bypass SmartScreen.
- Use a standard code-signing certificate and timestamp the package with a
  trusted timestamp service.
- Keep the private key outside the repository and CI artifact cache.
- Verify the signature and publisher before installation.

The public release process must document the actual certificate subject once a
certificate is obtained. Until then, the project should not claim a signed
release or a trusted publisher identity.

## Distribution

The intended distribution is a GitHub Release containing the signed MSIX, its
symbols (optional), checksums and release notes. Windows App Runtime and VCLibs
are declared framework dependencies; the release must either include the
required Microsoft redistributable packages or clearly document installation of
the supported Microsoft runtime.

Do not bundle a ZapFast binary inside the WhatBar MSIX. ZapFast remains a
separate artifact with its own upstream and compatibility provenance. Do not
publish an unsigned package as a stable release.

## Versioning and rollback

- Use the MSIX version field consistently and keep the package family name
  stable.
- Preserve the previous signed package for rollback.
- Rollback is package re-registration plus the existing host data; it does not
  restore the WhatsApp account database or restart Windows.
- Document the supported WidBar version and the compatible ZapFast source/build
  for each release.

## Remaining work

A certificate, publisher identity, release signing and public verification
remain owner decisions. This repository does not create or trust any
certificate.
