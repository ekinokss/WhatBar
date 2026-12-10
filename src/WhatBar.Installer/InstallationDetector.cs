using System.Security.Cryptography;
using System.Text;

namespace WhatBar.Installer;

/// <summary>
/// Read-only machine inventory. It lists every discovered official,
/// compatibility and portable backend instead of returning the first match,
/// and verifies Windows Installer identity through MSI product information.
/// </summary>
public sealed class InstallationDetector(IInstallerEnvironment environment)
{
    public DetectedState Detect()
    {
        var packages = environment.GetPackages();
        var widbarPackages = packages
            .Where(package => package.IsWidBarHost)
            .OrderByDescending(package => ParseVersion(package.Version))
            .ToList();
        var whatbarPackages = packages
            .Where(package => InstallerPaths.IsWhatBarPackageName(package.Name))
            .OrderByDescending(package => ParseVersion(package.Version))
            .ToList();

        var runs = environment.GetRunEntries();
        var shortcuts = environment.GetStartupShortcuts();
        var inventory = DetectZapFast(runs, shortcuts);
        var profiles = DetectProfiles();
        // Inventory and every journal-derived recovery field must come from the
        // same document. Keeping the raw text avoids a second read that could
        // observe a different journal between detection and planning.
        var journalText = environment.ReadJournal();
        var journal = InstallJournal.ReadStateText(journalText);

        var state = new DetectedState(
            new WidBarState(
                widbarPackages.Count > 0,
                ParseVersion(widbarPackages.FirstOrDefault()?.Version),
                widbarPackages.FirstOrDefault()?.Name),
            new WhatBarState(
                whatbarPackages.Count > 0,
                ParseVersion(whatbarPackages.FirstOrDefault()?.Version),
                whatbarPackages.FirstOrDefault()?.Name,
                whatbarPackages.FirstOrDefault()?.Publisher),
            inventory,
            runs,
            shortcuts,
            journal,
            profiles,
            string.Empty,
            journalText);
        return state with { Fingerprint = ComputeFingerprint(state) };
    }

    public ZapFastInventory DetectZapFast(
        IReadOnlyList<StartupEntry>? runEntries = null,
        IReadOnlyList<StartupShortcut>? shortcuts = null)
    {
        runEntries ??= environment.GetRunEntries();
        shortcuts ??= environment.GetStartupShortcuts();
        var running = environment.GetZapFastProcesses()
            .Where(process => process.Name is "zapfast" or "fastsapp")
            .ToList();
        var runningPaths = running
            .Select(process => TryCanonical(process.Path))
            .Where(path => path is not null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var targetDirectory = PathSafety.Canonical(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData));
        var targetExe = PathSafety.Canonical(InstallerPaths.ZapFastExecutable(environment.LocalAppData));
        var marker = InstallerPaths.CompatibilityMarker(environment.LocalAppData);

        var compatibility = new List<ZapFastInstallation>();
        var officialFolders = new List<string>();
        var unverified = new List<ZapFastInstallation>();
        var official = new List<ZapFastInstallation>();
        foreach (var entry in environment.GetUninstallEntries()
                     .Where(entry => LooksLikeZapFast(entry.DisplayName)))
        {
            if (!entry.WindowsInstaller || !InstallerPaths.IsProductCode(entry.ProductCode))
            {
                unverified.Add(new ZapFastInstallation(
                    ZapFastKind.UnverifiedMsi,
                    ParseVersion(entry.DisplayVersion),
                    TryCanonical(entry.InstallLocation is null ? null : Path.Combine(entry.InstallLocation, "zapfast.exe")),
                    entry.InstallLocation,
                    entry.ProductCode,
                    entry.Publisher,
                    running.Count > 0,
                    Identity: $"unverified:{entry.Source}:{entry.DisplayName}"));
                continue;
            }
            var info = environment.GetMsiProductInfo(entry.ProductCode!);
            var folder = TryCanonical(entry.InstallLocation)
                ?? TryCanonical(info?.InstallLocation)
                ?? TryInstallFolderFromRunning(runningPaths)
                ?? TryOfficialInstallFolder(info?.ProductName);
            if (info is null || folder is null || !LooksLikeZapFast(info.ProductName))
            {
                unverified.Add(new ZapFastInstallation(
                    ZapFastKind.UnverifiedMsi,
                    ParseVersion(entry.DisplayVersion),
                    folder is null ? null : Path.Combine(folder, "zapfast.exe"),
                    folder,
                    entry.ProductCode,
                    entry.Publisher,
                    running.Count > 0,
                    Identity: $"unverified-msi:{entry.ProductCode}"));
                continue;
            }
            officialFolders.Add(folder);
            var exe = Path.Combine(folder, "zapfast.exe");
            if (!environment.FileExists(exe))
            {
                exe = runningPaths.FirstOrDefault(path => PathSafety.IsUnderOrEqual(path, folder)) ?? exe;
            }
            var version = ParseVersion(info.Version) ?? ParseVersion(entry.DisplayVersion);
            official.Add(new ZapFastInstallation(
                ZapFastKind.OfficialMsi,
                version,
                exe,
                folder,
                entry.ProductCode,
                string.IsNullOrWhiteSpace(info.Publisher) ? entry.Publisher : info.Publisher,
                runningPaths.Any(path => StartupInventory.SamePath(path, exe)),
                Identity: $"msi:{entry.ProductCode}:{NormalizeVersion(version)}"));
        }
        official = official
            .GroupBy(item => $"{item.ProductCode}|{item.InstallFolder}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        if (environment.FileExists(marker) && environment.FileExists(targetExe))
        {
            var payload = PayloadIdentityValidator.TryRead(environment, targetDirectory, out _);
            compatibility.Add(new ZapFastInstallation(
                ZapFastKind.Compatibility,
                ParseVersion(environment.GetFileVersion(targetExe)),
                targetExe,
                targetDirectory,
                null,
                null,
                runningPaths.Any(path => StartupInventory.SamePath(path, targetExe)),
                PayloadTreeHash: payload?.TreeSha256,
                Identity: payload is null ? "compat:unverified" : $"compat:{payload.TreeSha256}"));
        }

        var portablePaths = new List<string>();
        foreach (var path in runningPaths.Concat(KnownPortableCandidates(runEntries, shortcuts)))
        {
            if (string.IsNullOrWhiteSpace(path) || !environment.FileExists(path))
            {
                continue;
            }
            if (StartupInventory.SamePath(path, targetExe)
                || officialFolders.Any(folder => PathSafety.IsUnderOrEqual(path, folder)))
            {
                continue;
            }
            portablePaths.Add(path);
        }
        var portable = portablePaths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => new ZapFastInstallation(
                ZapFastKind.Portable,
                ParseVersion(environment.GetFileVersion(path)),
                path,
                Path.GetDirectoryName(path),
                null,
                null,
                runningPaths.Any(runningPath => StartupInventory.SamePath(runningPath, path)),
                PortableExecutablePath: path,
                Identity: $"portable:{path}"))
            .ToList();

        return new ZapFastInventory(
            official,
            compatibility,
            portable,
            unverified.GroupBy(item => item.Identity, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToList(),
            running);
    }

    public IReadOnlyList<string> DetectProfiles()
    {
        var profiles = new List<string>();
        foreach (var directory in InstallerPaths.ProfileDirectories(environment.RoamingAppData, environment.LocalAppData))
        {
            if (!environment.DirectoryExists(directory))
            {
                continue;
            }
            try
            {
                if (environment.EnumerateFiles(directory, recursive: true).Count > 0)
                {
                    profiles.Add(PathSafety.Canonical(directory));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // An unreadable or reparse-point profile is still an existing
                // profile and must not bypass the recovery gate.
                profiles.Add(PathSafety.Canonical(directory));
            }
        }
        return profiles;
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

    private IEnumerable<string> KnownPortableCandidates(
        IReadOnlyList<StartupEntry> runEntries,
        IReadOnlyList<StartupShortcut> shortcuts)
    {
        foreach (var path in InstallerPaths.KnownPortableProbePaths(environment.LocalAppData))
        {
            yield return path;
        }
        foreach (var entry in runEntries.Where(StartupInventory.TargetsZapFast))
        {
            if (!string.IsNullOrWhiteSpace(entry.TargetPath))
            {
                yield return entry.TargetPath;
            }
        }
        foreach (var shortcut in shortcuts.Where(StartupInventory.TargetsZapFast))
        {
            if (!string.IsNullOrWhiteSpace(shortcut.TargetPath))
            {
                yield return shortcut.TargetPath;
            }
        }
    }

    private string? TryInstallFolderFromRunning(IEnumerable<string> runningPaths)
    {
        var path = runningPaths.FirstOrDefault();
        return path is null ? null : Path.GetDirectoryName(path);
    }

    /// <summary>
    /// Some official Windows Installer packages leave the ARP InstallLocation
    /// empty or unformatted. When the product identity is trustworthy, fall
    /// back to the conventional machine-wide install folders rather than
    /// downgrading a real installation to "unverified".
    /// </summary>
    private string? TryOfficialInstallFolder(string? productName)
    {
        if (!LooksLikeZapFast(productName))
        {
            return null;
        }
        foreach (var root in environment.ProgramFilesRoots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
            {
                continue;
            }
            foreach (var name in new[] { "ZapFast", "FastSapp", "FastWhatsApp" })
            {
                var folder = Path.Combine(root, name);
                if (environment.FileExists(Path.Combine(folder, "zapfast.exe")))
                {
                    return TryCanonical(folder);
                }
            }
        }
        return null;
    }

    private static bool LooksLikeZapFast(string? text) =>
        !string.IsNullOrWhiteSpace(text)
        && (text.Contains("ZapFast", StringComparison.OrdinalIgnoreCase)
            || text.Contains("fastsapp", StringComparison.OrdinalIgnoreCase));

    private static string? TryCanonical(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }
        if (!Path.IsPathRooted(path))
        {
            return null;
        }
        try
        {
            return PathSafety.Canonical(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string NormalizeVersion(Version? version) => version?.ToString() ?? string.Empty;

    private static string ComputeFingerprint(DetectedState state)
    {
        var builder = new StringBuilder();
        foreach (var package in state.WhatBar.Installed ? new[] { state.WhatBar } : [])
        {
            builder.Append("whatbar|").Append(package.Version).Append('|').Append(package.Publisher).Append('\n');
        }
        foreach (var installation in state.ZapFast.Official
                     .Concat(state.ZapFast.Compatibility)
                     .Concat(state.ZapFast.Portable)
                     .Concat(state.ZapFast.Unverified)
                     .OrderBy(item => item.Identity, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append("zapfast|").Append(installation.Kind).Append('|')
                .Append(installation.Version).Append('|')
                .Append(installation.ExecutablePath).Append('|')
                .Append(installation.ProductCode).Append('|')
                .Append(installation.Identity).Append('\n');
        }
        foreach (var process in state.ZapFast.RunningProcesses
                     .OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append("process|").Append(process.Name).Append('|').Append(process.Path).Append('\n');
        }
        foreach (var entry in state.RunEntries.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append("run|").Append(entry.Name).Append('|').Append(entry.Command).Append('\n');
        }
        foreach (var shortcut in state.StartupShortcuts.OrderBy(item => item.Path, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append("shortcut|").Append(shortcut.Path).Append('|')
                .Append(shortcut.TargetPath).Append('|').Append(shortcut.Arguments).Append('\n');
        }
        foreach (var profile in state.ProfileDirectories.OrderBy(item => item, StringComparer.OrdinalIgnoreCase))
        {
            builder.Append("profile|").Append(profile).Append('\n');
        }
        if (state.Journal is { } journal)
        {
            builder.Append("journal|").Append(journal.Schema).Append('|').Append(journal.Status).Append('|')
                .Append(journal.OperationId).Append('|').Append(journal.Operation).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }
}
