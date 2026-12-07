# `runFullTrust` justification

WhatBar is a packaged WinUI 3 desktop application hosted as a WidBar widget. The
package declares exactly one restricted capability:

```xml
<rescap:Capability Name="runFullTrust" />
```

## Why full trust is required

- **WidBar AppExtension and packaged COM activation.** WidBar discovers WhatBar
  through the `com.widbar.widget` AppExtension and starts the widget process.
  Notification activation uses the package's COM/toast registration.
- **User-local backend bridge.** WhatBar reads a discovery file under the
  current user's local application data and connects to an authenticated,
  user-scoped named pipe published by the separately installed ZapFast
  compatibility backend.
- **Packaged desktop host.** The widget is a self-contained WinUI 3/.NET 10
  desktop process. It is not a UWP app and cannot run inside the app container
  with the same host and named-pipe integration.

## What the package does not request

- No elevation or administrator execution.
- No services, drivers or kernel components.
- No broad file-system capability; it reads only the documented user-local
  discovery and snapshot path.
- No microphone, camera, location, contacts, broadFileSystemAccess or other
  unrelated capability.
- No network capability declared for the project. The backend owns the
  ZapFast/WhatsApp connection.

## Data minimization

WhatBar displays a bounded, read-only snapshot and stores settings locally. It
does not include telemetry, analytics or a project-operated account. Snapshot
delivery is read-only; the only outbound actions are user-initiated exact-chat
navigation and confirmed mark-all-read, both routed through ZapFast.

## Submission options text

Suggested Partner Center explanation:

> WhatBar is a packaged WinUI 3 taskbar widget hosted by WidBar. `runFullTrust`
> is required for WidBar's AppExtension/COM host integration, the packaged
> desktop process and the user-local authenticated named pipe used to read the
> separately installed backend's read-only snapshot. The app does not request
> elevation, install services or drivers, or declare unrelated capabilities. It
> has no telemetry and does not transmit conversation data to the project.

This justification does not guarantee approval. The owner must review it against
the exact submitted package and Microsoft's current policy.
