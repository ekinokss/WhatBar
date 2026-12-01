# Installer foundation

Status: implementation for review. No production deployment, public binary
release, certificate purchase or live-account test.

## Entry point

`src/WhatBar.Installer` is a per-user console installer foundation. It is a
single entry point but installs independently managed components:

- **WidBar** — detected through the `com.widbar.widget` AppExtension host; the
  official Microsoft Store page is opened when it is missing.
- **WhatBar MSIX** — installed or updated with `Add-AppxPackage`.
- **Compatible ZapFast** — copied into a WhatBar-owned program folder; the
  installer never launches it and never creates a second data profile.

The default is a **dry run**. `--apply` is required to execute a plan, and a
plan with blockers is never executed.

## Detection and safety

- Official ZapFast: Windows Installer product entries, by product code. The
  official UpgradeCode is **not** reused and the official client is never
  uninstalled without `--replace-official`.
- Portable ZapFast: marker/running copy outside the official folder. It blocks
  installation because it shares the same account profile and single-instance
  slot.
- Compatibility ZapFast: `whatbar-compat.txt` plus `zapfast.exe` in the
  WhatBar-owned folder.
- Running `zapfast.exe`/`fastsapp.exe`: install, upgrade and uninstall refuse;
  the installer never force-closes a session.
- Startup: exactly one WhatBar-owned entry with
  `--whatbar-bridge --start-hidden`; duplicate/stale WhatBar entries are
  normalised. Official entries are removed only during explicit replacement.
- Uninstall: removes WhatBar/compatibility program files and owned startup
  entries; account, session, archive, settings and the official client remain.
- Interrupted installation: an atomic journal records every completed action.
  A later run refuses to start until `recover --resume` or `recover --clear` is
  chosen.
- Dry run lists every proposed mutating and informational action, plus blockers.

## Tests

`tests/WhatBar.InstallerProbe` is a synthetic contract probe. It covers clean
install, missing WidBar, explicit official replacement, running process,
portable conflict, duplicate startup normalisation, uninstall data preservation,
interrupted journal, journaled apply and dry-run immutability. It uses an
in-memory environment; it never touches the real registry, Store, package
registration or WhatsApp data.

Hosted CI (`.github/workflows/whatbar-package.yml`) builds the installer and
probe, runs the probe, builds BridgeProbe, builds an unsigned MSIX, inspects the
package and uploads reports only.

## Upgrade and rollback

The installer plans upgrades, not automatic rollbacks. WhatBar MSIX updates
preserve package data for a stable package family. ZapFast program replacement
does not touch `%APPDATA%`/`%LOCALAPPDATA%` data, but a v0.21.3 profile is not
assumed safe to open with v0.21.1 after forward migration. A pre-upgrade backup
or export is required; the installer never restores, overwrites or deletes an
account database.

## Publisher parameterization

`scripts/stage-whatbar-package.ps1` stages tracked source into a fresh directory
and optionally rewrites the staged `Package.appxmanifest` Publisher. The source
manifest and the existing development package identity are unchanged. The
signing pipeline supplies the approved certificate subject only after owner
approval; the MSIX publisher must match that subject exactly. No publisher is
finalized here.

## Remaining gates

- Public publisher/certificate, MSIX package-family migration and signing
  service selection.
- Interactive VM validation of fresh install, upgrade, rollback, startup,
  uninstall and actual WidBar host discovery.
- Microsoft/MPL/font/WhatsApp legal review and binary-distribution approval.
- The upstream compatibility backend must never self-update; the installer
  owns compatible-backend updates.
