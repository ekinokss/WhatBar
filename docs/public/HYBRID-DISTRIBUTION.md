# Hybrid distribution architecture

Status: backend prerelease channel live as of 2026-12-09
(`backend-v0.21.3-r8`); `backend-v0.21.3-r7` withdrawn. The Microsoft Store
widget remains prepared but not submitted.

Qualification record:
[`../audits/m7e-d-qualification.md`](../audits/m7e-d-qualification.md). It
covers the Microsoft Store widget package and the separate unsigned backend
with synthetic bridge data only. No real WhatsApp account was used.

Corrective qualification for backend-only recovery, component isolation,
inventory hardening and GUI authorization:
[`../audits/m7e-d-r1-corrections.md`](../audits/m7e-d-r1-corrections.md).

## Product split

WhatBar and the compatible ZapFast backend are independent components with
independent lifecycles.

| Component | Distribution | Update owner | Trust model |
| --- | --- | --- | --- |
| WhatBar widget MSIX | Microsoft Store | Microsoft Store | Microsoft Store signature |
| Compatible ZapFast backend | GitHub Releases | WhatBar backend setup utility | Unsigned; hashes and build provenance |
| WidBar host | Microsoft Store (third party) | WidBar | WidBar's own signing |

The Store package does not contain the backend. The backend setup utility does
not install, register, update or uninstall the Store widget. Either component
can be installed, updated or removed without changing the other, except that
the widget shows missing-backend guidance when the backend is absent.

The backend setup and CLI are framework-dependent .NET 10 applications. The
official **Microsoft .NET 10 Desktop Runtime 10.0.x (x64)** must be installed
separately before running them. The runtime is not included in the backend ZIP
and is not distributed by WhatBar.

## Runtime flow

```text
Microsoft Store MSIX (WhatBar)
  WhatBar.Widget.exe
    - standalone status/setup window when launched from Start
    - WidBar widget host when launched by WidBar
    - explicit DEMO mode using synthetic presentation data
  AppExtension com.widbar.widget
  Public/plugin.json
        |
        |  reads %LOCALAPPDATA%\WhatBar\zapfast-bridge.json
        |  authenticated local named pipe (WHATBAR/1 + token)
        v
GitHub Releases (compatible ZapFast)
  WhatBar-Backend-0.21.3-m7f-f.zip
    WhatBar-Backend-Setup.exe
    WhatBar-Installer.exe
    ZapFast-0.21.3-whatbar-compat\
      zapfast.exe
      whatbar-payload.json
      whatbar-build.json
    SHA256SUMS.txt
    licenses\
    corresponding-source\
        |
        v
%LOCALAPPDATA%\Programs\WhatBar\ZapFast\
  zapfast.exe
%LOCALAPPDATA%\WhatBar\zapfast-bridge.json  (written by the backend)
```

## Standalone window

The existing widget application detects whether it was launched by WidBar.
When it is launched normally (for example from Start), it shows a status and
setup window instead of acting as a widget. The window:

- reports WidBar installation and version;
- reports backend installation, version, running state and bridge state;
- explains missing dependencies and links to the official WidBar Store page
  and the WhatBar GitHub setup documentation;
- offers an explicitly labelled, account-free interactive demo;
- shows privacy, unofficial-integration and support information.

It never downloads or executes external software. It does not require WidBar or
the backend to open. WidBar inventory uses a fixed, read-only system
Windows PowerShell query with an explicit executable path, bounded execution
and no execution-policy override; an inventory failure is displayed separately
from a confirmed missing dependency. When another WhatBar process (normally the
WidBar widget) is active, the status window does not open the single-consumer
snapshot pipe, so refreshing it does not replace or disrupt the active widget
connection.

When WidBar launches the application as a widget host, the existing preview,
flyout, settings, notification and call presentation behavior is preserved.

## Demo isolation

Demo mode is a separate window/session:

- it uses `MockWhatsAppSummarySource`, which is in-memory and deterministic;
- it does not read `zapfast-bridge.json`;
- it does not connect to a named pipe;
- it does not request notification activation or message-toast ownership;
- it cannot navigate a real chat or issue mark-all-read;
- it uses a temporary pin store, deleted when the demo closes;
- it never replaces the live widget source or persists a demo flag into normal
  operation.

The live widget always uses the authenticated ZapFast source. The old
environment-variable mock override is removed from the production widget.

## Backend setup utility

The primary download is `WhatBar-Backend-0.21.3-m7f-f.zip`; it carries the setup
utility, CLI, exact payload, notices, SBOM and corresponding source together.
Install the official Microsoft .NET 10 Desktop Runtime 10.0.x (x64) before
running the setup or CLI. The ZIP does not include the runtime.

`WhatBar-Backend-Setup.exe` is a thin WinForms front end over the qualified
installer engine. It exposes a backend-only operation:

- validates the schema-2 payload manifest, version, hashes and build provenance;
- refuses a running client;
- refuses ambiguous official/portable/compatible installations;
- requires the existing verified recovery plan when a WhatsApp profile exists;
- stages and replaces the backend with the existing journal and rollback;
- creates or removes only the WhatBar-owned startup entry;
- installs, replaces or removes the consumer setup app inside the same
  journaled backend operation; the setup app never self-copies at launch;
- can uninstall the backend without touching the Store widget;
- preserves account, session, archive and settings directories.

Future automated bundles derive the supported Store widget versions from
`config/store-compatibility.json`. The 1.0.1.0 package remains supported while
the proposed 1.1.0.0 package uses the same backend release line; the installer
does not weaken digest, attestation, asset-URL or revision validation.

The CLI remains available:

```text
WhatBar.Installer status
WhatBar.Installer install-zapfast --zapfast-dir PATH --zapfast-version VERSION [--recovery-plan PATH] [--apply]
WhatBar.Installer uninstall --zapfast [--apply]
WhatBar.Installer recover --resume|--clear [--apply]
```

Both the setup utility and the backend are unsigned. The UI says so. It does
not claim Authenticode or an independently verified publisher identity.

## Compatibility

Compatibility uses the existing authenticated protocol and capability
advertisement, not a strict application-version lock:

- discovery `schema` must equal 1;
- the token and named pipes are required;
- optional event and ownership capabilities are used only when advertised;
- mark-all-read is enabled only when `read_all_schema` and a command pipe are
  advertised;
- malformed, missing or unsupported-schema discovery fails closed;
- a backend version is displayed for support only; it is not used to authorize
  commands;
- an older backend remains usable with the features it advertises;
- an incompatible newer schema prompts the user to update the widget and
  connects to nothing until a compatible contract exists.

## Store identity

The development package remains `WhatBar.Widget` with publisher
`CN=WhatBar-Dev` until real Partner Center identity values are provided. Store
reservation, package identity, publisher and package family name are not
invented in this repository. The Store package will be associated with the
real identity before submission. The plugin ID `com.ekin.whatbar` must remain
unchanged so WidBar settings and discovery stay addressable.
