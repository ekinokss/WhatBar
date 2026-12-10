# M8B-R1 Store 1.1.0.0 preparation

Status: **FINAL 1.1.0.0 UPLOAD PREPARATION - NOT SUBMITTED.** The currently
published Store package remains `ekinoks.WhatBar` 1.0.1.0. The legal text was
adopted on 2026-12-11; see `docs/legal/M8C-ADOPTION.md`.

## Version and identity

| Field | Value |
|---|---|
| Store identity | `ekinoks.WhatBar` |
| Publisher | `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21` |
| Package family name | `ekinoks.WhatBar_02zscfqw94596` |
| Target version | `1.1.0.0` |
| Architecture | x64 |
| WidBar plugin id | `com.ekin.whatbar` |
| Previous published package | `ekinoks.WhatBar` 1.0.1.0 |

The tracked `src/WhatBar.Package/Package.appxmanifest` intentionally keeps the
development identity/version used by the test channel. The Store package is
produced from a staged tree, not by editing the tracked development manifest.

## Build preparation

```powershell
$stage = 'D:\Backups\WhatBar\m8b-r1-store-1.1.0.0\stage'
.\scripts\stage-whatbar-package.ps1 `
  -OutputRoot $stage `
  -IdentityName 'ekinoks.WhatBar' `
  -Publisher 'CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21' `
  -Version '1.1.0.0'
```

Then build/pack/sign with the existing MakeAppx or wapproj procedure. The
staging script changes only `Identity/@Publisher` and `Identity/@Version` in the
staged manifest.

## Backend compatibility

`config/store-compatibility.json` is the single compatibility policy:

```json
{
  "current_store_version": "1.1.0.0",
  "published_store_version": "1.0.1.0",
  "supported_widget_versions": ["1.0.1.0", "1.1.0.0"]
}
```

Future automated backend bundles read this file by default. The packaging
script refuses an explicit `--supported-widget` list that omits either the
current or the published Store version. This preserves installed 1.0.1.0 users
while allowing the 1.1.0.0 package to use the same backend release line.

No release metadata needs editing for each upstream backend update: the
publication workflow derives the supported widget list from the policy file.

## Qualification

- Install the 1.1.0.0 package with the future Store identity in a disposable
  guest and verify `InstallationDetector` recognizes it.
- Verify a backend record with both `1.0.1.0` and `1.1.0.0` is selected for
  both widget versions.
- Verify the existing 1.0.1.0 package remains supported by the same record.
- Verify an installed 1.1.0.0 package can install/update the backend and that
  the onboarding/setup handoff works.
- Keep synthetic-MSI migration evidence separate from real official ZapFast
  migration evidence.

## Approval gates

Do not submit, publish, merge, or alter the r8 release/assets until the owner
approves the proposed legal text and the 1.1.0.0 Store package.
