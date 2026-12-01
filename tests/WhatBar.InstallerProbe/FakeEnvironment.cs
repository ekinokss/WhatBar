using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal sealed class FakeEnvironment : IInstallerEnvironment
{
    public string LocalAppData { get; } = @"C:\Users\Test\AppData\Local";
    public string RoamingAppData { get; } = @"C:\Users\Test\AppData\Roaming";
    public string StartupFolder { get; } = @"C:\Users\Test\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup";

    public List<PackageInfo> Packages { get; } = [];
    public List<ProcessInfo> Processes { get; } = [];
    public List<UninstallEntry> UninstallEntries { get; } = [];
    public List<StartupEntry> RunEntries { get; } = [];
    public List<StartupShortcut> Shortcuts { get; } = [];
    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Text { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> InstalledMsix { get; } = [];
    public List<string> UninstalledMsix { get; } = [];
    public List<string> UninstalledMsi { get; } = [];
    public List<string> DeletedDirectories { get; } = [];
    public List<string> OpenedStores { get; } = [];
    public List<string> Logged { get; } = [];
    public List<string> Copied { get; } = [];
    public bool FailInstallMsix { get; set; }
    public string? Journal { get; set; }

    public IReadOnlyList<PackageInfo> GetPackages() => Packages;
    public IReadOnlyList<ProcessInfo> GetZapFastProcesses() => Processes;
    public IReadOnlyList<UninstallEntry> GetUninstallEntries() => UninstallEntries;
    public IReadOnlyList<StartupEntry> GetRunEntries() => RunEntries;
    public IReadOnlyList<StartupShortcut> GetStartupShortcuts() => Shortcuts;

    public bool FileExists(string path) => Files.Contains(path) || Text.ContainsKey(path);

    public string? ReadAllText(string path) => Text.TryGetValue(path, out var text) ? text : null;

    public void WriteAllText(string path, string text)
    {
        Text[path] = text;
        Files.Add(path);
    }

    public void CopyDirectory(string source, string destination)
    {
        Copied.Add($"{source} -> {destination}");
        Files.Add(Path.Combine(destination, "zapfast.exe"));
        Versions[Path.Combine(destination, "zapfast.exe")] = "0.21.3";
    }

    public void DeleteDirectory(string path)
    {
        DeletedDirectories.Add(path);
        foreach (var file in Files.Where(file => file.StartsWith(path, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            Files.Remove(file);
        }
    }

    public string? GetFileVersion(string path) => Versions.TryGetValue(path, out var version) ? version : null;

    public void InstallMsix(string path)
    {
        if (FailInstallMsix) throw new InvalidOperationException("synthetic package failure");
        InstalledMsix.Add(path);
    }
    public void UninstallMsix(string packageName) => UninstalledMsix.Add(packageName);
    public void UninstallMsi(string productCode) => UninstalledMsi.Add(productCode);

    public void SetRunValue(string name, string value)
    {
        RunEntries.RemoveAll(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var (target, arguments) = Split(value);
        RunEntries.Add(new StartupEntry("Run", name, value, target, arguments));
    }

    public void DeleteRunValue(string name) => RunEntries.RemoveAll(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public void DeleteStartupShortcut(string path) => Shortcuts.RemoveAll(shortcut => shortcut.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    public void OpenStore(string productId) => OpenedStores.Add(productId);
    public string? ReadJournal() => Journal;
    public void WriteJournal(string json) => Journal = json;
    public void ClearJournal() => Journal = null;
    public void Log(string message) => Logged.Add(message);

    private static (string? Target, string? Arguments) Split(string command)
    {
        var text = command.Trim();
        if (!text.StartsWith('"')) return (text, null);
        var end = text.IndexOf('"', 1);
        if (end < 0) return (text.Trim('"'), null);
        var rest = text[(end + 1)..].Trim();
        return (text[1..end], rest.Length > 0 ? rest : null);
    }
}
