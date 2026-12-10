# Privacy policy

Adopted 2026-12-10. Applies to WhatBar 1.1.0.0 and later, including the
Microsoft Store widget and the separate WhatBar-compatible ZapFast backend and
setup utilities distributed through GitHub Releases.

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

WhatBar does not collect or transmit conversation data to the project or a
third party controlled by the project. It has no telemetry, analytics,
advertising SDK or remote account.

WhatBar's standalone onboarding window checks the public GitHub release list
when it opens or regains focus. This is a read-only HTTPS request to
`api.github.com` that retrieves release metadata so the window can show whether
a compatible backend is available. It sends standard request data such as an IP
address and user agent under GitHub's privacy policy; it does not send account,
conversation, credential or profile data, and it does not download an
executable itself.

The separately installed WhatBar setup app checks the public GitHub release
list when it opens, regains focus, or the user refreshes the release list. This
is a read-only HTTPS request to `api.github.com` that retrieves release metadata
so the setup can show whether
a compatible backend is available. It sends standard request data such as an IP
address and user agent under GitHub's privacy policy; it does not send account,
conversation, credential or profile data, and it does not download an executable
during that check.

When the user starts an install, migration, update or resume action, the setup
downloads the selected backend ZIP, verifies its published digest and build
attestation, reads local installation and profile metadata to prepare a recovery
backup, and writes a local setup log. The setup app does not send conversation
content, message data or credentials to the WhatBar project. The backend's own
ZapFast/WhatsApp connection is operated by ZapFast and is outside WhatBar;
ZapFast and WhatsApp have their own terms and privacy practices.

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
