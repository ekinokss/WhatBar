using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using WhatBar.Core.Data;
using WhatBar.Core.Models;

namespace WhatBar.Widget.Standalone;

internal sealed record OfficialZapFastInfo(
    Version? Version,
    string? Folder,
    string? ProductCode,
    bool Verified);

internal sealed record OnboardingInventory(
    bool WidBarInstalled,
    string? WidBarVersion,
    string? WidBarError,
    bool WhatBarInstalled,
    string WhatBarPackageName,
    string WhatBarVersion,
    bool ManagedInstalled,
    string? ManagedVersion,
    int ManagedRevision,
    bool ManagedRunning,
    bool DiscoveryPresent,
    bool OtherWidgetProcessActive,
    WhatsAppAvailability? BridgeAvailability,
    IReadOnlyList<OfficialZapFastInfo> Official,
    int PortableCount,
    int UnverifiedCount,
    bool JournalInterrupted,
    string? JournalDetail,
    OnboardingPrerequisites Prerequisites,
    LatestBackendRelease? LatestRelease,
    string? ReleaseError,
    bool UpdateAvailable,
    bool HelperInstalled,
    bool SetupInstalled,
    string? SetupPath)
{
    public bool Conflicts =>
        (Official.Count + PortableCount + UnverifiedCount > 0 && ManagedInstalled)
        || Official.Count > 1
        || (Official.Count > 0 && PortableCount > 0);

    public bool BackendReady => ManagedInstalled && ManagedRunning;

    public static async Task<OnboardingInventory> ReadAsync(
        CancellationToken cancellationToken = default)
    {
        var widBar = await ReadWidBarAsync(cancellationToken).ConfigureAwait(false);
        var (packageName, packageVersion) = ReadOwnPackage();
        var backend = ReadManagedBackend();
        var official = ReadOfficialZapFast();
        var unverified = official.Count(item => !item.Verified);
        var portable = ReadPortableCount(official, backend.Directory);
        var journal = ReadJournal();
        var prerequisites = OnboardingPrerequisites.Detect();
        var otherWidget = HasOtherWidgetProcess();
        var bridge = otherWidget
            ? null
            : await ReadBridgeAsync(cancellationToken).ConfigureAwait(false);

        LatestBackendRelease? latest = null;
        string? releaseError = null;
        var updateAvailable = false;
        if (prerequisites.Ready && Version.TryParse(packageVersion, out var widgetVersion))
        {
            try
            {
                var result = await OnboardingReleaseProbe.FindLatestAsync(
                    widgetVersion,
                    backend.Version,
                    backend.Revision,
                    cancellationToken).ConfigureAwait(false);
                latest = result.Release;
                releaseError = result.Error;
                updateAvailable = latest is not null && backend.Installed;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                releaseError = error.Message;
            }
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var helper = Path.Combine(local, "Programs", "WhatBar", "WhatBar-Installer.exe");
        var setup = Path.Combine(local, "Programs", "WhatBar", "WhatBar-Backend-Setup.exe");

        return new OnboardingInventory(
            widBar.Installed,
            widBar.Version,
            widBar.Error,
            packageName.StartsWith("ekinoks.WhatBar", StringComparison.OrdinalIgnoreCase)
                || packageName.StartsWith("WhatBar.Widget", StringComparison.OrdinalIgnoreCase),
            packageName,
            packageVersion,
            backend.Installed,
            backend.Version?.ToString(),
            backend.Revision,
            backend.Running,
            backend.Discovery,
            otherWidget,
            bridge,
            official,
            portable,
            unverified,
            journal.Interrupted,
            journal.Detail,
            prerequisites,
            latest,
            releaseError,
            updateAvailable,
            File.Exists(helper),
            File.Exists(setup),
            File.Exists(setup) ? setup : null);
    }

    private static async Task<(bool Installed, string? Version, string? Error)> ReadWidBarAsync(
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
            var result = await TrustedPowerShell.RunAsync(script, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                return (false, null, "The Windows package query returned no result.");
            }
            using var document = JsonDocument.Parse(result.StandardOutput);
            var root = document.RootElement;
            if (root.TryGetProperty("installed", out var installed) && installed.ValueKind == JsonValueKind.False)
            {
                return (false, null, null);
            }
            var name = root.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
            var version = root.TryGetProperty("version", out var versionValue) ? versionValue.GetString() : null;
            return string.IsNullOrWhiteSpace(name)
                ? (false, null, "The Windows package query returned an invalid result.")
                : (true, version, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            StandaloneDiagnostics.Log("WidBar inventory failed: " + error.GetType().Name);
            return (false, null, error is TimeoutException
                ? "The Windows package query timed out."
                : "The Windows package query failed.");
        }
    }

    private static (bool Installed, Version? Version, int Revision, bool Running, bool Discovery, string Directory)
        ReadManagedBackend()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var directory = Path.Combine(local, "Programs", "WhatBar", "ZapFast");
        var exe = Path.Combine(directory, "zapfast.exe");
        var installed = File.Exists(exe);
        var discovery = File.Exists(ZapFastSummarySource.DefaultDiscoveryPath);
        Version? version = null;
        var revision = 0;
        if (installed)
        {
            try
            {
                var build = Path.Combine(directory, "whatbar-build.json");
                if (File.Exists(build))
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(build));
                    if (document.RootElement.TryGetProperty("version", out var value)
                        && Version.TryParse(value.GetString(), out var parsed))
                    {
                        version = parsed;
                    }
                    if (document.RootElement.TryGetProperty("compatibility_revision", out var revisionValue)
                        && revisionValue.TryGetInt32(out var parsedRevision)
                        && parsedRevision >= 1)
                    {
                        revision = parsedRevision;
                    }
                }
            }
            catch (Exception error) when (error is IOException or JsonException)
            {
            }
            if (version is null)
            {
                try
                {
                    version = Version.TryParse(FileVersionInfo.GetVersionInfo(exe).FileVersion, out var fileVersion)
                        ? fileVersion
                        : null;
                }
                catch
                {
                }
            }
        }
        var running = new[] { "zapfast", "fastsapp" }.Any(name =>
        {
            try
            {
                return Process.GetProcessesByName(name).Length > 0;
            }
            catch
            {
                return false;
            }
        });
        return (installed, version, revision, running, discovery, directory);
    }

    private static IReadOnlyList<OfficialZapFastInfo> ReadOfficialZapFast()
    {
        var found = new List<OfficialZapFastInfo>();
        foreach (var (root, rootName) in new[]
                 {
                     (Registry.CurrentUser, "HKCU"),
                     (Registry.LocalMachine, "HKLM"),
                 })
        {
            foreach (var path in new[]
                     {
                         @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
                         @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                     })
            {
                try
                {
                    using var key = root.OpenSubKey(path);
                    if (key is null)
                    {
                        continue;
                    }
                    foreach (var name in key.GetSubKeyNames())
                    {
                        using var entry = key.OpenSubKey(name);
                        var display = entry?.GetValue("DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(display)
                            || !display.Contains("ZapFast", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        var productCode = entry?.GetValue("ProductCode") as string
                            ?? (name.StartsWith('{') ? name : null);
                        var installLocation = entry?.GetValue("InstallLocation") as string;
                        Version? version = null;
                        var verified = false;
                        string? folder = null;
                        if (!string.IsNullOrWhiteSpace(productCode) && productCode.StartsWith('{'))
                        {
                            var productName = MsiProperty(productCode, "ProductName");
                            var msiVersion = MsiProperty(productCode, "VersionString");
                            var msiLocation = MsiProperty(productCode, "InstallLocation");
                            if (!string.IsNullOrWhiteSpace(productName)
                                && productName.Contains("ZapFast", StringComparison.OrdinalIgnoreCase)
                                && Version.TryParse(msiVersion, out var parsed))
                            {
                                version = parsed;
                                verified = true;
                                folder = FirstNonEmpty(installLocation, msiLocation, FolderFromRunning());
                            }
                        }
                        if (!verified)
                        {
                            Version.TryParse(entry?.GetValue("DisplayVersion") as string, out version);
                            folder = FirstNonEmpty(installLocation, FolderFromRunning());
                        }
                        if (folder is not null && !File.Exists(Path.Combine(folder, "zapfast.exe")))
                        {
                            folder = FolderFromRunning() ?? folder;
                        }
                        found.Add(new OfficialZapFastInfo(version, folder, productCode, verified));
                    }
                }
                catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException)
                {
                }
            }
        }
        return found
            .GroupBy(item => item.ProductCode ?? item.Folder ?? "unknown", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    private static string? FolderFromRunning()
    {
        foreach (var name in new[] { "zapfast", "fastsapp" })
        {
            try
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        if (!string.IsNullOrWhiteSpace(process.MainModule?.FileName))
                        {
                            return Path.GetDirectoryName(process.MainModule.FileName);
                        }
                    }
                }
            }
            catch
            {
            }
        }
        return null;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static int ReadPortableCount(IReadOnlyList<OfficialZapFastInfo> official, string managedDirectory)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "zapfast", "fastsapp" })
        {
            try
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    using (process)
                    {
                        var path = process.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(path)
                            && !IsUnder(path, managedDirectory)
                            && !official.Any(item => item.Folder is not null && IsUnder(path, item.Folder)))
                        {
                            paths.Add(path);
                        }
                    }
                }
            }
            catch
            {
            }
        }
        foreach (var (root, path) in new[]
                 {
                     (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run"),
                     (Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run"),
                 })
        {
            try
            {
                using var key = root.OpenSubKey(path);
                if (key is null)
                {
                    continue;
                }
                foreach (var valueName in key.GetValueNames())
                {
                    var command = key.GetValue(valueName) as string;
                    if (string.IsNullOrWhiteSpace(command)
                        || !command.Contains("zapfast", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    var executable = ExtractExecutable(command);
                    if (!string.IsNullOrWhiteSpace(executable)
                        && !IsUnder(executable, managedDirectory)
                        && !official.Any(item => item.Folder is not null && IsUnder(executable, item.Folder)))
                    {
                        paths.Add(executable);
                    }
                }
            }
            catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException)
            {
            }
        }
        return paths.Count;
    }

    private static string? ExtractExecutable(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            return end > 1 ? trimmed[1..end] : null;
        }
        var space = trimmed.IndexOf(' ');
        return space < 0 ? trimmed : trimmed[..space];
    }

    private static bool IsUnder(string path, string directory)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                || string.Equals(full, Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static (bool Interrupted, string? Detail) ReadJournal()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var path = Path.Combine(local, "WhatBar", "installer", "journal.json");
            if (!File.Exists(path))
            {
                return (false, null);
            }
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            var status = root.TryGetProperty("status", out var statusValue) ? statusValue.GetString() : null;
            var operation = root.TryGetProperty("operation", out var operationValue) ? operationValue.GetString() : null;
            var interrupted = status is "in_progress" or "failed" or "recovery_required";
            return interrupted
                ? (true, "An interrupted " + (operation ?? "backend") + " operation is recorded (" + status + ").")
                : (false, null);
        }
        catch (UnauthorizedAccessException)
        {
            return (true, "The installer state directory is not accessible. The setup can repair it.");
        }
        catch (Exception error) when (error is IOException or JsonException)
        {
            return (true, "The installer journal could not be read. The setup can inspect it.");
        }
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
            return true;
        }
        return false;
    }

    private static async Task<WhatsAppAvailability?> ReadBridgeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var source = new ZapFastSummarySource(reconnectDelay: TimeSpan.FromMilliseconds(250));
            source.Start();
            var deadline = DateTime.UtcNow.AddMilliseconds(5000);
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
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
            return (package.Id.Name ?? "WhatBar.Widget",
                $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}");
        }
        catch
        {
            var assembly = Assembly.GetEntryAssembly()?.GetName();
            return (assembly?.Name ?? "WhatBar.Widget",
                assembly?.Version?.ToString() ?? "0.0.0.0");
        }
    }

    private static string? MsiProperty(string productCode, string property)
    {
        var size = 1024;
        var buffer = new StringBuilder(size);
        var result = MsiGetProductInfo(productCode, property, buffer, ref size);
        if (result == 234 && size > 0)
        {
            buffer = new StringBuilder(size);
            result = MsiGetProductInfo(productCode, property, buffer, ref size);
        }
        return result == 0 ? buffer.ToString() : null;
    }

    [DllImport("msi.dll", EntryPoint = "MsiGetProductInfoW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiGetProductInfo(
        string productCode,
        string property,
        StringBuilder value,
        ref int length);
}

