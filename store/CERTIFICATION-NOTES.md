# Notes for certification

Use this text in the Partner Center **Notes for certification** field after
reviewing it against the exact submitted package. It is not a certification
result.

Submission context:

- Product: WhatBar
- Store ID: `9NFQV9LL7GX1`
- Identity: `ekinoks.WhatBar`
- Publisher: `ekinoks` (`CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`)
- Package version: `1.1.0.0` (upload package; currently published package remains `1.0.1.0`), x64
- WidBar plugin ID: `com.ekin.whatbar`

## Suggested notes

> WhatBar is a WidBar taskbar widget, not a standalone WhatsApp client. It
> requires WidBar from the Microsoft Store and the separate WhatBar-compatible
> ZapFast backend from GitHub Releases for live data.
>
> **Account-free review path**
>
> 1. Install WhatBar from the submitted package.
> 2. Launch **WhatBar** from Start. A status/setup window opens; it does not
>    connect to WhatsApp.
> 3. Choose **Preview demo**.
> 4. The demo is labelled **SIMULATED DATA** and uses synthetic conversations
>    only. It does not open a WhatsApp connection, read a real bridge, navigate a
>    real chat, send a message or mark anything read.
> 5. Close the demo window. Temporary demo state is discarded.
> 6. Choose **Licenses** in the footer to open the bundled MIT license and
>    third-party notices page. It is local to the package and needs no network.
>
> **Live widget path (optional; requires external software and an account)**
>
> 1. Install WidBar 1.3.x from the Microsoft Store.
> 2. Install the separate ZapFast compatibility backend from GitHub Releases.
>    The backend and setup utility are unsigned; an unknown-publisher warning is
>    expected. Do not disable SmartScreen or Smart App Control.
> 3. Start the backend with the WhatBar bridge. WhatBar never starts it
>    automatically.
> 4. Add **WhatBar** from WidBar's **Layout** page.
> 5. Live data requires a WhatsApp account linked in ZapFast. Use only a
>    dedicated test account, never a personal or production account.
>
> **Onboarding and external setup handoff**
>
> The Store app's onboarding window inventories WidBar, WhatBar, the compatible
> backend and Microsoft prerequisites. It performs a read-only GitHub release
> metadata check and never downloads or executes the unsigned backend itself.
> Install, migration, update and resume actions open the official release page
> or an already-installed WhatBar setup app only after an explicit user action.
> The separate setup app performs the authenticated download, digest and
> build-attestation verification, recovery backup and journaled installation.
> Migrating a real per-machine ZapFast MSI requires a Windows administrator
> prompt; the elevated setup replaces only the program files and preserves the
> account, session, archive and settings directories. It does not disable
> SmartScreen or Smart App Control.
>
> **Capabilities and data**
>
> WhatBar declares only `runFullTrust`, which is required for the packaged
> WinUI 3 desktop host, WidBar AppExtension/COM integration and the user-local
> authenticated named pipe. It does not request elevation, install services or
> drivers, and declares no unrelated capabilities. It has no telemetry and does
> not transmit conversation data to the project.
>
> **Demo limitations**
>
> The demo is offered so the interface can be reviewed without an account or
> real WhatsApp data. It does not demonstrate live WhatsApp connectivity. The
> backend is unsigned and may be blocked by policy in the certification
> environment.

## Reviewer checklist

- [ ] Launch from Start and confirm the standalone status window opens.
- [ ] Confirm **Preview demo** opens and displays the SIMULATED DATA banner.
- [ ] Confirm demo navigation and mark-all-read controls are inert.
- [ ] Confirm **Licenses** opens the bundled notices page without a network
      request.
- [ ] Confirm no WhatsApp login, QR pairing or second session is requested.
- [ ] Confirm the package identity and publisher match the Partner Center
      product.
- [ ] Confirm only `runFullTrust` is declared.
- [ ] Confirm the privacy policy URL is publicly reachable over HTTPS.
- [ ] If live testing is required, use a dedicated test account and the
      separately installed backend; do not use the owner's primary account.

## Known qualification limits

- The offline qualification used the synthetic `WhatBar.BridgeProbe` fixture.
  No real WhatsApp account was used.
- WACK was not available in the disposable test environment. This is a tooling
  limitation, not a certification result.
- The signed Store package does not exist yet; Microsoft signs it after
  certification.
- The backend remains unsigned and separately distributed.

## Contact

Use the GitHub issue tracker for certification follow-up that does not contain
account data, message content, bridge tokens or credentials.
