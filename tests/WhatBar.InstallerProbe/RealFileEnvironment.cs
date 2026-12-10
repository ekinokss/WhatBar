using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

/// <summary>
/// Real-filesystem test environment: metadata is synthetic, but every file
/// mutation uses the production <see cref="InstallerFileSystem"/> in a private
/// temporary tree. Optional fault injection proves rollback behaviour.
/// </summary>
internal sealed class RealFileEnvironment : IInstallerEnvironment, IDisposable
{
    private readonly InstallerFileSystem fileSystem = new();
    private bool lockHeld;

    public RealFileEnvironment(string root)
    {
        Root = Path.GetFullPath(root);
        LocalAppData = Path.Combine(Root, "Local");
        RoamingAppData = Path.Combine(Root, "Roaming");
        StartupFolder = Path.Combine(RoamingAppData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup");
        CommonStartupFolder = Path.Combine(Root, "CommonStartup");
        ProgramFilesRoots =
        [
            Path.Combine(Root, "ProgramFiles"),
            Path.Combine(Root, "ProgramFilesX86"),
        ];
        Directory.CreateDirectory(LocalAppData);
        Directory.CreateDirectory(RoamingAppData);
        Directory.CreateDirectory(StartupFolder);
        Directory.CreateDirectory(CommonStartupFolder);
        Packages.Add(new PackageInfo(
            "30113AndreaDelBello.WidBar-WidgetTaskbarsystem",
            "1.3.7.0",
            "CN=Test",
            @"C:\Program Files\WindowsApps\WidBar",
            IsWidBarHost: true));
    }

    public string Root { get; }
    public string LocalAppData { get; }
    public string RoamingAppData { get; }
    public string StartupFolder { get; }
    public string CommonStartupFolder { get; }
    public IReadOnlyList<string> ProgramFilesRoots { get; }
    public List<PackageInfo> Packages { get; } = [];
    public List<ProcessInfo> Processes { get; } = [];
    public List<UninstallEntry> UninstallEntries { get; } = [];
    public List<StartupEntry> RunEntries { get; } = [];
    public List<StartupShortcut> Shortcuts { get; } = [];
    public Dictionary<string, MsiProductInfo> MsiProducts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, MsixIdentity> MsixIdentities { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> InstalledMsix { get; } = [];
    public List<string> UninstalledMsix { get; } = [];
    public List<string> UninstalledMsi { get; } = [];
    public List<string> Logged { get; } = [];
    public List<string> Moved { get; } = [];
    public bool FailCopyDirectory { get; set; }
    public bool FailDeleteDirectory { get; set; }
    public bool PartialDeleteDirectory { get; set; }
    public string? FailJournalOnceContaining { get; set; }
    public int FailOnMoveNumber { get; set; } = -1;
    private bool journalFailureConsumed;
    public int MoveCount { get; private set; }
    public string? Journal { get; set; }

    public IReadOnlyList<PackageInfo> GetPackages() => Packages;
    public IReadOnlyList<ProcessInfo> GetZapFastProcesses() => Processes;
    public IReadOnlyList<UninstallEntry> GetUninstallEntries() => UninstallEntries;
    public IReadOnlyList<StartupEntry> GetRunEntries() => RunEntries;
    public IReadOnlyList<StartupShortcut> GetStartupShortcuts() => Shortcuts;

    public bool FileExists(string path) => fileSystem.FileExists(path);
    public bool DirectoryExists(string path) => fileSystem.DirectoryExists(path);
    public string? ReadAllText(string path) => fileSystem.ReadAllText(path);
    public byte[]? ReadAllBytes(string path) => fileSystem.ReadAllBytes(path);
    public void WriteAllText(string path, string text) => fileSystem.WriteAllText(path, text);
    public IReadOnlyList<string> EnumerateFiles(string path, bool recursive) => fileSystem.EnumerateFiles(path, recursive);
    public string? GetFileSha256(string path) => fileSystem.GetFileSha256(path);
    public long? GetFileSize(string path) => fileSystem.GetFileSize(path);
    public void CreateDirectory(string path) => fileSystem.CreateDirectory(path);
    public void CopyDirectory(string source, string destination)
    {
        if (FailCopyDirectory) throw new IOException("synthetic directory copy failure");
        fileSystem.CopyDirectory(source, destination);
        CopyVersions(source, destination);
    }
    public void MoveDirectory(string source, string destination)
    {
        MoveCount++;
        if (FailOnMoveNumber == MoveCount) throw new IOException("synthetic directory move failure");
        Moved.Add($"{source} -> {destination}");
        fileSystem.MoveDirectory(source, destination);
        MoveVersions(source, destination);
    }
    public void DeleteDirectory(string path)
    {
        if (FailDeleteDirectory) throw new IOException("synthetic directory delete failure");
        if (PartialDeleteDirectory && Directory.Exists(path))
        {
            var first = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).FirstOrDefault();
            if (first is not null)
            {
                File.Delete(first);
            }
            throw new IOException("synthetic partial directory delete failure");
        }
        fileSystem.DeleteDirectory(path);
        RemoveVersions(path);
    }

    private void CopyVersions(string source, string destination)
    {
        var prefix = source.TrimEnd('\\') + "\\";
        foreach (var pair in Versions.Where(pair => pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            Versions[destination.TrimEnd('\\') + pair.Key[source.TrimEnd('\\').Length..]] = pair.Value;
        }
    }

    private void MoveVersions(string source, string destination)
    {
        var prefix = source.TrimEnd('\\') + "\\";
        var moved = Versions.Where(pair => pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var pair in moved)
        {
            Versions.Remove(pair.Key);
            Versions[destination.TrimEnd('\\') + pair.Key[source.TrimEnd('\\').Length..]] = pair.Value;
        }
    }

    private void RemoveVersions(string path)
    {
        var prefix = path.TrimEnd('\\') + "\\";
        foreach (var key in Versions.Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            Versions.Remove(key);
        }
    }
    public bool IsReparsePoint(string path) => fileSystem.IsReparsePoint(path);
    public string? GetFileVersion(string path) => Versions.TryGetValue(path, out var version) ? version : null;
    public MsiProductInfo? GetMsiProductInfo(string productCode) => MsiProducts.TryGetValue(productCode, out var info) ? info : null;
    public MsixIdentity? GetMsixIdentity(string path) => MsixIdentities.TryGetValue(path, out var identity) ? identity : null;
    public void InstallMsix(string path) => InstalledMsix.Add(path);
    public void UninstallMsix(string packageName) => UninstalledMsix.Add(packageName);
    public void UninstallMsi(string productCode) => UninstalledMsi.Add(productCode);
    public void SetRunValue(string name, string value)
    {
        RunEntries.RemoveAll(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var (target, arguments) = Split(value);
        RunEntries.Add(new StartupEntry("HKCU Run", name, value, target, arguments));
    }
    public void DeleteRunValue(string name) => RunEntries.RemoveAll(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public void DeleteStartupShortcut(string path) => Shortcuts.RemoveAll(shortcut => shortcut.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
    public void OpenStore(string productId) => Logged.Add("store:" + productId);
    public string? ReadJournal() => Journal;
    public void WriteJournal(string json)
    {
        if (!journalFailureConsumed
            && FailJournalOnceContaining is { Length: > 0 } marker
            && json.Contains(marker, StringComparison.Ordinal))
        {
            journalFailureConsumed = true;
            throw new IOException("synthetic journal persistence failure");
        }
        Journal = json;
    }
    public void ClearJournal() => Journal = null;
    public void Log(string message) => Logged.Add(message);
    public IDisposable AcquireInstallerLock()
    {
        if (lockHeld) throw new InstallerLockUnavailableException("synthetic concurrent installer");
        lockHeld = true;
        return new Lock(this);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        }
        catch
        {
            // A failed test cleanup must not mask the assertion result.
        }
    }

    private static (string? Target, string? Arguments) Split(string command)
    {
        var text = command.Trim();
        if (!text.StartsWith('"')) return (text, null);
        var end = text.IndexOf('"', 1);
        if (end < 0) return (text.Trim('"'), null);
        var rest = text[(end + 1)..].Trim();
        return (text[1..end], rest.Length > 0 ? rest : null);
    }

    private sealed class Lock(RealFileEnvironment environment) : IDisposable
    {
        public void Dispose() => environment.lockHeld = false;
    }
}
