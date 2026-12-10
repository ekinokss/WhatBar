using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sigstore.Verification;

namespace WhatBar.Installer;

/// <summary>
/// One-click compatible-backend update flow. The release body and attached
/// channel record must agree, the GitHub release metadata must name the exact
/// asset and digest, the ZIP must match its declared size and SHA-256, and a
/// GitHub build attestation must verify before the existing installer engine is
/// allowed to run.
/// </summary>
public static class BackendUpdateService
{
    public const string OfficialRepositoryBase = "https://github.com/ekinokss/WhatBar";
    public const string OfficialApiBase = "https://api.github.com/repos/ekinokss/WhatBar";

    /// <summary>
    /// GitHub rejects anonymous REST requests that do not identify a client.
    /// Every production HTTP client must send this exact persistent value.
    /// </summary>
    public const string HttpUserAgent = "WhatBar-Installer/1.0";

    /// <summary>
    /// GitHub's Actions OIDC subject includes immutable owner and repository
    /// identifiers, for example
    /// <c>repo:ekinokss@63476529/WhatBar@1479096452:ref:refs/heads/main</c>.
    /// The regex pins the owner, repository and trusted ref.
    /// </summary>
    public const string AttestationSubjectPattern =
        "^repo:ekinokss@\\d+/WhatBar@\\d+:ref:refs/heads/main$";

    /// <summary>The exact backend publication workflow and ref recorded in the Fulcio SAN.</summary>
    public const string AttestationWorkflowIdentity =
        "https://github.com/ekinokss/WhatBar/.github/workflows/backend-release-publish.yml@refs/heads/main";

    /// <summary>
    /// Qualification hosts and attestation bypasses are compiled only into
    /// explicit qualification builds. Distributed production executables have
    /// no command-line or environment switch that can disable verification.
    /// </summary>
    public static bool QualificationBuild
    {
        get
        {
#if WHATBAR_QUALIFICATION
            return true;
#else
            return false;
#endif
        }
    }

    private static bool qualificationForTests;

    internal static void EnableQualificationForTests() => qualificationForTests = true;

    public static bool QualificationAllowed => QualificationBuild || qualificationForTests;

    private static void RequireQualification(bool qualification)
    {
        if (qualification && !QualificationAllowed)
        {
            throw new InvalidOperationException(
                "Qualification release hosts and attestation bypasses are not available in this build.");
        }
    }
    public const long MaxAssetBytes = 256L * 1024 * 1024;
    public const long MaxExtractedBytes = 2L * 1024 * 1024 * 1024;
    public const int MaxArchiveEntries = 20_000;
    public const int MaxEntryBytes = 512 * 1024 * 1024;
    public const int MaxJsonBytes = 4 * 1024 * 1024;
    private const string Repository = "ekinokss/WhatBar";
    private const string BlockStart = "<!-- whatbar-channel";
    private const string BlockEnd = "-->";

    public sealed record Release(
        string Tag,
        string UpstreamVersion,
        int CompatibilityRevision,
        string Channel,
        string Status,
        string AssetName,
        long AssetSize,
        string AssetSha256,
        string? GitHubAssetDigest,
        string ReleaseUrl,
        IReadOnlyList<string> SupportedWidgetVersions,
        string AttestationStatus,
        string BodyRecordJson,
        string AttachedRecordJson);

    public sealed record InstallContext(
        string RepositoryBase,
        string ApiBase,
        bool Qualification);

    public static string NormalizeRepositoryBase(string value, bool qualification)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("The release host is not an absolute URL.");
        }
        var normalized = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        if (string.Equals(normalized, OfficialRepositoryBase, StringComparison.OrdinalIgnoreCase))
        {
            return OfficialRepositoryBase;
        }
        if (!qualification || !uri.IsLoopback)
        {
            throw new ArgumentException(
                "Production downloads are restricted to the official WhatBar repository.");
        }
        RequireQualification(qualification);
        if (uri.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("A qualification release host must use HTTP or HTTPS.");
        }
        return normalized;
    }

    public static string NormalizeApiBase(string value, bool qualification)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("The API host is not an absolute URL.");
        }
        var normalized = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        if (string.Equals(normalized, OfficialApiBase, StringComparison.OrdinalIgnoreCase))
        {
            return OfficialApiBase;
        }
        if (!qualification || !uri.IsLoopback
            || uri.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException(
                "Production metadata is restricted to the official WhatBar GitHub API.");
        }
        RequireQualification(qualification);
        return normalized;
    }

    public static async Task<Release> GetReleaseAsync(
        string tag,
        Version? installedWidgetVersion,
        Version? installedVersion,
        int installedRevision,
        string repositoryBase,
        string apiBase,
        bool qualification,
        CancellationToken cancellationToken)
    {
        RequireQualification(qualification);
        if (tag.Length is 0 or > 100 || tag.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_')))
        {
            throw new ArgumentException("Release tag contains unsupported characters.");
        }
        if (installedWidgetVersion is null && !qualification)
        {
            throw new InvalidOperationException(
                "The WhatBar Store package could not be identified; refusing an update whose widget compatibility cannot be checked.");
        }

        var attached = await FetchTextAsync(
            $"{repositoryBase}/releases/download/{tag}/backend-channel.json",
            repositoryBase, apiBase, qualification, MaxJsonBytes,
            "The attached release channel record", cancellationToken);
        var releaseJson = await FetchTextAsync(
            $"{apiBase}/releases/tags/{tag}",
            repositoryBase, apiBase, qualification, MaxJsonBytes,
            "The GitHub release metadata", cancellationToken);
        using var attachedDocument = ParseJson(attached, "attached channel record");
        using var releaseDocument = ParseJson(releaseJson, "release metadata");
        var attachedRecord = attachedDocument.RootElement;
        var metadata = releaseDocument.RootElement;

        if (!metadata.TryGetProperty("tag_name", out var tagName)
            || !string.Equals(tagName.GetString(), tag, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The GitHub release tag does not match the requested tag.");
        }
        if (metadata.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
        {
            throw new InvalidOperationException("Draft releases are not eligible for updates.");
        }
        var prerelease = metadata.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True;
        if (!metadata.TryGetProperty("body", out var bodyElement) || bodyElement.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException("The release body is missing.");
        }
        var bodyRecord = ParseBodyRecord(bodyElement.GetString()!);
        using var bodyDocument = ParseJson(bodyRecord, "release-body channel record");
        var body = bodyDocument.RootElement;
        if (!Canonical(body).Equals(Canonical(attachedRecord), StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The release body and attached channel record disagree; refusing an inconsistent release.");
        }

        var record = ReadRecord(attachedRecord, tag);
        if (record.Channel is not ("stable" or "prerelease"))
        {
            throw new InvalidOperationException("The release channel is not approved.");
        }
        if (record.Status != "active")
        {
            throw new InvalidOperationException("The release is withdrawn or inactive.");
        }
        if ((record.Channel == "prerelease") != prerelease)
        {
            throw new InvalidOperationException("The GitHub prerelease flag and channel record disagree.");
        }
        if (installedWidgetVersion is not null
            && !record.SupportedWidgetVersions.Contains(installedWidgetVersion.ToString()))
        {
            throw new InvalidOperationException(
                $"The release does not support the installed WhatBar widget {installedWidgetVersion}.");
        }
        if (!TryParseVersion(record.UpstreamVersion, out var releaseVersion))
        {
            throw new InvalidOperationException("The release upstream version is not semantic.");
        }
        if (installedVersion is not null)
        {
            if (releaseVersion < installedVersion)
            {
                throw new InvalidOperationException("The release would downgrade the installed backend.");
            }
            if (releaseVersion == installedVersion && record.CompatibilityRevision <= installedRevision)
            {
                throw new InvalidOperationException(
                    "The release is already installed or is older than the installed compatibility revision.");
            }
        }

        if (!metadata.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The GitHub release has no asset inventory.");
        }
        JsonElement? channelAsset = null;
        JsonElement? zipAsset = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            if (name == "backend-channel.json")
            {
                channelAsset = asset;
            }
            if (name == record.AssetName)
            {
                zipAsset = asset;
            }
        }
        if (channelAsset is null || zipAsset is null)
        {
            throw new InvalidOperationException("The release does not contain the exact channel record and asset.");
        }
        var zipSize = zipAsset.Value.GetProperty("size").GetInt64();
        var zipDigest = zipAsset.Value.TryGetProperty("digest", out var digestElement)
            ? digestElement.GetString()
            : null;
        if (zipSize != record.AssetSize || zipSize > MaxAssetBytes)
        {
            throw new InvalidOperationException("The GitHub release asset size does not match the channel record.");
        }
        if (string.IsNullOrWhiteSpace(zipDigest))
        {
            throw new InvalidOperationException(
                "GitHub did not provide an authenticated digest for the release asset.");
        }
        var expectedDigest = "sha256:" + record.AssetSha256.ToLowerInvariant();
        if (!zipDigest.Equals(expectedDigest, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The GitHub release asset digest does not match the channel record.");
        }
        if (record.AttestationStatus != "github")
        {
            if (!qualification)
            {
                throw new InvalidOperationException("The release has no authenticated build attestation.");
            }
        }

        return new Release(
            tag,
            record.UpstreamVersion,
            record.CompatibilityRevision,
            record.Channel,
            record.Status,
            record.AssetName,
            record.AssetSize,
            record.AssetSha256,
            zipDigest,
            record.ReleaseUrl,
            record.SupportedWidgetVersions,
            record.AttestationStatus,
            bodyRecord,
            attached);
    }

    private sealed record ParsedRecord(
        string UpstreamVersion,
        int CompatibilityRevision,
        string Channel,
        string Status,
        string AssetName,
        long AssetSize,
        string AssetSha256,
        string ReleaseUrl,
        IReadOnlyList<string> SupportedWidgetVersions,
        string AttestationStatus);

    private static ParsedRecord ReadRecord(JsonElement record, string tag)
    {
        if (record.GetProperty("schema").GetInt32() != 1
            || record.GetProperty("product").GetString() != "WhatBar.Backend"
            || !string.Equals(record.GetProperty("tag").GetString(), tag, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The release channel record is not for this WhatBar release.");
        }
        var upstream = record.GetProperty("upstream_version").GetString() ?? string.Empty;
        var tagVersion = tag.StartsWith("backend-v", StringComparison.Ordinal)
            ? tag[9..]
            : string.Empty;
        var revisionFromTag = 1;
        var dash = tagVersion.IndexOf("-r", StringComparison.Ordinal);
        if (dash >= 0)
        {
            if (!int.TryParse(tagVersion[(dash + 2)..], out revisionFromTag))
            {
                throw new InvalidOperationException("The release tag revision is invalid.");
            }
            tagVersion = tagVersion[..dash];
        }
        if (!string.Equals(tagVersion, upstream, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The release tag and upstream version disagree.");
        }
        var revision = record.GetProperty("compatibility_revision").GetInt32();
        if (revision != revisionFromTag)
        {
            throw new InvalidOperationException("The release tag and compatibility revision disagree.");
        }
        var asset = record.GetProperty("asset");
        var name = asset.GetProperty("name").GetString() ?? string.Empty;
        var size = asset.GetProperty("size").GetInt64();
        var sha = (asset.GetProperty("sha256").GetString() ?? string.Empty).ToUpperInvariant();
        var releaseUrl = record.GetProperty("release_url").GetString() ?? string.Empty;
        var expectedUrl = $"https://github.com/{Repository}/releases/tag/{tag}";
        if (!IsAssetBasename(name)
            || !name.StartsWith("WhatBar-Backend-", StringComparison.Ordinal)
            || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || size <= 0
            || size > MaxAssetBytes
            || sha.Length != 64
            || !sha.All(Uri.IsHexDigit)
            || releaseUrl != expectedUrl)
        {
            throw new InvalidOperationException("The release asset identity or official release URL is invalid.");
        }
        var supported = record.GetProperty("supported_widget_versions").EnumerateArray()
            .Select(item => item.GetString() ?? string.Empty)
            .ToList();
        if (supported.Count == 0
            || supported.Distinct(StringComparer.OrdinalIgnoreCase).Count() != supported.Count
            || supported.Any(value => value.Split('.').Length != 4 || !Version.TryParse(value, out _)))
        {
            throw new InvalidOperationException("The release supported-widget list is empty or invalid.");
        }
        var attestation = record.TryGetProperty("attestation", out var attestationElement)
            && attestationElement.TryGetProperty("status", out var statusElement)
            ? statusElement.GetString() ?? "none"
            : "none";
        if (attestation is not ("none" or "github"))
        {
            throw new InvalidOperationException("The release attestation status is unknown.");
        }
        if (attestation == "github")
        {
            var subject = attestationElement.TryGetProperty("subject_sha256", out var subjectElement)
                ? subjectElement.GetString()
                : null;
            if (!string.Equals(subject, sha, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The release attestation subject does not match the asset digest.");
            }
        }
        return new ParsedRecord(
            upstream, revision,
            record.GetProperty("channel").GetString() ?? string.Empty,
            record.GetProperty("status").GetString() ?? string.Empty,
            name, size, sha, releaseUrl, supported, attestation);
    }

    public static async Task<string> DownloadAsync(
        Release release,
        InstallContext context,
        string destinationDirectory,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        RequireQualification(context.Qualification);
        Directory.CreateDirectory(destinationDirectory);
        var destination = Path.Combine(destinationDirectory, release.AssetName);
        var url = $"{context.RepositoryBase}/releases/download/{release.Tag}/{release.AssetName}";
        using var client = CreateClient(TimeSpan.FromMinutes(10));
        using var response = await SendWithRedirectsAsync(client, url, context, cancellationToken);
        EnsureSuccess(response, "The release asset download");
        if (response.Content.Headers.ContentLength is { } length && length > MaxAssetBytes)
        {
            throw new InvalidOperationException("The release asset exceeds the maximum download size.");
        }
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var target = File.Create(destination))
        {
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                received += read;
                if (received > MaxAssetBytes || received > release.AssetSize)
                {
                    throw new InvalidOperationException("The release asset exceeded its declared size.");
                }
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                if (release.AssetSize > 0)
                {
                    progress?.Report(Math.Min(1.0, (double)received / release.AssetSize));
                }
            }
        }
        var info = new FileInfo(destination);
        if (info.Length != release.AssetSize)
        {
            File.Delete(destination);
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
        await VerifyAttestationAsync(destination, release, context, cancellationToken);
        return destination;
    }

    public static string ExtractSafely(string zipPath, string destination)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);
        if (archive.Entries.Count > MaxArchiveEntries)
        {
            throw new InvalidOperationException("The release ZIP contains too many entries.");
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (!IsSafeEntryName(name) || !names.Add(name))
            {
                throw new InvalidOperationException("The release ZIP contains an unsafe or ambiguous entry.");
            }
            total += entry.Length;
            if (entry.Length > MaxEntryBytes || total > MaxExtractedBytes)
            {
                throw new InvalidOperationException("The release ZIP expands beyond the maximum allowed size.");
            }
            if ((entry.ExternalAttributes & 0xF0000000) == 0xA0000000)
            {
                throw new InvalidOperationException("The release ZIP contains a symbolic link.");
            }
            var target = Path.GetFullPath(Path.Combine(destination, name));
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
            entry.ExtractToFile(target, overwrite: false);
        }
        return destination;
    }

    private static bool IsSafeEntryName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 240
            || name.Contains(':') || name.Contains('\0')
            || name.StartsWith('/') || name.StartsWith('\\')
            || Path.IsPathRooted(name))
        {
            return false;
        }
        var segments = name.Split('/', '\\');
        if (segments.Any(segment => segment is "" or "." or ".."
                || segment.EndsWith(' ') || segment.EndsWith('.')))
        {
            return false;
        }
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };
        return segments.All(segment =>
            !reserved.Contains(Path.GetFileNameWithoutExtension(segment)));
    }

    private static bool IsAssetBasename(string name) =>
        name.Length > 0
        && name.IndexOfAny(['/', '\\', ':']) < 0
        && !name.Contains("..", StringComparison.Ordinal);

    private static async Task VerifyAttestationAsync(
        string zipPath,
        Release release,
        InstallContext context,
        CancellationToken cancellationToken)
    {
        if (release.AttestationStatus != "github")
        {
            if (context.Qualification)
            {
                RequireQualification(qualification: true);
                return;
            }
            throw new InvalidOperationException("The release has no authenticated build attestation.");
        }
        var digest = "sha256:" + release.AssetSha256.ToLowerInvariant();
        var url = $"{context.ApiBase}/attestations/{digest}";
        var text = await FetchTextAsync(
            url, context.RepositoryBase, context.ApiBase, context.Qualification,
            MaxJsonBytes, "The GitHub build attestation", cancellationToken);
        using var document = ParseJson(text, "GitHub attestation");
        if (!document.RootElement.TryGetProperty("attestations", out var attestations)
            || attestations.ValueKind != JsonValueKind.Array
            || attestations.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("GitHub returned no build attestation for the release asset.");
        }
        var bundle = attestations[0].TryGetProperty("bundle", out var bundleElement)
            ? bundleElement.GetRawText()
            : string.Empty;
        if (string.IsNullOrWhiteSpace(bundle))
        {
            throw new InvalidOperationException("The GitHub attestation bundle is empty.");
        }
        var artifact = await File.ReadAllBytesAsync(zipPath, cancellationToken);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSigstore();
        await using var provider = services.BuildServiceProvider();
        var verifier = provider.GetRequiredService<Verifier>();
        var policy = VerificationPolicy.ForRegexSubject(
            "https://token.actions.githubusercontent.com",
            AttestationSubjectPattern);
        try
        {
            var result = await verifier.VerifyAsync(bundle, artifact, policy, cancellationToken);
            if (!result.IsSuccess)
            {
                throw new InvalidOperationException("The GitHub build attestation did not verify.");
            }
            if (!string.Equals(
                    result.SignerIdentity.SubjectAlternativeNameUri,
                    AttestationWorkflowIdentity,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The GitHub build attestation workflow identity does not match " + AttestationWorkflowIdentity + ".");
            }
        }
        catch (Exception error) when (error is not InvalidOperationException)
        {
            throw new InvalidOperationException("The GitHub build attestation could not be verified: " + error.Message);
        }
    }

    public static RecoveryBackupService.Result PrepareRecovery(
        IInstallerEnvironment environment,
        IReadOnlyList<string> profileDirectories,
        string releaseTag,
        DateTimeOffset consentUtc,
        string consentSource) =>
        RecoveryBackupService.Prepare(
            environment, profileDirectories, releaseTag, consentUtc, consentSource);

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
        string? updaterSource,
        Version? expectedInstalledVersion,
        int? expectedInstalledRevision,
        Version? expectedWidgetVersion,
        bool replaceOfficial,
        out string message)
    {
        var request = new InstallRequest
        {
            ZapFastOnly = true,
            ZapFastSourceDirectory = payloadDirectory,
            ExpectedZapFastVersion = version,
            RecoveryPlanPath = recoveryPlan,
            UpdaterSourcePath = updaterSource,
            RequireUpdater = true,
            ReplaceOfficial = replaceOfficial,
            ExpectedInstalledZapFastVersion = expectedInstalledVersion,
            ExpectedInstalledCompatibilityRevision = expectedInstalledRevision,
            ExpectedWidgetVersion = expectedWidgetVersion,
            VerifyAdmissionSnapshot = true,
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
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = executable,
                Arguments = "--whatbar-bridge --start-hidden",
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = true,
            });
            if (process is null)
            {
                message = "The compatible backend restart could not be started.";
                return false;
            }
            Thread.Sleep(TimeSpan.FromSeconds(3));
            if (process.HasExited)
            {
                message = $"The compatible backend restart exited immediately with code {process.ExitCode}.";
                return false;
            }
            message = "Compatible backend restarted.";
            return true;
        }
        catch (Exception error)
        {
            message = "The compatible backend restart failed: " + error.Message;
            return false;
        }
    }

    public static Version? ReadInstalledVersionFrom(string buildPath)
    {
        try
        {
            if (!File.Exists(buildPath)) return null;
            using var document = JsonDocument.Parse(File.ReadAllText(buildPath));
            return Version.TryParse(document.RootElement.GetProperty("version").GetString(), out var version)
                ? version
                : null;
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public static int ReadInstalledRevisionFrom(string buildPath)
    {
        try
        {
            if (!File.Exists(buildPath)) return 0;
            using var document = JsonDocument.Parse(File.ReadAllText(buildPath));
            return document.RootElement.TryGetProperty("compatibility_revision", out var revision)
                && revision.TryGetInt32(out var value)
                ? value
                : 0;
        }
        catch (Exception error) when (error is IOException or JsonException or InvalidOperationException)
        {
            return 0;
        }
    }

    private static bool TryParseVersion(string value, out Version version) =>
        Version.TryParse(value, out version!);

    private static string ParseBodyRecord(string body)
    {
        var start = body.IndexOf(BlockStart, StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidOperationException("The release body has no WhatBar channel block.");
        }
        start += BlockStart.Length;
        var end = body.IndexOf(BlockEnd, start, StringComparison.Ordinal);
        if (end < 0)
        {
            throw new InvalidOperationException("The release body channel block is not terminated.");
        }
        return body[start..end].Trim();
    }

    private static string Canonical(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => JsonSerializer.Serialize(property.Name) + ":" + Canonical(property.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonical)) + "]",
        JsonValueKind.String => JsonSerializer.Serialize(element.GetString()),
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => "null",
    };

    private static JsonDocument ParseJson(string text, string label)
    {
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException error)
        {
            throw new InvalidOperationException($"The {label} is not valid JSON: {error.Message}");
        }
    }

    internal static HttpClient CreateClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(HttpUserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    internal static HttpClient CreateClientForTests(TimeSpan timeout) => CreateClient(timeout);

    internal static void EnsureSuccessForTests(HttpResponseMessage response, string description) =>
        EnsureSuccess(response, description);

    internal static void EnsureSuccess(HttpResponseMessage response, string description)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }
        var status = (int)response.StatusCode;
        var message = $"{description} failed with HTTP {status} ({response.ReasonPhrase ?? "error"}).";
        if (response.Headers.RetryAfter is { } retryAfter)
        {
            message += retryAfter.Delta is { } delta
                ? $" GitHub asked to retry after {Math.Max(0, (int)delta.TotalSeconds)} seconds."
                : " GitHub asked to retry later.";
        }
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining)
            && string.Equals(remaining.FirstOrDefault(), "0", StringComparison.Ordinal))
        {
            var reset = response.Headers.TryGetValues("X-RateLimit-Reset", out var resetValues)
                ? resetValues.FirstOrDefault()
                : null;
            message += " The GitHub API rate limit is exhausted";
            if (long.TryParse(reset, out var epoch))
            {
                message += $" until {DateTimeOffset.FromUnixTimeSeconds(epoch):u}";
            }
            message += "; retry later.";
        }
        else if (status is 403 or 429)
        {
            message += " This can indicate a rate limit, a blocked network or proxy, or an invalid GitHub request.";
        }
        throw new InvalidOperationException(message);
    }

    private static async Task<HttpResponseMessage> SendWithRedirectsAsync(
        HttpClient client,
        string url,
        InstallContext context,
        CancellationToken cancellationToken)
    {
        var current = new Uri(url, UriKind.Absolute);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            ValidateDownloadUri(current, context);
            HttpResponseMessage response;
            try
            {
                response = await client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (HttpRequestException error)
            {
                throw new InvalidOperationException(
                    "The GitHub request could not be completed. Check the network connection, proxy or firewall settings. "
                    + error.Message, error);
            }
            catch (TaskCanceledException error) when (!cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException(
                    "The GitHub request timed out. Check the network connection or proxy settings.", error);
            }
            if ((int)response.StatusCode is >= 300 and < 400
                && response.Headers.Location is { } location)
            {
                response.Dispose();
                current = new Uri(current, location);
                continue;
            }
            return response;
        }
        throw new InvalidOperationException("The release download redirected too many times.");
    }

    private static void ValidateDownloadUri(Uri uri, InstallContext context)
    {
        if (context.Qualification && uri.IsLoopback)
        {
            if (uri.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException("A qualification download used an unsupported scheme.");
            }
            return;
        }
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Production downloads must use HTTPS.");
        }
        var host = uri.Host;
        var allowed = host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
        if (!allowed)
        {
            throw new InvalidOperationException("The download redirected to an unapproved host: " + host);
        }
    }

    private static async Task<string> FetchTextAsync(
        string url,
        string repositoryBase,
        string apiBase,
        bool qualification,
        int maximumBytes,
        string description,
        CancellationToken cancellationToken)
    {
        var context = new InstallContext(repositoryBase, apiBase, qualification);
        using var client = CreateClient(TimeSpan.FromSeconds(30));
        using var response = await SendWithRedirectsAsync(client, url, context, cancellationToken);
        EnsureSuccess(response, description);
        if (response.Content.Headers.ContentLength is { } length && length > maximumBytes)
        {
            throw new InvalidOperationException("The release metadata exceeds the maximum allowed size.");
        }
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[8192];
        var builder = new StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            builder.Append(buffer, 0, read);
            if (builder.Length > maximumBytes)
            {
                throw new InvalidOperationException("The release metadata exceeds the maximum allowed size.");
            }
        }
        return builder.ToString();
    }
}
