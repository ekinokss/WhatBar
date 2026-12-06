# x64 Store package build record

Status: **completed**. The final unsigned `.msixupload` uses the assigned Store
identity and package version `1.0.0.0`.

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

The development manifest was not committed or replaced. In an isolated worktree
at accepted main `d248bf94893cb10f435cbc2bdc2963bac9e5545b`, only
`src/WhatBar.Package/Package.appxmanifest` was changed for the build. Its
original SHA-256 was
`022C687967A1BB2C0049218213FCABED38E2A1D5B2B4A4E52041C2CDE82DC1FB`; after the
build it was restored to the same hash and the registered production package was
not touched.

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

The build passed after the Store manifest substitution. The uploaded package is
not signed with the development certificate.

## Final artifact

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,740,346 bytes
- SHA-256: `23035876931A5C864F618DB0160F070BEB03B758A17766C5C776C2194BDAC81F`
- Bundle SHA-256:
  `C52F3F4DF228C42BBC0B2EB0F00BDCAC6602C4E3D456DE7EAC97BB0F623D412E`
- Inner x64 application MSIX SHA-256:
  `79016623C109DE3CE0423BE22769A053C9C4BB413A98DAB366D9B1B9437E6CB8`

The submission copy is archived outside Git with the final Store materials.

## Verification

- [x] Identity name is `ekinoks.WhatBar`.
- [x] Publisher is `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`.
- [x] Publisher display name is `ekinoks`.
- [x] Calculated PFN is `ekinoks.WhatBar_02zscfqw94596`.
- [x] Version is `1.0.0.0`.
- [x] Application package architecture is x64.
- [x] Bundle contains one x64 application package and scale resource packages.
- [x] `com.ekin.whatbar` is present in `Public/plugin.json`.
- [x] Only `runFullTrust` is declared.
- [x] Windows App Runtime 2.6.4 and both VCLibs dependencies are present.
- [x] No ONNX Runtime, DirectML, Windows ML or Tensors payload.
- [x] `WhatBar.Widget/WhatBar.Widget.exe` and WinUI/WebView2/runtime files exist.
- [x] No `AppxSignature.p7x`; no development certificate applied.
- [x] Tracked development manifest restored to its original hash.
- [x] Production registration remains `WhatBar.Widget` 0.1.0.0 and was not modified.

## Upload

Upload the archived `.msixupload` to the Partner Center submission for Store ID
`9NFQV9LL7GX1`. Do not upload a development-identity package or a
development-signed package. Microsoft signs the accepted package.
