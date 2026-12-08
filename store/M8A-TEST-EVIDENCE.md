# M8A test evidence

Date: 2026-12-07

Status: fixture, hosted-candidate, publication-verification and VM
qualification evidence. No new backend release was published, no production
deployment was made and no automatic publication was enabled.

## Python release-channel and packaging tests

Commands:

```text
python -m unittest discover -s scripts -p 'test_backend_channel.py' -v
python -m unittest discover -s scripts -p 'test_backend_license_changes.py' -v
python -m unittest discover -s scripts -p 'test_package_backend_candidate.py' -v
python -m unittest discover -s scripts -p 'test_build_backend_source_kit.py' -v
```

Results: 30 tests passed in one discovery run.

- Backend channel: 18 tests passed.
- License diff: 5 tests passed.
- Candidate packaging: 3 tests passed.
- MPL source kit: 4 tests passed.

Covered cases include no update, newer upstream, same upstream/newer
compatibility revision, prerelease rejection on stable, withdrawn records,
exact official release URL and asset identity, incompatible widget versions,
malformed/missing metadata, corrupt asset, license changes, missing MPL source,
bare-name `cargo vendor` packages, pre-1980 source timestamps, candidate-specific
pins and a candidate compatibility revision.

## Rust update-notification tests

Command:

```text
cargo +1.98.0 test --lib whatbar_update --locked
```

Result:

```text
running 6 tests
test whatbar_update::tests::parses_a_valid_record ... ok
test whatbar_update::tests::rejects_malformed_block ... ok
test whatbar_update::tests::rejects_revision_mismatch ... ok
test whatbar_update::tests::version_comparison_distinguishes_upstream_and_revision ... ok
test whatbar_update::tests::embedded_compatibility_revision_is_valid ... ok
test whatbar_update::tests::backoff_is_bounded ... ok
test result: ok. 6 passed; 0 failed
```

## Patch-kit reconstruction

Command:

```text
pwsh -NoProfile -File integrations/zapfast/scripts/reconstruct.ps1 ^
  -WorkspacePath D:\Temp\m8a-reconstruct2 -SkipBuild
```

Result:

- all 8 patches applied with `git apply --check` first;
- 23 production files matched the regenerated expected-source manifest;
- reconstruction succeeded with no source repair;
- the reconstructed source built and passed the six `whatbar_update` tests.

## Candidate pin generation

Command exercised against the reconstructed source:

```text
pwsh -NoProfile -File integrations/zapfast/scripts/prepare-candidate.ps1 ^
  -WorkspacePath D:\Temp\m8a-reconstruct2 ^
  -OutputDirectory D:\Temp\m8a-candidate-meta ^
  -UpstreamTag v0.21.3 ^
  -UpstreamCommit a6f0f624a4a82dbdc5b0b08e721794fbe943348a ^
  -CompatibilityRevision 2
```

Result: `candidate=backend-v0.21.3-r2 files=23`.

## Installer and update-flow probe

Command:

```text
dotnet build tests\WhatBar.InstallerProbe\WhatBar.InstallerProbe.csproj -c Release -p:Platform=x64
WhatBar.InstallerProbe.exe
WhatBar.InstallerProbe.exe --release-zip <fixture>.zip
```

Result: every probe passed, including:

- automatic update recovery copies `archive.db` and `credential-key.bin` to a
  backup outside the profile and builds a valid recovery plan;
- the extractor rejects ZIP path traversal;
- the qualification release host accepts HTTPS and loopback HTTP only;
- the generated schema-2 payload passes the production installer validator and
  read-only planner.

## VM update and recovery qualification

VM: `DevTest-Win11`, reset from `CLEAN-BASELINE`; synthetic profile at
`%APPDATA%\zapfast\session` with `archive.db` and `credential-key.bin`; .NET 10
Desktop Runtime 10.0.15 installed from Microsoft.

The published `backend-v0.21.3` package was installed first with the existing
`WhatBar-Installer.exe install-zapfast --apply`. The update CLI was then run
against a loopback release host serving the exact candidate ZIP and channel
record, so no public release was created.

Results:

- A channel record with a wrong asset SHA-256 was refused; the installed
  payload tree and journal were unchanged.
- A channel record with a non-official `release_url` was refused before
  download.
- The running-application guard waited for a synthetic `zapfast.exe` process to
  exit and then completed the update; it never force-closed the process.
- Killing the update while it waited left the installed payload tree unchanged.
- The successful update replaced 0.21.3 revision 1 with revision 2 through the
  existing staged-replacement executor.
- The automatic recovery backup contained `archive.db` and
  `credential-key.bin` with hashes identical to the profile, plus a valid
  `recovery-plan.json`.
- `recover --resume --apply` recognised the completed journal and made no
  further changes.

The same sequence was repeated after a clean reset with the exact hosted
candidate from run `47936866990`:

- candidate SHA-256
  `771C5FCF52809C16CBEB03BD6E63618BFEC14FCA13CA407779CD7B2AC58916FA`;
- installed payload tree after update
  `28023E658B9FA573FEAFAD9EAF8399DCE39FAB0A1962DC19A9A5840ED803FDC0`,
  matching the hosted installer validator;
- `whatbar-build.json` records `whatbar_commit`
  `0417f95b523ec216e983ba08c4565da91d83c612` and
  `compatibility_revision` 2;
- profile and backup hashes are identical, and `recover --resume --apply`
  reported that no action was required.

Evidence upload:
`gdrive:Dev-Backups/WhatBar/verification/m8a-r1-2026-12-08/`.

## Hosted candidate evaluation

Workflow run `47936866990`
(`upstream-compatibility-evaluation`, `candidate_ref=v0.21.3`,
`compatibility_revision=2`) succeeded at commit
`0417f95b523ec216e983ba08c4565da91d83c612`.

- Candidate: `WhatBar-Backend-0.21.3-m8a.zip`
- SHA-256:
  `771C5FCF52809C16CBEB03BD6E63618BFEC14FCA13CA407779CD7B2AC58916FA`
- Size: 34,149,078 bytes
- All gates PASS: evaluation, license diff, source kit, installer validator,
  installer planner, BridgeProbe and fail-closed checks.
- Planned tag `backend-v0.21.3-r2`, channel `prerelease`.

PR checks at the same commit: `package` passed and `reconstruct` passed.

## Publication dry run

The exact hosted candidate was checked with the same read-only logic as the
publication workflow: channel schema, official release URL, exact asset name,
size and SHA-256, qualification gates, license diff and outer checksum.

Result: `DRY_RUN_PASS`; planned tag `backend-v0.21.3-r2`; no tag or release was
created. The verification record is in
`publication-verify.json` from the evidence upload.

The `backend-release-publish` workflow is new on this branch. GitHub requires a
workflow to exist on the default branch before `workflow_dispatch`, so the
hosted candidate was verified with the workflow's read-only checks outside
GitHub. The workflow itself remains an owner gate after merge; publication
stays disabled.

## Not performed

- No real new upstream upgrade.
- No new backend release publication.
- No automatic public publication enablement.
- No Store submission modification.
- No production deployment.
