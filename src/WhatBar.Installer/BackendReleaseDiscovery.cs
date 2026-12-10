using System.Text.Json;
using WhatBar.Core.Backend;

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
        CancellationToken cancellationToken = default,
        bool requireAttestation = true)
    {
        _ = repositoryBase;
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
            if (string.IsNullOrWhiteSpace(tag))
            {
                continue;
            }
            if (!release.TryGetProperty("body", out var bodyValue)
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
            records,
            widgetVersion ?? new Version(0, 0, 0, 0),
            installedVersion,
            installedRevision,
            requireAttestation);
        return best is null
            ? null
            : new DiscoveredBackendRelease(
                best.Tag,
                best.UpstreamVersionText,
                best.CompatibilityRevision,
                best.Channel,
                best.ReleaseUrl,
                best.AssetName);
    }
}
