# M8A automated backend release and update channel

Date: 2026-12-08

Status: **R1 automation candidate. Public automatic publication is disabled.
No new backend release was published and no production deployment was made.**

Test evidence is in [`M8A-TEST-EVIDENCE.md`](M8A-TEST-EVIDENCE.md). Hosted run
`47936866990` qualified `backend-v0.21.3-r2` from `v0.21.3` plus compatibility
revision 2, and the exact candidate passed the VM update/recovery
qualification. The publication dry run returned `DRY_RUN_PASS` without creating
a tag or release.

## Certification baseline

- Tag: `store-v1.0.1.0-certification`
- Tag object: `950f5276f6c82006cd8241218418ae406a277c41`
- Baseline commit: `75a999eb0f391ff0124940e8f414607f6dfb81ff`
- Submitted package: `WhatBar-1.0.1.0-x64-store.msixupload`
- SHA-256: `187E1EF93B21D1AC3F0F089243D1AAF40E6E1E64AE8D880AA4F17D9AE6F87623`
- Existing backend release `backend-v0.21.3` and its assets are unchanged.

See `M8A-CERTIFICATION-BASELINE.md` for the full record.

## Daily maintenance flow

Workflow: `.github/workflows/upstream-compatibility-evaluation.yml`

- Runs daily at `23 4 * * *` UTC.
- Discovers newer stable ZapFast semantic tags only; accepts a manual ref for
  deliberate evaluation.
- Skips the accepted pin and every tag/commit listed in
  `integrations/zapfast/evaluated-upstream.json`.
- Resolves the tag to an immutable commit.
- Applies the ordered patch series with `git apply --check`; a conflict stops
  the candidate and is never fuzzy-applied or repaired.
- Regenerates candidate `upstream.lock`, `patch-set` metadata and
  `expected-source-manifest` in the report directory.
- Runs pristine and patched builds, the full regression suite, fail-closed
  checks and BridgeProbe.
- Runs the fail-closed dependency-license diff. A changed or unreviewed license
  expression stops the candidate.
- Builds framework-dependent .NET 10 backend setup/CLI.
- Runs `cargo vendor`, selects the MPL-licensed crate sources and builds the
  corresponding-source kit.
- Packages the exact qualified binary with notices, checksums, SBOM and source
  kit via `scripts/package_backend_candidate.py`.
- Uploads `backend-candidate` only after qualification; failure opens or
  updates one deduplicated `[M8A] Upstream compatibility failure: <ref>` issue.

Published `backend-v*` tags automatically raise the discovery floor: the
daily job will not rebuild an already published upstream version and cannot
select an older tag after a newer release exists. `evaluated-upstream.json`
remains the reviewed skip list for held or rejected candidates. The accepted
pin files are still updated through a separate reviewed change when source
provenance should be advanced.

## Release channel format

Schema: `docs/public/backend-channel.schema.json`
Example: `docs/public/backend-channel.example.json`
Tools: `scripts/backend_channel.py`

Each published backend release embeds its channel record in the release body:

```text
<!-- whatbar-channel
{ ...channel JSON... }
-->
```

The record is also attached as `backend-channel.json`. It identifies:

- stable, prerelease or withdrawn channel;
- upstream version and WhatBar compatibility revision;
- exact asset name, size and SHA-256;
- supported Store widget versions;
- source commit and patch-set hash;
- .NET 10 Desktop Runtime prerequisite;
- attestation status.

There is no mutable “latest” pointer. The updater lists published releases,
reads the highest compatible immutable record, and ignores drafts, withdrawn
records and prereleases when the stable channel is requested. A withdrawal is
published by editing only the release body channel record; assets and tags are
never overwritten or moved.

## Gated publication

Workflow: `.github/workflows/backend-release-publish.yml`

- The `verify`/dry-run path is read-only.
- Only the `publish` job receives `contents: write`, `id-token: write` and
  `attestations: write`; it first verifies run identity, trusted branch,
  immutable commit, qualification and the exact digest.
- The exact candidate artifact from the evaluation run is downloaded and
  re-uploaded; it is never rebuilt between qualification and publication.
- An already-published exact release is an idempotent no-op; a differing
  existing release or a tag pointing at another commit stops publication.
- A tag left by an interrupted publication is reused only when it points at
  the verified build commit.
- GitHub artifact attestation covers the exact ZIP bytes. The build commit and
  toolchain are inside `whatbar-build.json`; the publication job does not
  claim to have compiled the binary.
- Automatic publication is a one-time owner opt-in: set
  `WHATBAR_BACKEND_AUTO_PUBLISH=true` and optionally
  `WHATBAR_BACKEND_CHANNEL=stable|prerelease`. Set
  `WHATBAR_BACKEND_PUBLICATION_STOP=true` as the manual stop switch. Routine
  compatible releases do not need per-release approval.
- The default manual path is `dry-run`; the workflow does not configure
  repository variables or environments.

Dry-run:

```text
gh workflow run backend-release-publish.yml \
  -f candidate_run_id=<successful-evaluation-run-id> \
  -f confirm=dry-run \
  -f channel=prerelease
```

Publication (owner approval required):

```text
gh workflow run backend-release-publish.yml \
  -f candidate_run_id=<successful-evaluation-run-id> \
  -f confirm=publish \
  -f channel=prerelease
```

GitHub only dispatches a workflow that exists on the default branch. The R1
branch's hosted `backend-v0.21.3-r2` candidate was therefore checked with the
same read-only verification outside the workflow; no tag or release was
created. After merge, run the dry-run above before any `confirm=publish`.

## WhatBar-managed update notification

Patch: `integrations/zapfast/patches/0008-whatbar-update-notification.patch`

The compatibility build:

- refuses ZapFast's upstream updater;
- reads only the approved WhatBar release records;
- checks every six hours with a 10-second request timeout and bounded
  exponential backoff;
- distinguishes stable, prerelease and withdrawn records, and prefers a stable
  update over a prerelease when both exist;
- compares upstream version and compatibility revision, so the installed
  revision is not offered again;
- requires the exact official release URL and a `WhatBar-Backend-*.zip` asset;
- shows the available version/revision in the connection banner on every page
  and in Settings;
- sends only a GitHub Releases GET request, with no account, conversation,
  credential or profile data;
- never offers an official unpatched ZapFast binary.

The existing WhatBar backend setup utility remains the installer. Once it has
placed `WhatBar-Installer.exe` beside the backend, the banner and Settings offer
**Update with WhatBar**. That command:

1. reads and validates the attached `backend-channel.json`;
2. downloads the exact ZIP and verifies its size and SHA-256;
3. extracts it with a traversal-safe extractor;
4. waits for ZapFast to exit, without force-closing it;
5. copies `archive.db` and `credential-key.bin` to
   `%LOCALAPPDATA%\WhatBar\backups\<tag>-<timestamp>` and builds the recovery
   plan automatically, or verifies a folder passed with `--backup-dir`;
6. runs the existing installer planner/executor and prints its progress;
7. restarts ZapFast after a successful replacement, or prints the journaled
   `recover --resume` guidance after a failure.

The installer preserves account/session/archive/settings data and provides
journaled recovery. `--yes` skips only the confirmation prompt; it never skips
digest verification, the recovery backup or the running-application guard.

## Maintenance runbook

1. **Review the daily run.** If no candidate is found, no action is needed.
2. **Failure issue.** Inspect the sanitized compatibility report and license
   diff. Rebase the patch series on the new upstream tag; never hand-repair a
   production patch or weaken a test. Close the issue only after a reviewed
   fix.
3. **Successful candidate.** Review `candidate-metadata.json`,
   `license-diff.json`, the package manifest and the generated source kit.
4. **Dry-run publication.** Run the publish workflow with `confirm=dry-run`.
   Confirm tag, asset name, size, SHA-256, channel and supported widget
   versions.
5. **Publish.** An owner dispatches the workflow with `confirm=publish` (or
   opts into automatic publication once) and the workflow publishes the exact
   verified artifact. Update `evaluated-upstream.json` and the accepted pin
   through a reviewed change.
6. **Withdrawal.** If a published build must be withdrawn, edit only the
   release body channel record to `channel: withdrawn` and `status: withdrawn`
   with a reason. Do not delete or overwrite assets and do not move the tag.
7. **Compatibility revision.** If the same upstream version needs a new
   WhatBar fix, increment `compatibility_revision`, publish tag
   `backend-vX.Y.Z-rN`, and keep the old release immutable.

## Current limits

- Automatic public publication is **not enabled**.
- No new backend release was published.
- No production deployment or Store submission change was made.
- `backend-v0.21.3-r2` is a qualified candidate only. It has no tag or release
  and must not be published without owner approval.
- The update button runs the installed WhatBar update CLI, which delegates all
  mutations to the existing installer planner/executor. When the CLI is absent,
  the button opens the approved release page instead.
