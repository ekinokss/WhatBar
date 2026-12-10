using System.Net.Http;
using System.Text.Json;

namespace WhatBar.Widget.Standalone;

internal sealed record LatestBackendRelease(
    string Tag,
    string UpstreamVersion,
    int CompatibilityRevision,
    string Channel,
    string ReleaseUrl,
    string AssetName);

/// <summary>
/// Read-only release discovery for the onboarding surface. It requests only
/// public release metadata and never downloads or executes a backend artifact.
/// </summary>
internal static class OnboardingReleaseProbe
{
    private const string ReleasesUrl = "https://api.github.com/repos/ekinokss/WhatBar/releases?per_page=30";
    private static readonly HttpClient Client = CreateClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static LatestBackendRelease? _cached;
    private static DateTimeOffset _cachedAt;
    private static string? _cachedError;
    private static string _cachedKey = string.Empty;

    public static async Task<(LatestBackendRelease? Release, string? Error)> FindLatestAsync(
        Version widgetVersion,
        Version? installedVersion,
        int installedRevision,
        CancellationToken cancellationToken)
    {
        var key = widgetVersion + "|" + installedVersion + "|" + installedRevision;
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (string.Equals(key, _cachedKey, StringComparison.Ordinal)
                && DateTimeOffset.UtcNow - _cachedAt < TimeSpan.FromMinutes(2))
            {
                return (_cached, _cachedError);
            }
            try
            {
                using var response = await Client.GetAsync(ReleasesUrl, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    var message = $"GitHub release check returned HTTP {(int)response.StatusCode}.";
                    if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining)
                        && remaining.FirstOrDefault() == "0")
                    {
                        message += " The GitHub API rate limit is exhausted; try again later.";
                    }
                    return Cache(key, null, message);
                }
                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                {
                    return Cache(key, null, "GitHub returned an unexpected release list.");
                }
                LatestBackendRelease? best = null;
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
                    using var record = TryParseBodyRecord(body);
                    if (record is null)
                    {
                        continue;
                    }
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
                    if (!Version.TryParse(root.GetProperty("upstream_version").GetString(), out var version)
                        || !root.GetProperty("compatibility_revision").TryGetInt32(out var revision)
                        || revision < 1)
                    {
                        continue;
                    }
                    var supported = root.GetProperty("supported_widget_versions").EnumerateArray()
                        .Select(item => item.GetString())
                        .Where(item => !string.IsNullOrWhiteSpace(item))
                        .ToArray();
                    if (!supported.Contains(widgetVersion.ToString(), StringComparer.Ordinal))
                    {
                        continue;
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
                    var asset = root.GetProperty("asset").GetProperty("name").GetString();
                    if (string.IsNullOrWhiteSpace(asset) || !asset.EndsWith(".zip", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    var stable = string.Equals(channel, "stable", StringComparison.Ordinal);
                    var better = best is null
                        || version > bestVersion
                        || (version == bestVersion && stable && !bestStable)
                        || (version == bestVersion && stable == bestStable && revision > best!.CompatibilityRevision);
                    if (!better)
                    {
                        continue;
                    }
                    var releaseUrl = root.TryGetProperty("release_url", out var urlValue)
                        ? urlValue.GetString()
                        : null;
                    best = new LatestBackendRelease(
                        tag,
                        version.ToString(),
                        revision,
                        channel,
                        releaseUrl ?? "https://github.com/ekinokss/WhatBar/releases",
                        asset);
                    bestVersion = version;
                    bestStable = stable;
                }
                return Cache(key, best, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException)
            {
                return Cache(key, null, "The GitHub release check failed. Check the network connection or try again. " + error.Message);
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    private static (LatestBackendRelease?, string?) Cache(
        string key,
        LatestBackendRelease? release,
        string? error)
    {
        _cachedKey = key;
        _cachedAt = DateTimeOffset.UtcNow;
        _cached = release;
        _cachedError = error;
        return (release, error);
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

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WhatBar-Widget/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
