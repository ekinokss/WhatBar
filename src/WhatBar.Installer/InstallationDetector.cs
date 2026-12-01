namespace WhatBar.Installer;

/// <summary>
/// Read-only view of the machine. It never trusts a package name alone for
/// WidBar and never resolves an official ZapFast UpgradeCode for reuse.
/// </summary>
public sealed class InstallationDetector(IInstallerEnvironment environment)
{
    public DetectedState Detect()
    {
        var packages = environment.GetPackages();
        var widbar = packages.FirstOrDefault(package => package.IsWidBarHost);
        var whatbar = packages.FirstOrDefault(package =>
            string.Equals(package.Name, InstallerPaths.WhatBarPackageName, StringComparison.OrdinalIgnoreCase));

        return new DetectedState(
            new WidBarState(
                widbar is not null,
                ParseVersion(widbar?.Version),
                widbar?.Name),
            new WhatBarState(
                whatbar is not null,
                ParseVersion(whatbar?.Version),
                whatbar?.Name,
                whatbar?.Publisher),
            DetectZapFast(),
            environment.GetRunEntries(),
            environment.GetStartupShortcuts(),
            InstallJournal.ReadState(environment));
    }

    public ZapFastInstallation DetectZapFast()
    {
        var running = environment.GetZapFastProcesses()
            .Where(process => process.Name is "zapfast" or "fastsapp")
            .ToList();
        var runningPaths = running
            .Select(process => process.Path)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Cast<string>()
            .ToList();
        var targetDirectory = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var targetExe = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        var marker = InstallerPaths.CompatibilityMarker(environment.LocalAppData);

        if (environment.FileExists(marker) && environment.FileExists(targetExe))
        {
            var foreign = FindPortable(runningPaths, targetDirectory);
            return new ZapFastInstallation(
                ZapFastKind.Compatibility,
                ParseVersion(environment.GetFileVersion(targetExe)),
                targetExe,
                targetDirectory,
                null,
                running.Count > 0,
                foreign);
        }

        var official = environment.GetUninstallEntries()
            .Where(entry => entry.DisplayName.Contains("ZapFast", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(entry => !string.IsNullOrWhiteSpace(entry.ProductCode));
        if (official is not null)
        {
            var folder = string.IsNullOrWhiteSpace(official.InstallLocation)
                ? TryInstallFolderFromRunEntries() ?? Path.Combine(environment.LocalAppData, "Programs", "ZapFast")
                : official.InstallLocation;
            var officialExe = Path.Combine(folder, "zapfast.exe");
            var exe = environment.FileExists(officialExe)
                ? officialExe
                : runningPaths.FirstOrDefault() ?? officialExe;
            var foreign = FindPortable(runningPaths, folder);
            return new ZapFastInstallation(
                ZapFastKind.OfficialMsi,
                ParseVersion(official.DisplayVersion),
                exe,
                folder,
                official.ProductCode,
                running.Count > 0,
                foreign);
        }

        var portable = FindPortable(runningPaths, null);
        if (portable is not null)
        {
            return new ZapFastInstallation(
                ZapFastKind.Portable,
                ParseVersion(environment.GetFileVersion(portable)),
                portable,
                Path.GetDirectoryName(portable),
                null,
                running.Count > 0,
                portable);
        }

        return new ZapFastInstallation(ZapFastKind.None, null, null, null, null, running.Count > 0);
    }

    /// <summary>
    /// A copy outside the official or compatibility program folder. A running
    /// portable copy is enough to refuse installation even when an MSI is also
    /// registered: starting both would compete for one session.
    /// </summary>
    private string? FindPortable(IEnumerable<string> runningPaths, string? officialFolder)
    {
        var candidates = runningPaths.ToList();
        var conventional = Path.Combine(environment.LocalAppData, "Programs", "ZapFast", "zapfast.exe");
        candidates.Add(conventional);
        foreach (var path in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !environment.FileExists(path))
            {
                continue;
            }
            if (officialFolder is not null && IsUnder(path, officialFolder))
            {
                continue;
            }
            var directory = Path.GetDirectoryName(path);
            if (directory is null)
            {
                continue;
            }
            if (environment.FileExists(Path.Combine(directory, "zapfast-portable.txt"))
                || environment.FileExists(Path.Combine(directory, "zapfast-installer.txt"))
                || !IsUnder(path, InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)))
            {
                return path;
            }
        }
        return null;
    }

    private static bool IsUnder(string path, string? folder) =>
        folder is not null
        && path.StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private string? TryInstallFolderFromRunEntries()
    {
        foreach (var entry in environment.GetRunEntries())
        {
            if (!string.IsNullOrWhiteSpace(entry.TargetPath)
                && entry.TargetPath.EndsWith("zapfast.exe", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetDirectoryName(entry.TargetPath);
            }
        }
        return null;
    }

    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var numeric = new string(text.TakeWhile(character =>
            char.IsDigit(character) || character == '.').ToArray());
        return Version.TryParse(numeric, out var version) ? version : null;
    }
}
