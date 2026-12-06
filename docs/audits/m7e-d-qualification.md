# M7E-D hybrid distribution qualification

Date: 2026-12-06

> **Superseded package numbers:** the corrective M7E-D-R1 pass changed the
> standalone inventory, high-DPI layout, installer recovery policy and setup
> utility. The final artifact hashes and corrective qualification are in
> [`m7e-d-r1-corrections.md`](m7e-d-r1-corrections.md). The package table below
> describes the pre-correction candidate.

Status: guest-qualified release candidate; **not submitted**, **not released**,
and **not tested with a real WhatsApp account**.

## Scope

This record covers the Microsoft Store widget MSIX and the separate unsigned
ZapFast compatibility backend for M7E-D. It does not claim Store certification
or real-account behavior.

## Environment

- Isolated build worktree: `D:\WhatBarM7E-D`, branch
  `m7e-d/hybrid-distribution`.
- Public source baseline: `0fa08b85c4efb69808c21a0f997241d555898856`.
- Test VM: shared `DevTest-Win11`, Windows 11 Enterprise Evaluation 26H2 build
  26300, 4 vCPU, 8 GB, vTPM and Secure Boot, 1280x800 display.
- Guest packages: WidBar 1.3.8.0 and Windows App Runtime 2.7.0; WhatBar
  0.1.0.0 signed only by the guest-local `CN=WhatBar-Dev` test certificate.
- No WhatsApp account, QR pairing, session or message data was used.
- The synthetic side used the repository's `WhatBar.BridgeProbe serve` fixture
  on the real discovery path in the guest user session. It is test data, not a
  WhatsApp connection.

## Package artifacts

| Artifact | Size | SHA-256 |
| --- | ---: | --- |
| Unsigned MSIX (release candidate) | 44,658,927 bytes | `FBFF7BFBF8601C2B33EE64C6651B8AD1EC08979AD0CB832127F3CD1E2D02B569` |
| Guest test-signed MSIX | 44,676,707 bytes | `E4A51C2E0192DDFF26E4A36FE53A1F6B04EB928AE0D89E538BE1A9514CA7733C` |

The package contains 274 files and 114,012,883 bytes when unpacked. It keeps
`Microsoft.WinUI.dll`, WebView2, the .NET runtime and the Windows App Runtime
bootstrap. It contains no ONNX, DirectML, Microsoft.ML, Tensors or DWrite
payloads.

The package identity remains `WhatBar.Widget`, publisher `CN=WhatBar-Dev`,
x64, with only the `runFullTrust` capability. The plugin ID remains
`com.ekin.whatbar`.

## Results

| Check | Result | Evidence |
| --- | --- | --- |
| Start-menu launch shows the standalone status window, not a widget host session | PASS | `01-standalone-running.png` |
| Standalone works with WidBar and backend present | PASS | `01-standalone-running.png` |
| Standalone reports a missing backend with guidance | PASS | `08-backend-not-found.png` |
| Demo opens, reopens and works without a backend | PASS | `02-demo.png` |
| Demo stays synthetic while a bridge reports connected conversations | PASS | `02-demo.png`; observed with the live fixture |
| WidBar discovers WhatBar, places it and reports Running | PASS | `03-widbar-layout.png` |
| WidBar host launch does not open the standalone surface | PASS | observed host log and window state |
| Real taskbar flyout opens from the WidBar notification-area widget | PASS | `04-flyout-connected.png` |
| Synthetic unread conversations render with counts, previews and pin actions | PASS | `04-flyout-connected.png` |
| Exact-chat navigation sends the authenticated request for the clicked row | PASS | `09-navigation.log` (`alpha`, generation 1) |
| Genuine backend publishes schema-1 discovery with a user-readable ACL | PASS | `12-backend-discovery.txt` |
| Packaged widget reads the genuine backend and reports `running, WhatsApp not linked` | PASS | `01-standalone-running.png` |
| Installer refuses to change a running backend | PASS | `05-install-blocked-running.txt` |
| Backend-only update replaces program files and keeps the startup entry | PASS | observed exit 0 and preserved entry |
| Backend-only uninstall removes program/startup and preserves account markers | PASS | `06-uninstall-preserve.txt` |
| Backend-only uninstall leaves WhatBar and WidBar registered | PASS | `06-uninstall-preserve.txt` |
| Backend-only install after removal restores the backend | PASS | `07-install-backend-only.txt` |
| Alternate package identity and plugin ID read the real discovery without VirtualStore mirroring | PASS | `13-alt-identity.txt`, `13-alt-identity-manifest.xml` |
| Trimmed package loads WinUI, WebView2 and the runtime | PASS | `01`–`04`; `11-trim-contents.txt` |
| Mark-all-read GUI confirmation | NOT TESTED | policy/request path covered by `WhatBar.BridgeProbe` selftest |
| Windows App Certification Kit | NOT TESTED | WACK is not installed in the guest |
| High-DPI layout | NOT TESTED | guest used 100% at 1280x800; layout is XAML with a ScrollViewer |
| Real WhatsApp account / real message data | NOT TESTED | prohibited by the account-risk gate |
| Store submission or certification | NOT DONE | no account, reservation or submission |

## Observations and limitations

- After the backend was stopped, the widget retired its rows and showed
  `WhatsApp disconnected`; no stale rows remained.
- The first status probe after a package update once reported `connecting`
  until the window was refreshed. The probe now waits up to five seconds for a
  real frame; subsequent refreshes were correct.
- ZapFast's own GUI cannot start in this VM because the basic display adapter
  has no OpenGL 2.1; its bridge ran headless. This is the known guest graphics
  limitation, not a WhatBar failure.
- The synthetic fixture was run in the interactive user session so its
  discovery file had the same user ACL as a real backend. A session-0 elevated
  fixture produced an unreadable ACL and was discarded as a harness artifact.
- No Store package identity, product ID, reservation or signing certificate
  was created. The `CN=WhatBar-Dev` certificate and signed test MSIX exist only
  for this guest qualification.

## Evidence

The raw guest evidence is stored outside Git in the shared VM evidence folder
`D:\DevTest-Win11\Evidence\m7e-d-r1` and archived under the repository's
`Dev-Backups` Drive folder. It includes the screenshots named above, installer
outputs, package identity, trim inventory, redacted discovery metadata and the
navigation record. No discovery token or WhatsApp data is included.
