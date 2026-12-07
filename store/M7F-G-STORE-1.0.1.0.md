# M7F-G Store package 1.0.1.0 metadata repackage

Date: 2026-12-07

Status: **final unsigned Store submission package repackaged for version
1.0.1.0. Not submitted or certified.**

## Why this repackage exists

Partner Center rejected the M7F-F package because the previously uploaded
M7F-C package used the same identity `ekinoks.WhatBar` and version `1.0.0.0`
with different contents. Store package versions are immutable per identity.
This is a metadata-only correction: the application payload is unchanged.

No application was recompiled, no Rust binary was rebuilt and no VM
qualification was repeated for this correction.

## Exact packages

| Package | Size | SHA-256 |
| --- | ---: | --- |
| `WhatBar-1.0.0.0-x64-net10.msix` (accepted M7F-F payload) | 47,445,800 | `CD68A8E9B0043EF854F67BAD02AA1FE198C88F92827786B6FE63A4BC8494CEEB` |
| `WhatBar-1.0.1.0-x64-net10.msix` (M7F-G) | 47,445,636 | `11AAAA65CDAA4E41697C100EE322A1A064B54A4BE97611FA02EF0BA109416219` |
| `WhatBar-1.0.1.0-x64.msixbundle` | 47,447,424 | `9E5E77EA25A2C7753383B38C14BFCBF074C2CE4A0DDE1748B0375BE8EA2C7E6A` |
| `WhatBar-1.0.1.0-x64-store.msixupload` | 46,931,569 | `187E1EF93B21D1AC3F0F089243D1AAF40E6E1E64AE8D880AA4F17D9AE6F87623` |

Identity and metadata preserved:

- identity `ekinoks.WhatBar`
- publisher `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`
- publisher display `ekinoks`
- PFN `ekinoks.WhatBar_02zscfqw94596`
- plugin `com.ekin.whatbar`
- x64; only `runFullTrust`
- dependencies Windows App Runtime 2.6.4, VCLibs 14.0.33519.0 and
  VCLibs UWPDesktop 14.0.33728.0
- version `1.0.1.0`

Bundle metadata: MakeAppx generated bundle identity version
`2026.1207.506.0`, higher than the M7F-F bundle's `2026.1207.359.0`. The
bundle's application package entry is version `1.0.1.0` and its embedded MSIX
hash matches the standalone MSIX.

## Payload verification

The MSIX was unpacked, only `Identity/@Version` was changed from `1.0.0.0` to
`1.0.1.0`, the generated block map was removed, and MakeAppx repacked the same
layout.

- both packages contain 323 entries;
- no payload entry is missing or added;
- every entry except `AppxManifest.xml`, `AppxBlockMap.xml` and
  `[Content_Types].xml` has the identical SHA-256;
- the manifest is byte-identical after normalizing only the version;
- `resources.pri` SHA-256 is unchanged at
  `40DD4F22EC68E3E16BB12640B8B4AEB3DC353E6E8EAE790097D7CAA5FE043B1D`;
- `Public/plugin.json` SHA-256 is unchanged at
  `60CEFA1F92E35754C1FAF611EC89765A29E190DD46A9F4E08A74A6B5846A41A1`;
- `WhatBar.Widget/WhatBar.Widget.exe` SHA-256 is unchanged at
  `B0D6EC75C9BD9FFE6C5CCE9FBFD839E0D57AD852F060DB563E2470DB8FA11497`;
- `WhatBar.Widget/WhatBar.Widget.dll` SHA-256 is unchanged at
  `916EF2A50772F2B5B0B6FA266DF2F6ABAFEB71CE34F621BCB2D65BD7B580137E`.

The full per-entry verification is in the M7F-G archive
`payload-verification.json`.

## Reused `resources.pri` provenance

The M7F-F build could not regenerate PRI through the normal wapproj because the
host VS 2022 MSBuild cannot resolve .NET 10 and .NET 10 MSBuild cannot load the
older DesktopBridge task set. The accepted M7F-C `resources.pri` was reused
unchanged. Its provenance is:

- accepted M7F-C upload:
  `WhatBar-1.0.0.0-x64-store.msixupload`
  SHA-256 `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`;
- bundle: `WhatBar.Package_1.0.0.0_x64.msixbundle`
  SHA-256 `401A5605DB1E23F1DE35372F6825ABA05F46D17B0DA6FCD4D2ADCE4E05509662`;
- x64 application MSIX: `WhatBar.Package_1.0.0.0_x64.msix`
  SHA-256 `16CC6C7C173BCE8DF7222008FA707408C91A41EA40ADAC4704860132D1D79B16`;
- `resources.pri` SHA-256
  `40DD4F22EC68E3E16BB12640B8B4AEB3DC353E6E8EAE790097D7CAA5FE043B1D`.

The image names and qualifiers were unchanged and the M7F-F package rendered
correctly in the Store and WidBar qualification.

## Commands

```powershell
$makeappx = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe'

# 1. Extract the accepted 1.0.0.0 MSIX.
& $makeappx unpack /p WhatBar-1.0.0.0-x64-net10.msix /d layout /o

# 2. Change only Identity/@Version in layout\AppxManifest.xml to 1.0.1.0.
#    Remove the generated AppxBlockMap.xml; MakeAppx regenerates it.

# 3. Repack the same layout.
& $makeappx pack /d layout /p WhatBar-1.0.1.0-x64-net10.msix /o

# 4. Bundle the single application MSIX.
& $makeappx bundle /d bundle /p WhatBar-1.0.1.0-x64.msixbundle /o

# 5. Build the Partner Center upload ZIP.
Compress-Archive -Path WhatBar-1.0.1.0-x64.msixbundle `
  -DestinationPath WhatBar-1.0.1.0-x64-store.msixupload
```

The full procedure, including verification, is in
`docs/packaging/MAKEAPPX-PROCEDURE.md`.

## Submission status

- The package is unsigned; Microsoft Store certification would re-sign it.
- No Store submission was made.
- No attestation covers this artifact.
- The M7F-F 1.0.0.0 package remains the accepted payload record; this 1.0.1.0
  package supersedes it for the next Partner Center upload.
