# WhatBar privacy policy

Last updated: 2026-12-10
Applies to: WhatBar 1.1.0.0 and later, including the Microsoft Store widget and
the separate WhatBar-compatible ZapFast backend and setup utilities distributed
through GitHub Releases.

## Summary

WhatBar is a Windows taskbar widget for WidBar. It displays unread WhatsApp
information from a locally installed ZapFast compatibility backend. WhatBar is
not a WhatsApp client, does not create a WhatsApp session and does not send
messages.

WhatBar is published on the Microsoft Store by **ekinoks** under Store ID
`9NFQV9LL7GX1`.

WhatBar does not include telemetry, analytics, advertising or a project-operated
account. It does not transmit conversation data to the WhatBar project or to a
third party controlled by the project.

## Data WhatBar displays

When the backend is connected, WhatBar receives a bounded local snapshot that
may include:

- conversation display names;
- message previews and timestamps;
- unread counts and conversation flags such as muted, archived, locked or
  pinned;
- the active account display name and connection state;
- a current-call projection when ZapFast reports one.

WhatBar displays this information in the taskbar preview, flyout, widget board
tile and optional Windows notifications. Notification privacy settings are
available in the widget.

## How WhatBar obtains data

WhatBar reads a user-local discovery file and connects to a named pipe published
by the ZapFast compatibility backend. The pipe is restricted to the current
Windows user and authenticated with a per-session token. WhatBar does not read
the ZapFast archive, credential store or WhatsApp session files directly.

Snapshot delivery is read-only. WhatBar has two explicit, user-initiated
outbound actions:

- opening the selected conversation in ZapFast;
- marking all authorized chats read after the user activates and confirms the
  control.

ZapFast remains the authority for both actions. WhatBar does not send WhatsApp
messages, create a second session, pair a device or automate account activity.

## Collection and transmission

WhatBar does not collect or transmit conversation data to the project. It has no
telemetry, analytics, advertising SDK or remote account.

WhatBar's standalone onboarding window checks the public GitHub release list
when it opens or regains focus. This is a read-only HTTPS request to
`api.github.com` that retrieves release metadata so the window can show whether
a compatible backend is available. It sends standard request data such as an IP
address and user agent under GitHub's privacy policy; it does not send account,
conversation, credential or profile data, and it does not download an executable
itself.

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
content, message data or credentials to the WhatBar project. The backend's
ZapFast/WhatsApp connection is operated by ZapFast and is outside WhatBar;
ZapFast and WhatsApp have their own terms and privacy practices.

Microsoft Store services may process installation, update, licensing and
diagnostic information under Microsoft's own privacy statement. WhatBar does
not receive a Store-operated analytics feed.

## External links

Some controls open external destinations when the user activates them: the
WidBar Store page, the WidBar app, the backend setup documentation, this privacy
policy, and the project support page. These are user-initiated launches in the
default browser or Store app. The destination may receive standard request data
such as an IP address, user agent or Store context under its own privacy policy.
WhatBar does not fetch these pages in the background, embed tracking, or receive
the destination's data.

## Local storage

Settings and pins are stored locally by the WidBar host or in the WhatBar
package data directory. WhatBar does not store message history.

Widget diagnostic logging is optional and off by default. When enabled, WhatBar
writes fixed categorical events and outcomes with UTC timestamps to
`diagnostics.jsonl` in its package data directory. The retained categories are
start, stop, bridge connected/reconnecting/disconnected/locked, snapshot
applied, ownership acquired/lost, message shown/suppressed, settings committed,
export, and error, with the outcomes ok, rejected, failed or unavailable. It
never records message text, names, phone numbers, account/chat/message
identifiers, tokens, raw payloads or notification content. Retention is seven
days or 256 KiB, whichever is reached first. Turning logging off when settings
are saved deletes WhatBar-owned retained records. Export creates a local `.log`
file under `Documents\WhatBar`; it is never uploaded by WhatBar.

The standalone status window always writes a local lifecycle log to
`%LOCALAPPDATA%\WhatBar\standalone.log`. It records startup and refresh phase
markers and, on failure, exception text that may include local file paths or
other technical diagnostics. It does not intentionally record message content,
conversation names, phone numbers, account/chat/message identifiers, discovery
or pipe tokens, raw payloads or notification content. The file remains local
and is not uploaded by WhatBar.

## Retention and deletion

Local settings, pins and logs remain on the device until the user removes them
or uninstalls the relevant component. Uninstalling WhatBar does not delete the
ZapFast account, session, archive or settings directories. Uninstall the
backend separately if it is no longer wanted.

## User choices

Users can:

- disable Windows message notifications and notification previews;
- disable call alerts and caller details;
- disable diagnostic logging;
- clear local WhatBar settings and pins;
- uninstall WhatBar without deleting the ZapFast profile;
- uninstall the backend separately.

## Security

The local bridge uses a user-scoped named pipe and a per-session token. WhatBar
does not ask users to disable SmartScreen, Smart App Control, certificate
validation or execution policy. The separate backend is unsigned; verify its
release checksum and provenance before running it.

Do not post WhatsApp identifiers, message content, bridge tokens, credentials or
private paths in a public issue.

## Children

WhatBar is a general-purpose desktop utility. It does not knowingly collect
personal information from children. Live data comes from the user's own
WhatsApp account through ZapFast.

## Unofficial integration

WhatBar is not affiliated with, endorsed by or supported by WhatsApp, Meta,
ZapFast or WidBar. ZapFast uses an unofficial WhatsApp client. Account
enforcement is external and opaque; WhatBar cannot guarantee that an account
will not be limited or banned. Do not use a primary account unless you
understand and accept that risk.

## Changes

Material changes to this policy will be published with a new effective date and,
where appropriate, noted in the release notes. The current version is maintained
in the WhatBar repository.

## Contact

Use the project's GitHub issue tracker or security advisory channel:

- https://github.com/ekinokss/WhatBar/issues
- https://github.com/ekinokss/WhatBar/security

Do not include message content, account identifiers, bridge tokens or other
sensitive material in a public report.
