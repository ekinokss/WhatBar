# Privacy policy (draft)

Status: draft for Store and repository review. This is a product description,
not legal advice.

## What WhatBar is

WhatBar is a Windows taskbar widget for WidBar. It displays unread WhatsApp
conversation information from a locally installed, separately distributed
ZapFast compatibility backend. WhatBar is not a WhatsApp client and does not
create a WhatsApp session.

## Data WhatBar displays

With the backend connected, WhatBar receives a bounded local snapshot that may
include:

- conversation display names;
- message previews and timestamps;
- unread counts and conversation flags (muted, archived, locked, pinned);
- the active account display name and connection state;
- a current-call projection, when ZapFast reports one.

WhatBar displays this data in the taskbar preview, flyout, widget board tile and
optional Windows notifications. Notification privacy settings are available in
the widget.

## How data is obtained

WhatBar reads a user-local discovery file and connects to a named pipe
published by the ZapFast compatibility backend. The pipe is restricted to the
current Windows user and authenticated with a per-session token. WhatBar does
not read the ZapFast archive or credential store directly.

Snapshot delivery is read-only. WhatBar has two explicit, user-initiated
outbound actions:

- opening the selected conversation in ZapFast;
- marking all authorized chats read after the user activates and confirms the
  control.

ZapFast remains the authority for both actions.

## Collection and transmission

WhatBar does not include telemetry, analytics, advertising or a remote account.
It does not transmit conversation data to the WhatBar project or any third
party.

WhatBar does not make background network requests. The only network access
directly associated with its function is the user's own ZapFast/WhatsApp
connection, which is owned by ZapFast and is outside WhatBar.

Some controls open external destinations when the user activates them: the
WidBar Store page, the WidBar app, the backend setup documentation, the privacy
policy and the project support page. These are user-initiated launches in the
default browser or Store app. The destination may receive standard request data
such as an IP address, user agent or Store context under its own privacy policy.
WhatBar does not fetch these pages in the background or embed tracking.

Widget diagnostic logging is optional and off by default. When enabled, WhatBar
retains fixed categorical events and outcomes with UTC timestamps for at most
seven days or 256 KiB. It never records message text, names, phone numbers,
account/chat/message identifiers, tokens, raw payloads or notification content.
Export creates a local text file under `Documents\WhatBar`; it is never uploaded
by WhatBar.

The standalone status window always writes a local lifecycle log to
`%LOCALAPPDATA%\WhatBar\standalone.log`. It records startup and refresh phase
markers and, on failure, exception text that may include local file paths or
other technical diagnostics. It does not intentionally record message content,
conversation names, phone numbers, account/chat/message identifiers, discovery
or pipe tokens, raw payloads or notification content. The file remains local and
is not uploaded by WhatBar.

## Storage

Settings and pins are stored locally by the WidBar host or in the package data
directory. WhatBar does not store message history. Uninstalling WhatBar does not
delete the ZapFast account, session, archive or settings directories.

## User choices

Users can:

- disable Windows message notifications and notification previews;
- disable call alerts and caller details;
- disable diagnostic logging;
- uninstall WhatBar without deleting the ZapFast profile;
- uninstall the backend separately.

## Unofficial integration

WhatBar is not affiliated with, endorsed by or supported by WhatsApp, Meta,
ZapFast or WidBar. ZapFast uses an unofficial WhatsApp client. Account
enforcement is external and opaque; WhatBar cannot guarantee that an account
will not be limited or banned. Do not use a primary account unless you
understand and accept that risk.

## Contact

Use the project's GitHub issue tracker or security advisory channel. Do not post
WhatsApp identifiers, message content, bridge tokens, credentials or private
paths in a public issue.

## Distribution

The WhatBar widget is distributed through the Microsoft Store. The separate
WhatBar-compatible ZapFast backend and its setup utilities are distributed
through GitHub Releases and are unsigned. Microsoft Store services may process
installation, update, licensing and diagnostic information under Microsoft's
own privacy statement; WhatBar receives no Store-operated analytics feed.

This policy applies to WhatBar 0.1.0 and later, including the Store widget and
the separate backend. The Store submission uses the policy text in
`store/PRIVACY-POLICY.md`.
