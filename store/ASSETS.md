# Store asset inventory

Status: ready for owner review. All artwork is project-owned or derived from the
qualified WhatBar UI. No WhatsApp, Meta, WidBar or ZapFast logo is added to the
listing art.

## Store tile

| File | Size | Source | Notes |
| --- | --- | --- | --- |
| `assets/StoreLogo-300x300.png` | 300x300 PNG, RGBA | `src/WhatBar.Package/Images/AppIcon.targetsize-256.png` | Project WhatBar mark, trimmed and resized with Lanczos. |

The package manifest keeps its existing MSIX image set. The 300x300 file is the
optional Store listing tile, which overrides the package icon on the listing.

## Screenshots

All four are 1920x1080 PNG, under 50 MB, landscape 16:9.

| File | Shows | Source evidence |
| --- | --- | --- |
| `assets/screenshots/01-status-1920x1080.png` | Standalone status/setup window with WidBar, backend and widget state. | `D:\DevTest-Win11\Evidence\m7e-d-r1\01-standalone-running.png` |
| `assets/screenshots/02-demo-1920x1080.png` | Full account-free demo window with the SIMULATED DATA disclosure and taskbar preview. | `...\02-demo.png` |
| `assets/screenshots/03-demo-flyout-1920x1080.png` | Close-up of the demo flyout with unread counts and synthetic conversations. | `...\02-demo.png` |
| `assets/screenshots/04-widbar-layout-1920x1080.png` | WidBar Layout page with WhatBar discovered and running. | `...\03-widbar-layout.png` |

The source captures are from the qualified disposable-VM run with synthetic
bridge/demo data. The compositions crop out the test console, VM desktop and
taskbar chrome, and add a neutral WhatBar background and explanatory text. They
do not add or alter any conversation content. The SIMULATED DATA labels remain
visible where demo data is shown.

## Captions

Use the captions in `LISTING.md`. Do not describe the demo as live WhatsApp data.

## Provenance and limitations

- The screenshots are marketing compositions of actual WhatBar UI, not
  screenshots of a different product.
- The status screenshot was captured from the qualified development package
  (`WhatBar.Widget` 0.1.0.0). The final Store package is `ekinoks.WhatBar`
  1.0.0.0. The screenshot is still an accurate UI preview, but the owner may
  recapture it after installing the Store build if the version/package metadata
  should match exactly. Do not edit the UI text in the image.
- The UI is English-only in these captures.
- No real account, message, contact, phone number or QR code appears.
- The app icon is project artwork. The owner should confirm trademark
  distinctness before submission.

## Regenerating

The source evidence is retained outside Git. Rebuild the compositions from the
qualified package screenshots rather than editing conversation rows. Keep the
1920x1080 size and the SIMULATED DATA labels. Do not remove the dependency
disclosure from the listing copy.
