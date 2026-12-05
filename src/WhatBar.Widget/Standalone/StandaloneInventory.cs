using System.Diagnostics;
using System.Reflection;
using System.Text;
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
    bool BackendInstalled,
    string? BackendVersion,
    bool BackendRunning,
    bool DiscoveryPresent,
    WhatsAppAvailability? BridgeAvailability,
    string WidgetPackageName,
    string WidgetVersion,
    string PluginId)
{
    public static async Task<StandaloneInventory> ReadAsync(
        CancellationToken cancellationToken = default)
    {
        var widbar = await ReadWidBarAsync(cancellationToken).ConfigureAwait(false);
        var backend = ReadBackend();
        var bridge = await ReadBridgeAsync(cancellationToken).ConfigureAwait(false);
        var (packageName, version) = ReadOwnPackage();

        return new StandaloneInventory(
            widbar.Installed,
            widbar.Version,
            widbar.PackageName,
            backend.Installed,
            backend.Version,
            backend.Running,
            backend.DiscoveryPresent,
            bridge,
            packageName,
            version,
            "com.ekin.whatbar");
    }

    private static async Task<(bool Installed, string? Version, string? PackageName)> ReadWidBarAsync(
        CancellationToken cancellationToken)
    {
        const string script = """
            $ErrorActionPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
            $items = Get-AppxPackage | ForEach-Object {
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
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                },
            };
            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var output = await outputTask.ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(output))
            {
                return (false, null, null);
            }

            using var document = JsonDocument.Parse(output);
            var root = document.RootElement;
            if (root.TryGetProperty("installed", out var installed)
                && installed.ValueKind == JsonValueKind.False)
            {
                return (false, null, null);
            }

            var name = root.TryGetProperty("name", out var nameValue)
                ? nameValue.GetString()
                : null;
            var version = root.TryGetProperty("version", out var versionValue)
                ? versionValue.GetString()
                : null;
            return (true, version, name);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return (false, null, null);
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
                if (Process.GetProcessesByName(name).Length > 0)
                {
                    running = true;
                }
            }
            catch
            {
            }
        }

        return (installed, version, running, discovery);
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
