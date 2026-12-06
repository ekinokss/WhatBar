# Microsoft Store submission preparation

> The submission-ready material is now in [`../../store/`](../../store/README.md).
> This document remains background and policy notes.

Status: draft only. No Store account was created, no name was reserved, no
product ID exists and nothing was submitted.

Offline qualification: the current release candidate was installed and
exercised in `DevTest-Win11` with the shared test certificate and synthetic
bridge data. WACK and Store certification were not run. See
[`../audits/m7e-d-qualification.md`](../audits/m7e-d-qualification.md).

## Store description preamble

The Store description must disclose the external dependencies first:

> **Requires WidBar from the Microsoft Store and the separate ZapFast
> compatibility backend from GitHub Releases.** WhatBar is an unofficial
> integration and is not affiliated with, endorsed by or supported by
> WhatsApp, Meta, ZapFast or WidBar. Live WhatsApp data requires a WhatsApp
> account linked in ZapFast. A built-in demo mode shows the widget without an
> account or backend. WhatBar does not log in, pair a device, send messages or
> automate account actions.

## Short description

> Unread WhatsApp conversations from ZapFast, on your Windows 11 taskbar
> through WidBar.

## Full description draft

WhatBar is a lightweight WidBar widget that shows unread WhatsApp
conversations from the separately installed ZapFast compatibility backend. It
keeps WhatsApp in ZapFast and gives you a compact taskbar preview and an
interactive flyout.

Features:

- unread conversation or message counts on the taskbar;
- a compact flyout with previews, timestamps and per-conversation counts;
- mute, archive and locked-chat filtering;
- account-scoped pinned conversations and a searchable whitelist;
- configurable sorting, density, previews, avatars and notification privacy;
- exact-chat navigation when you click a conversation;
- account-wide mark-all-read only after you explicitly activate and confirm it;
- an account-free demo mode for reviewing the interface.

WhatBar is a display layer. ZapFast remains the only WhatsApp session owner and
the authority for messages, read state and calls. WhatBar receives a bounded
snapshot over a user-local named pipe. Snapshot delivery is read-only; the two
outbound actions are explicit and user-initiated: opening a selected
conversation in ZapFast and marking all authorized chats read after
confirmation.

WhatBar does not include telemetry. Settings and pins are stored locally by the
WidBar host. The widget does not create a second WhatsApp connection.

This is an unofficial integration. WhatsApp does not support unofficial apps;
account enforcement is external and opaque. WhatBar cannot guarantee that an
account will not be limited or banned. Do not use a primary account unless you
understand and accept that risk.

## Required dependency disclosure

Policy 10.2.4 permits a dependency on non-integrated software when it is
disclosed at the beginning of the description. The preamble above is the
disclosure. Do not bury it in a FAQ or release notes.

## Privacy policy

A Store privacy policy URL is required. WhatBar is a packaged Win32/WinUI 3
desktop app and displays personal data from the local ZapFast bridge. The
policy must cover:

- what data is displayed (conversation names, previews, unread counts, call
  state);
- that it is read from a user-local named pipe published by ZapFast;
- that WhatBar has no telemetry and does not transmit data to the project;
- that settings and pins are stored locally by WidBar or in the package data
  directory;
- that diagnostic logging is opt-in and local;
- that uninstalling WhatBar does not delete the ZapFast profile;
- the support contact and the unofficial-integration disclosure.

Draft: [`PRIVACY.md`](PRIVACY.md).

## Certification instructions

Suggested "Notes for certification":

> WhatBar is a WidBar taskbar widget. It requires WidBar, available from the
> Microsoft Store, and the separate ZapFast compatibility backend from GitHub
> Releases for live data.
>
> To review the interface without an account or backend:
> 1. Launch WhatBar from Start.
> 2. Choose **Preview demo**.
> 3. The demo is labelled SIMULATED DATA and uses only synthetic conversations.
>    It does not open a WhatsApp connection, read a real bridge, navigate a real
>    chat or mark anything read.
>
> To test the live widget:
> 1. Install WidBar from the Microsoft Store.
> 2. Install the ZapFast compatibility backend using the GitHub setup
>    instructions. Live data requires an account linked in ZapFast; use a test
>    account only.
> 3. Add WhatBar from WidBar's Layout page.
>
> WhatBar declares `runFullTrust` because it is a packaged WinUI 3 WidBar
> extension and uses packaged COM and authenticated local named pipes to read
> the backend snapshot. It has no telemetry and does not create a WhatsApp
> session.

The demo mode is offered for certification convenience. It does not guarantee
that Microsoft will accept demo-only evidence, and it is not a claim that the
product has been certified.

## `runFullTrust` justification

The package is a packaged desktop WinUI 3 application. It needs full trust for:

- the WidBar widget host integration and packaged COM/toast activation;
- reading the user-local backend discovery file and authenticated named pipe;
- starting the widget process from the WidBar host.

The package does not request elevation, does not install services or drivers,
and does not declare unrelated capabilities. Only `runFullTrust` is declared.
The Store submission must explain this on the Submission options page.

## Store assets

- Use original WhatBar artwork. Do not use WhatsApp or Meta logos.
- Screenshots must show the current UI and the demo label where demo data is
  used.
- Include at least four screenshots: taskbar preview, flyout with demo data,
  demo disclosure, and setup/status window.
- Store logo assets already exist under `src/WhatBar.Package/Images`; review
  them for the current brand and transparency requirements.
- Do not imply that WidBar, WhatsApp or ZapFast endorse WhatBar.

## Identity and package family

The Store reserves the product name and supplies the package identity and
publisher. The current development publisher `CN=WhatBar-Dev` and PFN are not
Store values. Do not invent a product ID or PFN. The plugin ID
`com.ekin.whatbar` remains unchanged.

Existing development installs require uninstall/reinstall after the Store
identity is associated. No production user is affected.

## Remaining risks

- Microsoft may reject the product because of the unofficial WhatsApp
  integration, privacy presentation, trademark use or testability.
- The demo may not be accepted as sufficient evidence of live functionality.
- `runFullTrust` approval is not guaranteed.
- A Store listing is not a substitute for legal review of WhatsApp/Meta terms,
  Microsoft runtime terms or MPL obligations.
