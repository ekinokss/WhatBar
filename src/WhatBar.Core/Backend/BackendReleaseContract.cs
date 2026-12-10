using System.Text.Json;
using System.Text.RegularExpressions;

namespace WhatBar.Core.Backend;

/// <summary>
/// Shared release-channel contract used by the onboarding hub, the graphical
/// setup, the CLI and the notification integration. Parsing is deliberately
/// fail-closed: malformed or inconsistent records are skipped, not thrown.
/// </summary>
public sealed record BackendReleaseRecord(
    string Tag,
    Version UpstreamVersion,
    string UpstreamVersionText,
    int CompatibilityRevision,
    string Channel,
    string Status,
    string AssetName,
    long AssetSize,
    string AssetSha256,
    string ReleaseUrl,
    IReadOnlyList<string> SupportedWidgetVersions,
    string AttestationStatus,
    string? AttestationSubjectSha256);

public static partial class BackendReleaseContract
{
    public const string OfficialRepositoryBase = "https://github.com/ekinokss/WhatBar";
    public const long MaximumAssetBytes = 256L * 1024 * 1024;

    private static readonly string OfficialReleasePrefix =
        OfficialRepositoryBase + "/releases/tag/";

    [GeneratedRegex("^backend-v(?<version>[0-9]+\\.[0-9]+\\.[0-9]+)(?:-r(?<revision>[0-9]+))?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    public static bool TryParseChannelBlock(
        string? body,
        string expectedTag,
        out BackendReleaseRecord? record,
        out string error)
    {
        record = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(body))
        {
            error = "release body is empty";
            return false;
        }
        var start = body.IndexOf("<!-- whatbar-channel", StringComparison.Ordinal);
        if (start < 0)
        {
            error = "release body has no whatbar-channel block";
            return false;
        }
        start += "<!-- whatbar-channel".Length;
        var end = body.IndexOf("-->", start, StringComparison.Ordinal);
        if (end < 0)
        {
            error = "release body has an unterminated whatbar-channel block";
            return false;
        }
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body[start..end].Trim());
        }
        catch (JsonException exception)
        {
            error = "invalid whatbar-channel JSON: " + exception.Message;
            return false;
        }
        using (document)
        {
            return TryParseRecord(document.RootElement, expectedTag, out record, out error);
        }
    }

    public static bool TryParseRecord(
        JsonElement root,
        string expectedTag,
        out BackendReleaseRecord? record,
        out string error)
    {
        record = null;
        error = string.Empty;
        if (root.ValueKind != JsonValueKind.Object)
        {
            error = "channel record is not an object";
            return false;
        }
        if (!TryInt(root, "schema", out var schema) || schema != 1)
        {
            error = "channel schema is not 1";
            return false;
        }
        if (!TryString(root, "product", out var product)
            || !string.Equals(product, "WhatBar.Backend", StringComparison.Ordinal))
        {
            error = "channel product is not WhatBar.Backend";
            return false;
        }
        if (!TryString(root, "tag", out var tag)
            || !string.Equals(tag, expectedTag, StringComparison.Ordinal))
        {
            error = "channel tag does not match the release tag";
            return false;
        }
        var match = TagPattern().Match(tag);
        if (!match.Success)
        {
            error = "channel tag is not a backend-vX.Y.Z[-rN] tag";
            return false;
        }
        var tagVersion = match.Groups["version"].Value;
        var tagRevision = match.Groups["revision"].Success
            ? int.Parse(match.Groups["revision"].Value, System.Globalization.CultureInfo.InvariantCulture)
            : 1;
        if (!TryString(root, "upstream_version", out var upstream)
            || !string.Equals(upstream, tagVersion, StringComparison.Ordinal)
            || !Version.TryParse(upstream, out var upstreamVersion))
        {
            error = "upstream_version is not semantic or disagrees with the tag";
            return false;
        }
        if (!TryInt(root, "compatibility_revision", out var revision)
            || revision < 1
            || revision != tagRevision)
        {
            error = "compatibility_revision is not positive or disagrees with the tag";
            return false;
        }
        if (!TryString(root, "status", out var status)
            || status is not ("active" or "withdrawn"))
        {
            error = "status is not active or withdrawn";
            return false;
        }
        if (!TryString(root, "channel", out var channel)
            || channel is not ("stable" or "prerelease" or "withdrawn"))
        {
            error = "channel is not stable, prerelease or withdrawn";
            return false;
        }
        if (status == "active" && channel is not ("stable" or "prerelease"))
        {
            error = "an active release must use the stable or prerelease channel";
            return false;
        }
        if (channel == "withdrawn" && status != "withdrawn")
        {
            error = "the withdrawn channel requires the withdrawn status";
            return false;
        }
        if (!root.TryGetProperty("asset", out var asset) || asset.ValueKind != JsonValueKind.Object)
        {
            error = "channel asset is missing";
            return false;
        }
        if (!TryString(asset, "name", out var assetName)
            || !assetName.StartsWith("WhatBar-Backend-", StringComparison.Ordinal)
            || !assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetFileName(assetName), assetName, StringComparison.Ordinal))
        {
            error = "asset name is not an official WhatBar backend ZIP";
            return false;
        }
        if (!TryLong(asset, "size", out var assetSize)
            || assetSize < 1
            || assetSize > MaximumAssetBytes)
        {
            error = "asset size is outside the accepted range";
            return false;
        }
        if (!TryString(asset, "sha256", out var assetSha)
            || assetSha.Length != 64
            || !assetSha.All(Uri.IsHexDigit))
        {
            error = "asset sha256 is not 64 hexadecimal characters";
            return false;
        }
        if (!TryString(root, "release_url", out var releaseUrl)
            || !string.Equals(releaseUrl, OfficialReleasePrefix + tag, StringComparison.Ordinal))
        {
            error = "release_url is not the exact official WhatBar release URL";
            return false;
        }
        if (!root.TryGetProperty("supported_widget_versions", out var widgets)
            || widgets.ValueKind != JsonValueKind.Array)
        {
            error = "supported_widget_versions is missing";
            return false;
        }
        var supported = new List<string>();
        foreach (var item in widgets.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.GetString())
                || item.GetString()!.Split('.').Length != 4
                || !Version.TryParse(item.GetString(), out _))
            {
                error = "supported_widget_versions contains a non-four-part version";
                return false;
            }
            supported.Add(item.GetString()!);
        }
        if (supported.Count == 0
            || supported.Distinct(StringComparer.OrdinalIgnoreCase).Count() != supported.Count)
        {
            error = "supported_widget_versions is empty or contains duplicates";
            return false;
        }
        var attestation = "none";
        string? subject = null;
        if (root.TryGetProperty("attestation", out var attestationElement))
        {
            if (attestationElement.ValueKind != JsonValueKind.Object
                || !TryString(attestationElement, "status", out attestation)
                || attestation is not ("none" or "github"))
            {
                error = "attestation.status is not none or github";
                return false;
            }
            if (attestation == "github")
            {
                if (!TryString(attestationElement, "subject_sha256", out var subjectValue)
                    || !string.Equals(subjectValue, assetSha, StringComparison.OrdinalIgnoreCase))
                {
                    error = "attestation.subject_sha256 does not match the asset digest";
                    return false;
                }
                subject = subjectValue;
            }
        }
        record = new BackendReleaseRecord(
            tag,
            upstreamVersion,
            upstream,
            revision,
            channel,
            status,
            assetName,
            assetSize,
            assetSha.ToUpperInvariant(),
            releaseUrl,
            supported,
            attestation,
            subject);
        return true;
    }

    public static BackendReleaseRecord? SelectBest(
        IEnumerable<BackendReleaseRecord> records,
        Version widgetVersion,
        Version? installedVersion,
        int installedRevision,
        bool requireAttestation = true)
    {
        BackendReleaseRecord? best = null;
        var bestStable = false;
        foreach (var record in records)
        {
            if (record.Status != "active"
                || record.Channel is not ("stable" or "prerelease")
                || (requireAttestation && record.AttestationStatus != "github")
                || !record.SupportedWidgetVersions.Contains(widgetVersion.ToString(), StringComparer.Ordinal))
            {
                continue;
            }
            if (installedVersion is not null)
            {
                if (record.UpstreamVersion < installedVersion)
                {
                    continue;
                }
                if (record.UpstreamVersion == installedVersion
                    && record.CompatibilityRevision <= installedRevision)
                {
                    continue;
                }
            }
            var stable = record.Channel == "stable";
            var better = best is null
                || record.UpstreamVersion > best.UpstreamVersion
                || (record.UpstreamVersion == best.UpstreamVersion && stable && !bestStable)
                || (record.UpstreamVersion == best.UpstreamVersion
                    && stable == bestStable
                    && record.CompatibilityRevision > best.CompatibilityRevision);
            if (better)
            {
                best = record;
                bestStable = stable;
            }
        }
        return best;
    }

    private static bool TryString(JsonElement root, string name, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        value = element.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryInt(JsonElement root, string name, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt32(out value);
    }

    private static bool TryLong(JsonElement root, string name, out long value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt64(out value);
    }
}
