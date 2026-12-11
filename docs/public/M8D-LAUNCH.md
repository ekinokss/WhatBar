# M8D launch record — 2026-12-11

Status: **Microsoft Store published; production verified; WidBar catalog PR
open.** No Store or backend changes were made in this milestone.

## Public links

- Microsoft Store: https://apps.microsoft.com/detail/9NFQV9LL7GX1
- Backend download page: https://ekinokss.github.io/WhatBar/download/
- WhatBar repository: https://github.com/ekinokss/WhatBar
- WidBar catalog PR: https://github.com/andelby/widbar/pull/43
- Privacy: https://ekinokss.github.io/WhatBar/privacy/
- Terms: https://ekinokss.github.io/WhatBar/terms/

## Production verification (read-only)

- Store package: `ekinoks.WhatBar` **1.1.0.0**, publisher
  `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`, installed from Microsoft Store.
- WidBar: **1.3.8.0** (`30113AndreaDelBello.WidBar-WidgetTaskbarsystem`).
- Compatible backend: ZapFast **0.21.3**, compatibility revision **9**, commit
  `d8c8e04ad28c34377dd4d6971022efc79fa53e03`.
- Setup app: `8EB16F4ED27F000674E830DBDDADE01BE6B3B30301FA39781E9CC944A82CC737`.
- Update helper: `9D1004BB50AC56E4FCA77058AD7742DC6C3786E44316BC30BC6BD7ECB5E776FC`.
- ZapFast is running and the bridge discovery file's PID matches the running
  backend. The WhatBar widget process is running and responding.
- The onboarding/status inventory recognizes the Store widget, WidBar 1.3.8.0
  and the managed 0.21.3 backend.
- Pins SHA-256 (read-only): `164E43CAD38537330380038E801CDC3919C1B5794FE0E380E5E2AF242F89F509`.
- Widget settings/whitelist store SHA-256 (read-only):
  `AA991ACE9F6B36BDD75210FD83479018B12ED77F87B75E16A7356D2781203E92`.
- Startup entry unchanged:
  `"C:\Users\Ekin\AppData\Local\Programs\WhatBar\ZapFast\zapfast.exe" --whatbar-bridge --start-hidden`.
- WhatsApp profile files remain present. No messages were sent, no chats were
  marked read and no applications were restarted during this verification.

## Launch screenshots

- Onboarding: https://ekinokss.github.io/WhatBar/assets/whatbar-onboarding.png
- Taskbar flyout (synthetic demo data):
  https://ekinokss.github.io/WhatBar/assets/whatbar-demo-flyout.png

## Discord announcement draft — do not post on the owner's behalf

> **WhatBar is now on the Microsoft Store!**
>
> WhatBar shows unread WhatsApp conversations from the separately installed
> compatible ZapFast backend on your Windows 11 taskbar through WidBar. It
> includes guided onboarding and an account-free demo with synthetic data.
>
> Install:
> 1. WidBar from the Microsoft Store: https://apps.microsoft.com/detail/9PKLDNM83TP9
> 2. WhatBar: https://apps.microsoft.com/detail/9NFQV9LL7GX1
> 3. Open WhatBar, then install the compatible backend from the official page:
>    https://ekinokss.github.io/WhatBar/download/
> 4. Add WhatBar from WidBar's Layout page.
>
> The backend is a separate unsigned download and uses an unofficial WhatsApp
> client. Review the prerequisites and risk disclosure; use a test account.
>
> Project: https://github.com/ekinokss/WhatBar

## Remaining actions

- andelby reviews and merges the WidBar catalog PR.
- The owner coordinates and posts the Discord announcement after the PR is
  merged.
- No further Store, backend or application changes are required for this
  documentation milestone.
