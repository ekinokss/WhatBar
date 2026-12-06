# x64 Store packaging

Status: instructions prepared; the real Store identity is not assigned. Do not
build a submission package with the development identity.

## Inputs the owner must provide first

From Partner Center **Product identity** after reserving the product name:

- `Package/Identity/Name` (identity name)
- `Package/Identity/Publisher` (`CN=...`)
- `Package/Properties/PublisherDisplayName`
- Store ID (for records; not written into the manifest)
- Package family name (derived after the first correct build)

The current development values are **not** Store values:

| Field | Development value |
| --- | --- |
| Identity name | `WhatBar.Widget` |
| Publisher | `CN=WhatBar-Dev` |
| Publisher display name | `WhatBar` |
| Package family name | `WhatBar.Widget_dpdd06prz7da8` |

## Build from a clean merged-main worktree

Do not edit the canonical checkout or the registered production layout.

```powershell
$repo = '<existing WhatBar checkout>'
$build = 'D:\WhatBarM7E-E\store-build'
$commit = 'd248bf94893cb10f435cbc2bdc2963bac9e5545b'
git -C $repo fetch public main
git -C $repo worktree add --detach $build $commit
```

In `$build`, edit `src\WhatBar.Package\Package.appxmanifest`:

```xml
<Identity
  Name="<Partner Center Identity Name>"
  Publisher="CN=<Partner Center Publisher>"
  Version="0.1.0.0" />
...
<Properties>
  <DisplayName>WhatBar</DisplayName>
  <PublisherDisplayName><Partner Center Publisher Display Name></PublisherDisplayName>
  <Logo>Images\StoreLogo.png</Logo>
</Properties>
```

Keep the version in the four-part MSIX form. Bump it for later submissions. Do
not change the plugin ID `com.ekin.whatbar`.

## Build the upload package

Use Visual Studio 2022 Build Tools/MSBuild with Windows SDK 10.0.26100 and the
.NET 8 SDK:

```powershell
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild `
  -find MSBuild\**\Bin\MSBuild.exe | Select-Object -First 1
if (-not $msbuild) { throw 'MSBuild not found' }

& $msbuild WhatBar.sln /t:Restore /p:Configuration=Release /p:Platform=x64 /v:minimal
if ($LASTEXITCODE -ne 0) { throw 'Restore failed' }

& $msbuild src\WhatBar.Package\WhatBar.Package.wapproj `
  /p:Configuration=Release `
  /p:Platform=x64 `
  /p:AppxPackageSigningEnabled=false `
  /p:GenerateAppxPackageOnBuild=true `
  /p:UapAppxPackageBuildMode=StoreUpload `
  /p:AppxBundle=Always `
  /p:AppxBundlePlatforms=x64 `
  /v:minimal
if ($LASTEXITCODE -ne 0) { throw 'Store package build failed' }
```

Find the newest upload package:

```powershell
Get-ChildItem src\WhatBar.Package\AppPackages -Recurse -Filter '*.msixupload' |
  Sort-Object LastWriteTime -Descending |
  Select-Object -First 1 FullName, Length, LastWriteTime
```

The `.msixupload` is a ZIP container. Inspect it before uploading:

```powershell
$upload = Get-ChildItem src\WhatBar.Package\AppPackages -Recurse -Filter '*.msixupload' |
  Sort-Object LastWriteTime -Descending | Select-Object -First 1
$inspect = 'D:\Temp\whatbar-store-inspect'
Remove-Item $inspect -Recurse -Force -ErrorAction SilentlyContinue
Expand-Archive -LiteralPath $upload.FullName -DestinationPath $inspect
Get-ChildItem $inspect -Recurse -File | Select-Object FullName, Length
```

Verify:

- [ ] `AppxManifest.xml` identity name, publisher and publisher display name
      exactly match Partner Center.
- [ ] Version is `0.1.0.0` for the first submission.
- [ ] Only `runFullTrust` is declared.
- [ ] `Public\plugin.json` and `WhatBar.Widget\WhatBar.Widget.exe` exist.
- [ ] The declared Windows App Runtime/VCLibs dependencies are present.
- [ ] `onnxruntime.dll`, `DirectML.dll`,
      `Microsoft.Windows.AI.MachineLearning.dll` and
      `System.Numerics.Tensors.dll` are absent from the widget payload.
- [ ] The unpacked package is approximately the qualified trimmed size
      (271-274 files; roughly 112-114 MB unpacked).
- [ ] The package is unsigned; do not sign it with `CN=WhatBar-Dev`.

The Store signs the accepted package. Do not upload a development-signed or
self-signed package.

## Upload and submission

1. Open the Partner Center submission.
2. Upload the verified `.msixupload`.
3. Resolve any identity or dependency validation errors; do not bypass them by
   inventing values.
4. Complete the listing, privacy URL, age rating and submission options.
5. Add the certification notes from `CERTIFICATION-NOTES.md`.
6. Submit only after the owner has reviewed the package and listing.

## If the build fails

Stop and report the exact error. Do not rebuild the Rust backend or change the
qualified widget source to make packaging convenient. The backend release
candidate uses the retained qualified ZapFast 0.21.3 artifact.
