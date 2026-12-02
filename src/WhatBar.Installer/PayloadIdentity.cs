using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WhatBar.Installer;

public sealed record PayloadFile(string Path, long Size, string Sha256);

public sealed record PayloadIdentity(
    string Version,
    string ManifestSha256,
    string TreeSha256,
    IReadOnlyList<PayloadFile> Files);

/// <summary>
/// Validates the complete compatible-backend directory against its signed-in
/// provenance manifest. A caller-supplied checksum alone is never treated as
/// publisher trust.
/// </summary>
public static class PayloadIdentityValidator
{
    public const int CurrentSchema = 1;
    public const string Component = "zapfast";

    public static PayloadIdentity? Validate(
        IInstallerFileSystem fileSystem,
        string directory,
        Version expectedVersion,
        out string error)
    {
        error = string.Empty;
        if (!fileSystem.DirectoryExists(directory))
        {
            error = $"The compatible ZapFast directory does not exist: {directory}";
            return null;
        }
        var manifestPath = Path.Combine(directory, InstallerPaths.PayloadManifestName);
        if (!fileSystem.FileExists(manifestPath))
        {
            error = $"The compatible ZapFast directory has no {InstallerPaths.PayloadManifestName}";
            return null;
        }
        var text = fileSystem.ReadAllText(manifestPath);
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "The compatible ZapFast payload manifest is empty or unreadable";
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (!root.TryGetProperty("schema", out var schema) || !schema.TryGetInt32(out var schemaValue)
                || schemaValue != CurrentSchema)
            {
                error = $"Unsupported payload manifest schema; expected {CurrentSchema}";
                return null;
            }
            if (!root.TryGetProperty("component", out var component)
                || !string.Equals(component.GetString(), Component, StringComparison.OrdinalIgnoreCase))
            {
                error = "The payload manifest is not for the ZapFast component";
                return null;
            }
            if (!root.TryGetProperty("version", out var versionElement)
                || !Version.TryParse(versionElement.GetString(), out var manifestVersion))
            {
                error = "The payload manifest has no valid version";
                return null;
            }
            if (manifestVersion != expectedVersion)
            {
                error = $"Payload version {manifestVersion} does not match the expected version {expectedVersion}";
                return null;
            }
            if (!root.TryGetProperty("files", out var filesElement) || filesElement.ValueKind != JsonValueKind.Array)
            {
                error = "The payload manifest has no file list";
                return null;
            }

            var files = new List<PayloadFile>();
            foreach (var entry in filesElement.EnumerateArray())
            {
                var relative = entry.TryGetProperty("path", out var pathElement) ? pathElement.GetString() : null;
                if (!IsSafeRelativePath(relative))
                {
                    error = $"The payload manifest contains an unsafe path: {relative}";
                    return null;
                }
                if (!entry.TryGetProperty("size", out var sizeElement) || !sizeElement.TryGetInt64(out var size))
                {
                    error = $"The payload manifest has no size for {relative}";
                    return null;
                }
                var hash = entry.TryGetProperty("sha256", out var hashElement) ? hashElement.GetString() : null;
                if (!IsSha256(hash))
                {
                    error = $"The payload manifest has no valid SHA-256 for {relative}";
                    return null;
                }
                if (files.Any(file => file.Path.Equals(relative, StringComparison.OrdinalIgnoreCase)))
                {
                    error = $"The payload manifest lists {relative} more than once";
                    return null;
                }
                files.Add(new PayloadFile(relative!, size, hash!.ToUpperInvariant()));
            }

            if (files.Count == 0 || !files.Any(file => file.Path.Equals("zapfast.exe", StringComparison.OrdinalIgnoreCase)))
            {
                error = "The payload manifest must list zapfast.exe and every payload file";
                return null;
            }

            var actualFiles = fileSystem.EnumerateFiles(directory, recursive: true)
                .Select(path => Path.GetRelativePath(directory, path).Replace('/', '\\'))
                .Where(path => !path.Equals(InstallerPaths.PayloadManifestName, StringComparison.OrdinalIgnoreCase)
                    && !path.Equals(InstallerPaths.CompatibilityMarkerName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var declared = files.Select(file => file.Path.Replace('/', '\\'))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (!actualFiles.SequenceEqual(declared, StringComparer.OrdinalIgnoreCase))
            {
                error = "The payload directory and manifest file lists differ";
                return null;
            }

            foreach (var file in files)
            {
                var absolute = Path.Combine(directory, file.Path.Replace('/', '\\'));
                if (!fileSystem.FileExists(absolute))
                {
                    error = $"The payload file is missing: {file.Path}";
                    return null;
                }
                var actualHash = fileSystem.GetFileSha256(absolute);
                if (!string.Equals(actualHash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"The payload checksum does not match: {file.Path}";
                    return null;
                }
                var actualSize = fileSystem.GetFileSize(absolute);
                if (actualSize != file.Size)
                {
                    error = $"The payload file size does not match: {file.Path}";
                    return null;
                }
            }

            return new PayloadIdentity(
                manifestVersion.ToString(),
                Sha256(Encoding.UTF8.GetBytes(text)),
                TreeHash(files),
                files);
        }
        catch (JsonException)
        {
            error = "The compatible ZapFast payload manifest is not valid JSON";
            return null;
        }
        catch (Exception failure) when (failure is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = "The compatible ZapFast payload could not be validated: " + failure.Message;
            return null;
        }
    }

    public static PayloadIdentity? TryRead(
        IInstallerFileSystem fileSystem,
        string directory,
        out string error)
    {
        error = string.Empty;
        if (!fileSystem.DirectoryExists(directory))
        {
            error = "directory missing";
            return null;
        }
        var manifest = Path.Combine(directory, InstallerPaths.PayloadManifestName);
        if (!fileSystem.FileExists(manifest))
        {
            error = "manifest missing";
            return null;
        }
        var text = fileSystem.ReadAllText(manifest);
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "manifest unreadable";
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(text);
            if (!document.RootElement.TryGetProperty("version", out var versionElement)
                || !Version.TryParse(versionElement.GetString(), out var version))
            {
                error = "manifest version missing";
                return null;
            }
            return Validate(fileSystem, directory, version, out error);
        }
        catch (JsonException)
        {
            error = "manifest invalid";
            return null;
        }
    }

    public static string TreeHash(IEnumerable<PayloadFile> files) =>
        Sha256(Encoding.UTF8.GetBytes(string.Join(
            "\n",
            files.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
                .Select(file => $"{file.Path.Replace('/', '\\').ToLowerInvariant()}\0{file.Size}\0{file.Sha256}"))));

    public static bool IsSafeRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && !Path.IsPathRooted(path)
        && !path.Contains("..", StringComparison.Ordinal)
        && !path.Contains(':', StringComparison.Ordinal)
        && !path.Contains('\0');

    public static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(character => Uri.IsHexDigit(character));

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes));
}
