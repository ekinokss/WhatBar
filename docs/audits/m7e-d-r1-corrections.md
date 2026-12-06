# M7E-D-R1 corrective qualification

Date: 2026-12-06

Base reviewed head: `55ce817d2992140e13d28abe20b2833f9cc18881`; the corrective
changes are on branch `m7e-d/hybrid-distribution`.

Status: corrective release candidate qualified offline in `DevTest-Win11`.
No merge, Store submission, public binary release or real-account test was
performed.

## Corrective findings

### WB-REL-001 - backend-only journal recovery

- Added a shared operation/action policy used by both planning and execution.
- `install-backend` now authorizes only compatible install, verified official
  replacement, official-startup removal and startup actions; `update-backend`
  only the compatible update and startup actions. Unknown, missing or
  out-of-operation actions are refused.
- Added real-filesystem recovery tests for fresh installation, compatible
  replacement, partial staging, backup movement, activation-before-journal,
  repeated recovery and the existing-profile recovery-plan gate.
- Recovery authorization is validated before the recovery try/catch that can
  write a failed status; a cross-component refusal leaves the journal and
  filesystem untouched.

### WB-REL-002 - backend-only component isolation

- Backend-only requests reject widget MSIX paths, widget uninstall flags,
  uninstall-without-explicit-component, and mixed install/uninstall or
  recovery/install arguments.
- The executor independently rejects a backend-only plan or journal containing
  widget actions or MSIX component metadata before creating/rewriting a
  journal.
- A backend-only recovery request accepts only `install-backend`,
  `update-backend` or `uninstall-zapfast`; a combined journal is refused before
  any filesystem, registry, package or journal change. The original combined
  CLI path can still resume or clear a legitimate combined journal.
- Journal clearing now requires `--confirm-clear` / GUI confirmation with the
  accurate warning that clearing does not restore, roll back or undo an
  installation.

### WB-REL-003 - standalone inventory

- Removed all execution-policy overrides.
- WidBar inventory now uses an explicit
  `%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe` path, a fixed
  read-only command, a bounded 20-second execution, concurrent stdout/stderr
  draining, cancellation and child-tree termination.
- An inventory failure is shown as **Status unavailable**, separate from the
  confirmed **Not found** state.
- The standalone status window no longer opens the single-consumer snapshot pipe
  when another `WhatBar.Widget` process is active. The normal WidBar widget keeps
  its connection; the status view reports that explicitly.

### WB-REL-004 - GUI authorization

- Form values are captured on the UI thread before background planning.
- A reviewed plan is invalidated when the payload, version, recovery plan or
  startup input changes.
- Apply re-captures and re-plans, compares the exact operation/action set and
  fingerprint, and refuses to apply a changed plan.
- Inputs and closing are disabled while an operation is running; the exact
  operation and mutation list are shown before every confirmation.
- Uninstall, resume and clear use the same review/confirmation path. Clearing
  displays the journal operation and the no-rollback warning first.
- The payload folder is auto-detected beside the setup utility (including a
  sibling release layout) when exactly one candidate exists; explicit version,
  payload identity and integrity validation remain mandatory.

## Tests

All local contract tests pass:

- `WhatBar.InstallerProbe`: PASS, including new backend-only fresh install,
  replacement, staging, backup, activation, repeated recovery, recovery-plan,
  cross-component, confirmation and action-set cases. Refusal cases include
  `backend-only recovery refuses a widget journal before changes`,
  `backend-only clear refuses a combined journal`,
  `backend-only clear requires explicit confirmation` and
  `backend-only journal action sets are enforced` (raw log:
  `installer-probe.txt`).
- `WhatBar.BridgeProbe selftest`: PASS (`bridgeprobe-selftest.txt`).
- Build isolation preflight: PASS.

## Production isolation

- The build isolation preflight passed before every build. All builds ran in
  `D:\WhatBarM7E-D` with outputs under that worktree or `D:\Temp`; nothing was
  built in the canonical checkout or written to the registered layout.
- The registered production layout `D:\WhatBarM6B\layout` contains 288 files
  (158,267,444 bytes). Its current manifest was compared with the accepted M6B
  deployment manifest: zero path, size or SHA-256 differences, and the manifest
  bytes are identical (SHA-256
  `4339BD79E9A992F6C63E11B880A581A1704E4406C5E60D772755D379D9B876F9`).
  Evidence: `production-layout-compare.txt`,
  `production-layout-after-m6b-order.txt`.
- The production package remains registered from that layout
  (`WhatBar.Widget` 0.1.0.0, status `Ok`). A disposable host signing
  certificate from an early test-signing attempt was removed after use; no
  `CN=WhatBar-Dev` certificate remains in the host user or machine stores.
- The canonical checkout was not switched, reset or built. Its only changes
  remain the pre-existing `M AGENTS.md` and `?? src/whatbar.rs`.

## Guest qualification

Performed in the shared `DevTest-Win11` guest with synthetic fixture data. No
real WhatsApp account, QR pairing or message data was used.

| Check | Result | Evidence |
| --- | --- | --- |
| Standalone Start launch at 125% scale | PASS | `high-dpi-standalone-top.png`, `high-dpi-standalone-bottom.png`; content scrolls to all actions |
| Backend setup GUI at 125% scale with payload auto-detection | PASS | `gui-setup-update-125.png`; exact plan and confirmation shown |
| Actual backend-only install and update through the setup GUI | PASS | install journal completed; update journal `gui-update-journal.json` (`update-backend`, completed); store widget untouched |
| Combined journal refused by backend-only Resume/Clear | PASS | observed in the guest with no file, registry or package change; contract cases in `installer-probe.txt` |
| Mark-all-read Cancel sends no request | PASS | request log stayed empty until confirmation |
| Mark-all-read confirmation sends account/generation request | PASS | `mark-all-read.log`: `read_all` plus `echo` navigation; UI reported `Marked 3 chats read.` |
| Keyboard focus and Enter on a conversation | PASS | `mark-all-read.log`: `echo` navigation after Tab/Enter |
| Status refresh while hosted widget is connected | PASS | `status-probe-clients.log` (one consumer), `status-probe-skip.png`, `status-probe-summary.txt` |
| Old backend 0.21.1 with current widget | PASS (schema-1 connection) | `old-backend.log`; old backend admitted the consumer; no read-all advertised |
| Old RC1 widget with current 0.21.3 backend | PARTIAL | `old-widget-fixture-client.log`; old widget process connected to the fixture; no tray flyout appeared in this guest |
| Windows App Certification Kit | BLOCKED | `wack.log`, `wack-exit.txt`; see below |

### WACK blocker

The host has the official Windows App Certification Kit, but the guest does not
have the full installed Windows SDK registration. A copied official kit plus
TAEF started the checks but failed with an internal `Win32Exception` while
launching a later task and produced no report. The official Windows SDK feature
installer in the guest exited `1001`. WACK was not run against the production
host because that would install/test the package on the production machine.
This is reported as unavailable tooling, not a product failure.

## Artifacts

Final published binaries from the corrective source:

- Unsigned MSIX: 44,148,619 bytes, SHA-256
  `EF60F6AC179C3B7D98752C19F226BDD644FBEF23EF5B30EFFA5B693DCC5EAB62`.
- Guest test-signed MSIX: 44,166,284 bytes, SHA-256
  `BCB08DE75F7CE1585F8EF2329083A34B6FB4C474088F1FE6D83BF2E89B51D562`.
- Backend setup utility (single-file): 161,934,995 bytes, SHA-256
  `A4F51B02D4BBD44006A049890716A4B76E61BBB03F7E8520DD023DCA9312A0AA`.
- Installer CLI (single-file): 67,695,744 bytes, SHA-256
  `CC6B4011F85CBED608AADB2733C2950DECA6EF1AFCDF6517FBDEE3E074203123`.
- The guest run used a separately published single-file setup utility from the
  same source revision (161,934,995 bytes, SHA-256
  `4D5CBCA00CB5C562D39E69D91F6BC351F21DF2125EFD1ACA5F32CFEB45BF6C3B`);
  .NET single-file output is not byte-reproducible between publish runs.
- The test signature uses a temporary `CN=WhatBar-Dev` certificate for the
  disposable test environment only; it is not a release signature. No host
  certificate remains installed.

Evidence folder: `D:\DevTest-Win11\Evidence\m7e-d-r1r` (guest test evidence from
`m7e-d-r1` remains alongside it). The guest was reset to `CLEAN-BASELINE`,
stopped and its lease released after export; the baseline has no `C:\M7EDR1`,
no WhatBar package, no task fixture and no test certificate.

## Limitations

- No real account or real WhatsApp data; synthetic fixture only.
- 125% was the highest available scale at the guest's 1280x800 display; 150%
  was not available. Standalone and setup layouts were exercised at 125%.
- The old RC1 widget connected to the current schema-1 backend, but its tray
  flyout was not observable in this guest; this combination remains PARTIAL.
- WACK remains blocked as described above.
