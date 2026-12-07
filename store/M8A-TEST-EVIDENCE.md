# M8A test evidence

Date: 2026-12-07

Status: local and CI-oriented fixture evidence. No new backend release was
published, no production deployment was made and no additional VM
qualification was performed.

## Python release-channel and packaging tests

Commands:

```text
python -m unittest discover -s scripts -p 'test_backend_channel.py' -v
python -m unittest discover -s scripts -p 'test_backend_license_changes.py' -v
python -m unittest discover -s scripts -p 'test_package_backend_candidate.py' -v
python -m unittest discover -s scripts -p 'test_build_backend_source_kit.py' -v
```

Results:

- Backend channel: 15 tests passed.
- License diff: 5 tests passed.
- Candidate packaging: 2 tests passed.
- MPL source kit: 2 tests passed.

Covered cases include no update, newer upstream, same upstream/newer
compatibility revision, prerelease rejection on stable, withdrawn records,
incompatible widget versions, malformed/missing metadata, corrupt asset,
license changes, missing MPL source and candidate assembly.

## Rust update-notification tests

Command:

```text
cargo +1.98.0 test --lib whatbar_update --locked
```

Result:

```text
running 5 tests
test whatbar_update::tests::parses_a_valid_record ... ok
test whatbar_update::tests::rejects_malformed_block ... ok
test whatbar_update::tests::rejects_revision_mismatch ... ok
test whatbar_update::tests::version_comparison_distinguishes_upstream_and_revision ... ok
test whatbar_update::tests::backoff_is_bounded ... ok
test result: ok. 5 passed; 0 failed
```

## Patch-kit reconstruction

Command:

```text
pwsh -NoProfile -File integrations/zapfast/scripts/reconstruct.ps1 ^
  -WorkspacePath D:\Temp\m8a-reconstruct2 -SkipBuild
```

Result:

- all 8 patches applied with `git apply --check` first;
- 21 production files matched the regenerated expected-source manifest;
- reconstruction succeeded with no source repair.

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

Result: `candidate=backend-v0.21.3-r2 files=21`.

## Publication dry run

Command exercised with a local fixture candidate:

```text
python scripts/backend_publication_dry_run.py ^
  --zip <fixture>.zip --channel <fixture>.channel.json ^
  --license-diff license-diff.json --checksum <fixture>.sha256.txt
```

Result:

```json
{
  "result": "DRY_RUN_PASS",
  "tag": "backend-v0.22.0",
  "channel": "prerelease",
  "would_create_tag": true,
  "would_create_release": true
}
```

No GitHub tag or release was created. The GitHub publication workflow was not
dispatched with a real candidate because no new upstream qualification was run;
M8A avoids a repeated full Rust build when the fixture path is sufficient.

## Not performed

- No real new upstream upgrade.
- No new backend release publication.
- No automatic public publication enablement.
- No Store submission modification.
- No production deployment.
- No additional VM qualification; the existing installer/recovery contracts
  remain covered by `WhatBar.InstallerProbe`.
