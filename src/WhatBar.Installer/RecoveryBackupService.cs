using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace WhatBar.Installer;

/// <summary>
/// Builds the real recovery backup for the pinned ZapFast layout. The archive
/// and session databases live under
/// %LOCALAPPDATA%\paolino\zapfast\data\accounts\&lt;id&gt;, while the archive
/// key lives in Windows Credential Manager. The backup directory is private to
/// the current user, and credential bytes are DPAPI-protected before they touch
/// disk. Secret contents are never written to logs or the plan.
/// </summary>
public static class RecoveryBackupService
{
    private static readonly string[] AccountFiles =
    [
        "archive.db", "archive.db-wal", "archive.db-shm", "archive.db-journal",
        "session.db", "session.db-wal", "session.db-shm", "session.db-journal",
        "settings.json",
    ];

    private static readonly string[] ConfigFiles = ["accounts.json", "settings.json"];

    public sealed record Result(string PlanPath, string BackupDirectory);

    public static Result Prepare(
        IInstallerEnvironment environment,
        IReadOnlyList<string> profileDirectories,
        string releaseTag,
        DateTimeOffset consentRecordedUtc,
        string consentSource)
    {
        if (profileDirectories.Count == 0)
        {
            throw new InvalidOperationException("No ZapFast profile was detected.");
        }
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
        var safeTag = string.Concat(releaseTag.Select(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' ? character : '-'));
        var backupDirectory = Path.Combine(
            InstallerPaths.RecoveryRoot(environment.LocalAppData),
            $"{safeTag}-{stamp}-{Guid.NewGuid().ToString("N")[..8]}");
        CreateRestrictedDirectory(backupDirectory);

        var accounts = new List<object>();
        var accountRecords = new List<AccountRecord>();
        foreach (var stateDirectory in FindAccountStateDirectories(profileDirectories))
        {
            var account = BackupAccount(environment, backupDirectory, stateDirectory);
            accountRecords.Add(account);
            object? credential = account.Credential is null
                ? null
                : new Dictionary<string, object?>
                {
                    ["kind"] = account.Credential.Kind,
                    ["target"] = account.Credential.Target,
                    ["user_name"] = account.Credential.UserName,
                    ["backup_path"] = account.Credential.BackupPath,
                    ["backup_sha256"] = account.Credential.BackupSha256,
                    ["plaintext_sha256"] = account.Credential.PlaintextSha256,
                };
            accounts.Add(new Dictionary<string, object?>
            {
                ["id"] = account.Id,
                ["state_path"] = account.StatePath,
                ["archive_plaintext"] = account.ArchivePlaintext,
                ["archive"] = new Dictionary<string, object?>
                {
                    ["path"] = account.Archive.Path,
                    ["size"] = account.Archive.Size,
                    ["sha256"] = account.Archive.Sha256,
                },
                ["files"] = account.Files.Select(file => new Dictionary<string, object?>
                {
                    ["path"] = file.Path,
                    ["size"] = file.Size,
                    ["sha256"] = file.Sha256,
                }).ToList(),
                ["credential"] = credential,
            });
        }

        var configFiles = new List<object>();
        var configRecords = new List<RecoveryFile>();
        foreach (var config in FindConfigFiles(profileDirectories))
        {
            var destination = Path.Combine(
                backupDirectory, "config", config.RootName, Path.GetFileName(config.Path));
            CopyBackupFile(config.Path, destination);
            var record = RecordFile(destination);
            configRecords.Add(record);
            configFiles.Add(new Dictionary<string, object?>
            {
                ["path"] = record.Path,
                ["size"] = record.Size,
                ["sha256"] = record.Sha256,
            });
        }

        if (accountRecords.Count == 0 && configRecords.Count == 0)
        {
            throw new InvalidOperationException(
                "The ZapFast profile was detected but no archive, session or configuration files were found.");
        }

        var planPath = Path.Combine(backupDirectory, "recovery-plan.json");
        var plan = new Dictionary<string, object?>
        {
            ["schema"] = RecoveryPlanReader.CurrentSchema,
            ["prepared_by"] = "WhatBar update helper",
            ["operator_verified"] = false,
            ["backup_verified"] = false,
            ["created_utc"] = DateTimeOffset.UtcNow,
            ["consent_recorded_utc"] = consentRecordedUtc,
            ["consent_source"] = consentSource,
            ["profile_paths"] = profileDirectories,
            ["accounts"] = accounts,
            ["config_files"] = configFiles,
        };
        WritePlan(planPath, plan);
        VerifyPrepared(environment, accountRecords, configRecords);
        plan["operator_verified"] = true;
        plan["backup_verified"] = true;
        plan["backup_verified_utc"] = DateTimeOffset.UtcNow;
        WritePlan(planPath, plan);
        RestrictFile(planPath);
        return new Result(planPath, backupDirectory);
    }

    private sealed record AccountRecord(
        string Id,
        string StatePath,
        bool ArchivePlaintext,
        RecoveryFile Archive,
        IReadOnlyList<RecoveryFile> Files,
        RecoveryCredential? Credential);

    private static AccountRecord BackupAccount(
        IInstallerEnvironment environment,
        string backupDirectory,
        string stateDirectory)
    {
        var state = Path.GetFullPath(stateDirectory).TrimEnd('\\');
        var id = string.Equals(
            Path.GetFileName(Path.GetDirectoryName(state)),
            "accounts",
            StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(state)
            : "legacy-" + Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(state)))[..8].ToLowerInvariant();
        id = string.Concat(id.Select(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
        var accountDirectory = Path.Combine(backupDirectory, "accounts", id);
        CreateRestrictedDirectory(accountDirectory);

        var archiveSource = Path.Combine(state, "archive.db");
        if (!environment.FileExists(archiveSource))
        {
            throw new InvalidOperationException($"The ZapFast archive is missing: {archiveSource}");
        }
        var archiveDestination = Path.Combine(accountDirectory, "archive.db");
        CopyBackupFile(archiveSource, archiveDestination);
        var plaintext = IsPlaintextArchive(environment, archiveSource);
        var archive = RecordFile(archiveDestination);

        var files = new List<RecoveryFile>();
        foreach (var name in AccountFiles.Where(name => !name.Equals("archive.db", StringComparison.OrdinalIgnoreCase)))
        {
            var source = Path.Combine(state, name);
            if (!environment.FileExists(source))
            {
                continue;
            }
            var destination = Path.Combine(accountDirectory, name);
            CopyBackupFile(source, destination);
            files.Add(RecordFile(destination));
        }

        RecoveryCredential? credential = null;
        if (!plaintext)
        {
            var target = WindowsCredentialStore.TargetForStateDirectory(state);
            var user = WindowsCredentialStore.UserForStateDirectory(state);
            var secret = WindowsCredentialStore.ReadSecret(target);
            try
            {
                if (secret.Length != 32)
                {
                    throw new InvalidOperationException(
                        "The Windows Credential Manager archive key has an invalid length; refusing a backup that cannot restore the archive.");
                }
                var protectedBytes = WindowsCredentialStore.Protect(secret);
                var credentialPath = Path.Combine(accountDirectory, "credential.dpapi");
                WriteRestrictedBytes(credentialPath, protectedBytes);
                var backupHash = Convert.ToHexString(SHA256.HashData(protectedBytes));
                var plaintextHash = Convert.ToHexString(SHA256.HashData(secret));
                credential = new RecoveryCredential(
                    WindowsCredentialStore.CredentialKind,
                    target,
                    user,
                    credentialPath,
                    backupHash,
                    plaintextHash);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }

        return new AccountRecord(id, state, plaintext, archive, files, credential);
    }

    private static IEnumerable<string> FindAccountStateDirectories(IReadOnlyList<string> profileDirectories)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profileDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(profile))
            {
                continue;
            }
            foreach (var archive in Directory.EnumerateFiles(
                         profile, "archive.db", SearchOption.AllDirectories))
            {
                var directory = Path.GetDirectoryName(archive);
                if (directory is not null && seen.Add(Path.GetFullPath(directory)))
                {
                    yield return directory;
                }
            }
        }
    }

    private static IEnumerable<(string RootName, string Path)> FindConfigFiles(
        IReadOnlyList<string> profileDirectories)
    {
        foreach (var profile in profileDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var name in ConfigFiles)
            {
                var path = Path.Combine(profile, name);
                if (File.Exists(path))
                {
                    yield return (RootNameFor(profile), path);
                }
            }
        }
    }

    private static string RootNameFor(string profile)
    {
        var parts = Path.GetFullPath(profile)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Length >= 2
            ? $"{parts[^2]}-{parts[^1]}"
            : "profile";
    }

    private static bool IsPlaintextArchive(IInstallerEnvironment environment, string path)
    {
        var header = new byte[16];
        using var stream = File.OpenRead(path);
        var read = stream.Read(header, 0, header.Length);
        if (read == 0)
        {
            return true;
        }
        return read == header.Length && header.SequenceEqual("SQLite format 3\0"u8.ToArray());
    }

    private static void VerifyPrepared(
        IInstallerEnvironment environment,
        IReadOnlyList<AccountRecord> accounts,
        IReadOnlyList<RecoveryFile> configFiles)
    {
        foreach (var account in accounts)
        {
            VerifyFile(account.Archive);
            foreach (var file in account.Files)
            {
                VerifyFile(file);
            }
            if (account.Credential is not null)
            {
                VerifyFile(new RecoveryFile(
                    account.Credential.BackupPath,
                    account.Credential.BackupSha256,
                    new FileInfo(account.Credential.BackupPath).Length));
                var protectedBytes = File.ReadAllBytes(account.Credential.BackupPath);
                var secret = WindowsCredentialStore.Unprotect(protectedBytes);
                try
                {
                    var actual = Convert.ToHexString(SHA256.HashData(secret));
                    if (!actual.Equals(account.Credential.PlaintextSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("The protected recovery credential did not verify.");
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(secret);
                }
            }
        }
        foreach (var file in configFiles)
        {
            VerifyFile(file);
        }
    }

    private static void VerifyFile(RecoveryFile file)
    {
        if (!File.Exists(file.Path) || new FileInfo(file.Path).Length != file.Size)
        {
            throw new InvalidOperationException("A recovery backup disappeared before verification: " + file.Path);
        }
        using var stream = File.OpenRead(file.Path);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        if (!hash.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("A recovery backup changed during verification: " + file.Path);
        }
    }

    private static RecoveryFile RecordFile(string path)
    {
        using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        return new RecoveryFile(Path.GetFullPath(path), hash, new FileInfo(path).Length);
    }

    private static void CopyBackupFile(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: false);
    }

    private static void WritePlan(string path, object plan) =>
        File.WriteAllText(path, JsonSerializer.Serialize(plan, new JsonSerializerOptions
        {
            WriteIndented = true,
        }), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static void CreateRestrictedDirectory(string path)
    {
        Directory.CreateDirectory(path);
        var identity = WindowsIdentity.GetCurrent().User
            ?? throw new InvalidOperationException("The current Windows user has no security identifier.");
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            identity,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static void RestrictFile(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl,
            AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(security);
    }

    private static void WriteRestrictedBytes(string path, byte[] bytes)
    {
        File.WriteAllBytes(path, bytes);
        RestrictFile(path);
    }
}
