# WidBar Showcase submission

Status: **SUBMITTED — OPEN, NOT MERGED.**

- Pull request: https://github.com/andelby/widbar/pull/43
- Title: `Add WhatBar widget`
- Branch: `ekinokss:add-whatbar-widget` at `5725fce3f7287e96513f7859f30b2ab7a05a36da`
- Base: `andelby/widbar:main`
- Submitted: 2026-12-11

The Store listing is public. The original 256×256 WhatBar icon is included in
PR #43 at `assets/whatbar.png` in the WidBar repository, following the
maintainer's request:

- Store: https://apps.microsoft.com/detail/9NFQV9LL7GX1
- Backend: https://ekinokss.github.io/WhatBar/download/
- Icon URL: https://andelby.github.io/widbar/assets/whatbar.png
- Icon source: `docs/assets/whatbar-256.png` in the WhatBar repository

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
  "iconUrl": "https://andelby.github.io/widbar/assets/whatbar.png"
}
```

## Verification

- The Store page returns HTTP 200 with the title
  `WhatBar - Free download and install on Windows | Microsoft Store`.
- The icon is the original 256×256 RGBA PNG (`22A70160…`), copied without
  re-encoding to `assets/whatbar.png` in the PR. The catalog URL follows the
  existing WidBar Pages convention and will resolve after merge.
- The catalog `schemaVersion` remains `1`.
- The PR changes only `catalog.json` and the new `assets/whatbar.png`; no
  unrelated widget, category or repository file is changed.
- The catalog entry is English-only; no localization block is added.
- The required values are exact:
  - `id`: `whatbar`
  - `pluginId`: `com.ekin.whatbar`
  - `publisher`: `ekinoks`
  - `category`: `information`
  - `storeProductId`: `9NFQV9LL7GX1`
  - `iconUrl`: `https://andelby.github.io/widbar/assets/whatbar.png`

## Submission procedure

1. Forked `andelby/widbar` to `ekinokss/widbar`.
2. Created branch `add-whatbar-widget` from `upstream/main` (`73bcac8`).
3. Added the English-only entry and updated `updatedAt`; JSON validation
   passed and both `id` and `pluginId` are unique.
4. Pushed commit `a692b69` and opened PR #43.
5. Pushed follow-up commit `4560c71` removing the proposed localization
   block, keeping the catalog entry English-only.
6. Pushed commit `5725fce` adding the original `assets/whatbar.png` to the
   WidBar repository and pointing the entry at
   `https://andelby.github.io/widbar/assets/whatbar.png`.
7. Did not merge or modify any upstream branch.

## Remaining

- andelby reviews and merges the catalog PR.
- The owner coordinates the Discord announcement with andelby after the PR is
  merged. Draft: [`M8D-LAUNCH.md`](M8D-LAUNCH.md).
