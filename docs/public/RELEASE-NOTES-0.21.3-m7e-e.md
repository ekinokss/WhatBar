# WhatBar backend 0.21.3 — M7E-E release notes

Status: private, unsigned release candidate. Not published.

## What this is

The backend-only portion of WhatBar: the compatible ZapFast 0.21.3 payload, a
new backend-only graphical setup utility and a new CLI recovery utility, built
from merged `main` after PR #5.

The Microsoft Store widget is separate. This release does not contain, install,
register, update or uninstall the Store widget.

## Backend identity

The exact qualified ZapFast 0.21.3 binary is reused; the unchanged Rust backend
was not rebuilt. `zapfast.exe` SHA-256:
`9CB2A6D2396D5E915B7D0AFB9030277A4ABF87C0FB9B0F079396EEEE74515724`.
Payload tree SHA-256:
`F90F59DF784353E633AD517B31989FE3F4FAF3CEAFA6C7FBB68BE92A8CBD6242`.

## Installer changes from the previous candidate

- New backend setup and CLI binaries built from the merged corrective source.
- Backend-only recovery uses one journal snapshot for description, identity,
  status, parsed authorization and fingerprint.
- Resume and clear remain bound to the exact reviewed journal.
- Completed journals no longer block a new backend-only operation; interrupted
  combined journals still require the original combined installer.
- No Rust rebuild and no change to the qualified backend binary.

## Verification

- `WhatBar.InstallerProbe`: PASS, 77/77 locally and in the hosted log.
- `WhatBar.BridgeProbe selftest`: PASS.
- Hosted `whatbar-package` and `pinned-zapfast-reconstruction`: PASS on the
  final PR head before merge.
- Build isolation preflight: PASS.

## Unsigned

The backend, setup utility and CLI are unsigned. Windows may show an
unknown-publisher or SmartScreen warning, and Smart App Control may block them.
Do not disable security controls or install a self-signed root.

## Store widget

The Store-candidate MSIX is built separately from the same merged tree with the
development identity. It is not a Store submission package; the real Partner
Center identity is still required.
