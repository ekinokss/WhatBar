# M8A automated backend release and update channel

Date: 2026-12-09

Status: **LIVE. Automatic prerelease publication is enabled and the publication
stop switch is cleared. Current compatible backend: `backend-v0.21.3-r8`.**
`backend-v0.21.3-r7` is withdrawn and must not be installed.

Release history:

- `backend-v0.21.3-r8` (current, prerelease): upstream ZapFast v0.21.3,
  compatibility revision 8, SHA-256
  `0947FDDB35195AFE35F85F03522E7508D73C4D58E4500149C230B0AF3E67B324`,
  published 2026-12-09. The exact candidate was produced by hosted evaluation
  run `48233172688` from main `ff2abd2`, dry-run verified, published through
  `48243945268`, and bootstrapped on the production host non-elevated with the
  embedded Sigstore verifier.
- `backend-v0.21.3-r7` (withdrawn): publication succeeded but production
  bootstrap failed because the helper sent no GitHub User-Agent. The tag,
  original assets, checksums and attestations are preserved; the release body
  now carries a withdrawal warning and a withdrawn channel block. Do not use.
- `backend-v0.21.3` (published baseline): the one-time bootstrap source. Its
  installed helper has no `update` command.

Repository variables (2026-12-09):

- `WHATBAR_BACKEND_AUTO_PUBLISH=true`
- `WHATBAR_BACKEND_PUBLICATION_STOP=false`
- `WHATBAR_BACKEND_CHANNEL=prerelease`

Qualification evidence for the R1/R2 history remains in
[`M8A-TEST-EVIDENCE.md`](M8A-TEST-EVIDENCE.md). Hosted run `47936866990`
qualified `backend-v0.21.3-r2`; R3 run `48186170830` qualified r7; R4 run
`48233172688` qualified r8.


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
- Rebases the compatibility patch kit automatically with
  `scripts/auto_rebase_upstream.py`. It reconstructs the accepted overlay,
  performs a three-way merge onto the candidate, resolves mechanical conflicts
  with deterministic rules, and emits a new hash-pinned candidate kit and
  expected-source manifest. The baseline kit is taken from the latest
  published active backend release when available (falling back to this
  repository), so routine updates advance without manual pin edits. Unresolved
  conflicts fail closed and are never fuzzy-applied or repaired.
- Applies every generated patch with `git apply --check`; a conflict still
  stops the candidate.
- Regenerates candidate `upstream.lock`, `patch-set` metadata and
  `expected-source-manifest` in the report directory.
- Runs pristine and patched builds, the full regression suite, fail-closed
  checks and BridgeProbe.
- Runs the fail-closed dependency-license diff. Reviewed expressions,
  canonical equivalents and expressions composed only of pre-approved
  permissive license atoms pass automatically; a changed expression or a new,
  restrictive or unknown license stops the candidate.
- Builds framework-dependent .NET 10 backend setup/CLI.
- Runs `cargo vendor`, selects the MPL-licensed crate sources and builds the
  corresponding-source kit.
- Packages the exact qualified binary with notices, checksums, SBOM and source
  kit via `scripts/package_backend_candidate.py`. The build provenance records
  the actual Rust/Cargo toolchain, workflow, run ID and run URL.
- Reconstructs the candidate from its packaged source kit with `-SkipBuild`,
  verifies every production file and checks the dependency notices.
- Uploads `backend-candidate` only after qualification; failure opens or
  updates one deduplicated `[M8A] Upstream compatibility failure: <ref>` issue.

The discovery floor is derived from **complete published GitHub releases**
that contain both `backend-channel.json` and `WhatBar-Backend-*.zip`, not from
bare Git tags. An interrupted release that has no complete asset set does not
raise the floor, so the unpublished candidate remains eligible for a retry.
`evaluated-upstream.json` remains the reviewed skip list for held or rejected
candidates. The accepted repository pin files stay as the reviewed v0.21.3
provenance baseline; the daily auto-rebase uses the latest published release's
corresponding-source kit as its evolving patch baseline and records any
conflict resolutions in `auto-rebase-report.json` (included in the candidate
artifact). No manual pin edit is required for routine compatible updates.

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
- supported Store widget versions (`ekinoks.WhatBar` and the legacy
  `WhatBar.Widget` identity are both recognised);
- source commit and patch-set hash;
- .NET 10 Desktop Runtime prerequisite;
- publication attestation status and subject digest.

The attached record is authoritative. Notification and installation both
fetch the release body and the attached record and reject them if they differ.
There is no mutable “latest” pointer. The updater lists published releases,
reads the highest compatible immutable record, and ignores drafts, withdrawn
records, unknown channels, downgrades, already-installed revisions and
prereleases when the stable channel is requested. A withdrawal is published by
editing only the release body channel record; assets and tags are never
overwritten or moved.

## Gated publication

Workflow: `.github/workflows/backend-release-publish.yml`

- The `verify`/dry-run path is read-only.
- Only the `publish` job receives `contents: write`, `id-token: write` and
  `attestations: write`; it first verifies run identity, trusted branch,
  immutable commit, qualification and the exact digest.
- The exact candidate artifact from the evaluation run is downloaded and
  re-uploaded; it is never rebuilt between qualification and publication.
- A successful discovery run with no candidate is a successful no-op; it does
  not try to download a nonexistent candidate artifact.
- An already-published exact release is an idempotent no-op; a differing
  existing release or a tag pointing at another commit stops publication.
- A draft release left by an interrupted publication is removed before the
  exact verified assets are created again. A tag left by an interrupted
  publication is reused only when it points at the verified build commit.
- GitHub artifact attestation covers the exact ZIP bytes. The build commit,
  actual toolchain and build workflow/run context are inside
  `whatbar-build.json`; the publication job does not claim to have compiled the
  binary. The channel record is promoted to `attestation.status=github` only
  after the attestation step succeeds.
- Automatic publication is live for qualified prerelease candidates:
  `WHATBAR_BACKEND_AUTO_PUBLISH=true`, `WHATBAR_BACKEND_CHANNEL=prerelease`,
  `WHATBAR_BACKEND_PUBLICATION_STOP=false`. A successful daily evaluation on
  `main` triggers the publication workflow automatically; routine compatible
  upgrades need no per-release approval.
- Published releases flow directly to the user-facing update surfaces: the
  official download page reads the public release list live, onboarding and
  setup read the same immutable release records, and the compatible ZapFast
  build's WhatBar backend update notice offers the newer version. Backend
  updates need no Store widget repackage; installing them remains an explicit
  user action.
- Set `WHATBAR_BACKEND_PUBLICATION_STOP=true` as the immediate stop switch.
  While it is true the publish job is skipped even if a candidate is ready.
- The manual `dry-run`/`publish` dispatch remains available for controlled
  activation or recovery, but it is not required for routine updates.
- The workflow does not configure repository variables or environments; the
  owner settings above are the source of truth.

Dry-run:

```text
gh workflow run backend-release-publish.yml \
  -f candidate_run_id=<successful-evaluation-run-id> \
  -f confirm=dry-run \
  -f channel=prerelease \
  -f attest=false
```

A qualification dry run may set `attest=true` to create and immediately verify a
public GitHub/Sigstore build attestation for the exact candidate ZIP. This
creates a public transparency-log entry and requires explicit owner approval;
it never creates a release or tag.

Publication (owner approval required):

```text
gh workflow run backend-release-publish.yml \
  -f candidate_run_id=<successful-evaluation-run-id> \
  -f confirm=publish \
  -f channel=prerelease
```

GitHub only dispatches a workflow that exists on the default branch. The R1
hosted candidate was therefore checked with the same read-only verification
outside the workflow; no tag or release was created. The R2 workflow adds the
no-candidate no-op, published-release floor, draft recovery, build-context and
attestation promotion checks. After merge, run the dry-run above before any
`confirm=publish`.

## WhatBar-managed update notification

Patch: `integrations/zapfast/patches/0008-whatbar-update-notification.patch`

The compatibility build:

- refuses ZapFast's upstream updater;
- reads only the approved WhatBar release records;
- checks every six hours with a 10-second request timeout and bounded
  exponential backoff;
- reads the installed `ekinoks.WhatBar` (or legacy `WhatBar.Widget`) package
  version from the per-user package repository and requires the release to list
  that exact widget version;
- requires the release body and attached `backend-channel.json` to agree;
- distinguishes stable, prerelease and withdrawn records, and prefers a stable
  update over a prerelease when both exist;
- compares upstream version and compatibility revision, so the installed
  revision is not offered again;
- requires the exact official release URL, a `WhatBar-Backend-*.zip` basename,
  the GitHub asset digest and a GitHub build attestation;
- shows the available version/revision in the connection banner on every page
  and in Settings;
- sends only GitHub REST GET requests, with no account, conversation,
  credential or profile data;
- never offers an official unpatched ZapFast binary.

The existing WhatBar backend setup utility remains the installer. Once it has
placed `WhatBar-Installer.exe` beside the backend, the banner and Settings offer
**Update with WhatBar**. That command:

1. reads the attached `backend-channel.json` and the release metadata, and
   requires the body and attached record to match;
2. verifies the GitHub asset digest and downloads the exact ZIP, bounded by a
   declared maximum size;
3. verifies the ZIP SHA-256 and a GitHub build attestation with Sigstore;
4. extracts it with a traversal-safe, duplicate-safe, size-bounded extractor;
5. waits for ZapFast to exit, without force-closing it;
6. backs up the real profile layout under
   `%LOCALAPPDATA%\paolino\zapfast\data\accounts\<id>`: archive, session and
   sidecar databases, configuration, and the Windows Credential Manager archive
   key protected with DPAPI in a current-user ACL-restricted directory;
7. re-reads the active release immediately before mutation and refuses a
   withdrawal or changed asset;
8. runs the existing installer planner/executor, installs the next
   `WhatBar-Installer.exe` inside the same journal, and prints its progress;
9. restarts ZapFast after a successful replacement, reporting failure
   truthfully, or prints the journaled `recover --resume` guidance.

`--yes` skips only the confirmation prompt; it never skips digest, attestation,
recovery, running-application or helper-installation checks. A checksum is
described as exact-byte verification, not as publisher authentication. The
GitHub attestation is the authenticated build-provenance check.

## Updater lifecycle

The update helper is not copied after the fact. `InstallUpdater`,
`UpdateUpdater` and `RemoveUpdater` are journaled installer actions in both the
GUI and CLI paths. The helper is staged and verified, the previous helper is
renamed aside, and the new helper is activated. This allows a running helper to
be replaced on Windows without deleting the executing file. A failed helper
installation leaves the operation failed and resumable; the updater does not
report success until the helper action completes. An unfinished journal keeps
its payload and recovery plan.

## Bootstrap from published backend-v0.21.3

Preflight prerequisites:

- Microsoft .NET 10 Desktop Runtime 10.0.x (x64).
- Microsoft Visual C++ 2015-2022 Redistributable (x64). The compatible ZapFast
  binary loads `VCRUNTIME140.dll`; without it the process exits with
  `0xC0000135` (`STATUS_DLL_NOT_FOUND`). The production host currently has
  .NET 10.0.14 and VC++ 14.51.36247.0.

The published `backend-v0.21.3` package predates the new updater
infrastructure; its installed helper has no `update` command. The one-time
bootstrap is deliberate:

1. Download the current `backend-v0.21.3-r8` or later backend ZIP and channel
   record from the approved release page.
2. Verify the ZIP SHA-256 and GitHub build attestation.
3. Extract it and run the **new** `WhatBar-Installer.exe update --tag
   backend-v0.21.3-r8 --yes` once. The new CLI verifies the release with its
   embedded Sigstore verifier, creates the real schema-2 recovery backup,
   replaces the backend, installs the corrected helper and restarts ZapFast
   inside the journal.
4. Do not run the old installed helper for this bootstrap; it cannot perform
   the new flow. Do not install the withdrawn r7 release.
5. Use `--verify-only` first if you want a no-change preflight of metadata,
   asset digest, attestation and payload.

After that single bootstrap, the installed helper understands `update`, and
every routine upgrade uses the banner/CLI automated flow. The production host
was bootstrapped this way on 2026-12-09 and verified at revision 8.

If an older elevated setup left `%LOCALAPPDATA%\WhatBar\installer` with a stale
logon-session SID, a non-elevated update reports that the state directory is
inaccessible. Run this once from an elevated prompt:

```powershell
WhatBar-Installer.exe repair-state
```

The repair sets a persistent current-user SID plus Administrators and SYSTEM on
the installer state directory and its children, preserves the journal and
recovery data, and does not touch the WhatsApp profile. Subsequent updates and
recovery run normally without elevation.


## Release verification

Production downloads are restricted to `https://github.com/ekinokss/WhatBar`
and approved GitHub asset-delivery hosts. Arbitrary HTTPS hosts are rejected.
Loopback HTTP and attestation bypasses exist only in qualification builds
compiled with `WHATBAR_QUALIFICATION`; the distributed production executable
has no `--qualification` option and ignores the environment variable. The
attached record, release body, release tag, asset basename, size, GitHub digest
and Sigstore attestation must all agree. HTTP clients send the persistent
WhatBar User-Agent and GitHub JSON Accept header; anonymous requests without
them are rejected by GitHub with HTTP 403. Rate-limit and network failures
produce actionable errors.

The embedded Sigstore verifier pins GitHub's real OIDC subject
`repo:ekinokss@<id>/WhatBar@<id>:ref:refs/heads/main` and the exact Fulcio SAN
`https://github.com/ekinokss/WhatBar/.github/workflows/backend-release-publish.yml@refs/heads/main`.
Withdrawals are rechecked immediately before installation. Downgrades and
already-installed revisions are rejected. Unknown channels, unsafe ZIP entries,
duplicate entry names and oversized archives are rejected before the installer
engine runs. `update --verify-only` exercises the complete verification path
without changing files.

## Maintenance runbook

1. **Routine daily runs need no manual action.** Discovery, patch rebasing,
   evaluation and publication are automatic. A successful candidate is
   published through the gated release workflow without a maintainer rebase.
   Published releases are then read automatically by the official download
   page, the WhatBar setup app and the WhatBar backend update notice in
   ZapFast; installing the unsigned backend remains a user-initiated action.
2. **Failure issue.** A failure means a gate failed closed: an unresolved
   conflict not covered by a deterministic resolution rule, a test/build
   failure, or a changed/new restrictive license. Inspect
   `auto-rebase-report.json`, the sanitized compatibility report and license
   diff. Add a reviewed deterministic resolution rule with a fixture test or
   review the license change; never hand-repair a production patch or weaken a
   test. Close the issue only after the reviewed fix reruns cleanly.
3. **Successful candidate.** The automatic flow records
   `candidate-metadata.json`, `license-diff.json`, the package manifest and
   the generated source kit; they remain available for audit in the run
   artifacts and release archive.
4. **Publication.** A successful daily evaluation on `main` automatically
   triggers the publication workflow. It verifies the originating run,
   immutable commit, qualification gates and exact digest, creates the release
   and attestation, and publishes the exact candidate without rebuilding it.
   The manual `confirm=publish` path remains available for controlled runs.
5. **Post-publication verification.** Verify the public release metadata,
   asset digest and attestation; run `update --verify-only` with the installed
   helper before applying an update to a real profile.
6. **Withdrawal.** If a published build must be withdrawn, edit only the
   release body channel record to `channel: withdrawn` and `status: withdrawn`
   with a reason, and add a withdrawal notice/asset. Do not delete or overwrite
   original assets and do not move the tag. The r7 withdrawal on 2026-12-09 is
   the reference example.
7. **Compatibility revision.** If the same upstream version needs a new
   WhatBar fix, dispatch `upstream-compatibility-evaluation` on `main` with
   `candidate_ref=<upstream tag>` and `compatibility_revision=N` (for example
   `2`). The automatic rebase accepts the current published baseline and
   regenerates the candidate kit with the deterministic post-merge
   adjustments; the gated workflow publishes tag `backend-vX.Y.Z-rN` and
   keeps the old release immutable. Withdraw a broken prior revision by
   editing only its release-body channel record.

## Current status and limits

- Automatic prerelease publication is **enabled** (`WHATBAR_BACKEND_AUTO_PUBLISH=true`,
  `WHATBAR_BACKEND_PUBLICATION_STOP=false`, channel `prerelease`).
- Current compatible backend: `backend-v0.21.3-r8`; production host updated and
  running revision 8 with the corrected helper.
- `backend-v0.21.3-r7` is withdrawn; do not install it.
- The Store widget remains the prepared 1.0.1.0 package; no Store submission or
  Store update was made.
- Real-account production use remains subject to the unofficial WhatsApp client
  risk described in the README.
- The hosted publication dry run and real GitHub build-attestation
  verification are now exercised by published releases; the production helper
  verifies the Sigstore bundle with genuine GitHub data.
- The update button runs the installed WhatBar update CLI, which delegates all
  mutations to the existing installer planner/executor. When the CLI is absent,
  the button opens the approved release page instead.
