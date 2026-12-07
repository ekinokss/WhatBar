# License texts and dependency inventory

This directory contains the license and notice material for the public WhatBar
snapshot.

## Release SBOMs

- `release-sbom/zapfast-v0.21.3-windows-x64.cdx.json` - 555-component Rust
  release graph.
- `release-sbom/whatbar-1.0.0.0-windows-x64.cdx.json` - 25-component WhatBar
  1.0.0.0 net10 Store MSIX graph.

See `release-sbom/README.md` for the exact source, hashes and limitations.
The corrected SBOM is embedded in the M7F-F package; the accepted M7F-C
package is superseded.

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
- `dotnet-runtime-LICENSE.txt` - normalized plain-text transcription of the
  exact .NET 10.0.15 installer license for `coreclr.dll`,
  `Microsoft.DiaSymReader.Native.amd64.dll` and the WPF native files. The
  source MSI license text has SHA-256
  `7F4C41F77DABF6D51B3F858D8F56D0E092696E5520C7B67D78B79A190E634BD6`;
  bullets and non-breaking spaces were normalized for readable packaging. The
  text contains no unmodified-code indemnity exception.
- `dotnet-runtime-ThirdPartyNotices.txt` - .NET 10.0.15 third-party notices.
- `dotnet-runtime-MIT.txt` - MIT license for the .NET runtime pack, apphost and
  other MIT-licensed .NET files.
- `Microsoft-WindowsSDK-license.txt` - Microsoft Windows SDK for Windows 10
  license, including the Distributable Code terms for
  `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll`. `WinRT.Runtime.dll`
  is the C#/WinRT runtime; its source repository is MIT, but the shipped binary
  is in `Microsoft.Windows.SDK.NET.Ref` and listed in the Windows SDK REDIST
  list, so the Windows SDK terms are retained for the binary and the MIT
  attribution is retained for the source.

These are **not all MIT**. The .NET Windows distribution is mixed: per
`dotnet/core/license-information-windows.md`, `coreclr.dll`,
`Microsoft.DiaSymReader.Native.amd64.dll`, the WPF native files and single-file
runtime hosts are under the .NET Library License; `D3DCompiler_47_cor3.dll` is
under the Windows SDK License; all other .NET binaries are MIT. The exact
.NET 10.0.15 installer text is the archived `dotnet-runtime-LICENSE.txt`; the
current online .NET Library License contains a later unmodified-code exception
that is not assumed to apply retroactively to 10.0.15.

Microsoft Windows App SDK, Windows App Runtime, VCLibs, WebView2, Windows
ML/ONNX Runtime, DirectML and other Microsoft redistributables retain their own
terms. The WebView2 SDK/loader text is BSD 3-Clause; the WebView2 Runtime is a
system component and is not included. The package texts are included so an
installer/release can carry them with the exact binary; this is not a legal
clearance.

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
