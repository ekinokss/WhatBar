# Store listing copy

Status: final 1.1.0.0 upload copy prepared for owner submission. The currently
published Store package remains `ekinoks.WhatBar` 1.0.1.0. The Store identity,
product ID and product links are assigned. The privacy-policy URL is live over
HTTPS. Nothing in this file has been submitted to Microsoft.

## Listing fields

| Field | Value |
| --- | --- |
| Product name | **WhatBar** (reserved) |
| Store ID | `9NFQV9LL7GX1` |
| Store URL | https://apps.microsoft.com/detail/9NFQV9LL7GX1 |
| Store protocol | `ms-windows-store://pdp/?productid=9NFQV9LL7GX1` |
| Publisher display name | `ekinoks` |
| Category | **Personalization** (recommended); Productivity is an acceptable alternative if the owner prefers |
| Pricing | Free |
| Primary language | English (United States) |
| Supported architecture | x64 |
| Minimum Windows | Windows 11 22H2 (build 22621) |
| Package version | `1.1.0.0` (proposed; adopted package remains `1.0.1.0`) |
| Store logo | `assets/StoreLogo-300x300.png` |
| Screenshots | Four files under `assets/screenshots/` |
| Support URL | `https://github.com/ekinokss/WhatBar/issues` |
| Privacy policy URL | `https://ekinokss.github.io/WhatBar/privacy/` (live) |
| Copyright | `© 2026 ekinoks` |
| What's new | Leave empty for the first submission |

## Short description

> Unread WhatsApp conversations from ZapFast, on your Windows 11 taskbar through
> WidBar. Includes a clearly labelled account-free demo.

Character count: 133 (safe for Store cards; the optional field allows more).

## Full description

Paste this plain-text block:

```text
Requires WidBar from the Microsoft Store and the separate, unsigned ZapFast
compatibility backend from GitHub Releases. WhatBar is an unofficial
integration and is not affiliated with, endorsed by or supported by WhatsApp,
Meta, ZapFast or WidBar. Live WhatsApp data requires a WhatsApp account linked
in ZapFast. The built-in demo works without an account or backend.

The WhatBar onboarding window explains the one-time external setup handoff. It
does not download or run the unsigned backend itself. Its install, migration,
update and resume actions open the official release page or the separately
installed WhatBar setup app. The backend and setup app are unsigned; Windows
may warn, and Smart App Control may block them. WhatBar does not bypass those
controls.

WhatBar is a lightweight WidBar widget that shows unread WhatsApp conversations
from the separately installed ZapFast compatibility backend. It keeps WhatsApp
in ZapFast and gives you a compact taskbar preview and an interactive flyout.

FEATURES

- Unread conversation or message counts on the Windows 11 taskbar.
- A flyout with conversation previews, timestamps and per-conversation counts.
- Mute, archive and locked-chat filtering.
- Account-scoped pinned conversations and a searchable whitelist.
- Configurable sorting, density, previews, avatars and notification privacy.
- Exact-chat navigation when you click a conversation.
- Account-wide mark-all-read only after you explicitly activate and confirm it.
- A clearly labelled, account-free demo mode for reviewing the interface.
- Bundled license and third-party notices, reachable from the app.
- No telemetry and no project-operated account.

HOW IT WORKS

WhatBar is a display layer. ZapFast remains the only WhatsApp session owner and
the authority for messages, read state and calls. WhatBar receives a bounded
snapshot over a user-local named pipe. Snapshot delivery is read-only. The two
outbound actions are explicit and user-initiated:

- opening a selected conversation in ZapFast;
- marking all authorized chats read after confirmation.

WhatBar does not log in, pair a device, send messages or create a second
WhatsApp connection. It does not read the ZapFast archive or credential store
directly.

DEMO MODE

Open WhatBar from Start and choose Preview demo. The demo is labelled SIMULATED
DATA, uses synthetic conversations only, and does not open a WhatsApp
connection, read a real bridge, navigate a real chat or mark anything read.
Demo state is temporary and is deleted when the window closes.

REQUIREMENTS

- Windows 11 22H2 or later, x64.
- WidBar 1.3.x from the Microsoft Store.
- The separate WhatBar-compatible ZapFast backend from GitHub Releases for live
  data. The backend is unsigned; Windows may show an unknown-publisher warning.
- A WhatsApp account linked in ZapFast for live data. Use only an account you
  are willing to test; account enforcement is external and opaque.

PRIVACY

WhatBar does not include telemetry, analytics, advertising or a remote account.
Conversation data is not transmitted to the WhatBar project. Settings and pins
are stored locally. The full policy is linked from the Store listing.

UNOFFICIAL INTEGRATION AND ACCOUNT RISK

WhatsApp does not support unofficial clients. WhatBar cannot guarantee that an
account will not be limited or banned. Do not use a primary account unless you
understand and accept that risk. WhatBar is not a WhatsApp or Meta product.

SUPPORT

Use the project's GitHub issue tracker. Do not post WhatsApp identifiers,
message content, bridge tokens, credentials or private paths in a public issue.
```

## Product features (Partner Center bullets)

Use these one per line; each is under 200 characters.

- Unread WhatsApp counts on the Windows 11 taskbar through WidBar.
- Flyout with previews, timestamps and per-conversation counts.
- Account-free demo with clearly labelled simulated data.
- Mute, archive and locked-chat filtering with pinned conversations.
- Configurable sorting, density, previews and notification privacy.
- Exact-chat navigation from a clicked conversation.
- Mark-all-read only after explicit activation and confirmation.
- Bundled license and third-party notices, reachable from the app.
- No telemetry and no project-operated account.
- Local settings and pins; no message history stored by WhatBar.
- Requires the separate ZapFast compatibility backend for live data.

## Keywords

Up to seven search terms:

1. WidBar
2. taskbar widget
3. WhatsApp unread
4. ZapFast
5. Windows 11
6. message notifications
7. productivity

## Screenshot captions

| File | Caption |
| --- | --- |
| `01-status-1920x1080.png` | Status and setup: see WidBar, the backend and the widget without an account. |
| `02-demo-1920x1080.png` | Account-free demo with clearly labelled synthetic conversations. |
| `03-demo-flyout-1920x1080.png` | Taskbar preview and flyout with demo unread counts and previews. |
| `04-licenses-1920x1080.png` | Read the bundled WhatBar license and third-party notices from the app. |

## Listing risks for owner review

- The product depends on WidBar and a separately distributed unsigned backend.
  The dependency disclosure must remain the first paragraph.
- WhatsApp/Meta and WidBar names are used descriptively. Do not imply
  endorsement or use their logos.
- The replacement icon is original project artwork with no WhatsApp/Meta
  motif. The owner should still obtain trademark advice before submission if
  advised. See `ICON-REVIEW.md` and `LEGAL-REVIEW.md`.
- Screenshots were recaptured from the Store-identity package
  (`ekinoks.WhatBar` 1.0.0.0) in a clean guest. The current 1.0.1.0 package
  reuses the same UI and assets. The status image shows WidBar and the backend
  as **Not found** because that guest did not include them; do not edit the UI
  text to imply otherwise.
- The package embeds the license and notice files, but Microsoft's
  redistributable-code terms still require owner/legal review of end-user terms
  and indemnity. See `REDISTRIBUTION-CHECKLIST.md`.
- Microsoft may reject the product for the unofficial integration, dependency
  model, privacy presentation or testability. No certification result is
  claimed.
