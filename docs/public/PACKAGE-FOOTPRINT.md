# Package footprint assessment

Status: historical investigation and local package-build experiment. No trim is
included in the installer PR and no trimmed package is published. The package
measurements below describe the earlier .NET 8 experiment; the current M7F-F
Store package is a self-contained .NET 10.0.15 build and its exact size and hash
are recorded in the M7F-F release record.

## Current package

The unsigned WhatBar MSIX built from merged `main` `64e0a1a`:

| Measure | Value |
| --- | --- |
| MSIX size | 62,911,549 bytes |
| Files | 289 |
| Unpacked size | 158,268,112 bytes |
| SHA-256 | `6C4ACE44C41D8ABECEE992EAE78F86C240EF19C08EF7E0653ED31CC3AE6F6353` |
| Signed | No (local test build) |

## Unused payload origins

`Microsoft.WindowsAppSDK` 2.6.4 is a meta-package. Its graph brings:

- `Microsoft.WindowsAppSDK.AI`, `Microsoft.WindowsAppSDK.ML` and
  `Microsoft.Windows.AI.MachineLearning`: Windows ML/AI projections, DirectML
  and ONNX Runtime.
- `Microsoft.Web.WebView2` (also a dependency of `Microsoft.WindowsAppSDK.WinUI`):
  WebView2 core/projection/loader and `Microsoft.Windows.WebView2`.
- `System.Numerics.Tensors`, pulled through the ML graph.

WhatBar source has no references to WebView2, Windows AI/ML, ONNX, DirectML or
`System.Numerics.Tensors`. The widget uses WinUI, WinRT projections, WidBar SDK,
notifications and its existing bridge. The package still needs
`Microsoft.WinUI.dll`, the Windows App SDK base/runtime/foundation/interactive
pieces and the .NET 8 runtime used by that historical build.

## Local trim experiment

In a disposable worktree, a `Publish`-time target removed the unused publish
files, and a packaging target removed the WebView2 root payload from
`AppxPackagePayload`. The built MSIX:

| Measure | Baseline | Trimmed candidate | Change |
| --- | ---: | ---: | ---: |
| MSIX size | 62,911,549 | 43,730,920 | −19,180,629 (−30.5%) |
| Files | 289 | 271 | −18 |
| Unpacked size | 158,268,112 | 111,102,976 | −47,165,136 (−29.8%) |
| SHA-256 | `6C4ACE44…` | `359B6278…` | candidate only |

The trimmed package still contains:

- `AppxManifest.xml` with `WhatBar.Widget` identity and the
  `com.widbar.widget` AppExtension;
- `Public/plugin.json`;
- `WhatBar.Widget\WhatBar.Widget.exe`;
- the declared Windows App Runtime/VCLibs dependencies;
- WinUI/WidBar/.NET runtime files.

The build completed without errors and BridgeProbe selftest remains unaffected.

## Validation limit

This is not GUI acceptance. WinUI/WidBar host discovery, widget startup,
preview/flyout rendering, notification activation and the exact runtime load
path were **not tested** because no interactive WidBar host VM/Anode validation
is permitted in this task. A source search and package build are not enough to
merge a footprint change.

## Recommendation

Keep the trim as a separate follow-up branch/PR. Before merging:

1. Build the trimmed MSIX in the report-only package workflow.
2. Install it in a disposable interactive Windows VM with WidBar 1.3.x.
3. Verify add/remove widget, preview, flyout, settings, notification click,
   bridge connection, startup and uninstall.
4. Confirm no WebView2/Windows ML component is loaded at runtime.
5. Keep the change separate from installer and license work.

Until then, the current package remains unchanged and the installer PR does not
depend on the trim.
