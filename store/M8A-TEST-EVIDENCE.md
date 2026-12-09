# M8A test evidence

Date: 2026-12-08

Status: R1 hosted-candidate evidence plus R2 lifecycle, recovery, release
verification and VM qualification evidence. No new backend release was
published, no production deployment was made and no automatic publication was
enabled.

## Python release-channel and packaging tests

Commands:

```text
python -m unittest discover -s scripts -p 'test_backend_channel.py' -v
python -m unittest discover -s scripts -p 'test_backend_license_changes.py' -v
python -m unittest discover -s scripts -p 'test_package_backend_candidate.py' -v
python -m unittest discover -s scripts -p 'test_build_backend_source_kit.py' -v
```

Results: 33 tests passed in one discovery run.

- Backend channel: 20 tests passed.
- License diff: 5 tests passed.
- Candidate packaging: 4 tests passed.
- MPL source kit: 4 tests passed.

Covered cases include no update, newer upstream, same upstream/newer
compatibility revision, prerelease rejection on stable, withdrawn records,
exact official release URL and asset identity, GitHub attestation subject
integrity, incompatible widget versions, malformed/missing metadata, corrupt
asset, license changes, missing MPL source, bare-name `cargo vendor` packages,
pre-1980 source timestamps, truthful build context, candidate-specific pins and
a candidate compatibility revision.

## Rust update-notification tests

Command:

```text
cargo +1.98.0 test --lib whatbar_update --locked
```

Result:

```text
running 10 tests
test whatbar_update::tests::parses_a_valid_record ... ok
test whatbar_update::tests::rejects_malformed_block ... ok
test whatbar_update::tests::rejects_revision_mismatch ... ok
test whatbar_update::tests::version_comparison_distinguishes_upstream_and_revision ... ok
test whatbar_update::tests::recognises_real_and_legacy_widget_packages ... ok
test whatbar_update::tests::rejects_withdrawn_or_unattested_records ... ok
test whatbar_update::tests::requires_widget_support_and_exact_asset ... ok
test whatbar_update::tests::update_button_launches_the_installed_helper ... ok
test whatbar_update::tests::embedded_compatibility_revision_is_valid ... ok
test whatbar_update::tests::backoff_is_bounded ... ok
test result: ok. 10 passed; 0 failed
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
- `cargo fmt --check` passed;
- the reconstructed source built and passed the ten `whatbar_update` tests.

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

- real-layout recovery prepares a schema-2 plan for
  `%LOCALAPPDATA%\paolino\zapfast\data\accounts\<id>`, backs up archive,
  session and sidecar databases, configuration and a synthetic Windows
  Credential Manager entry protected with DPAPI;
- the recovery plan reader verifies the DPAPI secret and refuses altered or
  mismatched credential entries;
- the extractor rejects traversal, ambiguous case-insensitive entries, unsafe
  names and oversized input;
- release metadata/body/attached-record mismatches, withdrawals, bad GitHub
  digests and already-installed revisions are refused;
- the updater installs and replaces its helper inside the journal, including a
  currently running helper, and repeats the replacement successfully;
- the generated schema-2 payload passes the production installer validator and
  read-only planner.

## R2 VM lifecycle, recovery and interruption qualification

VM: `DevTest-Win11`, reset from `CLEAN-BASELINE`, Windows 11 26H2, .NET 10
Desktop Runtime 10.0.15, synthetic profiles only.

Setup:

- Installed the published `backend-v0.21.3` package with its existing helper.
- Added a synthetic real-layout profile at
  `%LOCALAPPDATA%\paolino\zapfast\data\accounts\1` with an encrypted
  `archive.db`, `archive.db-wal`, `session.db`, settings, a configuration
  profile, and a synthetic Windows Credential Manager entry whose target was
  computed from the canonical account path. The 32-byte secret was written with
  `CredWriteW` through the probe and was never logged.
- Served r3-r6 candidates on a loopback release host with release metadata,
  attached records and GitHub-style asset digests.

Results:

- A tampered GitHub asset digest was rejected before download.
- Answering `n` to the consent prompt cancelled without changing the backend or
  creating a journal.
- r3 update: journal completed, revision 3 installed, helper matched the
  release, recovery plan schema 2, two account backups, one DPAPI-protected
  Credential Manager backup, and profile file hashes unchanged.
- r4 interruption: the process was killed at the actual `backup_moved`
  transition (`destination_exists=false`, `backup_exists=true`,
  `staging_exists=true`); `recover --resume --apply` completed the mutation,
  installed revision 4 and helper B, and left no staging or backup directory.
- r5 update from the now-installed helper B completed revision 5 and helper C,
  proving the updater remained functional after replacing itself.
- r6 update: a synthetic `zapfast.exe` process triggered the graceful-close
  guard; after it was stopped the update completed revision 6 and helper D.
- Uninstall removed the backend and update helper, preserved the synthetic
  profile, and scheduled the running helper's previous image for deletion after
  restart.
- The CLI reported the restart failure truthfully (`restart exited immediately
  with code -1073741515` in the headless guest); installation success was
  determined from the completed journal and installed revision, not from the
  restart result.

The banner's `spawn_installer` path is covered by a Rust test that launches an
installed helper; the VM exercised the same helper command line and consent
prompt. Evidence logs contain only synthetic paths, hashes and journal data.

Evidence upload:
`gdrive:Dev-Backups/WhatBar/verification/m8a-r2-2026-12-08/`.

## R1 VM update and recovery qualification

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

## R4 production hotfix and activation (2026-12-09)

This section supersedes the R2 "not performed" status above.

- PR #13 merged linearly at `ff2abd2dd6593a0f0b6693ca96c777fcf13c162b`;
  package and reconstruct checks passed.
- `backend-v0.21.3-r7` was withdrawn: tag, original assets, checksums and
  attestations preserved; release notes warn against installation and a
  separate withdrawn channel record was added.
- Fixed the production GitHub User-Agent/Accept headers, actionable rate-limit
  and network errors, the embedded Sigstore OIDC subject + publication-workflow
  SAN policy, and the installer state ACL repair (`repair-state`).
- Genuine r7 data verified the fixed HTTP client, redirect handling, asset
  digest and embedded Sigstore verifier before r8 publication.
- r8 hosted evaluation `48233172688` from main `ff2abd2`: all gates PASS.
  Candidate `backend-v0.21.3-r8`, revision 8, SHA-256
  `0947FDDB35195AFE35F85F03522E7508D73C4D58E4500149C230B0AF3E67B324`,
  size 40,633,094.
- Dry run `48243674191`: PASS. Publication `48243945268`: PASS. Release
  `backend-v0.21.3-r8` is a prerelease at target `ff2abd2`; asset digest and
  attestation subject match.
- The r8 production helper passed `update --verify-only` against the genuine
  public release with its embedded Sigstore verifier before any mutation.
- Production bootstrap ran non-elevated: recovery plan schema 2 verified with
  one encrypted account and one DPAPI credential; backend updated to revision
  8; helper hash matched the release; ZapFast restarted, linked and accepted
  two bridge consumers; startup and Store widget 1.0.1.0 preserved.
- Activated: `WHATBAR_BACKEND_AUTO_PUBLISH=true`,
  `WHATBAR_BACKEND_PUBLICATION_STOP=false`, channel `prerelease`.
- Prerequisites documented: .NET 10 Desktop Runtime 10.0.x (x64) and Visual C++
  2015-2022 Redistributable (x64).

Evidence: `gdrive:Dev-Backups/WhatBar/verification/m8a-r4-2026-12-09/`.
