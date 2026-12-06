# GitHub backend release and installation

Status: release design. The compatible ZapFast backend is unsigned and is not
published yet.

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

Each backend release contains:

```text
ZapFast-<version>-whatbar-compat.zip
  zapfast.exe
  whatbar-payload.json          schema 2
  whatbar-build.json            source, patch series, toolchain, binary hash
  SHA256SUMS.txt
  THIRD-PARTY-NOTICES.md
  LICENSE
  README.md

WhatBar-Backend-Setup.exe       unsigned setup utility
SBOM/
  zapfast-<version>-windows-x64.cdx.json
corresponding-source/
  upstream.lock
  patch-set.json
  patches/
  Cargo.lock
  reconstruct.ps1
  MPL crates and MANIFEST.json
```

The release does not contain the WhatBar Store package and does not modify the
Store widget.

## Build provenance

- Reconstruct from the pinned upstream tag and the public seven-patch series.
- Build on GitHub-hosted Windows runners with the pinned Rust toolchain.
- Run the Rust regressions and fail-closed reconstruction checks.
- Generate the schema-2 payload manifest and build provenance from the exact
  binary.
- Generate the CycloneDX SBOM and checksums.
- Publish an immutable GitHub Release with an artifact attestation.
- Keep the corresponding-source kit attached to the release.

Useful references:

- [About releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)
- [Immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases)
- [Artifact attestations](https://docs.github.com/en/actions/security-for-github-actions/using-artifact-attestations/using-artifact-attestations-to-establish-provenance-for-builds)

## Verification

Users should verify the downloaded ZIP and the setup utility before running
them:

```powershell
Get-FileHash .\ZapFast-<version>-whatbar-compat.zip -Algorithm SHA256
Get-FileHash .\WhatBar-Backend-Setup.exe -Algorithm SHA256
```

Compare with the release's `SHA256SUMS.txt` and the checksum in the release
notes. If, and only if, the release publishes a GitHub attestation for that
exact artifact hash, verify it against the repository:

```powershell
gh attestation verify .\ZapFast-<version>-whatbar-compat.zip -R ekinokss/WhatBar
```

Attestations prove that GitHub Actions produced the artifact from the recorded
workflow and source. They cover only the exact subject digest recorded in the
attestation; a rebuilt installer or reassembled ZIP is a different artifact and
is not covered. They are **not** Authenticode and do not create a Windows
publisher identity.

## GitHub artifact attestation preparation

A manual-only workflow is prepared at
`.github/workflows/backend-release-attest.yml`. It builds and attests the
source-built setup/CLI and uploads them as a short-retention repository Actions
artifact for owner assembly. On a public repository, Actions artifacts are
publicly downloadable. The workflow requires explicit publication approval and
must not be dispatched before that approval. It does not create a release or
rebuild ZapFast.

No attestation has been issued for the archived M7E-E candidate. Do not describe
its exact files as attested until a workflow run produces attestations for those
exact hashes.

Before publishing, a release workflow must run on the exact frozen source
commit and declare `id-token: write` and `attestations: write`. Build the setup
utility, CLI and full release ZIP from that commit, then attest the exact
subjects:

```yaml
- name: Attest release candidate
  uses: actions/attest-build-provenance@v2
  with:
    subject-path: |
      release/WhatBar-Backend-Setup.exe
      release/WhatBar-Installer.exe
      release/WhatBar-Backend-<version>-rc.zip
```

The full ZIP must carry the exact ZapFast payload, manifests, SBOMs, notices
and corresponding-source kit. The ZapFast binary is the accepted qualified
artifact; its provenance is the pinned source/patch manifest and binary hash,
not a new Rust build.

After publication, verify each subject:

```powershell
gh attestation verify .\WhatBar-Backend-Setup.exe -R ekinokss/WhatBar
gh attestation verify .\WhatBar-Backend-<version>-rc.zip -R ekinokss/WhatBar
```

An attestation is provenance, not Authenticode or a Windows publisher identity.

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

1. Download the release ZIP and the setup utility from the same GitHub Release.
2. Verify the SHA-256 values.
3. Extract the ZIP.
4. Run `WhatBar-Backend-Setup.exe`.
5. Review the read-only plan.
6. Close ZapFast if it is running.
7. If an existing WhatsApp profile is detected, provide the verified recovery
   plan required by the installer.
8. Choose **Install** or **Update** only after reviewing the plan.
9. Start ZapFast with the WhatBar bridge when ready. The installer never starts
   it.

The setup utility writes the backend under
`%LOCALAPPDATA%\Programs\WhatBar\ZapFast` and can create the WhatBar-owned
startup entry. It never deletes or moves the WhatsApp account, session, archive
or settings directories.

## Update

- The Store widget updates independently through Microsoft Store.
- The backend updates manually through a new GitHub Release and the setup
  utility.
- The setup utility refuses downgrades and preserves the profile.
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
