# WhatBar backend 0.21.3 - release notes (historical M7E-E candidate)

> **Historical candidate.** The current backend release candidate is the
> framework-dependent M7F-F ZIP documented in
> [`RELEASE-NOTES-0.21.3.md`](RELEASE-NOTES-0.21.3.md). This M7E-E
> self-contained candidate is not the current download.

Status: **historical unpublished unsigned release candidate.** Not a public
release.

## Recommended download

For ordinary users, download the single full ZIP:

`WhatBar-Backend-0.21.3-m7e-e-rc.zip`

Verify its SHA-256 against the release asset list, extract it, and run
`WhatBar-Backend-Setup.exe`. The setup utility auto-detects the adjacent
`ZapFast-0.21.3-whatbar-compat` folder. Advanced users can use the individual
setup, CLI, payload, SBOM and corresponding-source assets.

## What this is

The backend-only portion of WhatBar: the compatible ZapFast 0.21.3 payload, a
backend-only graphical setup utility and a CLI recovery utility. The Microsoft
Store widget is separate; this release does not contain, install, register,
update or uninstall the Store widget.

## Backend identity

The exact qualified ZapFast 0.21.3 binary is reused; the unchanged Rust backend
was not rebuilt.

- `zapfast.exe` SHA-256:
  `9CB2A6D2396D5E915B7D0AFB9030277A4ABF87C0FB9B0F079396EEEE74515724`
- Payload manifest SHA-256:
  `1DD271FECB08321B1C4AA0E89CBDF1DAF0DCFC158108B5D40F739D035119EDEF`
- Payload tree SHA-256:
  `F90F59DF784353E633AD517B31989FE3F4FAF3CEAFA6C7FBB68BE92A8CBD6242`
- Upstream: `crmne/zapfast` `v0.21.3`,
  `a6f0f624a4a82dbdc5b0b08e721794fbe943348a`

## Installer changes

- New backend setup and CLI binaries built from accepted main after PR #5.
- Backend-only recovery uses one journal snapshot for description, identity,
  status, parsed authorization and fingerprint.
- Resume and clear remain bound to the exact reviewed journal.
- Completed journals no longer block a new backend-only operation; interrupted
  combined journals still require the original combined installer.
- No Rust rebuild and no change to the qualified backend binary.

## Verify before running

```powershell
Get-FileHash .\WhatBar-Backend-0.21.3-m7e-e-rc.zip -Algorithm SHA256
Get-FileHash .\WhatBar-Backend-Setup.exe -Algorithm SHA256
Get-FileHash .\WhatBar-Installer.exe -Algorithm SHA256
Get-FileHash .\ZapFast-0.21.3-whatbar-compat\zapfast.exe -Algorithm SHA256
```

Compare with the release asset list and `SHA256SUMS.txt`. A SHA-256 checksum is
not a publisher signature.

**No attestation has been issued for this candidate.** Do not claim that these
exact files are attested. If a future build is attested, verify only the exact
artifact hash covered by that attestation; a rebuilt installer or reassembled
ZIP is a different artifact.

## Unsigned

The backend, setup utility and CLI are unsigned. Windows may show an
unknown-publisher or SmartScreen warning, and Smart App Control may block them.
Do not disable SmartScreen, Smart App Control, certificate validation or
execution policy, and do not install a self-signed root certificate.

## Store widget

The WhatBar widget is distributed separately through the Microsoft Store under
Store ID `9NFQV9LL7GX1`. The backend release does not install or update it. A
Store-identity package has been prepared; Store submission is a separate owner
action.

## Corresponding source and MPL

The binary links MPL-2.0 components. The release includes the exact patch kit,
upstream lock, `Cargo.lock`, source manifests, reconstruction instructions and
the 12 linked MPL `.crate` archives under `corresponding-source/`. Keep this
material available for the MPL retention period and state on the release page
how recipients can obtain it.

WhatBar-owned source is MIT. The exact public commit and source manifest are in
`corresponding-source/WhatBar/`.

## Unofficial integration

WhatBar is not affiliated with, endorsed by or supported by WhatsApp, Meta,
ZapFast or WidBar. ZapFast uses an unofficial WhatsApp client. Account
enforcement is external and opaque; WhatBar cannot guarantee that an account
will not be limited or banned. Use only an account you are willing to test.
