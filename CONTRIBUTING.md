# Contributing to WhatBar

WhatBar is a WidBar taskbar widget. It is not a standalone WhatsApp client and
does not own a WhatsApp session. ZapFast remains the only session owner and the
authority for account, message, read and call state.

## Ground rules

- Keep the product boundary: one WidBar widget, one ZapFast session, no second
  WhatsApp connection, no standalone notifier and no duplicate message store.
- Do not test against a live WhatsApp account. Use the synthetic fixtures,
  BridgeProbe and the isolated UI probe.
- Do not add account login, QR pairing, message sending, call actions or read
  mutations without a separately approved design.
- Keep changes focused. Do not combine feature work with broad refactors,
  dependency removals or formatting churn.
- Preserve the existing WidBar plugin identity and package compatibility.
- Do not commit generated binaries, build caches, package outputs, logs or
  local settings.

## Building and testing

Prerequisites: Windows 11, .NET 10 SDK, an MSBuild installation that supports
the Windows Application Packaging Project/DesktopBridge targets, PowerShell 7
and Git. The ZapFast compatibility build also uses the repository-pinned Rust
1.98.0 toolchain.

```powershell
dotnet build src\WhatBar.Widget\WhatBar.Widget.csproj -c Release -p:Platform=x64
dotnet build tests\WhatBar.BridgeProbe\WhatBar.BridgeProbe.csproj -c Release -p:Platform=x64
& tests\WhatBar.BridgeProbe\bin\x64\Release\net10.0\WhatBar.BridgeProbe.exe selftest
```

The isolated WinUI probe is for synthetic visual checks only. It must not be
pointed at the installed production WidBar or ZapFast.

## ZapFast patch kit

Changes to the downstream ZapFast integration belong in
`integrations/zapfast`:

1. Update the patch series or overlay, not a private fork checkout.
2. Update `upstream.lock`, `patch-set.json` and
   `expected-source-manifest.json` deliberately.
3. Run `reconstruct.ps1`, `compare-source.ps1` and the fail-closed tests.
4. Add or update synthetic regression coverage.
5. Never silently regenerate accepted manifests, fuzzy-apply a patch or repair
   a conflict by hand in a release build.

The compatibility build must continue to replace the upstream Pidgin GPLv2
sounds with the original WhatBar assets in
`integrations/zapfast/assets/sounds`.

## Licensing

Original WhatBar code is MIT-licensed. By contributing original code you agree
that it may be distributed under that license. Do not copy code or media from
another project without its license and attribution. Update
`THIRD-PARTY-NOTICES.md` and `licenses/` when adding a dependency or asset.

Do not add GPL-only audio, fonts, icons or other assets to the distributed
binary. MPL-2.0 and other file-level or notice-bearing dependencies must retain
their notices and source-availability terms.

## Privacy

Do not include personal machine paths, account data, message content, bridge
tokens or private backup locations in source, tests, documentation or evidence.
Use caller-supplied workspaces and temporary directories in probes.

## Pull requests

Describe the user-visible behavior, the tests run and any account-safety
boundary. Mark untested or blocked checks explicitly. Public releases and
production deployments require separate owner approval.
