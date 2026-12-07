# M7F-D distribution terms and publication review

Date: 2026-12-07

Status: **final proposed terms for explicit owner adoption. No backend
publication, no Store submission, no Rust rebuild, no VM work and no legal
clearance.** This document is not legal advice.

M7F-G update: the current Store submission package is
`WhatBar-1.0.1.0-x64-store.msixupload` (SHA-256
`187E1EF93B21D1AC3F0F089243D1AAF40E6E1E64AE8D880AA4F17D9AE6F87623`), a
metadata-only version bump of the accepted M7F-F net10 payload. The current
backend release candidate is `WhatBar-Backend-0.21.3-m7f-f.zip` (SHA-256
`8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D`).

Accepted main: `d409090dc6391d5a32fc728440e11ed0d6b58fd2`

Accepted Store payload: `WhatBar-1.0.0.0-x64-net10.msix`
SHA-256 `CD68A8E9B0043EF854F67BAD02AA1FE198C88F92827786B6FE63A4BC8494CEEB`

## 1. Method and exact artifacts

The archived Store package was inspected directly, without rebuilding it:

- extracted the `.msixupload` bundle and the x64 application MSIX;
- read `AppxManifest.xml`, `WhatBar.Widget.deps.json` and
  `WhatBar.Widget.runtimeconfig.json`;
- listed the application payload and the `Licenses/` payload;
- compared the committed Microsoft texts with the files actually present; and
- verified the archived backend assets against their published checksum lists.

The backend review now uses the qualified M7F-F ZIP. It contains 95 entries;
its `SHA256SUMS.txt` covers 94 files, and all 94 hashes matched. The setup and
CLI are framework-dependent .NET 10 apphosts and the ZIP contains no Microsoft
runtime binaries.

## 2. Microsoft component mapping

| Component | Version | Actual distributed files | Committed text | Finding |
| --- | --- | --- | --- | --- |
| Windows App SDK | 2.6.4 | `Microsoft.WinUI.dll`, Windows App SDK projections, `Microsoft.WindowsAppRuntime.Bootstrap*.dll` | `Microsoft-WindowsAppSDK-license.txt`, `Microsoft-WindowsAppSDK-NOTICE.txt` | Text present. Distribution requires significant functionality, protective end-user terms and a publisher indemnity to Microsoft. |
| .NET runtime | 10.0.15 (`Microsoft.NETCore.App` 10.0.15) | `coreclr.dll`, `hostfxr.dll`, `hostpolicy.dll`, `clrjit.dll`, `System.*.dll`, `Microsoft.CSharp.dll`, `Microsoft.VisualBasic*.dll`, `mscordaccore*`, `mscordbi.dll`, `Microsoft.DiaSymReader.Native.amd64.dll` | `dotnet-runtime-LICENSE.txt`, `dotnet-runtime-ThirdPartyNotices.txt`, `dotnet-runtime-MIT.txt` | Text present. Distribution requires significant functionality, protective end-user terms, a valid copyright notice and a publisher indemnity to Microsoft. No "solely unmodified code" exception is stated. The apphost and other MIT-licensed .NET files are MIT. |
| WebView2 SDK/loader | 1.0.3719.77 | `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.Core.Projection.dll`, `WebView2Loader.dll` | `Microsoft-WebView2-1.0.3719.77-LICENSE.txt`, `...-NOTICE.txt` | The committed text is BSD 3-Clause. It permits binary redistribution with the copyright notice and conditions. The WebView2 Runtime itself is a Windows/system component and is not in the package. |
| Windows SDK projection | 10.0.19041.57 | `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll` | `Microsoft-WindowsSDK-license.txt`; C#/WinRT MIT attribution retained | Resolved for the exact package: Windows SDK License; the SDK REDIST list permits unmodified redistribution. The SBOM now records the Windows SDK License instead of MIT. |
| Windows App Runtime / VCLibs | 2.6.4 / 14.0.33519.0 / 14.0.33728.0 | Framework package dependencies only; no VCLibs binaries in the app package | Microsoft framework terms | Supplied by the Microsoft Store/Windows; not distributed by the publisher. |
| Windows ML / ONNX / DirectML | 2.4.89 / build graph | **No binaries in the final trimmed package**; `deps.json` retains build-graph references | Windows ML license and third-party notices retained | No binary distribution in this package. Notices are retained for completeness; they are not evidence that the ML binaries were shipped. |
| System.Numerics.Tensors | 9.0.0 | Not in the package | MIT (SBOM) | Build-graph reference only; no binary. |

The package contains 47 `Licenses/` entries, including the WhatBar MIT license,
the third-party notices, the exact Microsoft texts above (including the Windows
SDK license), the corrected 25-component SBOM and the local notices page.

SBOM license labels are not a substitute for the exact texts. The corrected SBOM
maps WebView2 to BSD-3-Clause, the Windows SDK projections to the Windows SDK
License, and `coreclr`/DiaSymReader to the .NET Library License. The exact
committed text controls for the distributed binary.

## 3. What the Microsoft texts require

### Windows App SDK

The committed Windows App SDK license permits redistribution of binplaced files
only if the distributor:

1. adds significant primary functionality to the application;
2. requires distributors and external end users to agree to terms that protect
   Microsoft at least as much as the Windows App SDK license; and
3. indemnifies, defends and holds harmless Microsoft from claims, including
   attorneys' fees, related to the distribution or use of the application,
   except to the extent a claim is based solely on unmodified distributable
   code.

It also prohibits modifying or distributing Microsoft source in a way that
subjects it to an excluded/open-source license, and prohibits using Microsoft
marks to imply endorsement.

### .NET Library

The committed .NET Library license permits object-code distribution only if the
distributor:

1. adds significant primary functionality;
2. requires distributors and external end users to agree to terms that protect
   Microsoft at least as much as the .NET license;
3. displays a valid copyright notice on the programs; and
4. indemnifies, defends and holds harmless Microsoft from claims, including
   attorneys' fees, related to the distribution or use of the programs.

The .NET text does not state the Windows App SDK's "solely unmodified code"
exception.

### WebView2 SDK/loader

The committed WebView2 text is a BSD 3-Clause license. It requires retention of
the copyright notice, the conditions and the disclaimer in source or binary
distributions, and it does not permit using Microsoft's name to endorse derived
products. It does not impose the Windows App SDK/.NET indemnity. The WebView2
Runtime is not part of the package.

### Windows SDK projection

The exact Microsoft Windows SDK for Windows 10 license is now included as
`Microsoft-WindowsSDK-license.txt`. The SDK REDIST list permits unmodified
redistribution of `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll` as
part of an application. The Windows SDK terms contain their own distribution and
indemnity conditions. `WinRT.Runtime.dll` source is C#/WinRT under MIT; the MIT
attribution is retained alongside the Windows SDK terms for the shipped binary.

This resolves the earlier inventory gap for the exact package. It is a technical
mapping, not a legal conclusion.

## 4. SALT and Partner Center Additional license terms

### What SALT covers

The current Microsoft Store Standard Application License Terms (reviewed in the
US form) are a license between the application publisher and the customer. They
cover installation/use rights, Internet-based services, scope of license,
documentation, export restrictions, support, entire agreement, applicable law,
legal effect, warranty disclaimer and a limitation on remedies and damages. They
are accepted by downloading or using the application. SALT expressly preserves
rights that cannot be changed under local law.

SALT's "Entire Agreement" clause includes "any additional terms that accompany
the application" and the privacy policy. That gives Partner Center Additional
license terms a route into the consumer license.

### What SALT does not cover

SALT does **not**:

- reproduce the third-party open-source license texts or grant rights in those
  components (those licenses grant rights directly);
- contain the Windows App SDK, .NET, WebView2 or Windows SDK component terms;
- create, discharge or satisfy the publisher's indemnity to Microsoft;
- contain the WhatBar-specific WhatsApp/unofficial-integration/account-risk
  disclosures;
- contain the unsigned-backend warning; or
- prove that the Additional terms were actually presented and accepted in every
  Store client and region.

### Partner Center Additional license terms

Partner Center accepts either up to 10,000 characters of additional terms or a
URL to them. If the field is blank, SALT applies. If the publisher supplies its
own license, the ADA requires it to provide rights no more restrictive than the
Microsoft Usage Rules and to deliver the terms through the product description
materials. The Additional terms field is therefore the right place for the
WhatBar-specific disclosures and a link to the proposed terms page.

### Adequacy conclusion

**SALT plus Additional license terms are necessary but not sufficient.**

They can provide a coherent consumer-facing license and can incorporate the
WhatBar disclosures, the third-party notices by reference and the Microsoft
component terms by reference. If the final terms page is linked from Partner
Center and the Store presents it, the Store's consumer-license layer is
substantially addressed.

They do not, by themselves, satisfy the Microsoft redistributable-code
requirements because:

- the publisher's indemnity to Microsoft is a separate obligation, not an
  end-user term;
- the .NET "valid copyright notice" requirement must be evidenced in the app or
  terms; and
- the Additional terms are only a link/text field, and acceptance depends on
  the Store presentation.

The owner has accepted the Microsoft indemnity exposure in principle. That
acceptance does not by itself adopt these terms or prove Store presentation.
The owner should treat SALT + Additional terms as one layer of the distribution
program, not as a complete compliance answer.

## 5. Backend presentation and acceptance

The framework-dependent backend is distributed under the WhatBar MIT license for
WhatBar-owned code and the licenses/notices of its components. The setup and CLI
are framework-dependent .NET 10 apphosts. The official .NET 10 Desktop Runtime
is a separately installed Microsoft-licensed prerequisite and is not in the ZIP.

Do **not** add an installer checkbox, `--accept-terms` flag, first-run acceptance
screen or end-user indemnity to the framework-dependent backend unless
owner/legal review determines one is necessary. Those mechanisms are not
required by the framework-dependent distribution model and would add friction
without a clear legal basis. The release page should link the notices and exact
license bundle and state that no attestation exists.

The backend remains unsigned. That is a security/publisher-identity warning, not
a terms-acceptance gate.

## 6. Plain-language indemnity explanation

**Who owes it:** the publisher of WhatBar (the person or entity distributing the
app), not the end user. Microsoft's Windows App SDK and .NET licenses require
the distributor to indemnify Microsoft.

**What it covers:** claims, including attorneys' fees, related to the
distribution or use of WhatBar. That can include third-party intellectual
property claims, claims about the unofficial WhatsApp integration, and claims
arising from how users deploy the app. The Windows App SDK clause excepts claims
based solely on unmodified Windows App SDK code. The .NET clause, as committed,
does not state that exception.

**What it does not mean:** it does not mean end users must indemnify Microsoft
or the publisher. SALT does not create that obligation, and the proposed terms
do not impose a broad end-user indemnity. End users remain responsible for
their own lawful use and for complying with WhatsApp/Meta/ZapFast/WidBar terms.

**Practical effect:** the owner is carrying a Microsoft-facing contractual
indemnity that is not covered by the MIT license, the Store listing or SALT. The
owner has accepted this exposure in principle. That decision does not eliminate
the obligation and does not adopt the proposed terms on the owner's behalf. The
Store package remains self-contained and includes the .NET runtime and Windows
App SDK binplaced files. The framework-dependent backend removes the Microsoft
runtime binaries from its ZIP, but it does not remove Microsoft's terms for the
apphost or any other Microsoft component.

## 7. Exact backend release asset

The current backend candidate is the qualified M7F-F ZIP:

| Asset | Size | SHA-256 | Role |
| --- | ---: | --- | --- |
| `WhatBar-Backend-0.21.3-m7f-f.zip` | 33,848,831 | `8C26CCCD3A955B78346ED81F700353684FA88884B88D9CEE44D050BDF306411D` | **Primary ordinary-user download.** Full ZIP with setup, CLI, exact ZapFast payload, notices, SBOM and corresponding source. |

The ZIP has 95 entries and its internal `SHA256SUMS.txt` covers 94 files; all 94
matched. The source commit recorded in `RC-MANIFEST.json` is
`ea3b9c67e5190d9f6ab13766c2f8c31885a2f56a`, tree
`ee2ef8a066b379ab6e6c5395cd105837e58f1a1f`. The proposed tag is
`backend-v0.21.3` at that commit.

The release body is `docs/public/RELEASE-NOTES-0.21.3.md`. The GitHub Release
must remain a draft until the owner approves publication. No attestation exists
for this ZIP; do not claim one.

## 8. Remaining owner decisions

1. **Adopt the final proposed terms.** Explicitly approve the Markdown/HTML,
   governing-law/forum position and liability wording. The owner has accepted
   the Microsoft indemnity exposure in principle; that is not the same as
   adopting the terms.
2. **Use SALT + Additional terms.** Put the final terms URL in Partner Center's
   Additional license terms field; confirm the Store presents it; do not paste a
   placeholder URL.
3. **Do not add backend acceptance gates.** The framework-dependent backend
   should not impose a separate click-through, `--accept-terms` flag, first-run
   acceptance screen or end-user indemnity. It still carries the MIT and
   third-party notices and the unsigned-status warning.
4. **Approve backend publication separately.** The GitHub Release remains a
   draft; do not publish the M7F-F ZIP or create a public release until the owner
   explicitly approves.
5. **Keep MPL source available.** Retain the corresponding-source kit while the
   backend binary is distributed and state how recipients can obtain it.
6. **Complete legal/trademark/consumer review.** No legal clearance is claimed.
7. **Do not claim Store certification or public availability.** The 1.0.1.0
   package is prepared but not submitted, certified or listed.

## 9. References

- Microsoft Store App Developer Agreement:
  https://learn.microsoft.com/en-us/legal/windows/agreements/app-developer-agreement
- Microsoft Store Standard Application License Terms (US current text):
  https://www.microsoft.com/en-us/servicesagreement/
- Partner Center Additional license terms:
  https://learn.microsoft.com/en-us/windows/apps/publish/create-app-store-listings
- Windows SDK license URL used by the targeting pack:
  https://aka.ms/WinSDKLicenseURL
- Windows App SDK, .NET, WebView2 and Windows ML texts: `licenses/` in this
  repository and in the accepted package.
- Proposed terms: [`../docs/terms/APPLICATION-TERMS.md`](../docs/terms/APPLICATION-TERMS.md)
  and [`../docs/terms/index.html`](../docs/terms/index.html).
