using System.Security.Cryptography;
using System.Text.Json;

namespace WhatBar.Installer;

public sealed record RecoveryFile(string Path, string Sha256, long Size);

public sealed record RecoveryCredential(
    string Kind,
    string Target,
    string UserName,
    string BackupPath,
    string BackupSha256,
    string PlaintextSha256);

public sealed record RecoveryAccount(
    string Id,
    string StatePath,
    bool ArchivePlaintext,
    RecoveryFile Archive,
    IReadOnlyList<RecoveryFile> Files,
    RecoveryCredential? Credential);

public sealed record RecoveryPlan(
    string PlanPath,
    int Schema,
    DateTimeOffset CreatedUtc,
    string ArchiveBackupPath,
    string ArchiveBackupSha256,
    string? CredentialKeyBackupPath,
    string? CredentialKeyBackupSha256,
    IReadOnlyList<string> ProfilePaths,
    IReadOnlyList<RecoveryAccount> Accounts,
    IReadOnlyList<RecoveryFile> ConfigFiles,
    string PlanSha256);

/// <summary>
/// Verifies a user-supplied recovery plan before a backend can be upgraded.
/// The updater creates the plan and its backups; the installer verifies that
/// every declared archive, session file and Windows Credential Manager secret
/// still exists and matches its checksum. The installer never exports or logs
/// the secret itself.
/// </summary>
public static class RecoveryPlanReader
{
    public const int CurrentSchema = 2;
    public const int LegacySchema = 1;

    public static bool TryLoad(
        IInstallerEnvironment environment,
        string? planPath,
        IReadOnlyList<string> detectedProfileDirectories,
        out RecoveryPlan? plan,
        out string error)
    {
        plan = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(planPath))
        {
            error = "An existing WhatsApp profile requires an explicit recovery plan (--recovery-plan).";
            return false;
        }
        if (!environment.FileExists(planPath))
        {
            error = $"The recovery plan was not found: {planPath}";
            return false;
        }
        var text = environment.ReadAllText(planPath);
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "The recovery plan is empty or unreadable.";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (!root.TryGetProperty("schema", out var schema) || !schema.TryGetInt32(out var schemaValue)
                || schemaValue is not (LegacySchema or CurrentSchema))
            {
                error = $"Unsupported recovery plan schema; expected {LegacySchema} or {CurrentSchema}.";
                return false;
            }
            if (!root.TryGetProperty("operator_verified", out var verified)
                || verified.ValueKind != JsonValueKind.True)
            {
                error = "The recovery plan is not marked operator_verified.";
                return false;
            }
            if (!root.TryGetProperty("created_utc", out var createdElement)
                || !DateTimeOffset.TryParse(createdElement.GetString(), out var created))
            {
                error = "The recovery plan has no valid created_utc.";
                return false;
            }
            if (!root.TryGetProperty("profile_paths", out var profilesElement)
                || profilesElement.ValueKind != JsonValueKind.Array)
            {
                error = "The recovery plan has no profile_paths.";
                return false;
            }
            var profiles = profilesElement.EnumerateArray()
                .Select(element => element.GetString())
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => Normalize(path!))
                .ToList();
            if (profiles.Count == 0)
            {
                error = "The recovery plan has no profile paths.";
                return false;
            }
            var profileRoots = detectedProfileDirectories.Select(Normalize).ToList();
            foreach (var profile in profileRoots)
            {
                if (!profiles.Any(path => IsUnderOrEqual(profile, path)))
                {
                    error = $"The recovery plan does not cover the existing profile: {profile}";
                    return false;
                }
            }

            var planPathFull = Normalize(planPath);
            var planBytes = environment.ReadAllBytes(planPath)
                ?? throw new InvalidOperationException("The recovery plan could not be read as bytes.");
            var planSha = Convert.ToHexString(SHA256.HashData(planBytes));
            var backendFolder = Normalize(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData));
            plan = schemaValue == LegacySchema
                ? LoadLegacy(root, planPathFull, created, profiles, profileRoots, backendFolder, planSha, environment, out error)
                : LoadCurrent(root, planPathFull, created, profiles, profileRoots, backendFolder, planSha, environment, out error);
            return plan is not null;
        }
        catch (JsonException)
        {
            error = "The recovery plan is not valid JSON.";
            return false;
        }
        catch (InvalidOperationException error2)
        {
            error = "The recovery plan has an unexpected JSON shape: " + error2.Message;
            return false;
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "The recovery plan contains an invalid path.";
            return false;
        }
    }

    private static RecoveryPlan? LoadLegacy(
        JsonElement root,
        string planPath,
        DateTimeOffset created,
        IReadOnlyList<string> profiles,
        IReadOnlyList<string> profileRoots,
        string backendFolder,
        string planSha,
        IInstallerEnvironment environment,
        out string error)
    {
        error = string.Empty;
        var archivePath = GetString(root, "archive_backup_path");
        var archiveHash = GetString(root, "archive_backup_sha256");
        var keyPath = GetString(root, "credential_key_backup_path");
        var keyHash = GetString(root, "credential_key_backup_sha256");
        if (string.IsNullOrWhiteSpace(archivePath) || !PayloadIdentityValidator.IsSha256(archiveHash))
        {
            error = "The recovery plan must name the archive backup and its SHA-256.";
            return null;
        }
        if (string.IsNullOrWhiteSpace(keyPath))
        {
            error = "The recovery plan must name the credential-key backup.";
            return null;
        }
        if (!PayloadIdentityValidator.IsSha256(keyHash))
        {
            error = "The recovery plan must include the credential-key backup SHA-256.";
            return null;
        }
        var archive = Normalize(archivePath);
        var key = Normalize(keyPath);
        if (!VerifyFile(environment, archive, archiveHash, null, out error)
            || !VerifyFile(environment, key, keyHash, null, out error))
        {
            return null;
        }
        if (BackupInsideProfileOrProgram(archive, profileRoots, backendFolder)
            || BackupInsideProfileOrProgram(key, profileRoots, backendFolder))
        {
            error = "Recovery backups must not be stored inside the profile or program folder.";
            return null;
        }
        var archiveFile = new RecoveryFile(
            archive, archiveHash!.ToUpperInvariant(), environment.GetFileSize(archive) ?? 0);
        return new RecoveryPlan(
            planPath, LegacySchema, created, archive, archiveHash!.ToUpperInvariant(),
            key, keyHash!.ToUpperInvariant(), profiles, [], [], planSha);
    }

    private static RecoveryPlan? LoadCurrent(
        JsonElement root,
        string planPath,
        DateTimeOffset created,
        IReadOnlyList<string> profiles,
        IReadOnlyList<string> profileRoots,
        string backendFolder,
        string planSha,
        IInstallerEnvironment environment,
        out string error)
    {
        error = string.Empty;
        if (!root.TryGetProperty("backup_verified", out var verified)
            || verified.ValueKind != JsonValueKind.True)
        {
            error = "The recovery plan backups are not marked verified.";
            return null;
        }
        if (!root.TryGetProperty("consent_recorded_utc", out var consentElement)
            || !DateTimeOffset.TryParse(consentElement.GetString(), out _))
        {
            error = "The recovery plan has no recorded user consent.";
            return null;
        }
        if (!root.TryGetProperty("accounts", out var accountsElement)
            || accountsElement.ValueKind != JsonValueKind.Array)
        {
            error = "The recovery plan has no account backups.";
            return null;
        }
        var accounts = new List<RecoveryAccount>();
        foreach (var accountElement in accountsElement.EnumerateArray())
        {
            var id = GetString(accountElement, "id") ?? string.Empty;
            var statePath = GetString(accountElement, "state_path");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(statePath))
            {
                error = "A recovery account is missing its id or state path.";
                return null;
            }
            var state = Normalize(statePath);
            if (!profileRoots.Any(profile => IsUnderOrEqual(state, profile)))
            {
                error = $"The recovery account is outside the detected profile: {state}";
                return null;
            }
            if (!environment.DirectoryExists(state))
            {
                error = $"The recovery account state directory is missing: {state}";
                return null;
            }
            if (!accountElement.TryGetProperty("archive", out var archiveElement)
                || archiveElement.ValueKind != JsonValueKind.Object)
            {
                error = "A recovery account is missing its archive backup.";
                return null;
            }
            var archive = ReadFile(archiveElement, environment, out error);
            if (archive is null)
            {
                return null;
            }
            var plaintext = accountElement.TryGetProperty("archive_plaintext", out var plaintextElement)
                && plaintextElement.ValueKind == JsonValueKind.True;
            var files = new List<RecoveryFile>();
            if (accountElement.TryGetProperty("files", out var filesElement)
                && filesElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var fileElement in filesElement.EnumerateArray())
                {
                    var file = ReadFile(fileElement, environment, out error);
                    if (file is null)
                    {
                        return null;
                    }
                    files.Add(file);
                }
            }
            RecoveryCredential? credential = null;
            if (!plaintext)
            {
                if (!accountElement.TryGetProperty("credential", out var credentialElement)
                    || credentialElement.ValueKind != JsonValueKind.Object)
                {
                    error = "An encrypted archive has no Windows Credential Manager backup.";
                    return null;
                }
                var kind = GetString(credentialElement, "kind");
                var target = GetString(credentialElement, "target");
                var userName = GetString(credentialElement, "user_name");
                var backupPath = GetString(credentialElement, "backup_path");
                var backupSha = GetString(credentialElement, "backup_sha256");
                var plaintextSha = GetString(credentialElement, "plaintext_sha256");
                if (kind != WindowsCredentialStore.CredentialKind
                    || string.IsNullOrWhiteSpace(target)
                    || string.IsNullOrWhiteSpace(userName)
                    || string.IsNullOrWhiteSpace(backupPath)
                    || !PayloadIdentityValidator.IsSha256(backupSha)
                    || !PayloadIdentityValidator.IsSha256(plaintextSha))
                {
                    error = "The credential backup is incomplete or uses an unsupported store.";
                    return null;
                }
                var backup = Normalize(backupPath);
                var expectedTarget = WindowsCredentialStore.TargetForStateDirectory(state);
                var expectedUser = WindowsCredentialStore.UserForStateDirectory(state);
                if (!target.Equals(expectedTarget, StringComparison.Ordinal)
                    || !userName.Equals(expectedUser, StringComparison.Ordinal))
                {
                    error = "The credential backup does not match the archive's Credential Manager identity.";
                    return null;
                }
                if (!VerifyFile(environment, backup, backupSha, null, out error))
                {
                    return null;
                }
                var protectedBytes = environment.ReadAllBytes(backup)
                    ?? throw new InvalidOperationException("The credential backup could not be read.");
                byte[] secret;
                try
                {
                    secret = WindowsCredentialStore.Unprotect(protectedBytes);
                }
                catch (Exception failure) when (failure is System.ComponentModel.Win32Exception or CryptographicException)
                {
                    error = "The credential backup cannot be decrypted for this Windows user: " + failure.Message;
                    return null;
                }
                try
                {
                    var actual = Convert.ToHexString(SHA256.HashData(secret));
                    if (!actual.Equals(plaintextSha, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "The credential backup does not contain the declared archive key.";
                        return null;
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(secret);
                }
                credential = new RecoveryCredential(
                    kind!, target, userName, backup, backupSha!.ToUpperInvariant(),
                    plaintextSha!.ToUpperInvariant());
            }
            accounts.Add(new RecoveryAccount(id, state, plaintext, archive, files, credential));
        }

        var configFiles = new List<RecoveryFile>();
        if (root.TryGetProperty("config_files", out var configElement)
            && configElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var fileElement in configElement.EnumerateArray())
            {
                var file = ReadFile(fileElement, environment, out error);
                if (file is null)
                {
                    return null;
                }
                configFiles.Add(file);
            }
        }
        if (accounts.Count == 0 && configFiles.Count == 0)
        {
            error = "The recovery plan contains no backup files.";
            return null;
        }
        var allFiles = accounts.Select(account => account.Archive)
            .Concat(accounts.SelectMany(account => account.Files))
            .Concat(accounts.Where(account => account.Credential is not null)
                .Select(account => new RecoveryFile(
                    account.Credential!.BackupPath, account.Credential.BackupSha256,
                    environment.GetFileSize(account.Credential.BackupPath) ?? 0)))
            .Concat(configFiles)
            .ToList();
        if (allFiles.Any(file => BackupInsideProfileOrProgram(file.Path, profileRoots, backendFolder)))
        {
            error = "Recovery backups must not be stored inside the profile or program folder.";
            return null;
        }
        var first = accounts.FirstOrDefault();
        return new RecoveryPlan(
            planPath, CurrentSchema, created,
            first?.Archive.Path ?? string.Empty,
            first?.Archive.Sha256 ?? string.Empty,
            first?.Credential?.BackupPath,
            first?.Credential?.BackupSha256,
            profiles, accounts, configFiles, planSha);
    }

    private static RecoveryFile? ReadFile(
        JsonElement element,
        IInstallerEnvironment environment,
        out string error)
    {
        error = string.Empty;
        var path = GetString(element, "path");
        var sha = GetString(element, "sha256");
        var size = element.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var value)
            ? value
            : -1;
        if (string.IsNullOrWhiteSpace(path) || !PayloadIdentityValidator.IsSha256(sha) || size < 0)
        {
            error = "A recovery backup entry is missing its path, size or SHA-256.";
            return null;
        }
        var normalized = Normalize(path);
        if (!VerifyFile(environment, normalized, sha, size, out error))
        {
            return null;
        }
        return new RecoveryFile(normalized, sha!.ToUpperInvariant(), size);
    }

    private static bool VerifyFile(
        IInstallerEnvironment environment,
        string path,
        string? expectedSha,
        long? expectedSize,
        out string error)
    {
        error = string.Empty;
        if (!environment.FileExists(path))
        {
            error = $"The declared recovery backup does not exist: {path}";
            return false;
        }
        var actualSize = environment.GetFileSize(path);
        if (actualSize is null)
        {
            error = $"The declared recovery backup is unreadable: {path}";
            return false;
        }
        if (expectedSize is { } size && actualSize != size)
        {
            error = $"The recovery backup size does not match the plan: {path}";
            return false;
        }
        var actual = environment.GetFileSha256(path);
        if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
        {
            error = $"The recovery backup checksum does not match the plan: {path}";
            return false;
        }
        return true;
    }

    private static bool BackupInsideProfileOrProgram(
        string path,
        IReadOnlyList<string> profileRoots,
        string backendFolder) =>
        profileRoots.Any(profile => IsUnderOrEqual(path, profile))
        || IsUnderOrEqual(path, backendFolder);

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd('\\', '/');

    private static bool IsUnderOrEqual(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
}
