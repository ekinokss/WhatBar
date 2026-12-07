# M7F-D distribution terms and publication review

Date: 2026-12-07

Status: **review and proposed terms only. No package rebuild, no backend
publication, no Store submission, no Rust rebuild, no VM work and no legal
clearance.** This document is not legal advice.

Accepted main: `d409090dc6391d5a32fc728440e11ed0d6b58fd2`

Accepted Store package:
`WhatBar-1.0.0.0-x64-store.msixupload`
SHA-256 `BFB0FA36B976DFA36C6736BBA51533AE3FE70624CAA08B9B9B28E9FF97C2B4C0`

## 1. Method and exact artifacts

The archived Store package was inspected directly, without rebuilding it:

- extracted the `.msixupload` bundle and the x64 application MSIX;
- read `AppxManifest.xml`, `WhatBar.Widget.deps.json` and
  `WhatBar.Widget.runtimeconfig.json`;
- listed the application payload and the `Licenses/` payload;
- compared the committed Microsoft texts with the files actually present; and
- verified the archived backend assets against their published checksum lists.

The backend review used the archived M7E-E `github-assets` folder and the full
ZIP. All 12 non-self-referential outer asset hashes matched
`GITHUB-ASSETS-SHA256SUMS.txt`. The full ZIP contains 103 entries; its
`SHA256SUMS.txt` covers 102 files, and all 102 hashes matched.

## 2. Microsoft component mapping

| Component | Version | Actual distributed files | Committed text | Finding |
| --- | --- | --- | --- | --- |
| Windows App SDK | 2.6.4 | `Microsoft.WinUI.dll`, Windows App SDK projections, `Microsoft.WindowsAppRuntime.Bootstrap*.dll` | `Microsoft-WindowsAppSDK-license.txt`, `Microsoft-WindowsAppSDK-NOTICE.txt` | Text present. Distribution requires significant functionality, protective end-user terms and a publisher indemnity to Microsoft. |
| .NET runtime | 8.0.33 (`Microsoft.NETCore.App` 8.0.33) | `coreclr.dll`, `hostfxr.dll`, `hostpolicy.dll`, `clrjit.dll`, `System.*.dll`, `Microsoft.CSharp.dll`, `Microsoft.VisualBasic*.dll`, `mscordaccore*`, `mscordbi.dll`, `Microsoft.DiaSymReader.Native.amd64.dll` | `dotnet-runtime-LICENSE.txt`, `dotnet-runtime-ThirdPartyNotices.txt` | Text present. Distribution requires significant functionality, protective end-user terms, a valid copyright notice and a publisher indemnity to Microsoft. No "solely unmodified code" exception is stated. |
| WebView2 SDK/loader | 1.0.3719.77 | `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.Core.Projection.dll`, `WebView2Loader.dll` | `Microsoft-WebView2-1.0.3719.77-LICENSE.txt`, `...-NOTICE.txt` | The committed text is BSD 3-Clause. It permits binary redistribution with the copyright notice and conditions. The WebView2 Runtime itself is a Windows/system component and is not in the package. |
| Windows SDK projection | 10.0.19041.57 | `Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll` | **No dedicated text in the package.** SBOM says MIT; NuGet targeting-pack metadata points to the Microsoft Windows SDK for Windows 10 license at `https://aka.ms/WinSDKLicenseURL`. | **Unresolved.** The SBOM expression conflicts with the NuGet license metadata. The exact license text is not committed. |
| Windows App Runtime / VCLibs | 2.6.4 / 14.0.33519.0 / 14.0.33728.0 | Framework package dependencies only; no VCLibs binaries in the app package | Microsoft framework terms | Supplied by the Microsoft Store/Windows; not distributed by the publisher. |
| Windows ML / ONNX / DirectML | 2.4.89 / build graph | **No binaries in the final trimmed package**; `deps.json` retains build-graph references | Windows ML license and third-party notices retained | No binary distribution in this package. Notices are retained for completeness; they are not evidence that the ML binaries were shipped. |
| System.Numerics.Tensors | 9.0.0 | Not in the package | MIT (SBOM) | Build-graph reference only; no binary. |

The package contains 45 `Licenses/` entries, including the WhatBar MIT license,
the third-party notices, the exact Microsoft texts above, the release SBOMs and
the local notices page. It does not contain a standalone Microsoft Windows SDK
license text.

SBOM license labels are not a substitute for the exact texts. The SBOM labels
`Microsoft.Web.WebView2` as Microsoft terms although the committed WebView2
license is BSD 3-Clause, and it labels `Microsoft.NETCore.App` as MIT although
the binplaced runtime files are governed by the committed Microsoft .NET
Library license. The exact committed text controls for the distributed binary.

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

The NuGet targeting pack for `Microsoft.Windows.SDK.NET.Ref` requires license
acceptance and links to the Microsoft Windows SDK for Windows 10 license. That
license contains its own distribution and indemnity conditions. The package
SBOM's "MIT" label is not sufficient to establish that the generated
`Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll` are MIT, and the exact
SDK text is not committed. This must be resolved before the terms or notices are
described as complete.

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
- contain the unsigned-backend warning or the backend's separate acceptance;
- resolve the Windows SDK projection license gap; or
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
- the Windows SDK projection license text is missing/ambiguous;
- the .NET "valid copyright notice" requirement must be evidenced in the app or
  terms;
- the Additional terms are only a link/text field, and acceptance depends on
  the Store presentation; and
- the backend has no acceptance mechanism yet.

The owner should treat SALT + Additional terms as one layer of the distribution
program, not as a complete compliance answer.

## 5. Backend presentation and acceptance

A README or release note is notice, not acceptance. Downloading a ZIP is not a
clear affirmative acceptance of additional terms, especially where the ZIP also
contains MIT/MPL-licensed components whose own licenses already grant rights.

Before publication, the backend needs an affirmative acceptance step. Options:

1. **Installer checkbox** — the setup utility presents the terms and requires an
   unchecked "I accept" box before the plan/apply step.
2. **Explicit CLI flag** — `--accept-terms` is required for non-interactive
   install/update, with a persistent record of the accepted terms version.
3. **First-run terms screen** — the setup utility shows the terms and records
   acceptance before any file mutation.

The release page should also link the terms and the exact license bundle. A
README alone is not sufficient. Because engineering is frozen, this remains a
publication gate; the backend must not be published until the owner approves a
mechanism and it is implemented/tested.

The backend setup and CLI are self-contained .NET 8 binaries. The Microsoft .NET
Library terms therefore also apply to their distributed runtime files. The
backend ZIP includes `dotnet-runtime-LICENSE.txt` and the third-party notices.
The same affirmative acceptance should cover those terms.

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
owner should decide whether to accept it, obtain legal/insurance advice, or
avoid distributing the Microsoft binaries. The Store's use of Microsoft
framework packages may reduce the binplaced Microsoft surface, but it does not
by itself eliminate the .NET self-contained runtime or the Windows App SDK
binplaced files in this package.

## 7. Exact backend release assets

The archived M7E-E `github-assets` folder contains 13 files. All 12
non-self-referential hashes matched `GITHUB-ASSETS-SHA256SUMS.txt`; the outer
checksum file's own SHA-256 is
`DF8DD98591F76B0EA9FA6250A8E30685D5612D6F07BEE162A023A156007A692E`.

| Asset | Size | SHA-256 | Role |
| --- | ---: | --- | --- |
| `WhatBar-Backend-0.21.3-m7e-e-rc.zip` | 129,050,072 | `17D9CBA745A8805045378B327CDCB5B3FD6EA2A0219F66601A66CF3B6B954035` | **Recommended ordinary-user download.** Full ZIP. |
| `WhatBar-Backend-Setup.exe` | 161,938,067 | `331A6E5A4AE61D9A6CCA66DADEF2D89255BC8C496978EFBFA9D0A43E50F254D7` | Individual setup utility (advanced). |
| `WhatBar-Installer.exe` | 67,699,840 | `AFB3CB7B52AC1BAE4F636198FBB3BD975A85614482130A4A83630647402CE013` | Individual CLI/recovery utility (advanced). |
| `ZapFast-0.21.3-whatbar-compat.zip` | 33,473,930 | `CBFD03B55B8B257AAF012D6A18ED3E28F48AC75BAB4B196027AA4ADC5FE2BF47` | Payload-only ZIP. |
| `WhatBar-0.21.3-m7e-e-corresponding-source.zip` | 584,730 | `00927F267316EE4624EDD0AFE4A434D4BE9659F391B8C96A75B047C43DBE02ED` | Corresponding source and MPL kit. |
| `SHA256SUMS.txt` | 10,871 | `C7A32C7D503298C2B48CA3C30D20945A85715440E47207C11328703FC759D1D6` | Checksums for the full ZIP contents. |
| `GITHUB-ASSETS-SHA256SUMS.txt` | 1,129 | `DF8DD98591F76B0EA9FA6250A8E30685D5612D6F07BEE162A023A156007A692E` | Outer asset list. |
| `RELEASE-NOTES.md` | 3,852 | `57DFC8997D4BBFF8BA246E2F7EF7D7CC8C27F4D1723159874FD0BF14A71EF006` | Archived M7E-E notes asset; the proposed M7F-D body is separate. |
| `README-RC.md` | 5,674 | `0C1954B2A21EEE40E52CA5EB5CC65E570CB1C3B0D169EF221F0B27736F477834` | Candidate instructions. |
| `RC-MANIFEST.json` | 2,418 | `6107B6E8491E1E26E2D623C71C856608DA178DBEF770CCC7F9B11A8EEBB341EE` | Machine-readable identity and gates. |
| `whatbar-0.1.0-m7e-e-windows-x64.cdx.json` | 15,741 | `C50FB5A4C0F991E24365787832913F561BC6A3B1BDA448C4C9B3E35E5993761E` | WhatBar SBOM. |
| `zapfast-0.21.3-windows-x64.cdx.json` | 584,528 | `72315AFCFA17A2358E39A63208B9A140118DD20E2674EB31FC3165702CD4A2EE` | ZapFast SBOM. |
| `mpl-components.json` | 2,269 | `137939C5FA70CDB4E3A2F40D3B46FCD3A41CD842190EC8689A2C038CF784B8D9` | MPL component inventory. |

The full ZIP's internal `SHA256SUMS.txt` covers 102 files; all 102 matched. The
ZIP includes the setup, CLI, exact ZapFast payload, 39 license/notice files,
three SBOMs, corresponding-source kit and docs.

The `RELEASE-NOTES.md` row is the archived M7E-E text with its original hash.
The proposed M7F-D release body is `docs/public/RELEASE-NOTES-0.21.3-m7e-e.md`.
If the updated body is attached as an asset, regenerate
`GITHUB-ASSETS-SHA256SUMS.txt`; do not reuse the archived hash.

## 8. Remaining owner decisions

1. **Adopt or revise the proposed terms.** Approve the final Markdown/HTML,
   governing-law/forum position, liability wording and acceptance language.
2. **Resolve the Windows SDK projection license.** Confirm whether
   `Microsoft.Windows.SDK.NET.dll`/`WinRT.Runtime.dll` are MIT or under the
   Microsoft Windows SDK license; add the exact text to a future package and
   notices page if required. Do not claim the current notices are complete.
3. **Accept or avoid the Microsoft indemnity.** Decide whether the publisher can
   accept the Windows App SDK/.NET indemnity, obtain legal/insurance advice, or
   change the distribution (for example, framework-dependent deployment) to
   reduce the Microsoft binary surface. This is a separate obligation from any
   end-user term.
4. **Use SALT + Additional terms.** Put the final terms URL in Partner Center's
   Additional license terms field; confirm the Store presents it; do not paste a
   placeholder URL.
5. **Add backend acceptance.** Implement and test an install-time affirmative
   acceptance mechanism before publishing the backend. A README alone is not
   acceptance.
6. **Approve backend publication separately.** Do not publish the M7E-E assets
   or create the GitHub Release until the terms and acceptance gates are
   resolved and the owner explicitly approves.
7. **Keep MPL source available.** Retain the corresponding-source kit while the
   backend binary is distributed and state how recipients can obtain it.
8. **Complete legal/trademark/consumer review.** No legal clearance is claimed.
9. **Do not claim Store certification or public availability.** The Store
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
