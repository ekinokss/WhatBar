# WhatBar privacy policy

Last updated: 2026-12-06
Applies to: WhatBar 0.1.0 and later, including the Microsoft Store widget and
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

The only network activity associated with the product is the user's own
ZapFast/WhatsApp connection, which is owned and operated by ZapFast and is
outside WhatBar. ZapFast and WhatsApp have their own terms and privacy
practices. WhatBar does not control those services.

Microsoft Store services may process installation, update, licensing and
diagnostic information under Microsoft's own privacy statement. WhatBar does
not receive a Store-operated analytics feed.

## Local storage

Settings and pins are stored locally by the WidBar host or in the WhatBar
package data directory. WhatBar does not store message history.

Optional diagnostic logging is disabled by default. When enabled, logs are
stored locally in the package data directory and are not uploaded by WhatBar.

The standalone status window writes a minimal local lifecycle log to
`%LOCALAPPDATA%\WhatBar\standalone.log`. It records launch phases and exception
types only; it does not record messages, conversation names, account
identifiers, discovery tokens, pipe tokens or notification content.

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
