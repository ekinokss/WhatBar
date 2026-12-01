# WhatBar M6A isolated UI probe

A standalone unpackaged WinUI 3 executable that hosts the real
`WhatsAppFlyoutView` and `WhatBarSettingsView` against synthetic in-memory data.

It has no WidBar package identity, no WidBar host, no ZapFast process and no
WhatsApp account. It writes only under `WHATBAR_PROBE_ROOT` or a temporary
directory. Run it on an isolated desktop (Anode seat); never point production
WidBar or ZapFast at it.

Build order (the harness references the isolated x64 widget output):

```powershell
dotnet build ..\..\src\WhatBar.Widget\WhatBar.Widget.csproj -c Release -p:Platform=x64
dotnet build WhatBar.UiProbe.csproj -c Release -p:Platform=x64
```

Environment switches read at startup:

- `WHATBAR_UIPROBE_CONFIRM=0` starts with the confirmation setting off.
- `WHATBAR_UIPROBE_RESULT=partial|completed|uncertain|throw` scripts the
  synthetic result.
- `WHATBAR_UIPROBE_DELAY_MS` controls the pending interval.

The fixture log and optional screenshots belong under the same Public folder,
not in the repository.
