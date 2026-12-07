# M7F-G backend release preparation

Date: 2026-12-07

Status: **draft release prepared only. Nothing published. No attestation.**

## Exact primary asset

| Field | Value |
| --- | --- |
| File | `WhatBar-Backend-0.21.3-m7f-f.zip` |
| Size | 33,848,831 bytes |
| SHA-256 | `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D` |
| Source commit | `ea3b9c67e5190d9f6ab13766c2f8c31885a2f56a` |
| Source tree | `ee2ef8a066b379ab6e6c5395cd105837e58f1a1f` |
| Upstream ZapFast | `crmne/zapfast` `v0.21.3`, commit `a6f0f624a4a82dbdc5b0b08e721794fbe943348a` |
| ZapFast binary SHA-256 | `9CB2A6D2396D5E915B7D0AFB9030277A4ABF87C0FB9B0F079396EEEE74515724` |

The ZIP is the primary ordinary-user download. It contains the setup/CLI,
exact compatible ZapFast payload, checksums, notices, SBOM and corresponding
source. The setup and CLI are framework-dependent .NET 10 applications; the
official .NET 10 Desktop Runtime 10.0.x (x64) is a separately installed
prerequisite and is not in the ZIP.

## Tag

- Tag: `backend-v0.21.3`
- Target commit: `ea3b9c67e5190d9f6ab13766c2f8c31885a2f56a`
- This is the backend build commit recorded in the ZIP's `RC-MANIFEST.json` and
  `corresponding-source/WhatBar/README.md`.
- Do not move or retarget the tag. The later release-record commit only adds the
  final artifact hashes and does not change the backend binaries.

## Draft GitHub Release

| Field | Value |
| --- | --- |
| Tag | `backend-v0.21.3` |
| Title | **WhatBar Backend 0.21.3** |
| Draft | Yes |
| Prerelease | Yes until owner approval |
| Attestation | None; do not claim one exists |
| Primary asset | `WhatBar-Backend-0.21.3-m7f-f.zip` |
| Supporting assets | `SHA256SUMS.txt`, `THIRD-PARTY-NOTICES.md`, `RC-MANIFEST.json` |

The draft release body is
[`docs/public/RELEASE-NOTES-0.21.3.md`](../docs/public/RELEASE-NOTES-0.21.3.md).

The draft release was created on 2026-12-07 and remains unpublished. Draft URLs
are ephemeral; use `gh release view backend-v0.21.3 --repo ekinokss/WhatBar` to
get the current one. Uploaded asset digests:

| Asset | Size | SHA-256 |
| --- | ---: | --- |
| `WhatBar-Backend-0.21.3-m7f-f.zip` | 33,848,831 | `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D` |
| `SHA256SUMS.txt` | 100 | `1D96DEDAD2726885542F9EE3F3ACA515701C535A8F122F88EE71A20AD8BC9044` |
| `THIRD-PARTY-NOTICES.md` | 1,570 | `A238E71B1836A816440AC70A3EC4BA97E46F3BAD14A4478083B13BE2C118CFC5` |
| `RC-MANIFEST.json` | 2,503 | `38B844940A5837E39189911A741B13F2285850BFBB6D8841D9D539ED925CB4A3` |

The tag object is `964559bc632fcb7120a19f37fdff0addc5312936`; it points to
commit `ea3b9c67e5190d9f6ab13766c2f8c31885a2f56a`.

## Release asset checksums

`SHA256SUMS.txt` for the GitHub Release:

```text
8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D  WhatBar-Backend-0.21.3-m7f-f.zip
```

The ZIP's internal `SHA256SUMS.txt` covers 94 payload files. The ZIP hash above
is the outer hash and is not self-referential.

## Included notices and corresponding source

The ZIP contains:

- `THIRD-PARTY-NOTICES.md` and the backend-specific `licenses/` set;
- `SBOM/whatbar-backend-0.21.3-m7f-f.cdx.json`;
- `SBOM/zapfast-0.21.3-windows-x64.cdx.json`;
- `SBOM/mpl-components.json`;
- `corresponding-source/MPL/` with the 12 MPL `.crate` archives and manifest;
- `corresponding-source/ZapFast/` with the upstream lock, patch set,
  `Cargo.lock`, reconstruction script and source manifests;
- `corresponding-source/WhatBar/` with the exact source reference and
  `git ls-tree -r` manifest.

The ZapFast binary is the accepted qualified 0.21.3 binary. It was not rebuilt
for this release.

## Gates

- [x] Exact qualified ZIP selected.
- [x] Outer and internal checksums verified.
- [x] Source commit/tree recorded.
- [x] Tag target identified.
- [x] Draft release body prepared.
- [ ] Owner approves public binary distribution.
- [ ] Owner approves publishing the draft release.
- [ ] No attestation exists; do not claim one.

Do not publish the draft, upload binaries to a public release, adopt legal terms
or submit the Store package without the owner's explicit approval.
