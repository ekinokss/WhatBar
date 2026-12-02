namespace WhatBar.Installer;

/// <summary>
/// The filesystem surface used by planning validation and execution. The real
/// implementation is <see cref="InstallerFileSystem"/>; the probe substitutes
/// fault-injecting and in-memory implementations.
/// </summary>
public interface IInstallerFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    string? ReadAllText(string path);
    void WriteAllText(string path, string text);
    IReadOnlyList<string> EnumerateFiles(string path, bool recursive);
    string? GetFileSha256(string path);
    long? GetFileSize(string path);
    void CreateDirectory(string path);
    void CopyDirectory(string source, string destination);
    void MoveDirectory(string source, string destination);
    void DeleteDirectory(string path);
    bool IsReparsePoint(string path);
}

/// <summary>
/// Everything the installer changes or observes. Tests use synthetic metadata
/// with the real filesystem where replacement behaviour matters.
/// </summary>
public interface IInstallerEnvironment : IInstallerFileSystem
{
    string LocalAppData { get; }
    string RoamingAppData { get; }
    string StartupFolder { get; }
    string CommonStartupFolder { get; }

    IReadOnlyList<PackageInfo> GetPackages();
    IReadOnlyList<ProcessInfo> GetZapFastProcesses();
    IReadOnlyList<UninstallEntry> GetUninstallEntries();
    IReadOnlyList<StartupEntry> GetRunEntries();
    IReadOnlyList<StartupShortcut> GetStartupShortcuts();
    MsiProductInfo? GetMsiProductInfo(string productCode);
    MsixIdentity? GetMsixIdentity(string path);
    string? GetFileVersion(string path);

    void InstallMsix(string path);
    void UninstallMsix(string packageName);
    void UninstallMsi(string productCode);
    void SetRunValue(string name, string value);
    void DeleteRunValue(string name);
    void DeleteStartupShortcut(string path);
    void OpenStore(string productId);
    IDisposable AcquireInstallerLock();

    string? ReadJournal();
    void WriteJournal(string json);
    void ClearJournal();
    void Log(string message);
}

public sealed class InstallerLockUnavailableException(string message) : Exception(message);

public static class InstallerPaths
{
    public const string WidBarStoreProductId = "9pkldnm83tp9";
    public const string WhatBarPackageName = "WhatBar.Widget";
    public const string CompatibilityMarkerName = "whatbar-compat.txt";
    public const string PayloadManifestName = "whatbar-payload.json";
    public const string StartupValueName = "WhatBar ZapFast";
    public const string StartupArguments = "--whatbar-bridge --start-hidden";

    public static string ZapFastTargetDirectory(string localAppData) =>
        Path.Combine(localAppData, "Programs", "WhatBar", "ZapFast");

    public static string ZapFastProgramRoot(string localAppData) =>
        Path.Combine(localAppData, "Programs", "WhatBar");

    public static string ZapFastExecutable(string localAppData) =>
        Path.Combine(ZapFastTargetDirectory(localAppData), "zapfast.exe");

    public static string CompatibilityMarker(string localAppData) =>
        Path.Combine(ZapFastTargetDirectory(localAppData), CompatibilityMarkerName);

    public static string InstallerStateDirectory(string localAppData) =>
        Path.Combine(localAppData, "WhatBar", "installer");

    public static string JournalPath(string localAppData) =>
        Path.Combine(InstallerStateDirectory(localAppData), "journal.json");

    public static string LockPath(string localAppData) =>
        Path.Combine(InstallerStateDirectory(localAppData), "installer.lock");

    public static string LogPath(string localAppData) =>
        Path.Combine(InstallerStateDirectory(localAppData), "logs", "installer.log");

    public static bool IsProductCode(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.StartsWith('{')
        && value.EndsWith('}')
        && Guid.TryParse(value, out _);

    /// <summary>
    /// Account and session locations that no installer action may delete.
    /// The exact ZapFast ProjectDirs paths are resolved from the profile; the
    /// list is shown to the user and checked by contract tests.
    /// </summary>
    public static IReadOnlyList<string> PreservedDirectories(string roamingAppData, string localAppData) =>
    [
        Path.Combine(roamingAppData, "zapfast"),
        Path.Combine(localAppData, "zapfast"),
        Path.Combine(roamingAppData, "fastsapp"),
        Path.Combine(roamingAppData, "fastwhatsapp"),
        Path.Combine(localAppData, "fastsapp"),
        Path.Combine(localAppData, "fastwhatsapp"),
        Path.Combine(localAppData, "WhatBar"),
    ];

    /// <summary>The subset that can contain an actual WhatsApp account profile.</summary>
    public static IReadOnlyList<string> ProfileDirectories(string roamingAppData, string localAppData) =>
    [
        Path.Combine(roamingAppData, "zapfast"),
        Path.Combine(localAppData, "zapfast"),
        Path.Combine(roamingAppData, "fastsapp"),
        Path.Combine(roamingAppData, "fastwhatsapp"),
        Path.Combine(localAppData, "fastsapp"),
        Path.Combine(localAppData, "fastwhatsapp"),
    ];

    public static IReadOnlyList<string> KnownPortableProbePaths(string localAppData) =>
    [
        Path.Combine(localAppData, "Programs", "ZapFast", "zapfast.exe"),
        Path.Combine(localAppData, "ZapFast", "zapfast.exe"),
        Path.Combine(localAppData, "Programs", "zapfast", "zapfast.exe"),
    ];
}
