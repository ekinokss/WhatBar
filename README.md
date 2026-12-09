# WhatBar

WhatBar is a Windows taskbar widget for WidBar that shows unread WhatsApp
conversations from [ZapFast](https://github.com/crmne/zapfast). It is a
lightweight notification display, not a second WhatsApp client.

> **Unofficial integration / pre-release.** WhatBar is not affiliated with
> WhatsApp, Meta, ZapFast or WidBar. No public Store installer is available
> yet. The compatible backend is distributed separately from GitHub Releases.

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
- Microsoft Visual C++ 2015-2022 Redistributable (x64). The compatible
  ZapFast binary loads `VCRUNTIME140.dll`; a missing runtime makes it exit
  with `STATUS_DLL_NOT_FOUND` (`0xC0000135`). This is separate from the .NET
  Desktop Runtime.
- .NET 10 SDK (10.0.404 or later) and an MSBuild installation that can resolve
  both .NET 10 and the Windows Application Packaging Project/DesktopBridge
  targets; the current Windows 11 qualification used a task-local .NET 10 SDK
  plus the Windows SDK `MakeAppx` fallback described in
  `store/M7F-F-SUPPORTED-RUNTIME.md`. Rust 1.98.0 and PowerShell 7 are needed
  only for the ZapFast compatibility build.

The Store widget is self-contained .NET 10. The separately downloaded backend
setup and CLI are framework-dependent and require the official Microsoft .NET
10 Desktop Runtime 10.0.x (x64) to be installed. The runtime is not included in
the backend ZIP and remains subject to Microsoft's own terms. The compatible
ZapFast backend also requires the Microsoft Visual C++ 2015-2022 Redistributable
(x64); both prerequisites are Microsoft components and are not redistributed by
WhatBar.

## Status

The widget is a pre-release developer build. The current package is unsigned
and is intended for local development and isolated testing only. No stable
download, installer, release date or supported-platform promise is implied.

The accepted distribution plan is a Microsoft Store MSIX for the widget and a
separate, unsigned compatible ZapFast backend from GitHub Releases. The project
does not purchase a code-signing certificate or use SignPath. The Store listing
is prepared but not submitted; the backend release channel is live.

Backend release status on 2026-12-09:

- Current compatible backend: `backend-v0.21.3-r8` (prerelease), upstream
  ZapFast v0.21.3, compatibility revision 8, SHA-256
  `0947FDDB35195AFE35F85F03522E7508D73C4D58E4500149C230B0AF3E67B324`.
- `backend-v0.21.3-r7` is **withdrawn**: its update helper did not send the
  GitHub-required User-Agent, so it could not bootstrap or update. Its assets,
  checksums, tag and attestations are preserved for audit; do not install it.
- Automatic publication of qualified prerelease candidates is enabled with the
  publication stop switch cleared. See `store/M8A-AUTOMATION.md` for the
  operational runbook and activation controls.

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

## Backend installation and updates

Preflight prerequisites on Windows:

- Microsoft .NET 10 Desktop Runtime 10.0.x (x64)
- Microsoft Visual C++ 2015-2022 Redistributable (x64)

One-time bootstrap from the published `backend-v0.21.3` package (that package
predates the updater and its installed helper has no `update` command):

1. Download the current `WhatBar-Backend-*.zip` and `backend-channel.json` from
   the GitHub release. Prefer the `backend-v0.21.3-r8` or later release.
2. Verify the ZIP SHA-256 against the release and verify its GitHub build
   attestation (`gh attestation verify <zip> --repo ekinokss/WhatBar`).
3. Extract the ZIP and run the **new** `WhatBar-Installer.exe` once:
   `WhatBar-Installer.exe update --tag backend-v0.21.3-r8 --yes`.
   The new CLI downloads and verifies the public release, creates the automatic
   recovery backup, replaces the backend and installs the corrected helper.
   Do not run the old helper from the published 0.21.3 package; it cannot
   perform this flow.
4. The initial production installation was bootstrapped this way on 2026-12-09
   and now has revision 8 and the corrected helper installed.

Routine updates use the installed helper, either from the ZapFast connection
banner or by running `WhatBar-Installer.exe update --tag <release>`. Updates
are journaled, automatically back up the archive/session databases and the
DPAPI-protected Credential Manager key, and preserve the account, settings,
startup registration and Store widget.

`WhatBar-Installer.exe update --tag <release> --verify-only` performs the full
metadata, asset digest, embedded Sigstore and payload verification without
changing any file.

If an older elevated installation left the per-user installer state directory
with a stale logon-session ACL, run this once from an elevated prompt:

```powershell
WhatBar-Installer.exe repair-state
```

The repair changes only the installer state directory ACL, preserves the
journal and recovery data, and restores normal non-elevated updates.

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

## Installation and releases

The Store widget has not been submitted or listed yet. The accepted
distribution plan is:

- WhatBar widget: Microsoft Store MSIX, signed by Microsoft after certification.
- Compatible ZapFast backend: separate unsigned GitHub Releases download,
  installed by the backend-only setup/CLI. The prerelease channel is live; the
  current compatible backend is `backend-v0.21.3-r8`.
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
