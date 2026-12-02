using System.Text.Json;

namespace WhatBar.Installer;

public sealed record RecoveryPlan(
    string PlanPath,
    DateTimeOffset CreatedUtc,
    string ArchiveBackupPath,
    string ArchiveBackupSha256,
    string CredentialKeyBackupPath,
    string? CredentialKeyBackupSha256,
    IReadOnlyList<string> ProfilePaths);

/// <summary>
/// Verifies a user-supplied recovery plan before a backend can be upgraded.
/// The installer never exports credentials, copies account data or restores a
/// profile automatically; it verifies that the operator's independent backup
/// exists and matches the declared checksums.
/// </summary>
public static class RecoveryPlanReader
{
    public const int CurrentSchema = 1;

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
                || schemaValue != CurrentSchema)
            {
                error = $"Unsupported recovery plan schema; expected {CurrentSchema}.";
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

            var archivePath = GetString(root, "archive_backup_path");
            var archiveHash = GetString(root, "archive_backup_sha256");
            var keyPath = GetString(root, "credential_key_backup_path");
            var keyHash = GetString(root, "credential_key_backup_sha256");
            if (string.IsNullOrWhiteSpace(archivePath) || !PayloadIdentityValidator.IsSha256(archiveHash))
            {
                error = "The recovery plan must name the archive backup and its SHA-256.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(keyPath))
            {
                error = "The recovery plan must name the credential-key backup.";
                return false;
            }
            if (!PayloadIdentityValidator.IsSha256(keyHash))
            {
                error = "The recovery plan must include the credential-key backup SHA-256.";
                return false;
            }

            var archive = Normalize(archivePath);
            var key = Normalize(keyPath);
            if (!environment.FileExists(archive) || environment.GetFileSize(archive) is null or 0)
            {
                error = "The declared archive backup does not exist or is empty.";
                return false;
            }
            if (!environment.FileExists(key) || environment.GetFileSize(key) is null or 0)
            {
                error = "The declared credential-key backup does not exist or is empty.";
                return false;
            }

            var actualArchiveHash = environment.GetFileSha256(archive);
            if (!string.Equals(actualArchiveHash, archiveHash, StringComparison.OrdinalIgnoreCase))
            {
                error = "The archive backup checksum does not match the recovery plan.";
                return false;
            }
            if (keyHash is not null)
            {
                var actualKeyHash = environment.GetFileSha256(key);
                if (!string.Equals(actualKeyHash, keyHash, StringComparison.OrdinalIgnoreCase))
                {
                    error = "The credential-key backup checksum does not match the recovery plan.";
                    return false;
                }
            }

            var profileRoots = detectedProfileDirectories.Select(Normalize).ToList();
            var backendFolder = Normalize(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData));
            foreach (var profile in profileRoots)
            {
                if (!profiles.Any(path => IsUnderOrEqual(profile, path)))
                {
                    error = $"The recovery plan does not cover the existing profile: {profile}";
                    return false;
                }
            }
            foreach (var path in new[] { archive, key })
            {
                if (profileRoots.Any(profile => IsUnderOrEqual(path, profile))
                    || IsUnderOrEqual(path, backendFolder))
                {
                    error = "Recovery backups must not be stored inside the profile or program folder.";
                    return false;
                }
            }

            plan = new RecoveryPlan(
                Normalize(planPath),
                created,
                archive,
                archiveHash!.ToUpperInvariant(),
                key,
                keyHash?.ToUpperInvariant(),
                profiles);
            return true;
        }
        catch (JsonException)
        {
            error = "The recovery plan is not valid JSON.";
            return false;
        }
        catch (InvalidOperationException)
        {
            error = "The recovery plan has an unexpected JSON shape.";
            return false;
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "The recovery plan contains an invalid path.";
            return false;
        }
    }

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
