using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using WhatBar.Core.Data;
using WhatBar.Core.Models;

namespace WhatBar.Widget.Standalone;

/// <summary>
/// Read-only inventory for the standalone status window. WidBar is discovered
/// through the same AppExtension-host manifest test the installer uses; the
/// backend is discovered from the WhatBar-owned program folder and the real
/// user-local discovery file. No item here authorizes a bridge command.
/// </summary>
public sealed record StandaloneInventory(
    bool WidBarInstalled,
    string? WidBarVersion,
    string? WidBarPackageName,
    string? WidBarError,
    bool BackendInstalled,
    string? BackendVersion,
    bool BackendRunning,
    bool DiscoveryPresent,
    bool OtherWidgetProcessActive,
    WhatsAppAvailability? BridgeAvailability,
    string WidgetPackageName,
    string WidgetVersion,
    string PluginId)
{
    private sealed record WidBarInventory(
        bool Installed,
        string? Version,
        string? PackageName,
        string? Error);

    public static async Task<StandaloneInventory> ReadAsync(
        CancellationToken cancellationToken = default)
    {
        var widbar = await ReadWidBarAsync(cancellationToken).ConfigureAwait(false);
        var backend = ReadBackend();
        var otherWidgetProcess = HasOtherWidgetProcess();
        // The backend serves one snapshot consumer. Do not open the pipe when
        // another WhatBar process (normally the WidBar widget) may own it.
        var bridge = otherWidgetProcess
            ? null
            : await ReadBridgeAsync(cancellationToken).ConfigureAwait(false);
        var (packageName, version) = ReadOwnPackage();

        return new StandaloneInventory(
            widbar.Installed,
            widbar.Version,
            widbar.PackageName,
            widbar.Error,
            backend.Installed,
            backend.Version,
            backend.Running,
            backend.DiscoveryPresent,
            otherWidgetProcess,
            bridge,
            packageName,
            version,
            "com.ekin.whatbar");
    }

    private static async Task<WidBarInventory> ReadWidBarAsync(
        CancellationToken cancellationToken)
    {
        const string script = """
            $ErrorActionPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
            $items = Get-AppxPackage | Where-Object {
              $_.Name -notlike 'Microsoft*' -and $_.Name -notlike 'MicrosoftCorporationII*'
            } | ForEach-Object {
              $manifest = Join-Path $_.InstallLocation 'AppxManifest.xml'
              if (Test-Path -LiteralPath $manifest) {
                $text = Get-Content -LiteralPath $manifest -Raw
                if ($text -match 'windows\.appExtensionHost' -and $text -match 'com\.widbar\.widget') {
                  [pscustomobject]@{
                    name = $_.Name
                    version = $_.Version.ToString()
                  }
                }
              }
            }
            $items = @($items)
            if ($items.Count -eq 0) {
              '{"installed":false}'
            } else {
              $items | Sort-Object { [version]$_.version } -Descending |
                Select-Object -First 1 |
                ConvertTo-Json -Compress
            }
            """;

        try
        {
            var result = await TrustedPowerShell.RunAsync(script, cancellationToken)
                .ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                return new WidBarInventory(false, null, null, "The Windows package query failed.");
            }
            if (string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                return new WidBarInventory(false, null, null, "The Windows package query returned no result.");
            }

            using var document = JsonDocument.Parse(result.StandardOutput);
            var root = document.RootElement;
            if (root.TryGetProperty("installed", out var installed)
                && installed.ValueKind == JsonValueKind.False)
            {
                return new WidBarInventory(false, null, null, null);
            }

            var name = root.TryGetProperty("name", out var nameValue)
                ? nameValue.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                return new WidBarInventory(false, null, null, "The Windows package query returned an invalid result.");
            }
            var version = root.TryGetProperty("version", out var versionValue)
                ? versionValue.GetString()
                : null;
            return new WidBarInventory(true, version, name, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            StandaloneDiagnostics.Log("WidBar inventory failed: " + error.GetType().Name);
            return new WidBarInventory(
                false,
                null,
                null,
                error is TimeoutException
                    ? "The Windows package query timed out."
                    : "The Windows package query failed.");
        }
    }

    private static (bool Installed, string? Version, bool Running, bool DiscoveryPresent) ReadBackend()
    {
        var local = UserPaths.LocalAppData;
        var directory = Path.Combine(local, "Programs", "WhatBar", "ZapFast");
        var exe = Path.Combine(directory, "zapfast.exe");
        var installed = File.Exists(exe);
        var discovery = File.Exists(ZapFastSummarySource.DefaultDiscoveryPath);

        string? version = null;
        if (installed)
        {
            try
            {
                var build = Path.Combine(directory, "whatbar-build.json");
                if (File.Exists(build))
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(build));
                    if (document.RootElement.TryGetProperty("version", out var value))
                    {
                        version = value.GetString();
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (JsonException)
            {
            }

            if (string.IsNullOrWhiteSpace(version))
            {
                try
                {
                    version = FileVersionInfo.GetVersionInfo(exe).FileVersion;
                }
                catch
                {
                }
            }
        }

        var running = false;
        foreach (var name in new[] { "zapfast", "fastsapp" })
        {
            try
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        running = true;
                    }
                }
            }
            catch
            {
            }
        }

        return (installed, version, running, discovery);
    }

    private static bool HasOtherWidgetProcess()
    {
        try
        {
            foreach (var process in Process.GetProcessesByName("WhatBar.Widget"))
            {
                using (process)
                {
                    if (process.Id != Environment.ProcessId)
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // An inventory failure must not crash the status window. Treat an
            // uncertain result as "do not touch the pipe".
            return true;
        }
        return false;
    }

    private static async Task<WhatsAppAvailability?> ReadBridgeAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var source = new ZapFastSummarySource(
                reconnectDelay: TimeSpan.FromMilliseconds(250));
            source.Start();
            var deadline = DateTime.UtcNow.AddMilliseconds(5000);
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // The source announces Reconnecting before it has heard from
                // the bridge. Only a real frame carries a generation; wait for
                // that instead of reporting the transient connect state.
                if (source.Current.Generation > 0)
                {
                    return source.Current.Availability;
                }
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
            return source.Current.Availability;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            StandaloneDiagnostics.Log("Bridge probe failed: " + error.GetType().Name);
            return null;
        }
    }

    private static (string Name, string Version) ReadOwnPackage()
    {
        try
        {
            var package = Windows.ApplicationModel.Package.Current;
            var version = package.Id.Version;
            return (
                package.Id.Name ?? "WhatBar.Widget",
                $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}");
        }
        catch
        {
            var assembly = Assembly.GetEntryAssembly()?.GetName();
            var name = assembly?.Name ?? "WhatBar.Widget";
            var version = assembly?.Version?.ToString() ?? "unknown";
            return (name, version);
        }
    }
}
