# Partner Center identity fields

Status: **assigned and verified**. The Store package was built with these
values. The development identity remains unchanged in Git and on the host.

## Store identity

| Partner Center field | Value |
| --- | --- |
| Product name | **WhatBar** |
| Store ID | **9NFQV9LL7GX1** |
| Package/Identity/Name | `ekinoks.WhatBar` |
| Package/Identity/Publisher | `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21` |
| Package/Properties/PublisherDisplayName | `ekinoks` |
| Package family name | `ekinoks.WhatBar_02zscfqw94596` |
| Store URL | https://apps.microsoft.com/detail/9NFQV9LL7GX1 |
| Store protocol | `ms-windows-store://pdp/?productid=9NFQV9LL7GX1` |
| WidBar plugin ID | `com.ekin.whatbar` |

The PFN was independently derived from the identity name and publisher and
matches the assigned value exactly.

The current submission package is version `1.0.1.0` (M7F-G). The earlier
`1.0.0.0` package was uploaded as M7F-C and must not be reused under the same
identity with different contents.

## Package SID and seller details

The Package SID is not written into the manifest and is not needed for the
Partner Center upload. It is created for the installed Store package and can be
recorded after the owner installs the certified Store build. The Partner Center
seller/publisher ID is account-level and is not part of the package manifest.

## Privacy policy URL

Live GitHub Pages URL:

`https://ekinokss.github.io/WhatBar/privacy/`

The page is served from `main` / `/docs` over HTTPS and was verified public; see
[`GITHUB-PAGES.md`](GITHUB-PAGES.md). Use this exact URL in Partner Center.

## Development identity (preserved, do not submit)

| Field | Value |
| --- | --- |
| Identity name | `WhatBar.Widget` |
| Publisher | `CN=WhatBar-Dev` |
| Publisher display name | `WhatBar` |
| Package family name | `WhatBar.Widget_dpdd06prz7da8` |
| Signature | Unsigned/development only |

The tracked development manifest was restored byte-for-byte after the Store
build. The registered production layout still uses the development identity and
was not modified.

## Rules

- Do not change the Store identity after submission without a package-family
  migration plan.
- Increment the four-part package version for every subsequent Store submission.
- Keep `com.ekin.whatbar` unchanged so WidBar settings remain addressable.
- Do not use the development identity for a Store upload.
