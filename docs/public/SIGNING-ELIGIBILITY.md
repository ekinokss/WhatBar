# SignPath eligibility assessment and inquiry draft

Status: investigation only. **No application was submitted, no terms were
accepted and no certificate was purchased.** The owner must review and submit
any inquiry.

## Why SignPath

SignPath Foundation is the only free, publicly trusted code-signing route that
fits an open-source Windows project. It uses an HSM, verifies build provenance
and can sign EXEs, MSIs and MSIX packages. The certificate is issued to
SignPath Foundation, not to WhatBar.

## Eligibility questions

### 1. Newly published project without a downloadable release

SignPath's published conditions require the project to be **already released in
the form that should be signed** and documented on a download or app-store
page. WhatBar currently has public source and a qualified source candidate, but
no public downloadable MSIX/installer. This is a chicken-and-egg condition:
a release candidate is needed before signing, but the first release is not
signed.

Question for SignPath: may a public source tree plus a versioned, publicly
documented release-candidate build (not yet distributed as a stable release)
qualify for a first signing request, or must an unsigned public download exist
first?

### 2. Patch-generated modified upstream binaries

The ZapFast compatibility binary is upstream MIT source plus a public patch
series, not a private fork. SignPath's conditions allow signing a modified
upstream only when the upstream project publishes signed builds, the project
visibly uses a fork (for example GitHub's fork feature), and release branches
are based on signed upstream branches.

Questions:

- Does a public **patch kit** in the WhatBar repository satisfy "visibly uses a
  fork", or is a public GitHub fork of `crmne/zapfast` required?
- Must every signed release branch be a branch of that fork, or can it be
  generated from the pinned tag plus patch files?
- Upstream ZapFast publishes signed Windows releases under a different
  publisher. May WhatBar sign its modified build with the Foundation
  certificate while retaining MIT attribution and avoiding upstream's signing
  identity?
- May the WhatBar MSIX and the ZapFast compatibility MSI be signed in the same
  project, or are they separate products with separate publisher identities?

### 3. Microsoft runtime dependencies

The WhatBar MSIX contains Windows App SDK 2.6.4, WebView2 1.0.3719.77,
Windows ML Runtime 2.4.89, ONNX Runtime/DirectML and a self-contained .NET
8.0.33 runtime. It also declares Windows App Runtime 2.6.4 and VCLibs framework
dependencies.

SignPath excludes proprietary/non-open-source components, while allowing
defined "System Libraries". Questions:

- Are Microsoft Windows App SDK, WebView2, Windows ML and .NET runtime files
  treated as System Libraries for Foundation eligibility?
- If not, may the project still sign the outer MSIX while those files are
  present, with the exact Microsoft notices, or must the package use only
  framework dependencies and remove binplaced Microsoft payload?
- Does the project need to trim WebView2/Windows ML/ONNX/DirectML (the current
  footprint investigation) before applying?

### 4. MSIX publisher identity

An MSIX `Publisher` must exactly match the signing certificate subject. The
current development identity is `CN=WhatBar-Dev`; it is not a public cert and
changing it changes the package family name. SignPath Foundation's certificate
subject is the Foundation's, not WhatBar's.

Questions:

- What exact Publisher string will the Foundation certificate carry?
- Can the package use the project name while the certificate identifies the
  Foundation, or must Publisher be the Foundation subject?
- How should existing development installs migrate package-local pins/settings
  when the PFN changes? Is publisher bridging available if the old package was
  unsigned?
- Can the owner supply an approved project-owned certificate later without
  changing package identity again?

## Draft inquiry (not submitted)

> Hello SignPath Foundation,
>
> We maintain WhatBar, an MIT-licensed Windows WidBar widget, and a public
> compatibility patch series for the MIT-licensed ZapFast client. The project
> is public at https://github.com/ekinokss/WhatBar. We are preparing a
> Windows 11 x64 MSIX and a patched ZapFast MSI, both currently unsigned.
>
> We would like to know whether the project is eligible for the free OSS
> signing program, specifically:
>
> 1. whether a public source repository and a versioned release candidate can
>    qualify before the first public binary download exists;
> 2. whether a patch-kit-generated modified build of ZapFast can be signed, or
>    whether a public GitHub fork and release branches are required;
> 3. how Microsoft Windows App SDK, WebView2, Windows ML and self-contained
>    .NET runtime files are treated under the System Libraries / proprietary
>    components conditions;
> 4. what exact MSIX Publisher subject the Foundation certificate uses and how
>    a project with an existing development package family should migrate.
>
> We will not submit binaries or accept terms until the owner has reviewed the
> answers. Thank you.

## Recommendation

Do not submit yet. Resolve the release-availability and modified-fork
questions first, then decide between SignPath Foundation (free, Foundation
publisher) and Certum Open Source (about €49, individual publisher, purchase
approval required). Azure Artifact Signing is not currently available for an
individual in this jurisdiction. No publisher is finalized in this milestone.
