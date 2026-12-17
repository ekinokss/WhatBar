# ZapFast dependency integration

This directory makes the WhatBar integration with upstream
[`crmne/zapfast`](https://github.com/crmne/zapfast) reproducible without the
private ZapFast-WhatBar fork.

The patch kit pins the upstream source and provides a small patch
series, a portable reconstruction script, original notification assets and
fail-closed tests. Normal reconstruction uses only public upstream plus the
files in this directory.

## Pinned baseline

| Item | Value |
| --- | --- |
| Upstream repository | `https://github.com/crmne/zapfast.git` |
| Upstream tag | `v0.21.3` |
| Upstream commit | `a6f0f624a4a82dbdc5b0b08e721794fbe943348a` |
| Expected source | 21 files verified by `expected-source-manifest.json` |
| Accepted production baseline | ZapFast `v0.21.3` source `a6f0f624a4a82dbdc5b0b08e721794fbe943348a`, published binary `9CB2A6D2396D5E915B7D0AFB9030277A4ABF87C0FB9B0F079396EEEE74515724` |
| Rust toolchain | repository `rust-toolchain.toml`, currently `1.98.0` |
| Build | `cargo build --release --locked --bin zapfast` with no extra features |

`upstream.lock` is the machine-readable pin. `Cargo.lock` is not patched:
upstream carries its own locked dependency graph.

`patch-set.json` pins each patch file by SHA-256 and byte size. Its
`series_sha256` is the SHA-256 of the UTF-8 lines
`<patch-file>:<patch-sha256>\n` in patch order.

## Layout

```text
integrations/zapfast/
  README.md
  upstream.lock
  evaluated-upstream.json
  patch-set.json
  expected-source-manifest.json
  patches/
    0001-whatbar-bridge-protocol.patch
    0002-app-state-and-call-projection.patch
    0003-backend-worker-archive.patch
    0004-original-notification-sounds.patch
  assets/
    sounds/
      alert.wav
      receive.wav
      generate-sounds.ps1
      README.md
  scripts/
    reconstruct.ps1
    discover-upstream.ps1
    evaluate-upstream.ps1
    run-regressions.ps1
  tests/
    test-fail-closed.ps1
```

## Reconstruct

Requirements: Windows, Git, PowerShell 7, Rustup, and access to the public
upstream repository and Cargo dependencies. The repository-pinned Rust
toolchain is selected automatically.

```powershell
pwsh -NoProfile -File integrations/zapfast/scripts/reconstruct.ps1 `
  -WorkspacePath "$env:TEMP\zapfast-whatbar-run1" `
  -OutputDirectory "$env:TEMP\zapfast-whatbar-out"
```

The workspace path is caller-supplied and must not already exist. The script:

1. reads `upstream.lock` and verifies the patch-set hashes;
2. creates a fresh Git repository in `<WorkspacePath>\source`;
3. fetches `refs/tags/v0.21.3` at depth 1 and verifies the tag commit equals
   the pinned commit;
4. checks out the exact commit and verifies a clean tree and the `Cargo.lock`
   hash;
5. applies each patch with `git apply --check` before `git apply --index`;
6. overlays the original WhatBar notification WAVs and sound README, verifying
   their pinned hashes;
7. verifies every expected production source hash and rejects extra changed
   files;
8. builds with `cargo build --release --locked --bin zapfast`;
9. writes `reconstruction-manifest.json` and `source-manifest.txt` and,
   optionally, stages the binary, `SHA256.txt`, source manifest and manifest in
   the output directory.

There is no fuzzy application, no source repair and no partial-success path.
A wrong tag, wrong commit, missing file, changed patch, extra file, source hash
mismatch or build failure stops the run. The script never installs, registers
or launches ZapFast.

The workspace is checked out with `core.autocrlf=false` and `core.eol=lf` in
that disposable repository, so the pinned source hashes do not depend on the
user's Git line-ending configuration. Use `-TargetDirectory` to reuse an
existing Cargo target cache; the source workspace is still new and fully
verified.

Use `-SkipBuild` for source-only verification or fail-closed tests. The
`-UpstreamRepository`, `-LockFile`, `-PatchSetFile`, `-PatchDirectory` and
`-ExpectedManifestFile` overrides exist for mirrors and negative tests; normal
reconstruction uses the pinned defaults.

## Patch series

The series is a curated overlay against the exact pinned upstream commit, not
a copy of the private fork history. It contains only the source needed for the
WhatBar compatibility build.

| Patch | Contents | Classification |
| --- | --- | --- |
| `0001-whatbar-bridge-protocol.patch` | `Cargo.toml`, `src/lib.rs`, `src/main.rs`, `src/whatbar.rs`, both `examples/whatbar_*` fixtures | WhatBar bridge, Windows pipes/discovery DACL, snapshot/event/ownership/call/global-read protocol, fixtures |
| `0002-app-state-and-call-projection.patch` | `src/app.rs`, `src/app/calls.rs`, `src/demo/tour/session.rs` | Upstream app hooks: snapshot publication, navigation, message events, call projection/action admission, authorization epochs |
| `0003-backend-worker-archive.patch` | `src/backend.rs`, `src/backend/worker.rs`, `src/backend/worker/calls.rs`, `src/archive.rs` | Command plumbing, worker global-read execution and durable read-sync, archive transactions and unread boundaries, call-action dispatch |
| `0004-original-notification-sounds.patch` | `THIRD-PARTY-NOTICES.md` | Removes the Pidgin GPLv2 sound notice and records the original WhatBar sound assets and upstream MIT attribution |
| `0005-backend-lifecycle.patch` | `src/autostart.rs`, `src/updates.rs`, `src/main.rs`, `src/app.rs`, `src/ui/settings.rs`, `src/archive.rs`, `src/backend/worker.rs` | WhatBar-owned startup, disabled upstream updater, managed-update UI, debug invariant pinning global reads outside runtime-event batches |
| `0006-upgrade-safety.patch` | `src/archive.rs` | Synthetic encrypted old-schema fixture proving forward archive migration keeps rows; no backward executable guarantee |
| `0007-read-batch-guard.patch` | `src/archive.rs`, `src/backend/worker.rs` | Runtime refusal of a global read while an outer archive batch is open; release-safe regression test |
| `0008-whatbar-update-notification.patch` | `src/whatbar_update.rs`, `src/lib.rs`, `src/app.rs`, `src/ui/settings.rs` | Approved WhatBar release-channel check, bounded timeout/backoff, stable/prerelease/withdrawn handling and a Settings notification linking to the exact WhatBar release page |

### Backend lifecycle

`0005` makes the WhatBar installer the owner of startup registration and
compatible-backend updates. ZapFast's own "Start at login" switch is hidden and
is a no-op, so it cannot create a second Run value; the installer must write one
entry with `--whatbar-bridge --start-hidden`. The upstream self-updater is
refused, no official update helper runs, and Settings says that WhatBar manages
updates. The patch also adds a debug-only assertion and regression test that a
global read never executes inside a runtime-event batch.

`0008` replaces the static managed-update row with a WhatBar-channel check. It
reads only the `whatbar-channel` records embedded in published WhatBar releases,
checks every six hours with a 10-second request timeout and bounded exponential
backoff, and never offers a withdrawn build. The row shows the available
upstream version, compatibility revision and channel. **Update with WhatBar**
opens the installed consumer setup app with the selected `--release` tag, or the
official WhatBar download page when the setup app is not installed. The CLI
remains an advanced/recovery fallback. Normal updates install the setup and
helper from the authenticated release bundle; the GUI does not pass local
component overrides. The check sends only the GitHub Releases GET request; it
never sends account, conversation, credential or profile data.

The sound WAVs are a deterministic asset overlay, not a binary patch. The
original upstream `assets/sounds/alert.wav` and `receive.wav` are replaced
before compilation with the MIT assets in `assets/sounds/`; the reconstruction
manifest records their hashes. No Pidgin recording or GPLv2 audio is embedded
in the compatibility build.

The patched source retains upstream's MIT license, copyright and source
attribution. The reconstruction fetches upstream's `LICENSE` unchanged.

### Deliberately excluded private files

The last accepted production source (ZapFast `v0.21.1` plus this series) also
changed private-fork documentation, repository policy and machine-specific
tooling. They are not required to build the compatibility binary and are
intentionally excluded from the public patch kit. The excluded categories are
private repository policy/architecture notes, private fork notes,
machine-specific deployment notes/scripts, a machine-specific production
diagnostic and WhatBar-owned build-isolation tooling.

`upstream.lock` keeps `accepted_source_commit` and
`accepted_production_binary_sha256` as the accepted published baseline for
reporting only. The `v0.21.3` source and binary are the published
`backend-v0.21.3` prerelease. A local reconstruction reports whether the built
bytes equal the published binary; a false result means the build environment or
non-reproducible upstream inputs changed the bytes, not that the source pin is
wrong. The replacement notification assets and the notice change described
above are separate, documented differences.

## Maintenance hotspots

The highest future upstream-conflict areas are:

| Area | Why |
| --- | --- |
| `src/app.rs` | Adds fields, lifecycle hooks, snapshot dirtiness, navigation and authorization-epoch bumps directly into the app update path. |
| `src/backend.rs` | Adds command variants and lifecycle-epoch state to the backend thread and offline path. |
| `src/backend/worker.rs` | Large command-dispatch and execution surface for global read, read-sync, ownership and call dispatch. |
| `src/archive.rs` | Read mutation/queue transactions and unread boundary semantics are upstream-sensitive. |
| `src/app/calls.rs` | Call identity/token projection and one-shot action admission follow upstream call state. |
| `src/main.rs`, `src/lib.rs`, `Cargo.toml` | Small but easy-to-miss module, CLI and Windows feature changes. |
| `src/whatbar.rs` | Mostly independent protocol/Windows IPC, but its snapshot projection directly consumes upstream app/model types. |

When upstream changes these files, prefer rebasing the overlay against the new
tag and re-running source equivalence and tests rather than resolving patches
by hand in production.

## Updating the pin

The daily `upstream-compatibility-evaluation` workflow performs automatic
rebasing and evaluation in a read-only candidate workspace, then publishes a
qualified candidate through the gated release workflow. It opens or updates a
failure issue only when a patch, test, license or packaging gate fails closed.
`evaluated-upstream.json` is the reviewed list of tags/commits that the daily
discovery may skip. The auto-rebase tool is
`scripts/auto_rebase_upstream.py`; it prefers the latest published active
backend release's corresponding-source kit as its baseline and falls back to
this repository's kit. Its deterministic conflict rules are covered by
`scripts/test_auto_rebase_upstream.py`.

Manual steps remain useful when changing the conflict-resolution rules or the
sound/notice overlay itself:

1. Choose the upstream tag and commit and verify it with `git ls-remote`.
2. Update `upstream.lock` and `patch-set.json`.
3. Regenerate the patch series and the sound/notice overlay against the new
   upstream commit.
4. Regenerate `expected-source-manifest.json`.
5. Update the patch hashes and `series_sha256`.
6. Run the reconstruction, source comparison, fail-closed tests, Rust tests and
   WhatBar BridgeProbe.
7. Record the new source/build/binary equivalence separately.

## License and attribution

Upstream ZapFast is MIT-licensed. The patch series is a modification of that
source and retains upstream's copyright and license. Original WhatBar code and
the replacement notification sounds are MIT-licensed. The public repository's
`THIRD-PARTY-NOTICES.md` and `licenses/` cover the wider dependency and
redistribution inventory. The Pidgin GPLv2 sounds are removed by the overlay and
must not be reintroduced.
