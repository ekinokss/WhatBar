namespace WhatBar.Installer;

/// <summary>
/// Everything the installer changes or observes. Tests use a synthetic
/// implementation; the real one is <see cref="WindowsInstallerEnvironment"/>.
/// </summary>
public interface IInstallerEnvironment
{
    string LocalAppData { get; }
    string RoamingAppData { get; }
    string StartupFolder { get; }

    IReadOnlyList<PackageInfo> GetPackages();
    IReadOnlyList<ProcessInfo> GetZapFastProcesses();
    IReadOnlyList<UninstallEntry> GetUninstallEntries();
    IReadOnlyList<StartupEntry> GetRunEntries();
    IReadOnlyList<StartupShortcut> GetStartupShortcuts();

    bool FileExists(string path);
    string? ReadAllText(string path);
    void WriteAllText(string path, string text);
    void CopyDirectory(string source, string destination);
    void DeleteDirectory(string path);
    string? GetFileVersion(string path);

    void InstallMsix(string path);
    void UninstallMsix(string packageName);
    void UninstallMsi(string productCode);
    void SetRunValue(string name, string value);
    void DeleteRunValue(string name);
    void DeleteStartupShortcut(string path);
    void OpenStore(string productId);

    string? ReadJournal();
    void WriteJournal(string json);
    void ClearJournal();
    void Log(string message);
}

public static class InstallerPaths
{
    public const string WidBarStoreProductId = "9pkldnm83tp9";
    public const string WhatBarPackageName = "WhatBar.Widget";
    public const string CompatibilityMarkerName = "whatbar-compat.txt";
    public const string StartupValueName = "WhatBar ZapFast";
    public const string StartupArguments = "--whatbar-bridge --start-hidden";

    public static string ZapFastTargetDirectory(string localAppData) =>
        Path.Combine(localAppData, "Programs", "WhatBar", "ZapFast");

    public static string ZapFastExecutable(string localAppData) =>
        Path.Combine(ZapFastTargetDirectory(localAppData), "zapfast.exe");

    public static string CompatibilityMarker(string localAppData) =>
        Path.Combine(ZapFastTargetDirectory(localAppData), CompatibilityMarkerName);

    public static string JournalPath(string localAppData) =>
        Path.Combine(localAppData, "WhatBar", "installer", "journal.json");

    public static string LogPath(string localAppData) =>
        Path.Combine(localAppData, "WhatBar", "installer", "logs", "installer.log");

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
}
