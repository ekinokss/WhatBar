# Installer foundation

Status: implementation for review. No production deployment, public binary
release, certificate purchase or live-account test.

## Entry point

`src/WhatBar.Installer` is a per-user console installer foundation. It is a
dry-run-first single entry point with independently managed components:

- **WidBar** - detected through the `com.widbar.widget` AppExtension host; the
  official Microsoft Store page is opened when it is missing.
- **WhatBar MSIX** - installed or updated with `Add-AppxPackage` only after its
  package identity and publisher match the expected values.
- **Compatible ZapFast** - installed or replaced from a manifest-verified
  payload; the installer never launches it and never creates a second profile.

`--apply` is required to execute a plan. A plan with blockers is never
executed. `status` and `plan` are read-only.

`src/WhatBar.Installer.Gui` is a thin WinForms front end over the same planner
and executor. It is used for the GitHub backend-only setup experience. It does
not contain a second installation implementation and does not manage the Store
widget.

### Backend-only operation

The `install-zapfast` command (also available as `--zapfast-only`) plans and
applies only the compatible ZapFast component:

- it does not require, install, register, update or uninstall the WhatBar MSIX;
- it does not require WidBar;
- it preserves the payload, recovery-plan, ambiguity, running-client, staging,
  journal, startup-ownership and independent-uninstall rules;
- it requires the same verified recovery plan when an existing profile is
  detected;
- it never starts ZapFast.

Component isolation is enforced in the planner, the executor and journal
recovery. A backend-only request rejects widget MSIX paths, widget uninstall
flags and mixed uninstall arguments. A backend-only recovery request must name
a backend-only journal (`install-backend`, `update-backend` or
`uninstall-zapfast`); a combined journal is refused before any filesystem,
registry, package or journal change. The original combined CLI path remains
able to resume a legitimate combined journal.

The setup utility captures form values on the UI thread, reviews one immutable
plan and disables Apply when an input changes. It re-detects state before
applying, refuses a changed plan, shows the exact operation and mutation list in
the confirmation and disables close while an operation is running. It also
prefills the payload folder beside the setup utility where one unambiguous
candidate exists.

The backend setup utility is unsigned. It states that fact and does not claim
Authenticode or an independently verified publisher identity.

## Installation detection

The detector inventories every discovered backend instead of returning the
first matching kind:

- **Official MSI** - a registry uninstall entry with `WindowsInstaller=1` and a
  product code whose `MsiGetProductInfo` name, version, publisher and install
  location agree. A display-name substring or an arbitrary product code is not
  enough.
- **Compatibility** - `whatbar-payload.json`, `whatbar-compat.txt` and
  `zapfast.exe` in the WhatBar-owned program folder.
- **Portable** - a running copy, a startup target, or a known portable
  location outside the official and WhatBar-owned folders.
- **Unverified** - a ZapFast-looking uninstall entry whose MSI identity cannot
  be proven. It blocks replacement and uninstall.

Multiple official entries, multiple compatibility entries, official plus
compatibility, multiple portable copies, or a portable copy alongside a
registered backend are ambiguous and block. A dormant portable executable that
is not running, referenced by startup, or in a known location cannot be
discovered; this limit is intentional and documented.

## Payload and package identity

The compatible backend directory must contain `whatbar-payload.json`. New
payloads use schema 2:

```json
{
  "schema": 2,
  "component": "zapfast",
  "version": "0.21.3",
  "build_provenance": "whatbar-build.json",
  "files": [
    { "path": "zapfast.exe", "size": 1234, "sha256": "..." },
    { "path": "whatbar-build.json", "size": 456, "sha256": "..." }
  ]
}
```

`whatbar-build.json` is a listed, hashed build-provenance file containing the
source tag and 40-character commit, build toolchain/profile and the
`zapfast.exe` SHA-256. Schema 2 requires the manifest version, the executable's
PE file version and the provenance version to agree, and requires the
provenance binary hash to match the listed `zapfast.exe` hash. Schema 1
manifests remain readable for existing installations but are still checked
against the executable's file version. The installer requires
`--zapfast-version`, validates every listed path, size and SHA-256, rejects
unlisted or duplicate files, and computes a tree identity recorded in the
journal.

These are version and integrity checks only. Unsigned metadata, a
caller-supplied checksum or a matching file hash does **not** authenticate a
publisher; publisher authentication still requires the selected signing
provider.

The MSIX `AppxManifest.xml` identity name, version and publisher are checked
against `WhatBar.Widget` and `--expected-publisher` (default `CN=WhatBar-Dev`).
Signature verification is **not implemented**; it becomes mandatory when the
production signing provider is selected. Downgrades are refused.

## Execution safety

- A per-user file lock serializes mutations. A concurrent installer invocation
  is refused.
- The reviewed plan carries a machine-state fingerprint. Execution re-detects
  state after acquiring the lock and refuses a stale plan.
- Immediately before each destructive action the installer rechecks the running
  client, package/payload identity and startup entry; the client is never
  terminated.
- Compatibility update uses **staged replacement**: copy to
  `<target>.staging-<id>`, validate, move the previous directory to
  `<target>.previous-<id>`, activate the new directory, write the marker, then
  remove the previous directory. A failure restores the previous directory; the
  journal records each transition phase.
- Uninstall moves the program directory to `<target>.removed-<id>` before
  deleting it, so an interrupted uninstall is recoverable.
- Source/destination overlap, unowned destinations, filesystem roots and
  reparse-point components are refused.

## Journal and recovery

The journal schema is versioned (currently 2) and records the operation id,
operation, plan fingerprint, authorized actions, component identities and the
current directory transition. It is written atomically after every transition.

`recover --resume` resumes only the same recorded operation and payload
identity. It refuses if the payload, MSIX, MSI identity or recovery plan
changed, or if the operation string and authorized actions disagree. Every
operation has an explicit permitted mutation set: for example,
`install-backend` may contain a compatible install, a verified official
replacement, its official-startup removal and startup writes, but never a
WhatBar MSIX action; `update-backend` may contain only the compatible update
and startup actions. `replace-official` requires both the compatible install
and the official replacement. Unknown actions, actions outside the operation's
set and backend-only metadata are refused. A transition interrupted after the
previous directory was moved is either completed from the staged directory or
rolled back to the preserved previous directory.

`recover --clear` only discards the journal. It does **not** restore, roll back
or undo an installation, and the command prints that distinction. It requires
`--confirm-clear` (and an explicit confirmation in the setup utility).
Unsupported or corrupt journal schemas cannot be resumed; only explicit clear
is available. The original combined CLI can clear a combined journal, while the
backend-only setup refuses one it cannot prove is within its component.

## Existing-profile recovery gate

If any WhatsApp profile directory contains files, installing, replacing or
upgrading the backend requires `--recovery-plan PATH`. The plan is verified as
actual data, not a checkbox:

```json
{
  "schema": 1,
  "operator_verified": true,
  "created_utc": "2026-12-02T00:00:00Z",
  "profile_paths": ["C:\\Users\\name\\AppData\\Roaming\\zapfast"],
  "archive_backup_path": "D:\\Backups\\recovery\\archive.db",
  "archive_backup_sha256": "...",
  "credential_key_backup_path": "D:\\Backups\\recovery\\credential-key.bin",
  "credential_key_backup_sha256": "..."
}
```

Every detected profile must be covered, both backups must exist outside the
profile and program folder, and the declared hashes must match. The installer
does not export credentials, does not write secrets, and does not restore or
copy account data. A backup can only be verified as a file and checksum here;
restore usability remains an operator responsibility.

## Recovery ordering and crash reconciliation

Recovery takes the same per-user lock as installation and, before touching the
filesystem, validates the journal operation, the authorized action, the
transition kind/path/identity, the running-client state and the recovery-plan
requirements. It validates any staged or activated payload before retaining it,
and it never removes the previous installation until the replacement payload
has been verified.

Recovery reconciles the journal phase with the actual directories rather than
replaying blindly. It distinguishes a transition that has not happened from one
that happened immediately before the journal update, covering staging
completion, moving the previous directory to backup, activating the staged
directory, writing the ownership marker, committing the replacement, removing
the previous directory and recording action completion. A missing or tampered
staged payload, an unexpected backup, an unrelated uninstall directory, or a
destination matching neither side is refused conservatively. Action completion
and transition removal are persisted together; a completed replacement or
uninstall is not repeated. Interrupted recovery is idempotent, and a restore is
reported only after the verified previous directory has actually been moved
back.

## Startup ownership

Startup inventory covers HKCU Run, HKLM Run (read-only), the current user's
Startup folder and the common Startup folder. An entry is WhatBar-owned only
when its name matches `WhatBar ZapFast` **and** its canonical target is exactly
the WhatBar compatibility executable. Arguments are parsed and compared as
`--whatbar-bridge --start-hidden`; substring presence is not accepted.

An entry with a WhatBar-looking name but a different target belongs to another
installation and is never deleted. Official startup entries are removed only
during an explicit `--replace-official` and only when their target exactly
matches the verified official executable.

## Component independence

- `uninstall --whatbar` removes the MSIX and keeps a retained backend's startup
  configuration.
- `uninstall --zapfast` removes the compatibility program files and their
  startup configuration, and keeps the WhatBar MSIX.
- Plain `uninstall` removes both components and their owned startup entry.

Account, session, archive and settings directories are always preserved.

## Tests

`tests/WhatBar.InstallerProbe` has 53 contract cases. It covers concurrent
invocation, stale plans, complete-installation ambiguity, unverified MSI
identity, official plus compatible installations, wrong startup targets,
payload/MSIX identity failures, mismatched executable/manifest versions,
schema-2 build provenance and provenance mismatch, the recovery gate,
interrupted upgrade and uninstall, changed operation/payload on resume,
independent uninstalls, corrupt/unsupported journals, and real-filesystem
crash states around staging, backup movement, activation, marker/commit
completion, repeated recovery, unexpected uninstall backups, cleanup failure
after activation and journal-persistence failure after commit.

Replacement and recovery cases additionally run against the production
filesystem implementation in isolated temporary directories with injected
failure at each move/delete transition. Hosted CI
(`.github/workflows/whatbar-package.yml`) runs the same probe and uploads
reports only.

## Remaining gates

- Trusted Store publisher/package identity and package-family migration.
- Signature verification for any non-Store MSIX path; the Store package is
  verified by the Store.
- Interactive VM validation of fresh install, upgrade, rollback, startup,
  uninstall, trimmed-package runtime loading and actual WidBar host discovery.
- Microsoft/MPL/font/WhatsApp legal review and binary-distribution approval.
- The upstream compatibility backend must never self-update; the backend setup
  utility owns compatible-backend updates.
