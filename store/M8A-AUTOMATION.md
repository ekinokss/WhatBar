# M8A automated backend release and update channel

Date: 2026-12-07

Status: **automation candidate. Public automatic publication is disabled. No
new backend release was published and no production deployment was made.**

Test evidence is in [`M8A-TEST-EVIDENCE.md`](M8A-TEST-EVIDENCE.md). A local
fixture publication dry run returned `DRY_RUN_PASS` for
`backend-v0.22.0` without creating a tag or release.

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

The accepted pin is not written by the workflow. A maintainer reviews the
candidate and updates `evaluated-upstream.json`/`upstream.lock` through a
separate reviewed change.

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

- `verify` and `dry-run` jobs are read-only.
- The `publish` job receives `contents: write`, `id-token: write` and
  `attestations: write` only after the protected `backend-release` environment
  approval.
- The exact candidate artifact from the evaluation run is downloaded and
  re-uploaded; it is never rebuilt between qualification and publication.
- Publication refuses an existing tag or release.
- GitHub build provenance covers the exact ZIP.
- A failed publication does not move an existing tag or overwrite an asset.
- Automatic publication is disabled unless the owner sets the repository
  variable `WHATBAR_BACKEND_AUTO_PUBLISH=true`, sets
  `WHATBAR_BACKEND_CHANNEL` if a non-default channel is wanted, and configures
  the protected `backend-release` environment with required reviewers. The
  default manual path is `dry-run`; the workflow does not create or configure
  the environment.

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

## WhatBar-managed update notification

Patch: `integrations/zapfast/patches/0008-whatbar-update-notification.patch`

The compatibility build:

- refuses ZapFast's upstream updater;
- reads only the approved WhatBar release records;
- checks every six hours with a 10-second request timeout and bounded
  exponential backoff;
- distinguishes stable, prerelease and withdrawn records;
- compares upstream version and compatibility revision;
- shows the available version/revision and opens the exact WhatBar release
  page;
- sends only a GitHub Releases GET request, with no account, conversation,
  credential or profile data;
- never offers an official unpatched ZapFast binary.

The existing WhatBar backend setup utility remains the installer. The user
downloads the exact release ZIP, verifies the published SHA-256, closes ZapFast,
reviews the installer plan, applies the staged replacement, and restarts
ZapFast. The installer preserves account/session/archive/settings data and
provides journaled recovery.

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
5. **Publish.** An owner approves the `backend-release` environment and the
   workflow publishes the exact verified artifact. Update
   `evaluated-upstream.json` and the accepted pin through a reviewed change.
6. **Withdrawal.** If a published build must be withdrawn, edit only the
   release body channel record to `channel: withdrawn` and `status: withdrawn`
   with a reason. Do not delete or overwrite assets and do not move the tag.
7. **Compatibility revision.** If the same upstream version needs a new
   WhatBar fix, increment `compatibility_revision`, publish tag
   `backend-vX.Y.Z-rN`, and keep the old release immutable.

## Current limits

- Automatic public publication is **not enabled**.
- No new backend release was published.
- No production deployment, Store submission change, VM qualification or
  additional Rust release build was performed for M8A.
- The updater notification links to the approved release page; the existing
  installer remains the only replacement engine.
