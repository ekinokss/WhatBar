using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace WhatBar.Installer;

/// <summary>
/// The real Windows implementation. It is only used by the command-line
/// entry point; contract tests use an in-memory environment.
/// </summary>
public sealed class WindowsInstallerEnvironment : IInstallerEnvironment
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public string LocalAppData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public string RoamingAppData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public string StartupFolder { get; } = Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public IReadOnlyList<PackageInfo> GetPackages()
    {
        const string script = """
            $ErrorActionPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
            $items = Get-AppxPackage | ForEach-Object {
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
        var output = Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command " + Quote(script), out _);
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
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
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
                    result.Add(new UninstallEntry(
                        display,
                        entry?.GetValue("DisplayVersion") as string ?? string.Empty,
                        entry?.GetValue("InstallLocation") as string,
                        entry?.GetValue("ProductCode") as string ?? (name.StartsWith('{') ? name : null),
                        entry?.GetValue("UninstallString") as string));
                }
            }
        }
        return result;
    }

    public IReadOnlyList<StartupEntry> GetRunEntries()
    {
        var result = new List<StartupEntry>();
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (key is null) return result;
        foreach (var name in key.GetValueNames())
        {
            var command = key.GetValue(name) as string;
            if (string.IsNullOrWhiteSpace(command)) continue;
            var (target, arguments) = CommandLine.Split(command);
            result.Add(new StartupEntry("Run", name, command, target, arguments));
        }
        return result;
    }

    public IReadOnlyList<StartupShortcut> GetStartupShortcuts()
    {
        var result = new List<StartupShortcut>();
        if (!Directory.Exists(StartupFolder)) return result;
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        object? shell = shellType is null ? null : Activator.CreateInstance(shellType);
        foreach (var path in Directory.EnumerateFiles(StartupFolder, "*.lnk"))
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
                // An unreadable shortcut is still listed; its name can block a
                // duplicate rather than being silently ignored.
            }
            result.Add(new StartupShortcut(Path.GetFileNameWithoutExtension(path), path, target, arguments));
        }
        return result;
    }

    public bool FileExists(string path) => File.Exists(path);

    public string? ReadAllText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch { return null; }
    }

    public void WriteAllText(string path, string text)
    {
        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(parent)) Directory.CreateDirectory(parent);
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    public void CopyDirectory(string source, string destination)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException(source);
        var staging = destination + ".new-" + Guid.NewGuid().ToString("N");
        try
        {
            CopyTree(source, staging);
            if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
            Directory.Move(staging, destination);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    public void DeleteDirectory(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }

    public string? GetFileVersion(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileVersion; }
        catch { return null; }
    }

    public void InstallMsix(string path) =>
        RunChecked("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command " + Quote($"Add-AppxPackage -Path '{Escape(path)}' -ErrorAction Stop"));

    public void UninstallMsix(string packageName) =>
        RunChecked("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command " + Quote($"Get-AppxPackage -Name '{Escape(packageName)}' | Remove-AppxPackage -ErrorAction Stop"));

    public void UninstallMsi(string productCode)
    {
        if (!productCode.StartsWith('{')) throw new ArgumentException("A Windows Installer product code is required", nameof(productCode));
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
        var full = Path.GetFullPath(path);
        var startup = Path.GetFullPath(StartupFolder);
        if (!full.StartsWith(startup, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Refusing to delete a shortcut outside the Startup folder");
        }
        if (File.Exists(full)) File.Delete(full);
    }

    public void OpenStore(string productId)
    {
        Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?productid={productId}") { UseShellExecute = true });
    }

    public string? ReadJournal()
    {
        var path = InstallerPaths.JournalPath(LocalAppData);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public void WriteJournal(string json)
    {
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

    private static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static string Escape(string text) => text.Replace("'", "''");

    private static string Quote(string text) => "\"" + text.Replace("\"", "\\\"") + "\"";

    private static string Run(string fileName, string arguments, out int exit)
    {
        var (code, output) = RunProcess(fileName, arguments);
        exit = code;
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
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(120_000);
        return (process.ExitCode, output.Trim());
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
