# WidBar Showcase submission

Status: **SUBMITTED — OPEN, NOT MERGED.**

- Pull request: https://github.com/andelby/widbar/pull/43
- Title: `Add WhatBar widget`
- Branch: `ekinokss:add-whatbar-widget` at `a692b69106ec5b0a22b232e1f5169aa75174f668`
- Base: `andelby/widbar:main`
- Submitted: 2026-12-11

The Store listing is public and the icon URL resolves:

- Store: https://apps.microsoft.com/detail/9NFQV9LL7GX1
- Backend: https://ekinokss.github.io/WhatBar/download/
- Icon: https://ekinokss.github.io/WhatBar/assets/whatbar-256.png

## Submitted catalog entry

```json
{
  "id": "whatbar",
  "pluginId": "com.ekin.whatbar",
  "name": "WhatBar",
  "summary": "Unread WhatsApp conversations from the separately installed ZapFast backend, on your Windows taskbar.",
  "description": "WhatBar is a WidBar widget that shows unread WhatsApp conversations from the separately installed compatible ZapFast backend. It includes guided onboarding, unread counts, conversation previews, muted, archived and locked-chat filtering, pinned chats and a searchable whitelist. WhatBar is not a WhatsApp client: ZapFast remains the only WhatsApp session owner, and read-state actions are explicit and confirmed. A built-in demo shows the interface without an account. WhatBar is an unofficial integration and is not affiliated with, endorsed by or supported by WhatsApp, Meta, ZapFast or WidBar. WidBar and the separate ZapFast compatibility backend are required for live data.",
  "publisher": "ekinoks",
  "category": "information",
  "storeProductId": "9NFQV9LL7GX1",
  "iconUrl": "https://ekinokss.github.io/WhatBar/assets/whatbar-256.png",
  "localizations": {
    "tr-TR": {
      "name": "WhatBar",
      "summary": "Ayrı olarak kurulan ZapFast uyumluluk arka ucu üzerinden okunmamış WhatsApp sohbetlerini Windows görev çubuğunda gösterir.",
      "description": "WhatBar, ayrı olarak kurulan ZapFast uyumluluk arka ucu üzerinden okunmamış WhatsApp sohbetlerini gösteren bir WidBar widget'ıdır. Yönlendirmeli kurulum, okunmamış sayıları, sohbet önizlemeleri, sessize alınmış, arşivlenmiş ve kilitli sohbet filtreleri, sabitlenmiş sohbetler ve aranabilir bir beyaz liste içerir. WhatBar bir WhatsApp istemcisi değildir; WhatsApp oturumunun tek sahibi ZapFast'tır ve okundu işlemleri açık onay gerektirir. Hesap gerektirmeyen bir demo arayüzü de vardır. WhatBar resmî olmayan bir entegrasyondur; WhatsApp, Meta, ZapFast veya WidBar ile bağlantılı değildir. Canlı veri için WidBar ve ayrı ZapFast uyumluluk arka ucu gerekir."
    }
  }
}
```

## Verification

- The Store page returns HTTP 200 with the title
  `WhatBar - Free download and install on Windows | Microsoft Store`.
- The icon URL returns HTTP 200, `image/png`, 256×256.
- The catalog `schemaVersion` remains `1`.
- The PR changes only `catalog.json`: 19 insertions and the `updatedAt`
  timestamp. No unrelated widget, category or repository file is changed.
- The English and Turkish copy follow the existing `localizations` shape used
  by the catalog.
- The required values are exact:
  - `id`: `whatbar`
  - `pluginId`: `com.ekin.whatbar`
  - `publisher`: `ekinoks`
  - `category`: `information`
  - `storeProductId`: `9NFQV9LL7GX1`
  - `iconUrl`: `https://ekinokss.github.io/WhatBar/assets/whatbar-256.png`

## Submission procedure

1. Forked `andelby/widbar` to `ekinokss/widbar`.
2. Created branch `add-whatbar-widget` from `upstream/main` (`73bcac8`).
3. Added the entry and updated `updatedAt`; JSON validation passed and both
   `id` and `pluginId` are unique.
4. Pushed commit `a692b69` and opened PR #43.
5. Did not merge or modify any upstream branch.

## Remaining

- andelby reviews and merges the catalog PR.
- The owner coordinates the Discord announcement with andelby after the PR is
  merged. Draft: [`M8D-LAUNCH.md`](M8D-LAUNCH.md).
