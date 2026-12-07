# GitHub backend release assets (historical M7E-E)

> **Historical record.** The current backend release candidate is
> `WhatBar-Backend-0.21.3-m7f-f.zip` with SHA-256
> `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D`.
> See [`M7F-G-BACKEND-RELEASE.md`](M7F-G-BACKEND-RELEASE.md) and
> [`docs/public/RELEASE-NOTES-0.21.3.md`](../docs/public/RELEASE-NOTES-0.21.3.md).
> The M7E-E assets below are superseded and are not the current download.

Status: historical unpublished release candidate record. Not published. The
owner must approve public binary distribution separately.

## Proposed GitHub Release

| Field | Value |
| --- | --- |
| Title | **WhatBar Backend 0.21.3** |
| Tag | **backend-v0.21.3** |
| Target | accepted main `d248bf94893cb10f435cbc2bdc2963bac9e5545b` |
| Release state | **not created; awaiting owner approval** |
| Recommended ordinary-user download | **`WhatBar-Backend-0.21.3-m7e-e-rc.zip`** |
| Advanced-user assets | Individual setup, CLI, payload, SBOM and corresponding-source ZIP |

The exact M7E-E unpublished candidate is reused. It was built from accepted main
`d248bf94893cb10f435cbc2bdc2963bac9e5545b` (tree
`2bfa06e68ee44371beabebbb9183ae92e3c2f25e`). The unchanged Rust backend was not
rebuilt; the accepted ZapFast 0.21.3 binary is reused.

## Suggested release assets

Attach these files to the GitHub Release. They are staged in the repository's
Drive backup folder
`Dev-Backups/WhatBar/releases/m7e-e-rc-2026-12-06/github-assets/`.

| Asset | SHA-256 |
| --- | --- |
| `WhatBar-Backend-0.21.3-m7e-e-rc.zip` | `17D9CBA745A8805045378B327CDCB5B3FD6EA2A0219F66601A66CF3B6B954035` |
| `WhatBar-Backend-Setup.exe` | `331A6E5A4AE61D9A6CCA66DADEF2D89255BC8C496978EFBFA9D0A43E50F254D7` |
| `WhatBar-Installer.exe` | `AFB3CB7B52AC1BAE4F636198FBB3BD975A85614482130A4A83630647402CE013` |
| `ZapFast-0.21.3-whatbar-compat.zip` | `CBFD03B55B8B257AAF012D6A18ED3E28F48AC75BAB4B196027AA4ADC5FE2BF47` |
| `WhatBar-0.21.3-m7e-e-corresponding-source.zip` | `00927F267316EE4624EDD0AFE4A434D4BE9659F391B8C96A75B047C43DBE02ED` |
| `whatbar-0.1.0-m7e-e-windows-x64.cdx.json` | `C50FB5A4C0F991E24365787832913F561BC6A3B1BDA448C4C9B3E35E5993761E` |
| `zapfast-0.21.3-windows-x64.cdx.json` | `72315AFCFA17A2358E39A63208B9A140118DD20E2674EB31FC3165702CD4A2EE` |
| `mpl-components.json` | `137939C5FA70CDB4E3A2F40D3B46FCD3A41CD842190EC8689A2C038CF784B8D9` |
| `RELEASE-NOTES.md` | `57DFC8997D4BBFF8BA246E2F7EF7D7CC8C27F4D1723159874FD0BF14A71EF006` |
| `README-RC.md` | `0C1954B2A21EEE40E52CA5EB5CC65E570CB1C3B0D169EF221F0B27736F477834` |
| `RC-MANIFEST.json` | `6107B6E8491E1E26E2D623C71C856608DA178DBEF770CCC7F9B11A8EEBB341EE` |
| `SHA256SUMS.txt` | `C7A32C7D503298C2B48CA3C30D20945A85715440E47207C11328703FC759D1D6` |

The full ZIP contains the same setup, CLI, exact payload, SBOMs, licenses,
notices and corresponding-source kit. It is the recommended single download for
ordinary users: verify, extract, and run the setup utility. The individual setup,
CLI, payload, SBOM and source assets remain available for advanced users and
auditing.

The full ZIP is the exact M7E-E candidate and retains its original internal
candidate notes. The separate `RELEASE-NOTES.md` asset is the current
user-facing release body and should be used for the GitHub Release page.

No GitHub Release has been created, no binary has been uploaded, and no
attestation has been issued for these exact assets. `gh attestation verify` is
not applicable to the archived M7E-E hashes until a future attested build
produces a matching subject digest.

## Release notes

The current user-facing release notes are
`docs/public/RELEASE-NOTES-0.21.3-m7e-e.md`, staged as the separate
`RELEASE-NOTES.md` asset. They state the unsigned status, exact backend
identity, installer changes, verification results, the recommended download and
the separation from the Store widget.

## Artifact attestation workflow

`.github/workflows/backend-release-attest.yml` is a manual-only workflow with an
explicit publication-approval input. It:

- builds the setup utility and CLI from the selected source commit;
- attests both unsigned executables with
  `actions/attest-build-provenance`;
- uploads them as a short-retention repository Actions artifact for owner
  assembly. On a public repository, Actions artifacts are publicly downloadable;
- does not create a GitHub Release, publish a binary or rebuild ZapFast.

**No attestation exists for the archived M7E-E assets.** The workflow is a
future publication step and must not be dispatched before the owner approves
public binary distribution. An attestation covers only the exact subject hashes
produced by that workflow run; a rebuilt installer or reassembled ZIP is a
different artifact and is not covered.

The ZapFast payload is pinned by its binary, payload-manifest and tree hashes;
it is not rebuilt by this workflow. The owner must verify the exact payload and
corresponding-source kit before assembling the final release.

## Publication gates

- Keep the release unpublished until the owner approves public binary
  distribution.
- Verify every asset against `GITHUB-ASSETS-SHA256SUMS.txt`.
- Confirm the MPL corresponding-source kit is attached and retained.
- State that the backend and utilities are unsigned.
- Do not describe GitHub attestations as Authenticode or a trusted publisher
  identity.
- Do not attach test certificates, VM evidence, synthetic bridge data or
  account material.
