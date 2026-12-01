# Security policy

## Supported versions

WhatBar is currently a pre-release developer build. There is no supported
public release, installer or version-support window yet. Security reports are
nevertheless welcome.

## Reporting

Use this repository's private GitHub security advisory feature. Do not open a
public issue containing:

- WhatsApp account identifiers, phone numbers or chat contents;
- bridge tokens, discovery-file contents, credentials or session material;
- personal machine paths or private backup locations;
- exploitable details before a fix is available.

If a private advisory channel is not yet available, contact the repository owner
through the public profile rather than posting sensitive material.

## Scope and account risk

WhatBar is a display-only WidBar widget. ZapFast remains the WhatsApp session
owner and the authority for messages, read state and calls. Reports should
identify whether the issue is in WhatBar, the patch kit/reconstruction, or the
upstream ZapFast source.

The ZapFast integration uses an unofficial WhatsApp client. Account
enforcement by WhatsApp/Meta is external and opaque. No configuration,
integration or test can promise that an account will not be limited or banned.
Do not use a primary account for security experiments.

## Safe testing

Use synthetic fixtures and a disposable WidBar host. Do not test against a live
account, create additional WhatsApp sessions, pair devices, send messages,
mark chats read, or run automated GUI actions against a production desktop.
The repository's tests and probes are designed for synthetic data.

## Secrets

WhatBar does not require repository secrets for its build. Do not submit bridge
tokens, discovery files, package data, notification contents or production
configuration in issues, pull requests or test artifacts.
