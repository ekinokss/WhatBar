# License texts and dependency inventory

This directory contains the license and notice material for the public WhatBar
snapshot.

## Release SBOMs

- `release-sbom/zapfast-v0.21.3-windows-x64.cdx.json` — 555-component Rust
  release graph.
- `release-sbom/whatbar-0.1.0-windows-x64.cdx.json` — 21-component WhatBar MSIX
  graph.

See `release-sbom/README.md` for the exact source, hashes and limitations.

## WhatBar, ZapFast and the patch kit

- `MIT.txt` - canonical MIT text used by WhatBar-owned source and the patch kit.
- `ZapFast-MIT.txt` - upstream ZapFast MIT license and copyright.
- `WidBar-SDK-MIT.txt` - WidBar SDK MIT license and copyright.

## Notification sounds

The replacement sounds are original WhatBar procedural assets under the MIT
License. Their generator and provenance are in
`integrations/zapfast/assets/sounds/README.md`.

## Microsoft and .NET

Exact texts from the packages used by the current WhatBar build:

- `Microsoft-WindowsAppSDK-license.txt` — Windows App SDK 2.6.4
- `Microsoft-WindowsAppSDK-NOTICE.txt` — Windows App SDK 2.6.4
- `Microsoft-WebView2-1.0.3719.77-LICENSE.txt`
- `Microsoft-WebView2-1.0.3719.77-NOTICE.txt`
- `Microsoft-WindowsML-2.4.89-license.txt`
- `Microsoft-WindowsML-2.4.89-ThirdPartyNotices.txt`
- `dotnet-runtime-LICENSE.txt` — .NET 8.0.33 host
- `dotnet-runtime-ThirdPartyNotices.txt` — .NET 8.0.33 host

These are **not** MIT. Microsoft Windows App SDK, Windows App Runtime, VCLibs,
WebView2, Windows ML/ONNX Runtime, DirectML and other Microsoft redistributables
retain their own terms. The package texts are included so an installer/release
can carry them with the exact binary; this is not a legal clearance.

## Rust dependencies

- `rust-dependencies.csv` - every locked package with version and license
  expression.
- `rust-license-summary.json` - grouped license counts and the review set.
- Standard texts for the selected expressions are included here: MIT,
  Apache-2.0, Apache-2.0 WITH LLVM-exception, BSD-1-Clause, BSD-2-Clause,
  BSD-3-Clause, ISC, MPL-2.0, Unicode-3.0, Zlib, BSL-1.0, 0BSD, Unlicense,
  CC0-1.0, MIT-0, OFL-1.1, CDLA-Permissive-2.0, WTFPL and the SQLite blessing.
- The ZapFast 0.21.3 graph adds `sqlcipher-src` (SQLCipher 4.20 on SQLite
  3.54.1 with libtomcrypt 1.18.2), licensed under MIT, BSD-3-Clause, the SQLite
  blessing and WTFPL. The corresponding texts are included.

The dependency inventory found no GPL-only Rust crate. Some crates offer
GPL/LGPL alternatives as part of a dual-license expression; WhatBar uses the
MIT or Apache-2.0 alternative and does not select those copyleft options. The
CSV retains the full upstream expression for review. MPL-2.0 packages
(including the Symphonia media stack and `option-ext`) are file-level copyleft;
their source is not modified by WhatBar. A public binary release must include
the MPL notice and corresponding-source availability as required.

This inventory and the included texts are inputs to review, not a legal
clearance. Generate a complete SBOM/license bundle immediately before any
binary release.

## Fonts and icons

- `Inter-OFL-1.1.txt`, `NotoColorEmoji-OFL-1.1.txt`,
  `NotoEmoji-OFL-1.1.txt`, `Ubuntu-font-1.0.txt`, `Hack-font.txt`
- `Lucide-Feather-icons.txt`
- `EmojiIconFont-MIT.txt`

These are relevant when distributing a reconstructed ZapFast binary; the
WhatBar MSIX does not contain ZapFast.
