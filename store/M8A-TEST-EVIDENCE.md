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

Results: 29 tests passed in one discovery run.

- Backend channel: 18 tests passed.
- License diff: 5 tests passed.
- Candidate packaging: 2 tests passed.
- MPL source kit: 4 tests passed.

Covered cases include no update, newer upstream, same upstream/newer
compatibility revision, prerelease rejection on stable, withdrawn records,
exact official release URL and asset identity, incompatible widget versions,
malformed/missing metadata, corrupt asset, license changes, missing MPL source,
bare-name `cargo vendor` packages, candidate-specific pins and a candidate
compatibility revision.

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

The same sequence is repeated with the exact hosted candidate before
publication evidence is accepted.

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
