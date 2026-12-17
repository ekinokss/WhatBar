# WhatBar

<p align="center">
  <a href="https://apps.microsoft.com/detail/9NFQV9LL7GX1?mode=direct">
    <img src="https://get.microsoft.com/images/en-us%20dark.svg" width="220" alt="Get WhatBar from Microsoft Store">
  </a>
</p>

WhatBar is a Windows 11 taskbar widget for [WidBar](https://apps.microsoft.com/detail/9PKLDNM83TP9) that shows unread WhatsApp conversations from a separately installed, compatible [ZapFast](https://github.com/crmne/zapfast) backend. It is a lightweight notification display, not a second WhatsApp client.

> **Unofficial integration.** WhatBar is not affiliated with, endorsed by or supported by WhatsApp, Meta, ZapFast or WidBar. The compatible backend uses an unofficial WhatsApp client. Account enforcement is external and opaque; do not use a primary account unless you understand and accept that risk.

## Screenshots

<table>
  <tr>
    <td width="50%"><img src="docs/assets/whatbar-onboarding.png" alt="WhatBar onboarding window showing WidBar, WhatBar and the compatible ZapFast backend"><br><b>Guided onboarding</b>: checks WidBar, the Store widget and the separately installed backend in one place.</td>
    <td width="50%"><img src="docs/assets/whatbar-demo-flyout.png" alt="WhatBar demo flyout with synthetic conversations, unread counts and pins"><br><b>Taskbar flyout</b>: unread counts, previews and pins. The demo uses synthetic data only.</td>
  </tr>
</table>

## Install for ordinary users

1. **Install WidBar** from the Microsoft Store: [WidBar 1.3.x](https://apps.microsoft.com/detail/9PKLDNM83TP9).
2. **Install WhatBar 1.1.0.0** from the Microsoft Store using the badge above or [the official listing](https://apps.microsoft.com/detail/9NFQV9LL7GX1).
3. **Open WhatBar from Start.** The onboarding window shows the three setup steps and detects WidBar, WhatBar and the compatible backend.
4. **For live data, install the separate compatible backend.** Open the official backend download page, download the current release ZIP, verify its SHA-256, extract it and run `WhatBar-Backend-Setup.exe`. The setup verifies the published digest and GitHub build attestation, creates a recovery backup, preserves your WhatsApp account/session/settings and startup entry, installs the backend and starts ZapFast.
5. **Finish in WidBar.** Sign in to WhatsApp in ZapFast, then add **WhatBar** from WidBar's **Layout** page.

Official backend download page: **https://ekinokss.github.io/WhatBar/download/**

The Store app is the widget and onboarding hub. It never downloads or runs the unsigned backend itself; install, migration, update and resume actions open the official download page or the already-installed WhatBar setup app.

### Try it without an account

Open WhatBar from Start and choose **Try the demo**. The demo uses synthetic conversations, is labelled **SIMULATED DATA**, and does not connect to WhatsApp, read a real bridge or change any account state.

## What you need

**For ordinary use:**

- Windows 11 22H2 or later, x64.
- WidBar 1.3.x from the Microsoft Store.
- WhatBar 1.1.0.0 from the Microsoft Store.
- For live data: the compatible ZapFast backend from the official download page, plus:
  - Microsoft .NET 10 Desktop Runtime 10.0.x (x64)
  - Microsoft Visual C++ 2015-2022 Redistributable (x64)
- A WhatsApp account linked in ZapFast for live data. The demo needs neither an account nor the backend.

The Store widget is self-contained. The separately downloaded backend setup and CLI are framework-dependent and require the official Microsoft .NET 10 Desktop Runtime. The Microsoft runtime and VC++ components are not included in the backend ZIP and remain subject to Microsoft's terms.

## Backend updates

The compatible backend is maintained on the official release channel. The download page reads the public release list and selects the newest eligible release that supports your installed WhatBar version; both Store versions `1.0.1.0` and `1.1.0.0` are supported.

Qualified upstream updates are automatically rebased, contract-tested and published through the project's gated release process. The setup app checks the same channel when it opens and when you start an update. It downloads the exact ZIP, verifies the published SHA-256 and GitHub build attestation, creates a recovery backup and preserves your account, session, settings, pins and startup registration. Installing an update remains your explicit action in WhatBar or the setup app.

At the M8D launch, the current release is `backend-v0.21.3-r9` (compatibility revision 9). Newer compatible releases appear on the same page automatically; no manual revision hunting is required.

## Privacy and safety

WhatBar is a display layer. ZapFast remains the only WhatsApp session owner and the authority for messages, read state and calls. The widget connects to a user-local authenticated named pipe, receives a bounded read-only snapshot and does not create a WhatsApp session, pair a device, send messages or read unprotected message stores.

The widget has no telemetry, analytics, advertising SDK or project-operated account. Settings and pins are stored locally. The only outbound actions are explicit and user-initiated: opening the selected conversation in ZapFast and marking authorized chats read after confirmation.

The separate compatible backend and its setup app are **unsigned**. Windows may show an unknown-publisher or SmartScreen warning, and Smart App Control may block them. WhatBar does not disable SmartScreen, Smart App Control, certificate validation or execution policy. A GitHub attestation proves the exact artifact's build provenance; it is not an Authenticode publisher signature. Do not install a self-signed root certificate to make the backend run.

Read the adopted [privacy policy](https://ekinokss.github.io/WhatBar/privacy/) and [application terms](https://ekinokss.github.io/WhatBar/terms/).

## If something is missing

- The onboarding window lists WidBar, WhatBar and the compatible backend separately and links to the appropriate install or update action.
- To update the backend, open **WhatBar setup** from the Start menu and choose the offered update. The setup checks the current eligible release and shows the exact version before changing anything.
- Setup logs are under `%LOCALAPPDATA%\WhatBar` and `%LOCALAPPDATA%\WhatBar\installer\logs`.
- Do not force-close ZapFast while an update is running. The setup asks it to quit gracefully and waits for it to exit.

## For developers

### Build the widget and installer

Requirements:

- Windows 11 with the Windows 11 SDK.
- .NET 10 SDK (the M8C build used 10.0.100; use a version compatible with your VS 2022 MSBuild).
- Visual Studio 2022 Build Tools with the Windows Application Packaging Project/DesktopBridge targets.
- PowerShell 7.

```powershell
dotnet build src\WhatBar.Widget\WhatBar.Widget.csproj -c Release -p:Platform=x64
dotnet build tests\WhatBar.BridgeProbe\WhatBar.BridgeProbe.csproj -c Release -p:Platform=x64
dotnet build src\WhatBar.Installer\WhatBar.Installer.csproj -c Release -p:Platform=x64
dotnet run --project src\WhatBar.Installer\WhatBar.Installer.csproj -- plan
```

The installer is dry-run by default. Run the synthetic and real-filesystem contracts with:

```powershell
dotnet run --project tests\WhatBar.InstallerProbe\WhatBar.InstallerProbe.csproj -c Release -p:Platform=x64
```

Build the MSIX with Visual Studio/MSBuild from `WhatBar.sln` or `src\WhatBar.Package\WhatBar.Package.wapproj`. Do not install an unsigned package over the production Store installation.

### Build the compatible backend

Rust 1.98.0 and PowerShell 7 are required. The upstream commit and patch kit are pinned; reconstruction is fail-closed and never installs or launches the binary.

```powershell
pwsh -NoProfile -File integrations/zapfast/scripts/reconstruct.ps1 `
  -WorkspacePath $env:TEMP\whatbar-zapfast `
  -OutputDirectory $env:TEMP\whatbar-zapfast-release
```

See [`integrations/zapfast/README.md`](integrations/zapfast/README.md) for the patch inventory, source manifest and reconstruction contract. The release automation and publication controls are documented in [`store/M8A-AUTOMATION.md`](store/M8A-AUTOMATION.md).

### Advanced installer and recovery

The CLI remains available for advanced and recovery use:

```powershell
WhatBar-Installer.exe update --tag <release> --verify-only
WhatBar-Installer.exe update --tag <release> --yes
WhatBar-Installer.exe recover --resume
```

Updates are journaled and create a verified backup of the archive/session databases and the DPAPI-protected Credential Manager key. The installer foundation lives in `src/WhatBar.Installer`; see [`docs/public/INSTALLER-FOUNDATION.md`](docs/public/INSTALLER-FOUNDATION.md), [`docs/public/UPGRADE-ROLLBACK.md`](docs/public/UPGRADE-ROLLBACK.md) and [`docs/public/PACKAGE-FOOTPRINT.md`](docs/public/PACKAGE-FOOTPRINT.md).

## Upstream attribution

- ZapFast: Copyright (c) 2026 Carmine Paolino, MIT License.
- WhatBar integration patches and replacement notification sounds: original WhatBar work, MIT License.
- WidBar SDK: Copyright (c) 2026 WidBar, MIT License.
- Windows App SDK, Windows App Runtime, VCLibs, WebView2, .NET and related Microsoft components retain their own Microsoft license terms; see [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) and [`licenses/`](licenses/).

The original Pidgin GPLv2 notification sounds are **not** part of the WhatBar compatibility build. The embedded sounds are original procedural assets in [`integrations/zapfast/assets/sounds`](integrations/zapfast/assets/sounds).

## License

WhatBar-owned source and compiled binaries are licensed under the MIT License. See [`LICENSE`](LICENSE) and [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). Third-party components remain under their respective licenses.

## Documentation

- [Store listing](https://apps.microsoft.com/detail/9NFQV9LL7GX1)
- [Official backend download page](https://ekinokss.github.io/WhatBar/download/)
- [Privacy policy](https://ekinokss.github.io/WhatBar/privacy/) and [application terms](https://ekinokss.github.io/WhatBar/terms/)
- [Hybrid distribution](docs/public/HYBRID-DISTRIBUTION.md)
- [Backend release process](docs/public/BACKEND-RELEASE.md)
- [WidBar Showcase submission](docs/public/WIDBAR-SHOWCASE.md)
- [Code signing policy](docs/public/CODE-SIGNING-POLICY.md)
