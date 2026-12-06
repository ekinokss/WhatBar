# M7E-D-R2 journal authorization correction

Date: 2026-12-06

Branch: `m7e-d/hybrid-distribution`
Base: `2fef9e5bd82980db94a114107b4428b931fd0eda`

Scope: narrow offline correction for WB-REL-005 and WB-REL-006. No VM matrix
was repeated and no real WhatsApp account, Store account, merge, submission or
binary publication was used.

## WB-REL-005 - completed combined journals

New-operation planning is now separate from recovery authorization.

- A completed journal is historical. It no longer blocks a legitimate
  backend-only install, update or uninstall, and the new operation writes its
  own journal.
- Backend-only `resume` and `clear` still refuse a combined journal, including a
  completed one.
- An interrupted combined journal still blocks a new operation; backend-only
  setup now points the user to the original combined installer.
- Existing recovery, profile, payload and component-isolation checks are
  unchanged.

## WB-REL-006 - reviewed journal binding

Recovery authorization is bound to the exact reviewed journal document.

- The plan records a SHA-256 fingerprint of the journal text. This covers the
  operation identity, status, authorized/completed actions, transition and
  component identities, and gives corrupt or unsupported journals a stable
  identity.
- Under the installer lock, `resume` and `clear` recompute the fingerprint and
  refuse a missing, stale or substituted journal before any recovery mutation
  or journal write.
- Recovery with no journal is now a truthful no-op: it returns success, logs
  that there is nothing to recover, and writes no journal. If a journal appears
  after that review, execution refuses instead of clearing or overwriting it.
- Corrupt and unsupported journals remain clearable because clearing is bound
  to their exact text rather than a synthesized parsed identity.

## M7E-E final integration follow-up

`InstallationDetector` now carries the exact journal text used to build
`JournalState`. The planner derives the recovery description, operation
identity, status, parsed authorization and authorization fingerprint from that
single snapshot instead of reading the journal a second time. If the journal
changes between inventory and planning, the executor refuses the reviewed plan
because the current document no longer matches its fingerprint.

Regression: `recovery planning uses one journal snapshot` simulates a different
valid backend journal appearing after inventory and confirms the plan keeps the
first snapshot while execution refuses the changed document.

## Tests

- `WhatBar.InstallerProbe`: PASS, 77/77 cases. New regressions:
  - completed combined journal does not block new operations;
  - interrupted combined journal blocks a backend-only new operation;
  - backend-only recovery refuses a completed combined journal;
  - recovery refuses a substituted journal for both resume and clear;
  - recovery without a journal is a truthful no-op;
  - unsupported and corrupt journal clearing executes after review.
- `WhatBar.BridgeProbe selftest`: PASS.
- Build isolation preflight: PASS.
- Hosted `whatbar-package` workflow: recorded on PR #5 for the final commit.

No installer binary or MSIX was published. The existing release artifacts must
be rebuilt before any later publication because this correction changes the
installer source. The 162 MB setup footprint remains deferred.
