# WhatBar — resolved behavior contract v1

**Status:** Canonical interpretation of the completed product decisions; **no implementation authorization**.  
**Date:** 2026-11-21.  
**Sources:** The internal product-decision record. Its supporting working notes are intentionally not part of this public snapshot.  
**Policy:** This document fixes contradictions and missing *precedence* without silently revising a user-selected option. Original interviews are retained as historical evidence. When requirements are infeasible, report the failed gate with evidence; **do not silently change the behavior or open another settings interview**.

## 1. Authority and scope

1. **Never weaken privacy or invent source permissions.** ZapFast is the authority for account identity, chat/message/call state, locking, authorization and action routing. Its app-wide lock and per-chat lock are different controls. WhatBar cannot disclose anything that ZapFast currently withholds; S-003 cannot unlock or bypass ZapFast. Unknown permission/protection state is **not authorized**.
2. **One message-state owner, one WhatsApp connection.** ZapFast owns sync, notifications/calls at the source, and its own lifecycle. WhatBar is a filtered projection/action surface inside WidBar. No second WhatsApp client, scraping of locked databases, independent messenger, persistent message cache, full editor or extra WhatBar notifier. A WidBar SDK-required widget process is not a standalone WhatBar application, but its resource cost must still be measured.
3. **Specific later decisions override earlier defaults only in their stated scope:** e.g. S-001–003 make D-003/004/009 exclusions configurable while preserving their default; S-004 adds a badge mode; S-005 adds optional hide-on-zero; S-072 changes *repeat* click only. Fixed safety/privacy rules override UI customization; fully read shortcut section never overrides unread-first or hide-on-zero.
4. **State must be authoritative and account-scoped.** Unknown sync state must not look like zero unread. On account/generation change, retire earlier rows, badge, preview, pending actions and WhatBar-owned notifications before admitting state for the new account. A chat key alone is not globally unique.
5. **Feasibility gates are separate from decisions.** Nothing in this document asserts that ZapFast exposes a bridge or that WidBar provides a hidden-widget call popover. Behaviors depending on unavailable native APIs are **NOT TESTED/BLOCKED** until demonstrated, never silently downgraded.

## 2. Conversation eligibility, badge and message toast precedence

Evaluate using a **single authoritative snapshot** for the currently active ZapFast account. No UI event, toast click, scrolling or preview may mark a chat as read merely by display (D-008). Terms below:

- `authorized`: ZapFast explicitly permits disclosure under **both** whole-app and individual-chat protection.
- `localPin`: explicitly pinned inside WhatBar; `pinOverride`: S-027 enabled and `localPin` true.
- `eligibleUnread`: authorized, currently unread, synchronized chat satisfying the visibility filters below.
- Unread badge counts eligible unread *conversations* by default, or their unread *messages* under S-004. It shows `99+` above 99 (S-061); no numeric badge at authoritative zero.
- An included fully read local pin is a **shortcut** only when S-022 is on. It never contributes to the unread count or message toasts.

### Eligibility algorithm

1. If no trustworthy account/sync/auth status, **withhold** rows, previews and numeric unread badge. Show disconnected/reconnecting/locked or an equivalent truthful host-visible state; never "All caught up".
2. If ZapFast's **app-wide lock** is active or its authorization state is unknown, **do not expose chat list, name, avatar, preview, per-chat unread counts, read shortcuts or account label**. Do not perform exact-chat or call Answer/Decline actions without authorized routing. If ZapFast explicitly supports anonymous message/call alert events under its lock model, only a generic non-identifying alert may be shown; otherwise suppress. An alert activation may open **ZapFast's own unlock UI only**. No WhatBar setting can override this.
3. For an individually locked chat, S-003 defaults to exclusion. With S-003 off, display/count only fields **ZapFast positively authorizes**; if protection state is missing, exclude. Even when included, its **message toasts always remain anonymous** (S-015), regardless of S-011/S-012/S-040. Locked-chat incoming calls remain anonymous (D-025/S-043).
4. For an otherwise authorized chat: a muted conversation is excluded iff S-001 is on **and** `pinOverride` is false; archived is excluded iff S-002 is on **and** `pinOverride` is false. A pin override affects **visibility and badge eligibility**, not mute state, archive state or privacy permissions.
5. Only after filtering may a message toast be considered. It needs a genuine new eligible unread event, S-010 enabled, WidBar currently available (D-033), OS permission, and S-020's active-chat suppression. A **muted chat never generates a WhatBar message toast unless S-013 is on**, even if visible/countable via `pinOverride`. An archived chat generates normal eligible message toasts when included either by S-002 or `pinOverride`; there is no separate archived-toast toggle. A chat both muted and archived is subject to **both** inclusion and muted-toast rules.
6. Toast content applies S-011/S-012/S-040, lock-screen rules and source authorization; anonymous means **no identity in title, body, avatar, accessibility text or visible action text**. Do not invent protected event metadata. S-016 controls only native message-toast sound, not ZapFast call tones. If an already-notified chat becomes **locked or otherwise unauthorized**, promptly retract its WhatBar-owned detailed notification and revoke its action. If a chat becomes excluded by the user's **mute/archive filter**, retract its no-longer-eligible WhatBar message toast; re-inclusion must not replay an old alert. Handle delayed transitions in account/generation order so a stale exclusion cannot remove a newer legitimate toast.

| Example (assuming synced, unread, authorized unless stated) | Flyout and unread badge | WhatBar message toast |
| --- | --- | --- |
| Ordinary eligible chat | Included | Allowed by S-010, active-chat and OS gates |
| Muted, S-001 on, not overridden | Excluded | No |
| Muted, S-001 off **or** local pin override | Included | Only if S-013 is on |
| Archived, S-002 on, not overridden | Excluded | No |
| Archived, S-002 off **or** local pin override | Included | Allowed if other gates pass |
| Muted + archived but included by settings/override | Included | Only if S-013 is on |
| Individually locked, S-003 on or no ZapFast authorization | Excluded | No |
| Individually locked, S-003 off and ZapFast authorizes event | Only authorized fields | **Anonymous generic** only |
| App-wide lock active/unknown | No sensitive list/identity and no numeric unread badge | Only explicitly authorized anonymous event, otherwise no toast |
| Fully read local pin with S-022 on | Separate read shortcut, if otherwise permitted | No new-message toast for the read shortcut |

**Zero/unavailable distinction:** S-005 hides the **taskbar preview** only at trustworthy zero eligible unread conversations; it does not stop the widget process, ZapFast sync or eligible toast handling. S-024 gives hide-on-zero priority over read shortcuts. While disconnected/locked/unknown, no synthetic zero may hide the warning/status indicator. When the preview is hidden, its S-073 right-click menu is necessarily inaccessible; **WhatBar settings remain reachable through WidBar's Layout/settings page**, as supported by the SDK. Do not automatically unhide WhatBar just to show settings.

## 3. Sorting, local pins and read shortcuts

- **Default:** pinned-first then newest (D-010/S-021); later choices permit four sorting modes. A custom pin does not modify WhatsApp pin state.
- **Pinned-first sort:** S-026 `Pin precedence` takes priority **within this sort**, even if S-023 `Always prioritize custom pins` is on. Two pin classes precede unpinned rows, ordered as `WhatBar pins first` (default) or `WhatsApp pins first`; a chat in **both** pin classes appears **once**, classified into whichever class wins the selected precedence. Local pin group uses **persistent manual S-025 order**; WhatsApp-only group uses source pin order if reliable, otherwise newest-first; unpinned group uses newest-first.
- **Newest/oldest unread/most unread sorts:** If S-023 is on (default), eligible local pins form one leading group in manual order and **all remaining** eligible unread rows use the chosen sort. If S-023 is off, **every** eligible unread row follows the selected sort, and neither local nor WhatsApp pinning changes its priority. S-026 is not applicable outside pinned-first.
- **Deterministic ordering:** For equal sort keys, preserve prior order within an open flyout and use a stable, account-scoped chat-key tie-breaker on a full reopen. No duplicate row if a chat is in several categories. New eligible rows are inserted at the appropriate priority group without reshuffling already-visible rows; ineligible/read rows leave. **Explicit user-triggered pin/unpin or manual pin reorder actions may immediately update their corresponding rows**; the no-jump rule concerns automatic activity updates, not user-intended reordering. Preserve focus and the user's scroll anchor where practicable. Reopening recomputes full order and resets scroll to top (D-030/S-038).
- **Oldest unread first** means the earliest timestamp of a **currently unread inbound message**, not latest-chat-activity time. If ZapFast cannot supply a reliable first-unread key, show the mode as unsupported and preserve the saved choice while using a **visibly explained, deterministic pinned-first fallback**; do not mislabel a latest-time sort as oldest-unread. This is a functionality verification gate, not permission to fabricate data.
- **Read shortcuts:** S-022 defaults off. If on, fully read eligible WhatBar pins appear in a distinct **`Pinned shortcuts`** section **after all unread chats** regardless of sorting/precedence. Only authorized names and optional S-007 avatars, no already-read preview, timestamp or `0` unread badge (S-062/S-065). Preserve local manual order. Section hides when empty (S-067), is collapsible (S-063), has a persisted last expansion state initially expanded (S-064), and a configurable header count default on (S-066) representing **read shortcuts only**. Collapse and pin membership do not change the main unread count or S-005 visibility.

## 4. Flyout dismissal, focus and action priority

**Ordinary flyout:** first taskbar icon click opens (D-007), repeat click toggles it closed (S-072); Escape closes (S-071); outside click or *ordinary* focus loss closes (S-070). These are **passive**: no implicit read-state mutation. The empty state is `All caught up` only at **authoritative** zero.

**Higher-priority action path:**

1. **Internal exact-chat launch overrides generic focus-loss dismissal.** On click of an eligible chat row, capture its currently authorized account+chat+generation and initiate the ZapFast handoff. Treat it as a guarded, pending navigation, not an ordinary outside click. Keep the flyout available until ZapFast **confirms exact-chat navigation**, then close (S-037). If the action fails or is rejected, show a compact error and retain/recover the flyout, never claim success on mere process launch.
2. Use WidBar's supported **modal scope** for child pickers/dialogs so selecting a file, editing a pin or confirming reset does not get accidentally dismissed by focus changes; Escape should honor the topmost child dialog first, otherwise dismiss the ordinary flyout.
3. An authorized incoming call (S-044/S-046) has higher **visual priority** than the ordinary flyout: close the conversation flyout and show the WidBar-hosted call popover, without restoring the flyout automatically afterward. If an exact-chat handoff is already pending, its completion must **not dismiss or overwrite the incoming-call popover**; use generation/state guards. This does **not** treat a call popover as an ordinary flyout toggled off by a second icon click; never interpret UI dismissal as Decline.
4. A call **Answer/Decline** is a separate explicit action delegated exactly once to ZapFast and only for its current still-ringing call. Camera-off / microphone-on on Answer remain ZapFast behavior (D-026–D-028), **not** a new WhatBar media implementation. S-042 gates WhatBar call-alert display only; S-010 gates message toasts only.
5. Host API constraint: if WidBar cannot retain a flyout while an exact-chat handoff changes focus, this is a **failed compatibility gate**, not a reason to silently replace S-037 with `close on attempt`. If S-045 hidden-preview auto-call-popover or S-073 right-click context menu cannot be hosted, record the gap and ask for a user decision **only if** implementation truly requires different behavior.

## 5. Settings persistence, deletion and reset transaction

WidBar's documented `IWidgetSettingsContext.SaveSettings(json)` creates a **draft**; the host provides Save/Cancel and calls `OnSettingsDraftChanged` also on Cancel ([SDK Settings](https://github.com/andelby/widbar-widget-template/blob/main/docs/Settings.md)). Therefore distinguish **preview** from **committed** side effects:

- Readonly visual settings may preview during a draft, then revert on Cancel. Do **not** commit persistent local pins/order, delete logs or mutate unrelated process state solely from a draft callback.
- S-053 diagnostics default off. When a committed transition **on → off** happens, stop WhatBar-owned logging and delete all **WhatBar-owned retained diagnostic logs immediately after commit** (S-055). During an unsaved draft-off preview, deletion is forbidden; Cancel leaves logs and committed logging policy unchanged. If secure removal fails, present truthful failure without claiming compliance. This rule also applies when a reset turns diagnostics off.
- S-056 keeps fixed age+size bounded logs while committed logging is enabled; S-054 explicit export creates only a user-requested local file (no upload); exported copies are **not** deleted by turning logging off. Never delete unrelated ZapFast/WidBar logs. If no retained logs exist, clearly say so instead of manufacturing a file of sensitive data.
- S-068 `Restore default settings`: require user confirmation, stage recorded preference defaults in the **current WidBar settings draft**, and let the host's **Save** commit or **Cancel** discard. Preserve **every local pinned chat's account-scoped ID and manual ordering** regardless of presentation settings returning to default. Reset only WhatBar preferences; no WhatsApp/ZapFast or other WidBar configuration changes. If saving defaults switches diagnostics off, the log-deletion rule above fires on commit. Section expansion state may reset to initially expanded; pin membership and manual order may not.
- S-069 intentionally rejects independent settings/pin export/import. S-054 diagnostic-log export is a separate explicitly allowed operation.
- S-032/S-033 height/width presets remain user choices but **the host may remember manual flyout resizing** and may initialize size only once ([SDK Flyout](https://github.com/andelby/widbar-widget-template/blob/main/docs/Flyout.md)). Verify preset changes, user-resize precedence and restart behavior. Do not promise live resizing without a supported method or make arbitrary window manipulation code.
- Persist settings through WidBar's per-instance JSON where viable; account-scoped pins/ordering use minimal identifiers. Any separate persistence beyond the host must be justified against the minimal-resource requirement, never assume settings JSON itself is a security vault.

## 6. Notifications, account changes, catch-up and companion lifecycle

- **Message notification ownership:** D-012 assigns eligible WhatBar message toasts to WhatBar **only while WidBar is available**. ZapFast already has native notifications ([ZapFast README](https://github.com/crmne/zapfast/blob/main/README.md)); prevent **duplicate message toasts**, and verify that selective ZapFast message-toasts suppression does **not** disable ZapFast-owned ringing/call alerts. When WidBar is unavailable, D-033 intentionally has **no new WhatBar message toasts**; do not silently turn ZapFast's own message toasts into an undocumented WhatBar fallback, add an always-on notifier, or allow a conflicting duplicate path. If ZapFast cannot selectively suppress its **message** notifications while preserving ZapFast-owned **call** alerts, the D-012/D-033 integration requirement is blocked pending evidence and a targeted product decision. Calls remain ZapFast-owned.
- **Notification lifecycle:** group/update per chat (S-017), dedupe across restarts and account epochs, remove a stale WhatBar toast when its authoritative read state says read (S-019), and never remove a newer unread generation because an older read event arrives. The active-foreground exact-chat suppression (S-020) must use positive ZapFast foreground/selection evidence; no guessing.
- **Catch-up summary:** only one per interruption for **newly received, currently unread, eligible** conversations (D-021/D-022/D-034/S-018). Require an account-scoped durable before-outage baseline/watermark and post-recovery authoritative read reconciliation, with deduplication of real-time toasts and previous summaries. Historical downloads, uncertain snapshots, first-install/no baseline and read-on-another-device messages **must not** trigger an invented summary. If evidence unavailable, suppress the catch-up **toast** and show only current authoritative badge/list; classify catch-up behavior as NOT TESTED/BLOCKED rather than misreporting a success.
- **Account switch:** S-059 follows ZapFast active account, no WhatBar account picker; S-060 displays identity only when several usable accounts are known. Clear/retire old-account previews, unread badge, read shortcuts, pending actions, WhatBar-owned Windows toasts/tags and click routes before showing the new account's reconciled state. Preserve account-specific custom-pin **storage** for when that account is active again. Never display account label when auth is locked/unknown. Use account ID plus session/event generation for toast action routing.
- **Background lifecycle:** closing ZapFast UI leaves exactly its own messaging companion (D-002); explicit ZapFast Quit stops sync, with no same-session silent relaunch (D-014); Windows new sign-in can start per D-015; unexpected crash gets bounded backoff recovery (D-016), **not** if the user intentionally Quit. WidBar exit must not kill the companion (D-032). No numeric unread badge or stale chat rows while disconnected (D-017/D-018/S-047).
- **Incoming calls while WidBar is absent:** WhatBar cannot display a WidBar popover when its host is not running. ZapFast's own call handling/alerts, if present, are the only permitted source, with normal ZapFast control. **Do not claim a call is guaranteed visible until ZapFast fallback is tested.** No standalone WhatBar notifier. S-045's popover when the *preview is hidden but WidBar is running* is an independent mandatory feasibility gate; do not conflate with host absence.

## 7. Acceptance matrix and integration gates

These are **test obligations**, not currently passing tests.

| ID | Test scenario | Expected evidence | Current status |
| --- | --- | --- | --- |
| T01 | Muted local pin override enabled; S-013 off/on | Badge counts pin; toast silent unless on | NOT TESTED |
| T02 | Archived local pin override, including muted+archived | Eligible archived toast; mute gate wins when muted | NOT TESTED |
| T03 | Locked chat S-003 off; ZapFast refuses data | No row, toast or identity leak | NOT TESTED |
| T04 | ZapFast app-wide lock active, then unlock | No disclosure through WhatBar; unlock restores authorized snapshot | NOT TESTED |
| T05 | Both systems pin same chat; switch S-026 precedence | One row; class order correct; manual WhatBar order stable | NOT TESTED |
| T06 | S-023 off in newest/oldest/most-unread modes | No pin priority; deterministic sort | NOT TESTED |
| T07 | Live incoming chat while scrolling | Insert without reshuffling existing rows, preserve anchor; reopen sorts/top | NOT TESTED |
| T08 | Exact-chat launch fails after ZapFast steals focus | Pending handoff does not appear successful; flyout retained/recovered with error | NOT TESTED |
| T09 | Edit diagnostics off then Cancel | No retained logs deleted | NOT TESTED |
| T10 | Commit diagnostics off; confirm reset and Save; Cancel reset | Logs deleted only on committed off, pins/order retained, Cancel non-destructive | NOT TESTED |
| T11 | WidBar restarts/crashes while ZapFast stays active | Single backend/session, no duplicate notifications, reconcilable state | NOT TESTED |
| T12 | Restart with already-read/newly-unread historical sync | At most one justified catch-up toast, no history replay | NOT TESTED |
| T13 | Switch active account with stale toasts and shortcuts | Old notifications/actions invalidated, local pins preserved per account | NOT TESTED |
| T14 | Hidden WhatBar preview receives incoming call | WidBar-hosted call popover appears without icon, if supported; otherwise record blocker | NOT TESTED |
| T15 | WidBar closed during an incoming call | ZapFast call handling remains independent; native visibility actually verified | NOT TESTED |
| T16 | S-032/S-033 presets after manual flyout resize | Verified host behavior; no fabricated live resize support | NOT TESTED |
| T17 | Oldest-unread sort without reliable first-unread time | Explicit unsupported fallback; no false chronological claim | NOT TESTED |
| T18 | Windows toast click on old account/new generation | No cross-account or stale-chat opening | NOT TESTED |
| T19 | ZapFast native message notifications versus WhatBar | One message toast owner while enabled; ZapFast calls unaffected | NOT TESTED |
| T20 | Resource budget at idle/startup/burst | Measured widget RAM/CPU + bridge overhead; no independent messenger/notifier | NOT TESTED |
| T21 | Chat becomes locked, muted or archived after a toast | Withdraw no-longer-authorized/eligible WhatBar toast without erasing a newer legitimate generation; no replay on re-include | NOT TESTED |
| T22 | S-005 hides taskbar preview at genuine zero | Widget stays active; settings remain accessible from WidBar Layout; later eligible unread restores preview | NOT TESTED |
| T23 | Manual pin reorder while flyout open, then new message arrives | User reorder applies immediately; automatic message event does not reshuffle settled rows | NOT TESTED |

**Hard integration gates before declaring implementation-ready:**

1. **P0:** Prove a viable, maintainable, authorized single-ZapFast-session **read-only event/metadata bridge**. Upstream [ZapFast](https://github.com/crmne/zapfast) policy rejects external message-reading APIs, so **do not assume one exists or upstream will accept a fork/extension**. No unauthorized database scraping or second login.
2. **P0:** Prove app-wide and chat-lock disclosure guarantees, message-toast ownership without call regressions, reliable exact-chat action routing and correct Windows notification identity/update/withdrawal.
3. **P0:** Prove normal and hidden-preview WidBar call popovers / supported contextual menus, or explicitly mark requirement BLOCKED. WidBar [Flyout](https://github.com/andelby/widbar-widget-template/blob/main/docs/Flyout.md) only documents the ordinary flyout; it does not prove S-045.
4. **P1:** Prove accurate wake/reconnect and catch-up watermarks, account generation handling, stable chat keys, availability of oldest-unread data, and settings Save/Cancel/resize behavior.
5. **P1:** Measure the actual separate WidBar widget process and integration overhead against the user goal of a minimal, lightweight notification surface.

**No new product questionnaire.** Any true, evidence-backed conflict requiring a changed user-approved behavior gets one small targeted decision rather than another open-ended settings grill.
