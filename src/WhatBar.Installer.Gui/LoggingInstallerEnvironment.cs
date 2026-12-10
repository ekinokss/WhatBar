namespace WhatBar.Installer.Gui;

/// <summary>
/// Forwards the installer engine's environment while routing its log to the
/// setup window. No planning or execution logic lives here.
/// </summary>
internal sealed class LoggingInstallerEnvironment(
    WhatBar.Installer.IInstallerEnvironment inner,
    Action<string> log) : WhatBar.Installer.IInstallerEnvironment
{
    public string LocalAppData => inner.LocalAppData;
    public string RoamingAppData => inner.RoamingAppData;
    public string StartupFolder => inner.StartupFolder;
    public string CommonStartupFolder => inner.CommonStartupFolder;
    public IReadOnlyList<string> ProgramFilesRoots => inner.ProgramFilesRoots;

    public bool FileExists(string path) => inner.FileExists(path);
    public bool DirectoryExists(string path) => inner.DirectoryExists(path);
    public string? ReadAllText(string path) => inner.ReadAllText(path);
    public byte[]? ReadAllBytes(string path) => inner.ReadAllBytes(path);
    public void WriteAllText(string path, string text) => inner.WriteAllText(path, text);
    public IReadOnlyList<string> EnumerateFiles(string path, bool recursive) => inner.EnumerateFiles(path, recursive);
    public string? GetFileSha256(string path) => inner.GetFileSha256(path);
    public long? GetFileSize(string path) => inner.GetFileSize(path);
    public void CreateDirectory(string path) => inner.CreateDirectory(path);
    public void CopyDirectory(string source, string destination) => inner.CopyDirectory(source, destination);
    public void MoveDirectory(string source, string destination) => inner.MoveDirectory(source, destination);
    public void DeleteDirectory(string path) => inner.DeleteDirectory(path);
    public bool IsReparsePoint(string path) => inner.IsReparsePoint(path);

    public IReadOnlyList<WhatBar.Installer.PackageInfo> GetPackages() => inner.GetPackages();
    public IReadOnlyList<WhatBar.Installer.ProcessInfo> GetZapFastProcesses() => inner.GetZapFastProcesses();
    public IReadOnlyList<WhatBar.Installer.UninstallEntry> GetUninstallEntries() => inner.GetUninstallEntries();
    public IReadOnlyList<WhatBar.Installer.StartupEntry> GetRunEntries() => inner.GetRunEntries();
    public IReadOnlyList<WhatBar.Installer.StartupShortcut> GetStartupShortcuts() => inner.GetStartupShortcuts();
    public WhatBar.Installer.MsiProductInfo? GetMsiProductInfo(string productCode) => inner.GetMsiProductInfo(productCode);
    public WhatBar.Installer.MsixIdentity? GetMsixIdentity(string path) => inner.GetMsixIdentity(path);
    public string? GetFileVersion(string path) => inner.GetFileVersion(path);

    public void InstallMsix(string path) => inner.InstallMsix(path);
    public void UninstallMsix(string packageName) => inner.UninstallMsix(packageName);
    public void UninstallMsi(string productCode) => inner.UninstallMsi(productCode);
    public void SetRunValue(string name, string value) => inner.SetRunValue(name, value);
    public void DeleteRunValue(string name) => inner.DeleteRunValue(name);
    public void DeleteStartupShortcut(string path) => inner.DeleteStartupShortcut(path);
    public void OpenStore(string productId) => inner.OpenStore(productId);
    public IDisposable AcquireInstallerLock() => inner.AcquireInstallerLock();

    public string? ReadJournal() => inner.ReadJournal();
    public void WriteJournal(string json) => inner.WriteJournal(json);
    public void ClearJournal() => inner.ClearJournal();

    public void Log(string message)
    {
        inner.Log(message);
        log(message);
    }
}
