using System.Net.Http;
using System.Text.Json;
using WhatBar.Core.Backend;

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
/// The eligibility rules are shared with the CLI and graphical setup.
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
                var records = new List<BackendReleaseRecord>();
                foreach (var release in document.RootElement.EnumerateArray())
                {
                    if (release.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }
                    if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
                    {
                        continue;
                    }
                    if (!release.TryGetProperty("tag_name", out var tagValue)
                        || tagValue.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }
                    var tag = tagValue.GetString();
                    if (string.IsNullOrWhiteSpace(tag)
                        || !release.TryGetProperty("body", out var bodyValue)
                        || bodyValue.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }
                    if (BackendReleaseContract.TryParseChannelBlock(bodyValue.GetString(), tag, out var record, out _)
                        && record is not null)
                    {
                        if (release.TryGetProperty("prerelease", out var prerelease)
                            && prerelease.ValueKind is JsonValueKind.True or JsonValueKind.False
                            && prerelease.GetBoolean() != (record.Channel == "prerelease"))
                        {
                            continue;
                        }
                        records.Add(record);
                    }
                }
                var best = BackendReleaseContract.SelectBest(
                    records, widgetVersion, installedVersion, installedRevision);
                if (best is null)
                {
                    return Cache(key, null, null);
                }
                return Cache(key, new LatestBackendRelease(
                    best.Tag,
                    best.UpstreamVersionText,
                    best.CompatibilityRevision,
                    best.Channel,
                    best.ReleaseUrl,
                    best.AssetName), null);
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

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WhatBar-Widget/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
