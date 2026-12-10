using System.Text.Json;

namespace WhatBar.Installer;

/// <summary>
/// Read-only discovery of the newest compatible backend release. It selects a
/// candidate from the public release list; the existing update path still
/// re-fetches the exact attached channel record, asset digest and Sigstore
/// attestation before anything is installed.
/// </summary>
public sealed record DiscoveredBackendRelease(
    string Tag,
    string UpstreamVersion,
    int CompatibilityRevision,
    string Channel,
    string ReleaseUrl,
    string AssetName);

public static class BackendReleaseDiscovery
{
    private const int ReleasePageSize = 30;

    public static async Task<DiscoveredBackendRelease?> FindLatestAsync(
        Version? widgetVersion,
        Version? installedVersion,
        int installedRevision,
        string repositoryBase,
        string apiBase,
        CancellationToken cancellationToken = default)
    {
        var url = $"{apiBase}/releases?per_page={ReleasePageSize}";
        using var client = BackendUpdateService.CreateClientForTests(TimeSpan.FromSeconds(30));
        using var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        BackendUpdateService.EnsureSuccessForTests(response, "The GitHub release list");
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The GitHub release list was not an array.");
        }

        DiscoveredBackendRelease? best = null;
        Version? bestVersion = null;
        var bestStable = false;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
            {
                continue;
            }
            var tag = release.TryGetProperty("tag_name", out var tagValue) ? tagValue.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag) || !tag.StartsWith("backend-v", StringComparison.Ordinal))
            {
                continue;
            }
            var body = release.TryGetProperty("body", out var bodyValue) ? bodyValue.GetString() : null;
            if (string.IsNullOrWhiteSpace(body))
            {
                continue;
            }
            var record = TryParseBodyRecord(body);
            if (record is null)
            {
                continue;
            }
            using (record)
            {
                var root = record.RootElement;
                if (!string.Equals(root.GetProperty("tag").GetString(), tag, StringComparison.Ordinal)
                    || !string.Equals(root.GetProperty("status").GetString(), "active", StringComparison.Ordinal))
                {
                    continue;
                }
                var channel = root.GetProperty("channel").GetString();
                if (channel is not ("stable" or "prerelease"))
                {
                    continue;
                }
                if (!Version.TryParse(root.GetProperty("upstream_version").GetString(), out var version))
                {
                    continue;
                }
                if (!root.GetProperty("compatibility_revision").TryGetInt32(out var revision)
                    || revision < 1)
                {
                    continue;
                }
                if (widgetVersion is not null)
                {
                    var widgets = root.GetProperty("supported_widget_versions").EnumerateArray()
                        .Select(item => item.GetString())
                        .Where(item => !string.IsNullOrWhiteSpace(item))
                        .ToArray();
                    if (!widgets.Contains(widgetVersion.ToString(), StringComparer.Ordinal))
                    {
                        continue;
                    }
                }
                if (installedVersion is not null)
                {
                    if (version < installedVersion)
                    {
                        continue;
                    }
                    if (version == installedVersion && revision <= installedRevision)
                    {
                        continue;
                    }
                }
                var assetName = root.GetProperty("asset").GetProperty("name").GetString();
                var releaseUrl = root.TryGetProperty("release_url", out var releaseUrlValue)
                    ? releaseUrlValue.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(assetName)
                    || !assetName.StartsWith("WhatBar-Backend-", StringComparison.Ordinal)
                    || !assetName.EndsWith(".zip", StringComparison.Ordinal))
                {
                    continue;
                }
                var stable = string.Equals(channel, "stable", StringComparison.Ordinal);
                var better = best is null
                    || version > bestVersion
                    || (version == bestVersion && stable && !bestStable)
                    || (version == bestVersion && stable == bestStable && revision > best.CompatibilityRevision);
                if (!better)
                {
                    continue;
                }
                best = new DiscoveredBackendRelease(
                    tag,
                    version.ToString(),
                    revision,
                    channel,
                    releaseUrl ?? $"{repositoryBase}/releases/tag/{tag}",
                    assetName);
                bestVersion = version;
                bestStable = stable;
            }
        }
        return best;
    }

    private static JsonDocument? TryParseBodyRecord(string body)
    {
        const string startMarker = "<!-- whatbar-channel";
        const string endMarker = "-->";
        var start = body.IndexOf(startMarker, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }
        start += startMarker.Length;
        var end = body.IndexOf(endMarker, start, StringComparison.Ordinal);
        if (end < 0)
        {
            return null;
        }
        try
        {
            return JsonDocument.Parse(body[start..end].Trim());
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
