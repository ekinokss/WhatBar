# WhatBar Application Distribution Terms

**Version 1.1 (proposed) - 2026-12-10. Not adopted until owner approval.**

These terms apply to the WhatBar application for Windows and, where expressly
stated, the separate WhatBar-compatible backend distributed through GitHub
Releases. They are intended to be read with the Microsoft Store Standard
Application License Terms where applicable.

## 1. Scope and parties

These terms are between you and the publisher of WhatBar identified in the
Microsoft Store listing as **ekinoks** ("the publisher", "we", "us" or "our").
They apply to:

- the WhatBar application for Windows, including its standalone status/setup
  window and account-free demo;
- the license and third-party notices bundled with that application; and
- where this document expressly says so, the separate WhatBar-compatible
  backend setup utility, CLI and ZapFast compatibility payload distributed
  through GitHub Releases.

These terms do not apply to WhatsApp, Meta, ZapFast, WidBar, the Microsoft
Store, Microsoft Windows, or any Microsoft component. Those products and
services have their own terms.

## 2. Relationship to other licenses

### 2.1 WhatBar-owned source code and compiled binaries

WhatBar-owned source code and WhatBar-owned compiled binaries are licensed
under the MIT License in the repository's `LICENSE` file. The MIT License
permits use, copy, modification, merger, publication, distribution,
sublicensing and/or sale of WhatBar-owned source and compiled binaries. These
terms do not change, reduce or replace those rights. If you received
WhatBar-owned source or compiled binaries under the MIT License, the MIT
License controls that material. This does not relicense Microsoft or
third-party components that may be included in a package.

### 2.2 Third-party open-source components

WhatBar and the backend include or link third-party open-source components.
Each component remains under its own license. The exact notices and license
texts are bundled with the relevant distribution. Nothing in these terms
restricts rights granted by those licenses, and no additional restriction is
intended for any open-source component. If these terms conflict with a
third-party license for that component, the third-party license controls for
that component.

### 2.3 Microsoft binary components

The WhatBar package includes separately licensed Microsoft binary components.
They are not relicensed by the publisher, and Microsoft is not a party to these
terms. The components and the committed texts shipped with the package are:

| Component | Files in the package | Committed text | Governing terms |
| --- | --- | --- | --- |
| Windows App SDK 2.6.4 | `Microsoft.WinUI.dll`, Windows App SDK projections, `Microsoft.WindowsAppRuntime.Bootstrap*.dll` | `Licenses/Microsoft-WindowsAppSDK-license.txt` and `Licenses/Microsoft-WindowsAppSDK-NOTICE.txt` | Microsoft Windows App SDK license terms |
| .NET 10.0.15 runtime | `coreclr.dll`, `hostfxr.dll`, `hostpolicy.dll`, `clrjit.dll`, `System.*.dll`, `Microsoft.CSharp.dll`, `Microsoft.VisualBasic*.dll`, `mscordaccore*`, `mscordbi.dll`, `Microsoft.DiaSymReader.Native.amd64.dll` | `Licenses/dotnet-runtime-LICENSE.txt`, `Licenses/dotnet-runtime-ThirdPartyNotices.txt` and `Licenses/dotnet-runtime-MIT.txt` | Microsoft .NET Library license terms for `coreclr`/DiaSymReader/WPF native files; MIT for the apphost and other MIT-licensed .NET files |
| WebView2 1.0.3719.77 SDK/loader | `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.Core.Projection.dll`, `WebView2Loader.dll` | `Licenses/Microsoft-WebView2-1.0.3719.77-LICENSE.txt` and `...-NOTICE.txt` | BSD 3-Clause for the SDK/loader; the WebView2 Runtime itself is a Windows/system component and is not distributed in this package |
| Windows SDK projection 10.0.19041.57 | `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll` | `Licenses/Microsoft-WindowsSDK-license.txt`; `WinRT.Runtime.dll` also carries the C#/WinRT MIT attribution | Microsoft Windows SDK License; the SDK REDIST list permits unmodified redistribution in an application. See section 2.4. |
| Windows App Runtime 2.6.4 and Microsoft.VCLibs 14.0 | Framework package dependencies; not binplaced by the publisher | Microsoft framework terms | Supplied by the Microsoft Store/Windows; not distributed by the publisher |
| Windows ML 2.4.89 / ONNX Runtime / DirectML | **No binaries in the final trimmed package** | Microsoft Windows ML texts are retained under `Licenses/` for build-graph completeness | Not distributed in this package |

Your use of Microsoft components is governed by Microsoft's terms. With
respect to Microsoft components only, you must not remove Microsoft notices,
reverse engineer Microsoft components except to the extent applicable law or
their licenses permit, or use Microsoft names or marks to suggest that WhatBar
comes from or is endorsed by Microsoft. These restrictions do not apply to
WhatBar-owned MIT material or third-party open-source components, which remain
governed by their own licenses. Microsoft does not provide support for WhatBar.

### 2.4 Windows SDK projection assemblies

The WhatBar package includes `Microsoft.Windows.SDK.NET.dll` and
`WinRT.Runtime.dll` from `Microsoft.Windows.SDK.NET.Ref 10.0.19041.57`. The
package metadata and the Windows SDK REDIST list treat them as Windows SDK
redistributables. The exact Microsoft Windows SDK for Windows 10 license text is
included as `Licenses/Microsoft-WindowsSDK-license.txt`.

`WinRT.Runtime.dll` is the C#/WinRT runtime. Its source repository is MIT, and
the MIT attribution is retained, while the shipped binary is distributed under
the Windows SDK terms. The package SBOM records the Windows SDK License for both
projection files, not MIT.

This mapping applies only to the Microsoft components identified above. It does
not relicense WhatBar-owned MIT material or any third-party open-source
component.

## 3. License to use WhatBar

### 3.1 Store package license

Subject to these terms, the [Microsoft Store Standard Application License
Terms](https://www.microsoft.com/en-us/servicesagreement/) ("SALT") where
applicable, and Microsoft's Usage Rules, the publisher grants you a limited,
non-exclusive, non-transferable, revocable license to install and use the
Store-distributed WhatBar application package on Windows devices that you own
or control, for your personal use or internal business use. This license
applies only to the Store package and its Microsoft components. It does not
limit any right you have under the MIT License or a third-party open-source
license.

### 3.2 WhatBar-owned MIT material

WhatBar-owned source code and WhatBar-owned compiled binaries are licensed
under the MIT License. Nothing in these terms restricts your right to use,
copy, modify, merge, publish, distribute, sublicense and/or sell WhatBar-owned
source or compiled binaries under the MIT License. If you received WhatBar-owned
material under the MIT License, that license controls.

### 3.3 Restrictions scoped to the Store package and Microsoft components

Except for WhatBar-owned MIT material and third-party open-source components,
and only to the extent permitted by applicable law, the Store package license
does not give you the right to:

- redistribute, sublicense, rent, lease, lend or make the Store-distributed
  WhatBar package available to others as a service;
- reverse engineer, decompile or disassemble any Microsoft component except to
  the extent applicable law or Microsoft's license expressly permits;
- remove or alter Microsoft or third-party copyright, license or attribution
  notices; or
- use the WhatBar name or logo in a way that suggests endorsement or
  affiliation.

No trademark rights are granted. These restrictions do not apply to
WhatBar-owned MIT material, and they do not limit rights granted by a
third-party open-source license.

## 4. Mandatory consumer rights

Nothing in these terms excludes, restricts or waives any right you have under
mandatory consumer-protection law. For Store distribution, SALT's "Legal
Effect" and regional consumer-rights provisions apply. You may have rights
against the party from whom you acquired the application that are separate
from your relationship with the publisher. Nothing in Sections 3, 9, 10, 11 or
12 limits any mandatory consumer right.

If any provision of these terms is found unenforceable, it will be limited or
removed only to the minimum extent required, and the remaining provisions will
continue to apply to the extent permitted by law.

## 5. Unofficial WhatsApp integration and account risk

WhatBar is an unofficial integration. It is not affiliated with, endorsed by,
sponsored by or supported by WhatsApp, Meta, ZapFast or WidBar. WhatsApp's
terms state that it does not support unofficial clients. ZapFast uses an
unofficial WhatsApp client. Account enforcement is external and opaque, and
the publisher cannot guarantee that an account will not be limited, suspended
or banned.

Use WhatBar only with an account you are willing to test. Do not use a primary,
production or business-critical account unless you understand and accept the
risk. WhatBar is not a WhatsApp client, does not create a WhatsApp session,
does not pair a device, does not send WhatsApp messages and does not automate
account activity. Its two outbound actions are explicit and user-initiated:
opening a selected conversation in ZapFast, and marking all authorized chats
read after confirmation. ZapFast remains the authority for both actions.

You are responsible for complying with WhatsApp, Meta, ZapFast and WidBar
terms and for any consequences of using WhatBar with your account.

## 6. Separate unsigned backend

The compatible ZapFast backend is a separate download from GitHub Releases. It
is not included in the Microsoft Store package. The Store app is an onboarding
and status surface: it does not download or execute the unsigned backend
itself. Its install, migration, update and resume actions open the official
release page or the separately installed WhatBar setup app, which performs the
authenticated download and installation. The backend, setup utility and CLI are
unsigned. Windows may show an unknown-publisher or SmartScreen warning, and
Smart App Control may block them. Do not disable SmartScreen, Smart App Control,
certificate validation or execution policy, and do not install a self-signed
root certificate to make the backend run.

The setup and CLI are framework-dependent .NET 10 applications. Install the
official Microsoft .NET 10 Desktop Runtime 10.0.x (x64) and the Microsoft Visual
C++ 2015-2022 Redistributable (x64) separately before running the backend. The
compatible ZapFast binary requires `VCRUNTIME140.dll`. These Microsoft
components are not in the backend ZIP and are not distributed by WhatBar; they
remain subject to Microsoft's terms.

Verify the published SHA-256 checksum against the exact downloaded file. The
release channel also publishes a GitHub build attestation for the exact ZIP.
An attestation proves build provenance; it is not an Authenticode or verified
Windows publisher signature. A checksum alone is not a publisher identity.

The backend setup utility can download the selected public release, verify its
digest and attestation, prepare a recovery backup, replace program files and
create or remove a WhatBar-owned startup entry. It is designed to preserve the
WhatsApp account, session, archive and settings directories. Review its
confirmation, keep backups, and uninstall the backend separately if you no
longer want it. The backend's own notices and licenses apply in addition to
these terms.

## 7. Privacy

The WhatBar privacy policy is published at
`https://ekinokss.github.io/WhatBar/privacy/`. WhatBar displays unread counts,
conversation names, previews, flags and call state from a local ZapFast bridge.
It has no telemetry and does not transmit conversation data to the publisher.
Settings and diagnostic logs are local.

The Microsoft Store may process installation, update, licensing and diagnostic
information under Microsoft's privacy statement. WhatsApp, Meta, ZapFast and
WidBar process data under their own policies. You are responsible for other
people's data on your device and for complying with the terms that apply to
your WhatsApp/ZapFast use.

## 8. Support, updates and availability

Support is provided through the project's GitHub issue tracker and security
advisory channel, without a service-level commitment. Microsoft does not
provide support for WhatBar. The publisher may release updates, change or
remove features, or stop distributing a component. Store updates are delivered
through the Microsoft Store; backend updates are manual. The publisher is not
obliged to support old versions or configurations.

## 9. Disclaimer of warranties

To the maximum extent permitted by applicable law, WhatBar and the backend are
provided "as is", "with all faults" and "as available". The publisher gives no
express warranties, guarantees or conditions, and excludes implied warranties
of merchantability, fitness for a particular purpose, non-infringement, accuracy
and quiet enjoyment. The publisher does not guarantee that WhatBar will be
uninterrupted, error-free, secure, compatible with every WhatsApp/ZapFast/WidBar
version, or free of data loss. You use WhatBar at your own risk and are
responsible for backups.

Nothing in this section limits rights that cannot be limited under applicable
consumer law.

## 10. Limitation of liability

To the maximum extent permitted by applicable law, the publisher is not liable
for indirect, incidental, special, consequential or punitive damages, or for
lost profits, revenue, data, goodwill or business interruption, arising out of
or relating to WhatBar, the backend, WhatsApp, Meta, ZapFast, WidBar, Microsoft
components or third-party services. This includes account limitations,
suspensions or bans and any decision by WhatsApp, Meta, ZapFast, WidBar or
Microsoft.

For Store distribution, SALT's limitation on and exclusion of remedies and
damages applies. For the backend, to the extent permitted by law, the
publisher's aggregate liability for direct damages will not exceed the greater
of the amount you paid for the backend (if any) or USD 1.00. Nothing in these
terms excludes liability that cannot be excluded by law, including liability
for fraud, wilful misconduct, death or personal injury where applicable law
prohibits exclusion.

## 11. Indemnity: publisher and end user

### 11.1 The publisher's obligation to Microsoft

Microsoft's Windows App SDK license requires the distributor of the binplaced
Windows App SDK code to indemnify, defend and hold harmless Microsoft from
claims, including attorneys' fees, related to the distribution or use of the
distributor's application, **except** to the extent a claim is based solely on
unmodified Windows App SDK distributable code.

Microsoft's .NET Library license requires the distributor of the .NET
distributable code to indemnify, defend and hold harmless Microsoft from claims,
including attorneys' fees, related to the distribution or use of the
distributor's programs. The committed .NET text does not contain the same
"solely unmodified code" exception.

This is an obligation owed by the **publisher** to Microsoft. It is separate
from your relationship with the publisher and is not an obligation of the end
user. The Microsoft Store's SALT does not create or discharge this obligation.

### 11.2 End-user responsibilities

These terms do **not** require you to indemnify Microsoft or the publisher.
You are responsible for your own lawful use of WhatBar and for complying with
WhatsApp, Meta, ZapFast, WidBar and Microsoft terms. If you use WhatBar for an
organization, that organization is responsible for its own compliance and
deployment decisions. No broader end-user indemnity is imposed by these terms.

## 12. Termination

These terms terminate if you materially breach them. On termination you must
stop using the Store-distributed WhatBar package and uninstall the relevant
components. Termination does not terminate, limit or revoke the MIT License for
WhatBar-owned source code or WhatBar-owned compiled binaries. The MIT License
continues according to its terms, including the rights to use, copy, modify,
merge, publish, distribute, sublicense and/or sell MIT-licensed material.
Third-party licenses continue according to their terms. Sections that by their
nature should survive—including consumer rights, disclaimers, liability,
indemnity, governing law and entire agreement—survive termination.

## 13. Governing law and forum

For Store distribution, SALT's applicable-law section applies between you and
the publisher. These Additional Terms are intended to be read with SALT and do
not select a different governing law or forum that would remove mandatory
consumer protections.

For the backend, to the extent permitted by law, the mandatory consumer law of
the country in which you reside applies. These terms do not select a governing
law or forum that would remove mandatory consumer protections.

## 14. Changes to these terms

The publisher may update these terms. Material changes will be published with a
new date, and the updated terms will apply prospectively. If you do not agree
to an update, stop using the affected component. Continued use after the
effective date may constitute acceptance to the extent permitted by law.

## 15. Entire agreement and severability

For Store distribution, SALT, these Additional Terms, the privacy policy and
the third-party license texts are the entire agreement between you and the
publisher for WhatBar. For the backend, these terms and the licenses and
notices shipped with the backend are the entire agreement for the backend.

If a third-party license conflicts with these terms for a component, the
third-party license controls for that component. If SALT's mandatory consumer
provisions conflict with these terms, SALT and applicable law control. If any
provision is unenforceable, it will be limited to the minimum extent necessary
and the rest will remain in effect.

## 16. Acceptance

**Microsoft Store.** Downloading, installing or using WhatBar through the
Microsoft Store is acceptance of SALT and these Additional Terms to the extent
permitted by law.

**GitHub backend.** The framework-dependent backend is distributed with its own
notices and licenses. These Additional Terms do not impose a separate
click-through, an `--accept-terms` flag, a first-run acceptance screen or an
end-user indemnity on the backend. Downloading and using the backend remains
subject to the applicable licenses and notices.

## 17. Contact

Use the project's GitHub issue tracker for non-sensitive support questions:

- https://github.com/ekinokss/WhatBar/issues
- https://github.com/ekinokss/WhatBar/security (security reports)

Do not post WhatsApp identifiers, message content, bridge tokens, credentials,
private paths or other sensitive material in a public issue.
