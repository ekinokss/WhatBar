# WidBar Showcase submission plan

Status: prepared. **Do not open a catalog PR until the Microsoft Store listing is
publicly available.** The Store identity is assigned; the catalog icon URL and
Store availability still need to be live.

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

## Proposed entry

Use this entry only after the Store listing is public and the icon URL resolves.
The icon URL below is proposed for GitHub Pages (`main` / `/docs`) and is not
live until Pages is enabled.

```json
{
  "id": "whatbar",
  "pluginId": "com.ekin.whatbar",
  "name": "WhatBar",
  "summary": "Unread WhatsApp conversations from ZapFast on your Windows taskbar.",
  "description": "WhatBar is a WidBar widget that shows unread WhatsApp conversations from the separately installed ZapFast compatibility backend. It supports unread counts, muted, archived and locked-chat filtering, pinned chats, a conversation whitelist and an interactive flyout. WhatBar is an unofficial integration and is not affiliated with, endorsed by or supported by WhatsApp, Meta, ZapFast or WidBar. WidBar and the ZapFast compatibility backend are required for live data; a built-in demo mode shows the interface without an account.",
  "publisher": "ekinoks",
  "category": "information",
  "storeProductId": "9NFQV9LL7GX1",
  "iconUrl": "https://ekinokss.github.io/WhatBar/assets/whatbar-256.png",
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

- Use a square PNG, at least 256×256; `docs/assets/whatbar-256.png` is prepared
  from the project's 256×256 app icon.
- The public URL must be stable HTTPS with no authentication or expiring
  redirect. Proposed: `https://ekinokss.github.io/WhatBar/assets/whatbar-256.png`.
- Keep the artwork original and theme-neutral. Do not use WhatsApp or Meta
  logos or imply affiliation.
- Check the icon in WidBar Showcase at 100%, 125% and 150% scaling.

## Submission procedure

1. Confirm the Store listing is live at
   https://apps.microsoft.com/detail/9NFQV9LL7GX1.
2. Confirm the icon URL returns the intended PNG.
3. Fork `andelby/widbar`.
4. Add the entry to the `widgets` array in `catalog.json`.
5. Keep `schemaVersion` at `1` unless the WidBar maintainer says otherwise.
6. Validate the JSON and confirm:
   - unique `id` and `pluginId`;
   - `pluginId` is exactly `com.ekin.whatbar`;
   - `publisher` is `ekinoks`;
   - `storeProductId` is exactly `9NFQV9LL7GX1`;
   - `iconUrl` returns a real PNG;
   - `category` is `information`.
7. Open a pull request titled `Add WhatBar widget`.
8. Include the Store link, plugin ID, screenshots and a note that the backend is
   a separate GitHub download.

Do not submit the catalog PR before the Store listing is publicly available.
