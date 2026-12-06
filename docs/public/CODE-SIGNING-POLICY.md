# Code signing policy

Status: current distribution decision. No paid certificate is used.

## WhatBar widget

WhatBar is distributed as an MSIX package through the Microsoft Store. Microsoft
re-signs the package after certification with a Microsoft certificate. The
project does not maintain its own code-signing certificate for the Store
package, and the Store package is never distributed unsigned from this
repository.

The current development package is unsigned and uses the development publisher
`CN=WhatBar-Dev`. It is for local testing only and is not a public release.

## Compatible ZapFast backend

The compatible ZapFast backend is distributed separately through GitHub
Releases and is **unsigned**. The project does not claim Authenticode, a
trusted publisher identity or SmartScreen trust for it. Windows may show an
unknown-publisher warning, and Smart App Control may block the executable.

Release integrity is provided by:

- SHA-256 checksums;
- a schema-2 payload manifest and build provenance;
- an exact pinned upstream and patch series;
- the corresponding-source kit;
- GitHub artifact attestations and immutable releases where available.

These measures are not interchangeable with a publicly trusted Authenticode
signature. Users should verify the release and understand that the backend is
unsigned before running it.

## What the project will not do

- It will not ask users to disable SmartScreen, Smart App Control, certificate
  validation or execution policy.
- It will not ask users to install a self-signed root certificate as a public
  installation step.
- It will not describe checksums, hashes or GitHub attestations as Authenticode
  signatures or as independently verified publisher identity.
- It will not publish the private release candidate as a stable release without
  the owner's separate approval.

## Verification

- Store package: use Windows **Apps & features** / Store provenance after
  installation.
- Backend: compare the published SHA-256 checksum with the exact downloaded
  file; verify a GitHub attestation only if one covers that exact artifact hash.
- Release notes state the unsigned status and the exact version and source
  identity.
