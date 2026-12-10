using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Win32;

namespace WhatBar.Installer;

/// <summary>
/// The real Windows implementation. It reads machine inventory but every
/// program-file mutation goes through <see cref="InstallerFileSystem"/>.
/// </summary>
public sealed class WindowsInstallerEnvironment : IInstallerEnvironment
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly InstallerFileSystem fileSystem = new();

    public string LocalAppData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public string RoamingAppData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public string StartupFolder { get; } = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    public string CommonStartupFolder { get; } = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
    public IReadOnlyList<string> ProgramFilesRoots { get; } = new[]
    {
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
    }.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public bool FileExists(string path) => fileSystem.FileExists(path);
    public bool DirectoryExists(string path) => fileSystem.DirectoryExists(path);
    public string? ReadAllText(string path) => fileSystem.ReadAllText(path);
    public byte[]? ReadAllBytes(string path) => fileSystem.ReadAllBytes(path);
    public void WriteAllText(string path, string text) => fileSystem.WriteAllText(path, text);
    public IReadOnlyList<string> EnumerateFiles(string path, bool recursive) => fileSystem.EnumerateFiles(path, recursive);
    public string? GetFileSha256(string path) => fileSystem.GetFileSha256(path);
    public long? GetFileSize(string path) => fileSystem.GetFileSize(path);
    public void CreateDirectory(string path) => fileSystem.CreateDirectory(path);
    public void CopyDirectory(string source, string destination) => fileSystem.CopyDirectory(source, destination);
    public void MoveDirectory(string source, string destination) => fileSystem.MoveDirectory(source, destination);
    public void DeleteDirectory(string path) => fileSystem.DeleteDirectory(path);
    public bool IsReparsePoint(string path) => fileSystem.IsReparsePoint(path);

    public IReadOnlyList<PackageInfo> GetPackages()
    {
        const string script = """
            $ErrorActionPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
            $items = Get-AppxPackage | Where-Object {
              $_.Name -notlike 'Microsoft*' -and $_.Name -notlike 'MicrosoftCorporationII*'
            } | ForEach-Object {
              $manifest = Join-Path $_.InstallLocation 'AppxManifest.xml'
              $isHost = $false
              if (Test-Path -LiteralPath $manifest) {
                $text = Get-Content -LiteralPath $manifest -Raw
                if ($text -match 'windows\.appExtensionHost' -and $text -match 'com\.widbar\.widget') { $isHost = $true }
              }
              [pscustomobject]@{
                name = $_.Name
                version = $_.Version.ToString()
                publisher = $_.Publisher
                install_location = $_.InstallLocation
                is_widbar_host = $isHost
              }
            }
            @($items) | ConvertTo-Json -Compress -Depth 3
            """;
        var output = Run(PowerShellPath(), "-NoLogo -NoProfile -NonInteractive -Command " + Quote(script));
        if (string.IsNullOrWhiteSpace(output))
        {
            return [];
        }
        try
        {
            List<PackageRow> rows;
            if (output.TrimStart().StartsWith('['))
            {
                rows = JsonSerializer.Deserialize<List<PackageRow>>(output, JsonOptions) ?? [];
            }
            else
            {
                var row = JsonSerializer.Deserialize<PackageRow>(output, JsonOptions);
                rows = row is null ? [] : [row];
            }
            return rows.Select(row => new PackageInfo(
                row.name ?? string.Empty,
                row.version ?? string.Empty,
                row.publisher ?? string.Empty,
                row.install_location ?? string.Empty,
                row.is_widbar_host)).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public IReadOnlyList<ProcessInfo> GetZapFastProcesses()
    {
        var result = new List<ProcessInfo>();
        foreach (var name in new[] { "zapfast", "fastsapp" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                string? path = null;
                try
                {
                    path = process.MainModule?.FileName;
                }
                catch
                {
                    // A process owned by another user can refuse inspection;
                    // its name is still enough to refuse installation.
                }
                result.Add(new ProcessInfo(process.ProcessName, path));
            }
        }
        return result;
    }

    public IReadOnlyList<UninstallEntry> GetUninstallEntries()
    {
        var result = new List<UninstallEntry>();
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
                using var key = root.OpenSubKey(path);
                if (key is null) continue;
                foreach (var name in key.GetSubKeyNames())
                {
                    using var entry = key.OpenSubKey(name);
                    var display = entry?.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(display)) continue;
                    var productCode = entry?.GetValue("ProductCode") as string
                        ?? (name.StartsWith('{') ? name : null);
                    var windowsInstallerValue = entry?.GetValue("WindowsInstaller");
                    var windowsInstaller = windowsInstallerValue is int value && value == 1
                        || windowsInstallerValue is string text && text == "1";
                    result.Add(new UninstallEntry(
                        display,
                        entry?.GetValue("DisplayVersion") as string ?? string.Empty,
                        entry?.GetValue("InstallLocation") as string,
                        productCode,
                        entry?.GetValue("UninstallString") as string,
                        entry?.GetValue("Publisher") as string,
                        windowsInstaller,
                        $"{rootName}\\{path}\\{name}"));
                }
            }
        }
        return result;
    }

    public IReadOnlyList<StartupEntry> GetRunEntries()
    {
        var result = new List<StartupEntry>();
        foreach (var (root, rootName) in new[]
                 {
                     (Registry.CurrentUser, "HKCU Run"),
                     (Registry.LocalMachine, "HKLM Run"),
                     (Registry.LocalMachine, "HKLM Run (WOW)"),
                 })
        {
            var path = rootName == "HKLM Run (WOW)"
                ? @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
                : @"Software\Microsoft\Windows\CurrentVersion\Run";
            try
            {
                using var key = root.OpenSubKey(path);
                if (key is null) continue;
                foreach (var name in key.GetValueNames())
                {
                    var command = key.GetValue(name) as string;
                    if (string.IsNullOrWhiteSpace(command)) continue;
                    var (target, arguments) = CommandLine.Split(command);
                    result.Add(new StartupEntry(rootName, name, command, target, arguments));
                }
            }
            catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException)
            {
                // An unreadable hive cannot be treated as empty for deletion
                // decisions, but it does not prevent listing the readable ones.
            }
        }
        return result;
    }

    public IReadOnlyList<StartupShortcut> GetStartupShortcuts()
    {
        var result = new List<StartupShortcut>();
        foreach (var folder in new[] { StartupFolder, CommonStartupFolder }
                     .Where(folder => !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)))
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            object? shell = shellType is null ? null : Activator.CreateInstance(shellType);
            foreach (var path in Directory.EnumerateFiles(folder, "*.lnk"))
            {
                string? target = null;
                string? arguments = null;
                try
                {
                    var shortcut = shell?.GetType().InvokeMember(
                        "CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod,
                        binder: null,
                        target: shell,
                        args: [path]);
                    target = shortcut?.GetType().InvokeMember(
                        "TargetPath",
                        System.Reflection.BindingFlags.GetProperty,
                        binder: null,
                        target: shortcut,
                        args: null) as string;
                    arguments = shortcut?.GetType().InvokeMember(
                        "Arguments",
                        System.Reflection.BindingFlags.GetProperty,
                        binder: null,
                        target: shortcut,
                        args: null) as string;
                }
                catch
                {
                    // An unreadable shortcut is still listed; its name can block
                    // a duplicate rather than being silently ignored.
                }
                result.Add(new StartupShortcut(Path.GetFileNameWithoutExtension(path), path, target, arguments));
            }
        }
        return result;
    }

    public MsiProductInfo? GetMsiProductInfo(string productCode)
    {
        if (string.IsNullOrWhiteSpace(productCode) || !productCode.StartsWith('{'))
        {
            return null;
        }
        var name = GetMsiProperty(productCode, "ProductName");
        var publisher = GetMsiProperty(productCode, "Publisher");
        var version = GetMsiProperty(productCode, "VersionString");
        var location = GetMsiProperty(productCode, "InstallLocation");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(version))
        {
            return null;
        }
        return new MsiProductInfo(name, publisher ?? string.Empty, version, location ?? string.Empty);
    }

    public MsixIdentity? GetMsixIdentity(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            using var archive = ZipFile.OpenRead(path);
            var entry = archive.GetEntry("AppxManifest.xml");
            if (entry is null)
            {
                return null;
            }
            using var stream = entry.Open();
            var document = XDocument.Load(stream);
            var identity = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "Identity");
            if (identity is null)
            {
                return null;
            }
            return new MsixIdentity(
                identity.Attribute("Name")?.Value ?? string.Empty,
                identity.Attribute("Publisher")?.Value ?? string.Empty,
                identity.Attribute("Version")?.Value ?? string.Empty,
                identity.Attribute("ProcessorArchitecture")?.Value ?? string.Empty);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or System.Xml.XmlException)
        {
            return null;
        }
    }

    public void InstallMsix(string path) =>
        RunChecked(PowerShellPath(), "-NoLogo -NoProfile -NonInteractive -Command " + Quote($"Add-AppxPackage -Path '{Escape(path)}' -ErrorAction Stop"));

    public void UninstallMsix(string packageName) =>
        RunChecked(PowerShellPath(), "-NoLogo -NoProfile -NonInteractive -Command " + Quote($"$pkg = Get-AppxPackage -Name '{Escape(packageName)}'; if ($pkg) {{ $pkg | Remove-AppxPackage -ErrorAction Stop }}"));

    public void UninstallMsi(string productCode)
    {
        if (!InstallerPaths.IsProductCode(productCode)) throw new ArgumentException("A Windows Installer product code is required", nameof(productCode));
        var (exit, output) = RunProcess("msiexec.exe", $"/x {productCode} /qn /norestart");
        if (exit is not (0 or 1605 or 3010))
        {
            throw new InvalidOperationException($"msiexec failed ({exit}): {output}");
        }
    }

    public void SetRunValue(string name, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void DeleteRunValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }

    public void DeleteStartupShortcut(string path)
    {
        var full = PathSafety.Canonical(path);
        var startup = PathSafety.Canonical(StartupFolder);
        if (!PathSafety.IsUnderOrEqual(full, startup))
        {
            throw new InvalidOperationException("Refusing to delete a shortcut outside the current user's Startup folder");
        }
        if (File.Exists(full)) File.Delete(full);
    }

    public void OpenStore(string productId)
    {
        Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?productid={productId}") { UseShellExecute = true });
    }

    public string? ReadJournal()
    {
        InstallerStateAccess.EnsureAccessible(LocalAppData);
        var path = InstallerPaths.JournalPath(LocalAppData);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public void WriteJournal(string json)
    {
        InstallerStateAccess.EnsureCreated(LocalAppData);
        var path = InstallerPaths.JournalPath(LocalAppData);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".new";
        File.WriteAllText(temporary, json, new UTF8Encoding(false));
        File.Move(temporary, path, overwrite: true);
    }

    public void ClearJournal()
    {
        var path = InstallerPaths.JournalPath(LocalAppData);
        if (File.Exists(path)) File.Delete(path);
    }

    public IDisposable AcquireInstallerLock()
    {
        InstallerStateAccess.EnsureCreated(LocalAppData);
        var path = InstallerPaths.LockPath(LocalAppData);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new InstallerLockUnavailableException(
                $"Another installer instance holds the per-user lock: {error.Message}");
        }
    }

    public void Log(string message)
    {
        Console.WriteLine(message);
        try
        {
            var path = InstallerPaths.LogPath(LocalAppData);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never make an installation fail.
        }
    }

    public string? GetFileVersion(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileVersion; }
        catch (Exception error) when (error is IOException or ArgumentException)
        {
            return null;
        }
    }

    private static string? GetMsiProperty(string productCode, string property)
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

    private static string PowerShellPath()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (string.IsNullOrWhiteSpace(windows) || !Path.IsPathFullyQualified(windows))
        {
            throw new InvalidOperationException("The Windows directory could not be resolved.");
        }
        var path = Path.GetFullPath(Path.Combine(
            windows, "System32", "WindowsPowerShell", "v1.0", "powershell.exe"));
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Windows PowerShell was not found.", path);
        }
        return path;
    }

    private static string Escape(string text) => text.Replace("'", "''");

    private static string Quote(string text) => "\"" + text.Replace("\"", "\\\"") + "\"";

    private static string Run(string fileName, string arguments)
    {
        var (_, output) = RunProcess(fileName, arguments);
        return output;
    }

    private static void RunChecked(string fileName, string arguments)
    {
        var (code, output) = RunProcess(fileName, arguments);
        if (code != 0) throw new InvalidOperationException($"{Path.GetFileName(fileName)} failed ({code}): {output}");
    }

    private static (int ExitCode, string Output) RunProcess(string fileName, string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"{Path.GetFileName(fileName)} did not exit within 120 seconds.");
        }
        Task.WaitAll(stdout, stderr);
        return (process.ExitCode, (stdout.Result + stderr.Result).Trim());
    }

    private sealed class PackageRow
    {
        public string? name { get; set; }
        public string? version { get; set; }
        public string? publisher { get; set; }
        public string? install_location { get; set; }
        public bool is_widbar_host { get; set; }
    }
}

internal static class CommandLine
{
    public static (string? Target, string? Arguments) Split(string command)
    {
        var text = command.TrimStart();
        string target;
        string rest;
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            if (end < 0)
            {
                return (text.Trim('"'), null);
            }
            target = text[1..end];
            rest = text[(end + 1)..].Trim();
        }
        else
        {
            var separator = text.IndexOf(' ');
            if (separator < 0)
            {
                return (text, null);
            }
            target = text[..separator];
            rest = text[(separator + 1)..].Trim();
        }
        return (target, rest.Length > 0 ? rest : null);
    }
}
