# WhatBar backend 0.21.3 release notes

Status: **unpublished unsigned framework-dependent candidate. Not a public
release and not a Store submission.** Proposed tag: `backend-v0.21.3` at
`ea3b9c67e5190d9f6ab13766c2f8c31885a2f56a`. The GitHub Release is a draft only.

## Recommended download

`WhatBar-Backend-0.21.3-m7f-f.zip`

SHA-256:
`8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D`

Size: 33,848,831 bytes.

## Runtime prerequisite

The setup and CLI are framework-dependent .NET 10 applications. Install the
official **Microsoft .NET 10 Desktop Runtime 10.0.x (x64)** first:

<https://dotnet.microsoft.com/download/dotnet/10.0>

The runtime is not included in the ZIP and is not distributed by WhatBar. If it
is missing, the apphost shows the standard "You must install .NET" message and
the Microsoft download link. Framework-dependent deployment does not eliminate
Microsoft's terms for the apphost or any other Microsoft component.

## What this is

The backend-only portion of WhatBar:

- the exact accepted ZapFast 0.21.3 compatible payload;
- `WhatBar-Backend-Setup.exe`, a backend-only setup utility;
- `WhatBar-Installer.exe`, a CLI recovery utility;
- notices, SBOM, checksums and corresponding-source material.

The existing installer engine is unchanged. ZapFast was not rebuilt. The
backend does not install, register, update or uninstall the Store widget.

## Verify before running

```powershell
Get-FileHash .\WhatBar-Backend-0.21.3-m7f-f.zip -Algorithm SHA256
```

Compare with the release record and the ZIP's internal `SHA256SUMS.txt`. Exact
payload identity:

- `zapfast.exe` SHA-256:
  `9CB2A6D2396D5E915B7D0AFB9030277A4ABF87C0FB9B0F079396EEEE74515724`
- payload manifest:
  `1DD271FECB08321B1C4AA0E89CBDF1DAF0DCFC158108B5D40F739D035119EDEF`
- payload tree:
  `F90F59DF784353E633AD517B31989FE3F4FAF3CEAFA6C7FBB68BE92A8CBD6242`
- setup:
  `329DB3BAC4DEF7028ED540A67D5ACA3D5AE9AB17BE53B15E15C1D33115665A88`
- CLI:
  `61A78AFFE8972F1E9F02BCD285282720A8B17B62295ECC14AF90ED2571BDB013`

A checksum is not a publisher signature.

## Attestation

**No attestation has been issued for these exact files.** Do not claim that one
exists. A GitHub attestation would cover only the exact attested hash and would
not be Authenticode or a Windows publisher identity.

## Unsigned

The backend, setup utility and CLI are unsigned. Windows may show an
unknown-publisher or SmartScreen warning, and Smart App Control may block them.
Do not disable SmartScreen, Smart App Control, certificate validation or
execution policy, and do not install a self-signed root certificate.

## Corresponding source and MPL

The ZapFast binary links MPL-2.0 components. The exact patch kit, upstream lock,
`Cargo.lock`, source manifests, reconstruction instructions and the 12 linked MPL
`.crate` archives are under `corresponding-source/`. Keep this material
available while the binary is distributed and state how recipients can obtain
it. WhatBar-owned source is MIT; the exact commit and tree are in
`corresponding-source/WhatBar/` and `RC-MANIFEST.json`.

## Store widget status

The WhatBar Store widget is prepared separately and is not part of this backend
ZIP. The next Store submission package is version `1.0.1.0`; it is not
published or certified.

## Unofficial integration and account risk

WhatBar is not affiliated with, endorsed by or supported by WhatsApp, Meta,
ZapFast or WidBar. ZapFast uses an unofficial WhatsApp client. Account
enforcement is external and opaque; WhatBar cannot guarantee that an account
will not be limited or banned. Use only an account you are willing to test.

## Publication gates

- Public binary release: **not approved**.
- Signing: **none**.
- GitHub Release: **draft only**.
- Real WhatsApp account tested: **no**.
- Store submission/certification: **no**.
- Owner review: **required**.
