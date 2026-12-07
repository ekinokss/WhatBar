# Store asset inventory

Status: ready for owner review. All artwork is project-owned or derived from
the qualified WhatBar UI. No WhatsApp, Meta, WidBar or ZapFast logo is added to
the listing art.

## Store tile

| File | Size | Source | Notes |
| --- | --- | --- | --- |
| `assets/StoreLogo-300x300.png` | 300x300 PNG, RGBA | project mark generator | Blue-to-teal rounded square, white W, amber unread dot; trimmed and resized with Lanczos. |

The package manifest carries the same mark across the MSIX image set. The
300x300 file is the optional Store listing tile.

## Screenshots

All four are 1920x1080 PNG, under 50 MB, landscape 16:9.

| File | Shows | Source evidence |
| --- | --- | --- |
| `assets/screenshots/01-status-1920x1080.png` | Standalone status/setup window with the installed widget state and honest dependency states. | `...\evidence\status-window.png` |
| `assets/screenshots/02-demo-1920x1080.png` | Full account-free demo window with the SIMULATED DATA disclosure and taskbar preview. | `...\evidence\demo-window.png` |
| `assets/screenshots/03-demo-flyout-1920x1080.png` | Close-up of the demo flyout with unread counts and synthetic conversations. | `...\evidence\demo-window.png` |
| `assets/screenshots/04-licenses-1920x1080.png` | Bundled WhatBar license and third-party notices page opened from the standalone window. | `...\evidence\notices-final-full.png` |

The source captures come from the M7F-C test package (`ekinoks.WhatBar`
1.0.0.0); the same UI and package assets are reused unchanged in the current
1.0.1.0 submission package. Captures were made in the disposable
`DevTest-Win11` guest at 1920x1080. The guest contained no WidBar or ZapFast backend, and the status
capture shows those states as **Not found** rather than inventing an installed
state. The compositions use the same actual WhatBar UI and add a neutral
WhatBar background and explanatory text. They do not add or alter conversation
content. The SIMULATED DATA labels remain visible where demo data is shown.

## Captions

Use the captions in `LISTING.md`. Do not describe the demo as live WhatsApp data.

## Provenance and limitations

- The screenshots are marketing compositions of actual WhatBar UI, not
  screenshots of a different product.
- The status screenshot was captured from the Store-identity package
  (`ekinoks.WhatBar` 1.0.0.0). The current 1.0.1.0 package uses the same UI and
  assets; only the package version changed for submission.
- The clean guest in this run did not include WidBar or the ZapFast backend.
  The screenshots therefore do not show the WidBar Layout page in its current
  branded state. The earlier `04-widbar-layout` image is superseded and was
  removed rather than edited.
- The UI is English-only in these captures.
- No real account, message, contact, phone number or QR code appears.
- The icon is original project artwork. Legal/trademark review remains an owner
  action; see `ICON-REVIEW.md` and `LEGAL-REVIEW.md`.

## Regenerating

The source captures and composition script are retained outside Git with the
M7F-C archive. Rebuild the compositions from the final package screenshots
rather than editing conversation rows. Keep the 1920x1080 size and the
SIMULATED DATA labels. Do not remove the dependency disclosure from the listing
copy.
