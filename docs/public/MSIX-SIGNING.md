# MSIX distribution and signing

Status: Store distribution preparation. No package has been submitted.

## Store-signed widget

WhatBar is intended for distribution as an MSIX package through the Microsoft
Store. The Store re-signs MSIX packages after certification, so the project does
not need a paid code-signing certificate for the widget.

The current development package is unsigned and uses the development publisher
`CN=WhatBar-Dev`. That identity is for local testing only. The Store identity,
publisher and package family name will be taken from the real Partner Center
product after the owner reserves the name. They must not be guessed or invented
in this repository.

## Package identity

- Keep the package name stable for the Store product.
- Keep the WidBar plugin ID `com.ekin.whatbar` unchanged.
- A Store identity change changes the package family name. Development installs
  must be uninstalled/reinstalled; there are no production users.
- WidBar settings are expected to remain because they are keyed by the plugin
  ID, not the package family name. This must be validated on a clean VM.

## Dependencies and capabilities

- The package declares Windows App Runtime 2.6.4 and VCLibs framework
  dependencies. The Store supplies framework packages.
- The package uses `runFullTrust` for the packaged WinUI 3 widget host and its
  local named-pipe bridge. The Store submission must justify the restricted
  capability.
- WidBar and ZapFast are external dependencies, not MSIX package dependencies.
  The app detects them at runtime and guides the user. The Store description
  discloses them first.

## Signed artifacts and verification

- Store package: Microsoft Store signature; users should not see a SmartScreen
  warning for the Store installation.
- Development/sideload package: unsigned; use only a guest-only test certificate
  in the disposable VM and never distribute it as a stable release.
- Backend: separate GitHub Release, unsigned. See
  [`BACKEND-RELEASE.md`](BACKEND-RELEASE.md).

Do not instruct users to disable certificate validation, install a self-signed
root, or bypass SmartScreen or Smart App Control.

## Remaining work

- Real Partner Center identity and package family name.
- Store package association and `.msixupload` build.
- Windows App Certification Kit (WACK).
- Store privacy policy, screenshots, age rating and certification notes.
- Trimmed package validation and x64 runtime loading.
