using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WhatBar.Installer;

/// <summary>
/// One-click compatible-backend update flow. It downloads the exact release
/// asset from the approved WhatBar channel, verifies the published digest,
/// extracts it safely, builds a recovery plan from user-selected backup files,
/// and delegates every mutation to the existing installer engine.
/// </summary>
public static class BackendUpdateService
{
    private const string Repository = "ekinokss/WhatBar";

    public sealed record Release(
        string Tag,
        string UpstreamVersion,
        int CompatibilityRevision,
        string Channel,
        string Status,
        string AssetName,
        long AssetSize,
        string AssetSha256,
        string ReleaseUrl,
        IReadOnlyList<string> SupportedWidgetVersions);

    public const string OfficialRepositoryBase = "https://github.com/ekinokss/WhatBar";

    public static string NormalizeRepositoryBase(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps
                && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new ArgumentException(
                "The release base must be HTTPS, or HTTP on a loopback address for qualification.");
        }
        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    public static async Task<Release> GetReleaseAsync(
        string tag,
        Version? installedWidgetVersion,
        string repositoryBase,
        CancellationToken cancellationToken)
    {
        if (tag.Length is 0 or > 100 || tag.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_')))
        {
            throw new ArgumentException("Release tag contains unsupported characters.");
        }
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var url = $"{repositoryBase}/releases/download/{tag}/backend-channel.json";
        var text = await client.GetStringAsync(url, cancellationToken);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1
            || root.GetProperty("product").GetString() != "WhatBar.Backend"
            || root.GetProperty("tag").GetString() != tag)
        {
            throw new InvalidOperationException("The release channel record is not for this WhatBar release.");
        }
        var channel = root.GetProperty("channel").GetString() ?? string.Empty;
        var status = root.GetProperty("status").GetString() ?? string.Empty;
        if (channel is not ("stable" or "prerelease") || status != "active")
        {
            throw new InvalidOperationException("The release is withdrawn or its channel is not approved.");
        }
        var asset = root.GetProperty("asset");
        var record = new Release(
            tag,
            root.GetProperty("upstream_version").GetString() ?? string.Empty,
            root.GetProperty("compatibility_revision").GetInt32(),
            channel,
            status,
            asset.GetProperty("name").GetString() ?? string.Empty,
            asset.GetProperty("size").GetInt64(),
            (asset.GetProperty("sha256").GetString() ?? string.Empty).ToUpperInvariant(),
            root.GetProperty("release_url").GetString() ?? string.Empty,
            root.GetProperty("supported_widget_versions").EnumerateArray()
                .Select(item => item.GetString() ?? string.Empty).ToArray());
        if (installedWidgetVersion is not null
            && !record.SupportedWidgetVersions.Contains(installedWidgetVersion.ToString()))
        {
            throw new InvalidOperationException(
                $"The release does not support the installed WhatBar widget {installedWidgetVersion}.");
        }
        if (!record.AssetName.StartsWith("WhatBar-Backend-", StringComparison.Ordinal)
            || record.AssetSize <= 0
            || record.AssetSha256.Length != 64
            || !record.ReleaseUrl.StartsWith(
                $"https://github.com/{Repository}/releases/tag/", StringComparison.Ordinal)
            || record.ReleaseUrl != $"https://github.com/{Repository}/releases/tag/{tag}")
        {
            throw new InvalidOperationException("The release asset identity or official release URL is invalid.");
        }
        return record;
    }

    public static async Task<string> DownloadAsync(
        Release release,
        string repositoryBase,
        string destinationDirectory,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        var destination = Path.Combine(destinationDirectory, release.AssetName);
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var url = $"{repositoryBase}/releases/download/{release.Tag}/{release.AssetName}";
        await using (var source = await client.GetStreamAsync(url, cancellationToken))
        await using (var target = File.Create(destination))
        {
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                if (release.AssetSize > 0)
                {
                    progress?.Report(Math.Min(1.0, (double)received / release.AssetSize));
                }
            }
        }
        var info = new FileInfo(destination);
        if (info.Length != release.AssetSize)
        {
            throw new InvalidOperationException("The downloaded release size does not match the channel record.");
        }
        string hash;
        await using (var stream = File.OpenRead(destination))
        {
            hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
        }
        if (!hash.Equals(release.AssetSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(destination);
            throw new InvalidOperationException("The downloaded release SHA-256 does not match the channel record.");
        }
        return destination;
    }

    public static string ExtractSafely(string zipPath, string destination)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The release ZIP contains an unsafe path.");
            }
            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
        return destination;
    }

    public static string? CreateRecoveryPlan(
        IInstallerEnvironment environment,
        IReadOnlyList<string> profileDirectories,
        string backupDirectory,
        string destinationDirectory)
    {
        if (profileDirectories.Count == 0) return null;
        var archive = Directory.EnumerateFiles(backupDirectory, "archive.db", SearchOption.AllDirectories)
            .FirstOrDefault();
        var key = Directory.EnumerateFiles(backupDirectory, "credential-key.bin", SearchOption.AllDirectories)
            .FirstOrDefault();
        if (archive is null || key is null)
        {
            throw new InvalidOperationException(
                "The backup folder must contain archive.db and credential-key.bin.");
        }
        Directory.CreateDirectory(destinationDirectory);
        var planPath = Path.Combine(destinationDirectory, "recovery-plan.json");
        var plan = new
        {
            schema = 1,
            operator_verified = true,
            created_utc = DateTimeOffset.UtcNow,
            profile_paths = profileDirectories,
            archive_backup_path = Path.GetFullPath(archive),
            archive_backup_sha256 = HashFile(archive),
            credential_key_backup_path = Path.GetFullPath(key),
            credential_key_backup_sha256 = HashFile(key),
        };
        File.WriteAllText(planPath, JsonSerializer.Serialize(plan, new JsonSerializerOptions
        {
            WriteIndented = true,
        }), Encoding.UTF8);
        return planPath;
    }

    public static string CreateAutomaticRecoveryPlan(
        IInstallerEnvironment environment,
        IReadOnlyList<string> profileDirectories,
        string releaseTag,
        out string backupDirectory)
    {
        var archives = profileDirectories
            .SelectMany(directory => Directory.EnumerateFiles(directory, "archive.db", SearchOption.AllDirectories))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var keys = profileDirectories
            .SelectMany(directory => Directory.EnumerateFiles(directory, "credential-key.bin", SearchOption.AllDirectories))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (archives.Count != 1 || keys.Count != 1)
        {
            throw new InvalidOperationException(
                "The updater found " + archives.Count + " archive.db and " + keys.Count +
                " credential-key.bin files. Copy the right pair to a separate folder and pass --backup-dir PATH.");
        }
        backupDirectory = Path.Combine(
            environment.LocalAppData,
            "WhatBar",
            "backups",
            releaseTag + "-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backupDirectory);
        var archiveBackup = Path.Combine(backupDirectory, "archive.db");
        var keyBackup = Path.Combine(backupDirectory, "credential-key.bin");
        File.Copy(archives[0], archiveBackup, overwrite: false);
        File.Copy(keys[0], keyBackup, overwrite: false);
        return CreateRecoveryPlan(
            environment, profileDirectories, backupDirectory,
            Path.Combine(backupDirectory, "plan"))!;
    }

    public static bool WaitForZapFastExit(
        IInstallerEnvironment environment,
        TimeSpan timeout,
        out string error)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (new InstallationDetector(environment).Detect().ZapFast.Running)
        {
            if (DateTime.UtcNow >= deadline)
            {
                error = "ZapFast is still running. Close it completely and run the update again.";
                return false;
            }
            Thread.Sleep(TimeSpan.FromSeconds(1));
        }
        error = string.Empty;
        return true;
    }

    public static bool Apply(
        IInstallerEnvironment environment,
        string payloadDirectory,
        string version,
        string? recoveryPlan,
        out string message)
    {
        var request = new InstallRequest
        {
            ZapFastOnly = true,
            ZapFastSourceDirectory = payloadDirectory,
            ExpectedZapFastVersion = version,
            RecoveryPlanPath = recoveryPlan,
            Apply = true,
        };
        var state = new InstallationDetector(environment).Detect();
        if (state.ZapFast.Running)
        {
            message = "Close ZapFast completely, then run the update again. The installer never force-closes it.";
            return false;
        }
        var plan = new InstallerPlanner(environment).Plan(request with { Apply = false });
        if (!plan.CanApply)
        {
            message = "Update is blocked: " + string.Join("; ", plan.Blockers);
            return false;
        }
        var ok = new InstallerExecutor(environment).Execute(plan, request);
        message = ok
            ? "Compatible backend update completed."
            : "The update did not complete. Run `WhatBar-Installer.exe recover --resume` to recover the journaled operation.";
        return ok;
    }

    public static bool Restart(IInstallerEnvironment environment, out string message)
    {
        var executable = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        if (!File.Exists(executable))
        {
            message = "The compatible backend executable is missing.";
            return false;
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = executable,
            Arguments = "--whatbar-bridge --start-hidden",
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = true,
        });
        message = "Compatible backend restart requested.";
        return true;
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
