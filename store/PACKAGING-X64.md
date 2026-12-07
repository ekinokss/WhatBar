# x64 Store package build record

> **Historical M7F-C record.** The accepted M7F-F net10 payload was repackaged
> as Store version `1.0.1.0` in M7F-G. The current submission package is
> `WhatBar-1.0.1.0-x64-store.msixupload`; see
> [`M7F-G-STORE-1.0.1.0.md`](M7F-G-STORE-1.0.1.0.md). This file remains the
> M7F-C build record for the original `1.0.0.0` package.

Status: **historical M7F-C record**. The M7F-C unsigned `.msixupload` used the
assigned Store identity and package version `1.0.0.0`.

## Identity used for the Store build

| Field | Value |
| --- | --- |
| Identity name | `ekinoks.WhatBar` |
| Publisher | `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21` |
| Publisher display name | `ekinoks` |
| Package family name | `ekinoks.WhatBar_02zscfqw94596` |
| Version | `1.0.0.0` |
| Architecture | x64 |
| Plugin ID | `com.ekin.whatbar` (unchanged) |

The development manifest was not committed or replaced. In the isolated M7F-C
worktree based on main `82e07121d3c641fc70953e272043c491f3561d97`, only
`src/WhatBar.Package/Package.appxmanifest` was changed for the build. Its
original SHA-256 was
`022C687967A1BB2C0049218213FCABED38E2A1D5B2B4A4E52041C2CDE82DC1FB`; the
Store-identity version hashed
`46B4744F0C1340F8D162A06A357A6D5F88CEBCD8BD8DF547CA9422C0C1D761FD`. After the
build the tracked manifest was restored to the original hash and the registered
production package was not touched.

## Build commands

```powershell
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild `
  -find MSBuild\**\Bin\MSBuild.exe | Select-Object -First 1

& $msbuild WhatBar.sln /t:Restore /p:Configuration=Release /p:Platform=x64 /v:minimal
& $msbuild src\WhatBar.Package\WhatBar.Package.wapproj `
  /p:Configuration=Release `
  /p:Platform=x64 `
  /p:AppxPackageSigningEnabled=false `
  /p:GenerateAppxPackageOnBuild=true `
  /p:UapAppxPackageBuildMode=StoreUpload `
  /p:AppxBundle=Always `
  /p:AppxBundlePlatforms=x64 `
  /v:minimal
```

The build passed after the Store manifest substitution and a clean packaging
output. The uploaded package is not signed with the development certificate.

Known non-fatal build warnings: `PRI249` reports license filenames such as
`Apache-2.0-LLVM-exception.txt` as invalid MRT qualifiers. The license files are
still packaged and readable at their `Licenses/` paths; this is not a
certification result.

## Final artifact

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,934,561 bytes
- SHA-256: `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`
- Bundle SHA-256:
  `401A5605DB1E23F1DE35372F6825ABA05F46D17B0DA6FCD4D2ADCE4E05509662`
- Inner x64 application MSIX SHA-256:
  `16CC6C7C173BCE8DF7222008FA707408C91A41EA40ADAC4704860132D1D79B16`

The submission copy is archived outside Git with the final Store materials.

## Verification

- [x] Identity name is `ekinoks.WhatBar`.
- [x] Publisher is `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`.
- [x] Publisher display name is `ekinoks`.
- [x] Calculated PFN is `ekinoks.WhatBar_02zscfqw94596`.
- [x] Version is `1.0.0.0`.
- [x] Application package architecture is x64.
- [x] Bundle contains one x64 application package and four scale resource
      packages.
- [x] `com.ekin.whatbar` is present in `Public/plugin.json`.
- [x] Only `runFullTrust` is declared.
- [x] Windows App Runtime 2.6.4 and both VCLibs dependencies are present.
- [x] No ONNX Runtime, DirectML, Windows ML or Tensors payload.
- [x] `WhatBar.Widget/WhatBar.Widget.exe` and WinUI/WebView2/runtime files exist.
- [x] 45 license/notice/SBOM files are present under `Licenses/`.
- [x] The standalone window exposes the **Licenses** action, exercised in the
      disposable guest.
- [x] The replacement W icon is present at 16, 24, 32, 48, 256 and StoreLogo
      sizes.
- [x] No `AppxSignature.p7x`; no development certificate applied.
- [x] Tracked development manifest restored to its original hash.
- [x] Production registration remains `WhatBar.Widget` 0.1.0.0 and was not modified.
- [x] Guest install/launch/demo/notices checks passed; see the M7F-C audit.

## Upload

Upload the archived `.msixupload` to the Partner Center submission for Store ID
`9NFQV9LL7GX1`. Do not upload a development-identity package or a
development-signed package. Microsoft signs the accepted package.
