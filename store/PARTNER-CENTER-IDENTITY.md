# Partner Center identity fields

Status: **not assigned**. The owner must reserve the product name and copy the
real values. Do not invent, guess or reuse the development identity.

## Required values

| Partner Center field | Where it is used | Value |
| --- | --- | --- |
| Product name / reservation | Store listing and submission | **WhatBar** (proposed; owner must reserve) |
| Package/Identity/Name | `Package.appxmanifest` `<Identity Name>` | `<assigned>` |
| Package/Identity/Publisher | `Package.appxmanifest` `<Identity Publisher>` | `CN=<assigned>` |
| Package/Properties/PublisherDisplayName | `Package.appxmanifest` `<PublisherDisplayName>` | `<assigned>` |
| Package family name | Generated from identity name and publisher; recorded after build | `<derived>` |
| Store ID | Store product identifier; not written into the manifest | `<assigned>` |
| Package SID | Store/package identity value; not written into the manifest | `<assigned>` |
| Publisher ID / seller ID | Partner Center account identity | `<assigned>` |
| Privacy policy URL | Store listing and submission options | `<owner-hosted HTTPS URL>` |
| Support URL | Store listing | `https://github.com/ekinokss/WhatBar/issues` (proposed) |

## Current development identity (do not submit)

| Field | Value |
| --- | --- |
| Identity name | `WhatBar.Widget` |
| Publisher | `CN=WhatBar-Dev` |
| Publisher display name | `WhatBar` |
| Package family name | `WhatBar.Widget_dpdd06prz7da8` |
| Signature | Unsigned/development only |

The development package is for local and disposable-VM testing. The Store
identity change also changes the package family name, so a development install
must be uninstalled before installing the Store package. WidBar settings are
keyed by the plugin ID `com.ekin.whatbar` and are expected to remain, but this
must be confirmed by the owner after the Store identity exists.

## Values that must never be invented

- A Store ID or product ID.
- A publisher `CN=` value.
- A package family name.
- A package SID.
- An age rating or certification result.
- A privacy policy URL that is not live.

Stop and return to the owner when any of these values is required.
