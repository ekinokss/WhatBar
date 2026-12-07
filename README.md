# WhatBar

WhatBar is a Windows taskbar widget for WidBar that shows unread WhatsApp
conversations from [ZapFast](https://github.com/crmne/zapfast). It is a
lightweight notification display, not a second WhatsApp client.

> **Unofficial integration / pre-release.** WhatBar is not affiliated with
> WhatsApp, Meta, ZapFast or WidBar. No public installer is available. The
> project is under active preparation.

## Features

- Taskbar unread badge with conversation or message count modes.
- Compact flyout with unread conversations, previews, timestamps and per-chat
  counts.
- Mute, archive and locked-chat filtering, plus account-scoped pinned chats and
  read shortcuts.
- Searchable, account-scoped chat whitelist: an empty list keeps the normal
  unread view; a populated list restricts tracking to the selected chats.
- Configurable sorting, density, previews, avatars and notification privacy.
- Exact-chat navigation in ZapFast when a row is clicked.
- Global "Mark all as read" for the whole authorized account, subject to the
  existing confirmation and ownership rules.
- Optional native Windows message notifications when enabled; notification
  ownership and fail-closed privacy rules remain in the widget.

## Requirements

- Windows 11 (the package targets Windows 10.0.22621 or newer).
- WidBar 1.3.x; the current qualification used WidBar 1.3.8.0.
- ZapFast 0.21.3 with the WhatBar compatibility patch series in this
  repository. A stock ZapFast does not expose the WhatBar bridge.
- .NET 10 SDK (10.0.404 or later) and an MSBuild installation that can resolve
  both .NET 10 and the Windows Application Packaging Project/DesktopBridge
  targets; the current Windows 11 qualification used a task-local .NET 10 SDK
  plus the Windows SDK `MakeAppx` fallback described in
  `store/M7F-F-SUPPORTED-RUNTIME.md`. Rust 1.98.0 and PowerShell 7 are needed
  only for the ZapFast compatibility build.

The Store widget is self-contained .NET 10. The separately downloaded backend
setup and CLI are framework-dependent and require the official Microsoft .NET
10 Desktop Runtime 10.0.x (x64) to be installed. The runtime is not included in
the backend ZIP and remains subject to Microsoft's own terms.

## Status

The widget is a pre-release developer build. The current package is unsigned
and is intended for local development and isolated testing only. No stable
download, installer, release date or supported-platform promise is implied.

The accepted distribution plan is a Microsoft Store MSIX for the widget and a
separate, unsigned compatible ZapFast backend from GitHub Releases. The project
does not purchase a code-signing certificate or use SignPath. No Store listing
or public backend release exists yet. See
[`docs/public/HYBRID-DISTRIBUTION.md`](docs/public/HYBRID-DISTRIBUTION.md).

## Build

Build the widget and its tests from a checkout:

```powershell
dotnet build src\WhatBar.Widget\WhatBar.Widget.csproj -c Release -p:Platform=x64
dotnet build tests\WhatBar.BridgeProbe\WhatBar.BridgeProbe.csproj -c Release -p:Platform=x64
dotnet build src\WhatBar.Installer\WhatBar.Installer.csproj -c Release -p:Platform=x64
dotnet run --project src\WhatBar.Installer\WhatBar.Installer.csproj -- plan
```

The installer is dry-run by default and never starts ZapFast. Run the synthetic
and real-filesystem installer contracts with
`dotnet run --project tests\WhatBar.InstallerProbe\WhatBar.InstallerProbe.csproj -c Release -p:Platform=x64`.
Backend changes require `--zapfast-version`; an existing profile also requires a
verified `--recovery-plan` (see the installer documentation).

Build the MSIX with Visual Studio/MSBuild from `WhatBar.sln` or
`src\WhatBar.Package\WhatBar.Package.wapproj`. Do not install an unsigned
package over a production WidBar installation.

The ZapFast compatibility source is reconstructed from public upstream plus
the pinned patch kit:

```powershell
pwsh -NoProfile -File integrations/zapfast/scripts/reconstruct.ps1 `
  -WorkspacePath $env:TEMP\whatbar-zapfast `
  -OutputDirectory $env:TEMP\whatbar-zapfast-release
```

The reconstruction is fail-closed, uses the repository-pinned Rust toolchain
and never installs or launches the binary. See
[`integrations/zapfast/README.md`](integrations/zapfast/README.md).

## Privacy architecture

WhatBar is a display layer. ZapFast remains the only WhatsApp session owner and
the authority for messages, read state and calls. The widget connects to a
user-local named pipe published by ZapFast, receives a bounded snapshot and
never sends WhatsApp messages, creates a session, pairs a device or reads
unprotected message stores. The snapshot path is read-only. WhatBar has two
explicit, authenticated, user-initiated commands: opening the selected exact
chat in ZapFast, and marking all authorized chats read after the user activates
and confirms that control. ZapFast remains the authority for both. Settings and
pins are stored by the WidBar host on the local machine. WhatBar does not
include telemetry.

The bridge is optional on the ZapFast side (`--whatbar-bridge`). WhatBar does
not open chats, mark messages read or change account state unless the user
explicitly clicks the relevant control.

## Unofficial WhatsApp client risk

ZapFast uses an unofficial WhatsApp integration. Account enforcement is
external and opaque. WhatBar and the compatibility build are not ban-proof and
nothing in this project removes the underlying risk of using an unofficial
client. Do not use a primary account without understanding and accepting that
risk. The project does not automate account login, pairing, message sending or
read actions.

## Upstream attribution

- ZapFast: Copyright (c) 2026 Carmine Paolino, MIT License.
- WhatBar integration patches and replacement notification sounds: original
  WhatBar work, MIT License.
- WidBar SDK: Copyright (c) 2026 WidBar, MIT License.
- Windows App SDK, Windows App Runtime, VCLibs, WebView2 and related Microsoft
  components retain their own Microsoft license terms; see
  [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) and [`licenses/`](licenses/).

The original Pidgin GPLv2 notification sounds are **not** part of the WhatBar
compatibility build. The embedded sounds are original procedural assets in
[`integrations/zapfast/assets/sounds`](integrations/zapfast/assets/sounds).

## Planned installation and releases

There is no public download or installer yet. The accepted distribution plan
is:

- WhatBar widget: Microsoft Store MSIX, signed by Microsoft after certification.
- Compatible ZapFast backend: separate unsigned GitHub Releases download,
  installed by a backend-only setup utility.
- WidBar Showcase: a catalog entry added only after the Store product ID exists.

The Store package does not contain the backend, and the backend setup utility
does not manage the Store widget. The widget shows setup guidance when WidBar
or the backend is absent. A standalone status window and an account-free demo
are included in the widget application.

See:

- [`docs/public/HYBRID-DISTRIBUTION.md`](docs/public/HYBRID-DISTRIBUTION.md)
- [`docs/public/STORE-SUBMISSION.md`](docs/public/STORE-SUBMISSION.md)
- [`docs/public/BACKEND-RELEASE.md`](docs/public/BACKEND-RELEASE.md)
- [`docs/public/WIDBAR-SHOWCASE.md`](docs/public/WIDBAR-SHOWCASE.md)
- [`docs/public/CODE-SIGNING-POLICY.md`](docs/public/CODE-SIGNING-POLICY.md)
- [`docs/public/PRIVACY.md`](docs/public/PRIVACY.md)

The installer foundation lives in `src/WhatBar.Installer`; it is a dry-run-first
single entry point that detects WidBar, WhatBar and official/portable/compatible
ZapFast, preserves account data and refuses to start a second session. See
[`docs/public/INSTALLER-FOUNDATION.md`](docs/public/INSTALLER-FOUNDATION.md),
with the upgrade plan in
[`docs/public/UPGRADE-ROLLBACK.md`](docs/public/UPGRADE-ROLLBACK.md) and the
package-footprint assessment in
[`docs/public/PACKAGE-FOOTPRINT.md`](docs/public/PACKAGE-FOOTPRINT.md).

## License

WhatBar-owned source is licensed under the MIT License. See [`LICENSE`](LICENSE)
and [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). Third-party components
remain under their respective licenses.
