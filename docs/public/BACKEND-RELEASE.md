# GitHub backend release and installation

Status: release design. The compatible ZapFast backend is unsigned and is not
published yet.

## Runtime prerequisite

The setup and CLI are framework-dependent .NET 10 applications. Install the
official **Microsoft .NET 10 Desktop Runtime 10.0.x (x64)** first:

<https://dotnet.microsoft.com/download/dotnet/10.0>

The runtime is not included in the backend ZIP and is not distributed by
WhatBar. If it is missing, the apphost shows the standard "You must install
.NET" message and the Microsoft download link. Framework-dependent deployment
does not eliminate Microsoft's terms for the apphost or any other Microsoft
component.

The current candidate is `WhatBar-Backend-0.21.3-m7f-f.zip` (33,848,831 bytes,
SHA-256 `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D`).
The GitHub Release is prepared as a draft only and has not been published.

Offline qualification: backend-only install, update, uninstall, running-client
refusal and packaged discovery were exercised in `DevTest-Win11` with the
accepted ZapFast 0.21.3 binary. Nothing was published. See
[`../audits/m7e-d-qualification.md`](../audits/m7e-d-qualification.md).

Corrective qualification: backend-only journal recovery, component-isolated
recovery refusal, action-set validation and explicit journal-clear
confirmation are recorded in
[`../audits/m7e-d-r1-corrections.md`](../audits/m7e-d-r1-corrections.md). The
setup utility was exercised at 125% scale through the actual GUI.

## What is distributed

The primary ordinary-user download is the complete backend ZIP:

```text
WhatBar-Backend-0.21.3-m7f-f.zip
  WhatBar-Backend-Setup.exe     unsigned framework-dependent setup utility
  WhatBar-Installer.exe         unsigned framework-dependent CLI
  ZapFast-0.21.3-whatbar-compat/
    zapfast.exe
    whatbar-payload.json        schema 2
    whatbar-build.json          source, patch series, toolchain, binary hash
  SHA256SUMS.txt
  THIRD-PARTY-NOTICES.md
  licenses/
  SBOM/
  corresponding-source/
  docs/
```

The ZIP carries the exact ZapFast 0.21.3 payload, notices, SBOM and
corresponding-source material. It does not contain the WhatBar Store package,
the .NET runtime, or any Microsoft runtime binaries. The release does not
modify the Store widget.

Advanced users may also find the setup/CLI as individual GitHub Release assets,
but the full ZIP is the recommended download because it keeps the adjacent
payload folder and notices together.

## Build provenance

- Reconstruct from the pinned upstream tag and the public seven-patch series.
- Build on GitHub-hosted Windows runners with the pinned Rust toolchain.
- Run the Rust regressions and fail-closed reconstruction checks.
- Generate the schema-2 payload manifest and build provenance from the exact
  binary.
- Generate the CycloneDX SBOM and checksums.
- Keep the corresponding-source kit inside the release ZIP.
- Do not claim an attestation unless one covers the exact released hash.

Useful references:

- [About releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)
- [Immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases)
- [Artifact attestations](https://docs.github.com/en/actions/security-for-github-actions/using-artifact-attestations/using-artifact-attestations-to-establish-provenance-for-builds)

## Verification

Users should verify the downloaded ZIP before running anything:

```powershell
Get-FileHash .\WhatBar-Backend-0.21.3-m7f-f.zip -Algorithm SHA256
```

Compare with the release record and the ZIP's internal `SHA256SUMS.txt`. The
current release candidate has no GitHub artifact attestation. Do not claim that
one exists. A checksum is not Authenticode and does not create a Windows
publisher identity.

## Artifact attestation

**No attestation has been issued for the M7F-F backend ZIP or its setup/CLI.**
Do not describe those exact files as attested. A checksum in the release record
or inside the ZIP is not an attestation.

A future attestation would have to run on the exact frozen source commit and
cover the exact released hashes. It would not be Authenticode or a Windows
publisher identity. The manual workflow at
`.github/workflows/backend-release-attest.yml` is not approval to dispatch it;
publication and attestation remain separate owner decisions.

## Unsigned status

The backend and the setup utility are unsigned. Windows may show:

- "Windows protected your PC" / unknown publisher;
- a SmartScreen prompt requiring the user to choose **Run anyway**;
- a Smart App Control block on systems where unsigned files are not permitted.

This is expected. Do not instruct users to disable SmartScreen, Smart App
Control, certificate validation or execution policy. Do not ask them to install
a self-signed root certificate. Users who cannot run unsigned software should
build from source or wait for a future distribution decision.

## Installation

1. Install the official **Microsoft .NET 10 Desktop Runtime 10.0.x (x64)**:
   <https://dotnet.microsoft.com/download/dotnet/10.0>.
2. Download `WhatBar-Backend-0.21.3-m7f-f.zip` from the GitHub Release.
3. Verify the ZIP SHA-256 against the release record.
4. Extract the ZIP.
5. Run `WhatBar-Backend-Setup.exe` from the extracted folder. It auto-detects
   the adjacent `ZapFast-0.21.3-whatbar-compat` folder.
6. Review the read-only plan.
7. Close ZapFast if it is running.
8. If an existing WhatsApp profile is detected, provide the verified recovery
   plan required by the installer.
9. Choose **Install** or **Update** only after reviewing the plan.
10. Start ZapFast with the WhatBar bridge when ready. The installer never starts
    it.

Future bundles carry `WhatBar-Backend-Setup.exe` next to
`WhatBar-Installer.exe`. The journaled backend operation installs, replaces or
removes the setup app inside `%LOCALAPPDATA%\Programs\WhatBar`; the setup app
never copies itself into the user profile at launch. A failed operation
preserves the previous setup executable, and an uninstall removes it with the
backend helper.

The setup utility writes the backend under
`%LOCALAPPDATA%\Programs\WhatBar\ZapFast` and can create the WhatBar-owned
startup entry. It never deletes or moves the WhatsApp account, session, archive
or settings directories.

## Update

- The Store widget updates independently through Microsoft Store.
- The backend updates manually through a new GitHub Release and the setup
  utility.
- The setup utility refuses downgrades and preserves the profile.
- Automated bundles derive `supported_widget_versions` from
  `config/store-compatibility.json`, which keeps both the published 1.0.1.0 and
  the proposed 1.1.0.0 Store widget compatible.
- The widget shows a missing/outdated backend state with a link to the setup
  documentation.
- Do not download and execute an update automatically from the widget.

## Uninstall

- `uninstall --zapfast` removes the backend program files and the WhatBar-owned
  startup entry. It keeps the Store widget and the WhatsApp profile.
- Uninstalling the Store widget keeps the backend and profile.
- Remove both separately only when the user intends to remove the product.

## MPL and corresponding source

The compatible backend links MPL-2.0 components, including the Symphonia family
and `option-ext`. Keep the exact `.crate` archives, SHA-256 manifest and
corresponding-source instructions available for at least the period required
by the MPL, and state on each release page how recipients can obtain them. A
public repository link is helpful but is not a substitute for the required
offer.
