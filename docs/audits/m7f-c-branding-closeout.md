# M7F-C branding, notices and Store closeout

Date: 2026-12-07

Status: final unsigned Store package prepared with the replacement WhatBar
identity, bundled license/notices payload and refreshed screenshots. No Store
submission, public binary release, paid signing, production-package change or
live-account test was performed.

## Repositories

| Repository | Branch | Baseline |
| --- | --- | --- |
| `ekinokss/whatbar` | `m7f-c/branding-closeout` | main `82e07121d3c641fc70953e272043c491f3561d97` |
| `ekinokss/zapfast-whatbar` | unchanged | No shared IPC, data or action change in this milestone |

The milestone touches WhatBar presentation, packaging and publication material
only. ZapFast remains the single WhatsApp session owner; no protocol, bridge or
account behavior was changed.

## Account safety

- No real WhatsApp account, QR pairing, session, message send or live bridge was
  used.
- All UI checks used the account-free demo with synthetic conversations.
- The backend was not installed or started in this run.

## Changes

- Replaced the green speech-bubble mark with an original blue-to-teal rounded
  square, white bold W and amber unread dot.
- Regenerated all package icon/tile rasters, the 300x300 Store tile and the
  256x256 Showcase icon.
- Updated the taskbar preview, flyout, call flyout and standalone header to the
  new mark and accent.
- Bundled the MIT license, `THIRD-PARTY-NOTICES.md`, the exact dependency
  license texts, the release SBOMs and a local `Licenses/notices.html` in the
  MSIX.
- Added a **Licenses** action to the standalone footer with a dialog and a
  local-page fallback.
- Replaced unconditional attestation wording in the window, setup form and
  public signing guidance with checksum-first, conditional-attestation wording.
- Corrected the stale "Pages not live" statements now that the privacy policy
  is live over HTTPS.
- Refreshed the Store screenshots from the final Store-identity package.

## Final package

- File: `WhatBar-1.0.0.0-x64-store.msixupload`
- Size: 44,934,561 bytes
- SHA-256: `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`
- Bundle SHA-256:
  `401A5605DB1E23F1DE35372F6825ABA05F46D17B0DA6FCD4D2ADCE4E05509662`
- Inner application MSIX SHA-256:
  `16CC6C7C173BCE8DF7222008FA707408C91A41EA40ADAC4704860132D1D79B16`
- Identity `ekinoks.WhatBar`, publisher
  `CN=E8B8A6B8-AEB4-48D6-8107-61B30E367A21`, version `1.0.0.0`, x64, plugin
  `com.ekin.whatbar`.
- 288 application files / 114,070,307 bytes unpacked; bundle totals 332 files /
  114,507,200 bytes including four scale resource packages.
- 45 license, notice, SBOM and reference files under `Licenses/`.
- Only `runFullTrust`; Windows App Runtime 2.6.4 and VCLibs dependencies.
- No ONNX, DirectML, Windows ML or Tensors payload.
- Unsigned; no development certificate applied.

## Focused guest checks

The signed test copy of the inner MSIX used a disposable self-signed certificate
for installation only. It is not a Store signature and is not the submitted
artifact.

| Check | Result | Evidence |
| --- | --- | --- |
| Clean install of the test package | PASS | `ekinoks.WhatBar_1.0.0.0_x64__02zscfqw94596`, status Ok |
| Standalone launch | PASS | Status window with new W header and package metadata |
| Demo window and SIMULATED DATA | PASS | Synthetic conversations, new W mark, deferred actions |
| Licenses dialog | PASS | Title and bundled-local explanation |
| Bundled notices page | PASS | `Licenses/notices.html` opened from the installed MSIX path |
| New identity at taskbar/header/tile sizes | PASS | Installed taskbar icon and generated raster review |
| Privacy page | PASS | Live HTTPS page verified in M7F-B |
| Production package untouched | PASS | No write to `D:\WhatBarM6B\layout`; registered package still `WhatBar.Widget` 0.1.0.0 at that path, with a fresh read-only manifest archived |
| WidBar Layout recapture | NOT TESTED / BLOCKED | Clean guest has no WidBar; no installable package available |
| WACK | NOT TESTED | Not available in the offline environment; out of scope |
| Live WhatsApp/account test | NOT PERFORMED | Account-safety gate; no real account used |

The WidBar Layout screenshot was removed rather than edited or reused with the
superseded green icon. The refreshed set uses a real bundled-notices screenshot
in its place.

## Unresolved items

- Microsoft's redistributable-code terms require significant primary
  functionality, end-user terms at least as protective as Microsoft's and an
  indemnity for Microsoft. WhatBar has no separate end-user licence or indemnity
  flow. This is an unresolved owner/legal item.
- MPL-2.0 corresponding source is retained for as long as the backend binary is
  distributed; no fixed retention period is claimed.
- Trademark/legal review of the replacement mark and descriptive names remains
  outstanding.
- The package build emits non-fatal PRI249 warnings for license filenames. The
  files are present and readable in the MSIX.
- Store certification and publication have not happened.

## Cleanup and archival

- Final package, source-capture evidence and composition script are archived
  under `D:\Backups\WhatBar\m7f-c-branding-2026-12-07\` and the matching
  `Dev-Backups/WhatBar/releases/` folder.
- The previous M7F-A package is retained as superseded and must not be
  submitted.
- The disposable `DevTest-Win11` guest was reset to `CLEAN-BASELINE`, stopped
  and its lease released after the checks.
- Temporary build, signing and screenshot artifacts are removed from the
  repository and the task temp area.
