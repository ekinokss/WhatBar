# M7F-F supported runtime and final distribution build

Date: 2026-12-07

Status: **Store package and backend release ZIP built and qualified; not
published, not submitted, not signed for release.** No live account, no paid
signing and no WidBar catalog PR.

> **Submission note (M7F-G):** the M7F-F Store payload was repackaged as
> version `1.0.1.0` after Partner Center rejected reusing `1.0.0.0` with
> different contents. The M7F-F binary hashes below remain the accepted payload
> record. See [`M7F-G-STORE-1.0.1.0.md`](M7F-G-STORE-1.0.1.0.md) for the
> current submission package.

Accepted baseline: `d409090dc6391d5a32fc728440e11ed0d6b58fd2`

M7F-E local commit `55a1f4b` remains preserved on `m7f-e/distribution-blockers`.

## 1. Runtime migration

- .NET 8 is out of support as of 2026-11-10.
- The build used .NET SDK `10.0.404` (task-local installation) and runtime
  `10.0.15`.
- `WhatBar.Core`, `WhatBar.Widget`, `WhatBar.BridgeProbe`, `WhatBar.UiProbe`,
  `WhatBar.Installer` and `WhatBar.Installer.Gui` now target `net10.0` /
  `net10.0-windows` as appropriate.
- The existing WidBar.SDK 2.3.0 and Windows App SDK 2.6.4 graph builds and runs
  on .NET 10 without an architectural change. `Microsoft.Windows.SDK.NET.Ref`
  remains `10.0.19041.57`.
- The Store package remains self-contained .NET 10.0.15 and trimmed; the
  backend setup/CLI are framework-dependent and require the separately
  installed official .NET 10 Desktop Runtime 10.0.x (x64).

## 2. Final Store package

The host Visual Studio 2022 MSBuild 17.14 cannot resolve .NET SDK 10, while the
.NET 10 MSBuild 18 cannot load the older DesktopBridge task set. The Store MSIX
was therefore assembled from the verified net10 publish output plus the
accepted manifest/resource map with Windows SDK `MakeAppx`; the identity,
manifest, images, plugin metadata and dependency set were preserved. This is a
build-tooling limitation, not a product redesign. A future VS 2026 BuildTools
environment should use the normal wapproj build.

| Artifact | Size | SHA-256 |
| --- | ---: | --- |
| `WhatBar-1.0.0.0-x64-net10.msix` | 47,445,800 | `CD68A8E9B0043EF854F67BAD02AA1FE198C88F92827786B6FE63A4BC8494CEEB` |
| `WhatBar-1.0.0.0-x64.msixbundle` | 47,447,587 | `DF952D15CC88E503AD96C649017BB9FB63502D6135ACA9F8D37CDCD0CE42E39A` |
| `WhatBar-1.0.0.0-x64-store.msixupload` | 46,931,363 | `14F343F3947DB22FFE98C887556D6C6770F50DA1BD3643D04F1305F2C8BF8468` |

Identity:

- `ekinoks.WhatBar`
- publisher `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`
- publisher display `ekinoks`
- PFN `ekinoks.WhatBar_02zscfqw94596`
- version `1.0.0.0`
- plugin `com.ekin.whatbar`
- x64; only `runFullTrust`; Windows App Runtime 2.6.4 and VCLibs dependencies
- 323 package entries; 47 license/notice/SBOM files
- 25-component corrected SBOM generated from the actual net10 package
- `Licenses/Microsoft-WindowsSDK-license.txt` and
  `Licenses/dotnet-runtime-MIT.txt` included
- `.NET 10.0.15` runtimeconfig; no ONNX/DirectML/Windows ML/Tensors payload

Qualification:

- Installed the test-signed MSIX in `DevTest-Win11`.
- Store standalone window launched; new W branding.
- Demo window opened with SIMULATED DATA and synthetic conversations.
- Licenses dialog opened; bundled `Licenses/notices.html` opened from the
  installed MSIX and showed .NET 10.0.15/Windows SDK notices.
- WidBar 1.3.8 was installed from the Microsoft Store in the guest; WhatBar was
  added from Layout and reported **Running** in the actual WidBar host.
- After the embedded `Licenses/README.md` SBOM reference was corrected, the
  package was rebuilt, test-signed again, reinstalled, and re-verified: package
  status `Ok`; the installed README names the 1.0.0.0 SBOM; installed
  `notices.html` contains the Windows SDK and .NET 10.0.15 references; WidBar
  launched the plugin, the named pipe connected, preview content was created,
  and the UI reported **Running**.
- No live WhatsApp account was used. The plugin log confirms the WidBar host
  launch, pipe connection, plugin initialization and preview creation.

The accepted M7F-C package is superseded. The M7F-F package still reuses the
accepted package's `resources.pri` because the normal wapproj PRI generation was
blocked by the build-tool mismatch; the image names/qualifiers are unchanged and
the Store launch/taskbar/WidBar icons rendered correctly.

## 3. Final backend release

Framework-dependent net10 build of the existing installer source:

| Artifact | Size | SHA-256 |
| --- | ---: | --- |
| `WhatBar-Backend-Setup.exe` | 560,867 | `329DB3BAC4DEF7028ED540A67D5ACA3D5AE9AB17BE53B15E15C1D33115665A88` |
| `WhatBar-Installer.exe` | 360,144 | `61A78AFFE8972F1E9F02BCD285282720A8B17B62295ECC14AF90ED2571BDB013` |
| `WhatBar-Backend-0.21.3-m7f-f.zip` | 33,848,831 | `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D` |

Backend ZIP source commit: `ea3b9c67e5190d9f6ab13766c2f8c31885a2f56a`
(tree `ee2ef8a066b379ab6e6c5395cd105837e58f1a1f`). This release-record update
does not change the backend binaries.

The final ZIP has 95 files. It contains the exact qualified ZapFast 0.21.3
binary, the setup/CLI, backend-specific notices, a backend SBOM, corresponding
source and checksums. It contains **no** `coreclr.dll`, `hostfxr.dll`,
`hostpolicy.dll`, `clrjit.dll`, `Microsoft.DiaSymReader.Native.amd64.dll`,
`System.*.dll`, `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll`, Windows
App SDK or WebView2 binaries.

Runtime prerequisite:

- Official Microsoft .NET 10 Desktop Runtime 10.0.x (x64)
- https://dotnet.microsoft.com/download/dotnet/10.0
- Missing-runtime simulation with an empty `DOTNET_ROOT_X64` showed the
  standard .NET 10.0.15 apphost message and Microsoft download link; after
  installing the official runtime the CLI `--help`/`status` and setup GUI
  worked.

Qualification:

- Setup GUI reviewed and applied the backend plan; installed under
  `%LOCALAPPDATA%\Programs\WhatBar\ZapFast`; startup entry created.
- CLI status recognized the compatibility installation and payload tree.
- `recover --resume` reconciled the completed journal without action.
- Uninstall dry-run and apply removed the program files/startup entry while
  explicitly preserving account/session/archive/settings directories.
- Installer contract probe: PASS.
- BridgeProbe net10 selftest: PASS.
- A live ZapFast bridge was not started because no WhatsApp account/profile is
  present and no live-account access is permitted; bridge protocol behavior is
  covered by BridgeProbe.

## 4. Component licensing findings

The final Store package was inspected after assembly. The corrected
component-level mapping is:

| Component | Version | In the Store MSIX | License treatment |
| --- | --- | --- | --- |
| Windows App SDK | 2.6.4 | Binplaced WinUI/Windows App SDK files | Microsoft Software License Terms; distribution requires significant primary functionality, protective end-user terms and a publisher indemnity to Microsoft. |
| Windows App Runtime / VCLibs | 2.6.4 / 14.0 | Framework package dependencies only | Supplied by the Store/Windows; not distributed inside the app package. |
| .NET runtime | 10.0.15 | Self-contained runtime files | Mostly MIT. `coreclr.dll`, `Microsoft.DiaSymReader.Native.amd64.dll`, WPF native files and single-file runtime hosts are under the .NET Library License. The exact 10.0.15 text has no unmodified-code indemnity exception. |
| Windows SDK projection | 10.0.19041.57 | `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll` | Microsoft Windows SDK License; the SDK REDIST list permits unmodified redistribution in an application. `WinRT.Runtime.dll` source (C#/WinRT) is MIT, and the MIT attribution is retained. |
| WebView2 SDK/loader | 1.0.3719.77 | WebView2 core/projection/loader | BSD-3-Clause. The WebView2 Runtime is a Windows/system component and is not included. |
| Windows ML / ONNX / DirectML | 2.4.89 build graph | No binaries in the trimmed package | Notices retained for completeness only; no binary distribution. |
| System.Numerics.Tensors | 9.0.0 | Not in the package | MIT build-graph reference only. |
| WhatBar, WidBar.SDK, ZapFast | 1.0.0 / 2.3.0 / 0.21.3 | WhatBar and WidBar.SDK in the MSIX; ZapFast only in the backend | MIT. ZapFast is not in the Store package. |

The final Store package embeds 47 license/notice/SBOM files, including:

- WhatBar MIT; `THIRD-PARTY-NOTICES.md`; `notices.html`
- Windows App SDK 2.6.4 license/notice
- WebView2 1.0.3719.77 BSD license/notice
- .NET 10.0.15 .NET Library license/third-party notices
- .NET 10.0.15 MIT license
- Microsoft Windows SDK license
- Windows ML 2.4.89 license/notices (no ML binaries)
- WhatBar, ZapFast, WidBar SDK, Rust/font/icon texts and release SBOMs

The corrected 25-component SBOM is generated from the actual net10 package. It
maps WebView2 to BSD-3-Clause, the Windows SDK projections to the Windows SDK
License, and `coreclr`/DiaSymReader to the .NET Library License. The Windows SDK
license text has SHA-256
`8C83295B9D85E8BC9FFF08EB073658745F518B37093199C342C4399959452526`.
The exact .NET 10.0.15 MSI license source text has SHA-256
`7F4C41F77DABF6D51B3F858D8F56D0E092696E5520C7B67D78B79A190E634BD6`;
the packaged copy is a readable normalization with bullets/non-breaking spaces
converted, not a byte-for-byte copy.

Obligations differ by artifact:

- **Store widget.** It is self-contained and distributes Windows App SDK,
  .NET 10 runtime, Windows SDK projection and WebView2 SDK/loader binaries.
  The Windows App SDK, .NET Library and Windows SDK terms therefore apply to
  the Store package. Microsoft's terms require significant primary
  functionality, protective end-user terms, a valid copyright notice where
  stated, and an indemnity for Microsoft. SALT plus Partner Center Additional
  license terms may provide part of the consumer-license layer, but they do not
  by themselves discharge the publisher's Microsoft indemnity.
- **Backend.** The setup and CLI are framework-dependent and contain no
  `coreclr.dll`, `hostfxr.dll`, `hostpolicy.dll`, WPF native files, Windows SDK
  projection, Windows App SDK or WebView2 binaries. The official .NET 10
  Desktop Runtime is a separately installed, Microsoft-licensed prerequisite.
  Framework-dependent deployment reduces the set of redistributed Microsoft
  binaries; it does **not** eliminate Microsoft's terms for the apphost or any
  other Microsoft component, and it is not a legal clearance.
- **ZapFast/MPL.** The backend still carries the ZapFast MIT notice, the
  MPL-2.0 notice and the corresponding-source kit. MPL source availability is
  independent of the .NET runtime question.

This inventory is technical release input, not legal advice or a legal
clearance. Draft PR #8 contains the proposed distribution terms and must remain
draft until the owner/legal review finishes.

## 5. Remaining owner decisions

1. Approve the net10 Store package for Partner Center upload and certification.
2. Resolve the remaining Microsoft Store end-user-terms/indemnity decision.
3. Approve the framework-dependent backend release and .NET 10 Desktop Runtime
   prerequisite, or retain the self-contained backend.
4. Approve public binary distribution separately.
5. Review the M7F-F findings now recorded on draft PR #8. The PR remains draft;
   do not merge it as legal adoption.

## 6. Evidence and archive

Evidence is retained under the M7F-F archive: Store install/launch, demo,
notices, WidBar Running, backend setup plan/install, backend status/recovery/
uninstall, missing-runtime output and the final package/ZIP hashes.

- Local archive: `D:\Backups\WhatBar\m7f-f-supported-runtime-2026-12-07`
- Drive archive: `gdrive:Dev-Backups/WhatBar/releases/m7f-f-supported-runtime-2026-12-07`

The VM was reset to `CLEAN-BASELINE`, stopped and its lease released. Production
`WhatBar.Widget` 0.1.0.0 at `D:\WhatBarM6B\layout` was not modified.
