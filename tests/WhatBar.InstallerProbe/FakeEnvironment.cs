using System.Security.Cryptography;
using System.Text;
using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal sealed class FakeEnvironment : IInstallerEnvironment
{
    private bool lockHeld;

    public string LocalAppData { get; } = @"C:\Users\Test\AppData\Local";
    public string RoamingAppData { get; } = @"C:\Users\Test\AppData\Roaming";
    public string StartupFolder { get; } = @"C:\Users\Test\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup";
    public string CommonStartupFolder { get; } = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Startup";
    public IReadOnlyList<string> ProgramFilesRoots { get; } = [@"C:\Program Files", @"C:\Program Files (x86)"];

    public List<PackageInfo> Packages { get; } = [];
    public List<ProcessInfo> Processes { get; } = [];
    public List<UninstallEntry> UninstallEntries { get; } = [];
    public List<StartupEntry> RunEntries { get; } = [];
    public List<StartupShortcut> Shortcuts { get; } = [];
    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ReparsePoints { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Text { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, byte[]> Bytes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> FileHashes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, long> FileSizes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, MsiProductInfo> MsiProducts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, MsixIdentity> MsixIdentities { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> InstalledMsix { get; } = [];
    public List<string> UninstalledMsix { get; } = [];
    public List<string> UninstalledMsi { get; } = [];
    public List<string> DeletedDirectories { get; } = [];
    public List<string> OpenedStores { get; } = [];
    public List<string> Logged { get; } = [];
    public List<string> Copied { get; } = [];
    public List<string> Moved { get; } = [];
    public bool FailInstallMsix { get; set; }
    public bool FailCopyDirectory { get; set; }
    public bool FailDeleteDirectory { get; set; }
    public int FailOnMoveNumber { get; set; } = -1;
    public int MoveCount { get; private set; }
    public string? Journal { get; set; }
    public Func<string?>? JournalReader { get; set; }

    public IReadOnlyList<PackageInfo> GetPackages() => Packages;
    public IReadOnlyList<ProcessInfo> GetZapFastProcesses() => Processes;
    public IReadOnlyList<UninstallEntry> GetUninstallEntries() => UninstallEntries;
    public IReadOnlyList<StartupEntry> GetRunEntries() => RunEntries;
    public IReadOnlyList<StartupShortcut> GetStartupShortcuts() => Shortcuts;

    public bool FileExists(string path) => Files.Contains(path) || Text.ContainsKey(path) || Bytes.ContainsKey(path);
    public bool DirectoryExists(string path) => Directories.Contains(path)
        || Files.Any(file => file.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase));

    public string? ReadAllText(string path) => Text.TryGetValue(path, out var text) ? text : null;

    public byte[]? ReadAllBytes(string path) =>
        Bytes.TryGetValue(path, out var bytes) ? bytes
        : Text.TryGetValue(path, out var text) ? Encoding.UTF8.GetBytes(text)
        : null;

    public void WriteAllText(string path, string text)
    {
        Text[path] = text;
        Bytes.Remove(path);
        Files.Add(path);
        FileHashes[path] = Hash(text);
        FileSizes[path] = Encoding.UTF8.GetByteCount(text);
    }

    public void WriteAllBytes(string path, byte[] bytes)
    {
        Bytes[path] = bytes;
        Text.Remove(path);
        Files.Add(path);
        FileHashes[path] = Convert.ToHexString(SHA256.HashData(bytes));
        FileSizes[path] = bytes.Length;
    }

    public IReadOnlyList<string> EnumerateFiles(string path, bool recursive) =>
        Files.Where(file => file.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            .Where(file => recursive || !file[(path.TrimEnd('\\').Length + 1)..].Contains('\\'))
            .ToList();

    public string? GetFileSha256(string path)
    {
        if (FileHashes.TryGetValue(path, out var hash)) return hash;
        if (Bytes.TryGetValue(path, out var bytes)) return Convert.ToHexString(SHA256.HashData(bytes));
        if (Text.TryGetValue(path, out var text)) return Hash(text);
        return Files.Contains(path) ? Hash(path) : null;
    }

    public long? GetFileSize(string path)
    {
        if (FileSizes.TryGetValue(path, out var size)) return size;
        if (Bytes.TryGetValue(path, out var bytes)) return bytes.Length;
        if (Text.TryGetValue(path, out var text)) return Encoding.UTF8.GetByteCount(text);
        return Files.Contains(path) ? 1 : null;
    }

    public void CreateDirectory(string path) => Directories.Add(path);

    public void CopyDirectory(string source, string destination)
    {
        if (FailCopyDirectory) throw new IOException("synthetic directory copy failure");
        Copied.Add($"{source} -> {destination}");
        Directories.Add(destination);
        foreach (var file in Files.Where(file => file.StartsWith(source.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var relative = file[source.TrimEnd('\\').Length..];
            var target = destination.TrimEnd('\\') + relative;
            Files.Add(target);
            if (Text.TryGetValue(file, out var text)) Text[target] = text;
            if (Bytes.TryGetValue(file, out var bytes)) Bytes[target] = bytes;
            if (FileHashes.TryGetValue(file, out var hash)) FileHashes[target] = hash;
            if (FileSizes.TryGetValue(file, out var size)) FileSizes[target] = size;
            if (Versions.TryGetValue(file, out var version)) Versions[target] = version;
        }
    }

    public void MoveDirectory(string source, string destination)
    {
        MoveCount++;
        if (FailOnMoveNumber == MoveCount) throw new IOException("synthetic directory move failure");
        Moved.Add($"{source} -> {destination}");
        Directories.RemoveWhere(directory => directory.Equals(source, StringComparison.OrdinalIgnoreCase)
            || directory.StartsWith(source.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        Directories.Add(destination);
        foreach (var file in Files.Where(file => file.StartsWith(source.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var relative = file[source.TrimEnd('\\').Length..];
            var target = destination.TrimEnd('\\') + relative;
            Files.Remove(file);
            Files.Add(target);
            MoveDictionary(Text, file, target);
            MoveDictionary(FileHashes, file, target);
            MoveDictionary(FileSizes, file, target);
            MoveDictionary(Versions, file, target);
        }
    }

    public void DeleteDirectory(string path)
    {
        if (FailDeleteDirectory) throw new IOException("synthetic directory delete failure");
        DeletedDirectories.Add(path);
        foreach (var file in Files.Where(file => file.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            Files.Remove(file);
            Text.Remove(file);
            FileHashes.Remove(file);
            FileSizes.Remove(file);
            Versions.Remove(file);
        }
        Directories.RemoveWhere(directory => directory.Equals(path, StringComparison.OrdinalIgnoreCase)
            || directory.StartsWith(path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }

    public bool IsReparsePoint(string path) => ReparsePoints.Contains(path);

    public string? GetFileVersion(string path) => Versions.TryGetValue(path, out var version) ? version : null;

    public MsiProductInfo? GetMsiProductInfo(string productCode) =>
        MsiProducts.TryGetValue(productCode, out var info) ? info : null;

    public MsixIdentity? GetMsixIdentity(string path) =>
        MsixIdentities.TryGetValue(path, out var identity) ? identity : null;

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
        RunEntries.Add(new StartupEntry("HKCU Run", name, value, target, arguments));
    }

    public void DeleteRunValue(string name) => RunEntries.RemoveAll(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public void DeleteStartupShortcut(string path) => Shortcuts.RemoveAll(shortcut => shortcut.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
    public void OpenStore(string productId) => OpenedStores.Add(productId);
    public string? ReadJournal() => JournalReader is null ? Journal : JournalReader();
    public void WriteJournal(string json) => Journal = json;
    public void ClearJournal() => Journal = null;
    public void Log(string message) => Logged.Add(message);

    public IDisposable AcquireInstallerLock()
    {
        if (lockHeld) throw new InstallerLockUnavailableException("synthetic concurrent installer");
        lockHeld = true;
        return new Lock(this);
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static void MoveDictionary<T>(Dictionary<string, T> dictionary, string from, string to)
    {
        if (dictionary.Remove(from, out var value))
        {
            dictionary[to] = value;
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

    private sealed class Lock(FakeEnvironment environment) : IDisposable
    {
        public void Dispose() => environment.lockHeld = false;
    }
}
