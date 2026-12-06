# WidBar Showcase submission plan

Status: draft. Do not open a catalog PR until the Store listing exists and the
real Store product ID is assigned.

## Current schema

The WidBar catalog is `catalog.json` in
[`andelby/widbar`](https://github.com/andelby/widbar). The inspected catalog
uses `schemaVersion: 1` and these categories:

`system`, `media`, `productivity`, `information`, `utility`.

Each widget entry requires:

| Field | Requirement |
| --- | --- |
| `id` | Unique catalog id |
| `pluginId` | Must match the widget's WidBar plugin id |
| `name` | Display name |
| `summary` | Short description |
| `description` | Longer description |
| `publisher` | Publisher name |
| `category` | One of the catalog categories |
| `storeProductId` | Microsoft Store product id |
| `iconUrl` | Absolute public icon URL |

Optional: `localizations`, and `tags` is read by the website but is not part of
the documented minimum.

The current WidBar SDK documentation also describes the AppExtension
`com.widbar.widget`, `Public/plugin.json`, and the Store package flow:

- [Packaging and Publishing](https://github.com/andelby/widbar-widget-template/wiki/Packaging-and-Publishing)

## Proposed entry

Replace the placeholders only after the Store listing exists.

```json
{
  "id": "whatbar",
  "pluginId": "com.ekin.whatbar",
  "name": "WhatBar",
  "summary": "Unread WhatsApp conversations from ZapFast on your Windows taskbar.",
  "description": "WhatBar is a WidBar widget that shows unread WhatsApp conversations from the separately installed ZapFast compatibility backend. It supports unread counts, muted, archived and locked-chat filtering, pinned chats, a conversation whitelist and an interactive flyout. WhatBar is an unofficial integration and is not affiliated with, endorsed by or supported by WhatsApp, Meta, ZapFast or WidBar. WidBar and the ZapFast compatibility backend are required for live data; a built-in demo mode shows the interface without an account.",
  "publisher": "<Store publisher display name>",
  "category": "information",
  "storeProductId": "<STORE_PRODUCT_ID>",
  "iconUrl": "https://<stable-public-host>/whatbar-512.png",
  "localizations": {
    "tr-TR": {
      "name": "WhatBar",
      "summary": "ZapFast üzerinden okunmamış WhatsApp sohbetlerini Windows görev çubuğunda gösterir.",
      "description": "WhatBar, ayrı olarak kurulan ZapFast uyumluluk arka ucu üzerinden okunmamış WhatsApp sohbetlerini gösteren bir WidBar widget'ıdır. WhatBar resmî bir WhatsApp ürünü değildir; WhatsApp, Meta, ZapFast veya WidBar ile bağlantılı değildir. Canlı veri için WidBar ve ZapFast uyumluluk arka ucu gerekir; hesap gerektirmeyen bir demo modu da vardır."
    }
  }
}
```

## Icon requirements

The catalog documentation requires a public icon URL. Observed catalog icons
are square PNGs at 256×256 and 500×500. Use:

- a square PNG, at least 256×256, preferably 512×512;
- a stable public HTTPS URL with no authentication or expiring redirect;
- transparent or theme-neutral artwork that remains legible at small sizes;
- no WhatsApp or Meta logo, and no text that implies affiliation;
- a URL that the WidBar host can download directly.

Test the icon in the WidBar Showcase and at 100%, 125% and 150% scaling.

## Submission procedure

1. Confirm the Store listing is live and the exact product ID is assigned.
2. Fork `andelby/widbar`.
3. Add the entry to the `widgets` array in `catalog.json`.
4. Keep `schemaVersion` at `1` unless the WidBar maintainer says otherwise.
5. Validate the JSON and confirm:
   - unique `id` and `pluginId`;
   - `pluginId` is exactly `com.ekin.whatbar`;
   - `category` is `information`;
   - `storeProductId` is the real Store ID;
   - `iconUrl` returns a real PNG.
6. Open a pull request titled `Add WhatBar widget`.
7. Include the Store link, plugin ID, screenshots and a note that the backend is
   a separate GitHub download.

Do not invent a Store product ID, do not submit before the Store listing exists,
and do not open the PR as part of this milestone.
