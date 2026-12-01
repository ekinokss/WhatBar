using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Core.Data;

/// <summary>
/// The local discovery file ZapFast writes while its opt-in bridge is running.
/// It is a same-user file with a restricted DACL; an unreadable, malformed or
/// stale-schema file is treated as unavailable, never guessed at.
/// </summary>
internal sealed record ZapFastDiscovery(
    string Pipe,
    string CommandPipe,
    string Token,
    string? EventPipe,
    string? OwnerMutex,
    int EventSchema,
    int OwnershipSchema,
    int ReadAllSchema)
{
    /// <summary>
    /// A client may request message-toast ownership only when the bridge
    /// advertises every part of the event contract. Older bridges simply keep
    /// ZapFast's own message toasts.
    /// </summary>
    public bool HasEventContract =>
        !string.IsNullOrWhiteSpace(EventPipe)
        && !string.IsNullOrWhiteSpace(OwnerMutex)
        && EventSchema == ZapFastSummarySource.ProtocolSchema
        && OwnershipSchema == ZapFastSummarySource.ProtocolSchema;

    /// <summary>
    /// The authenticated global read command is available only when the
    /// bridge advertises its schema. Older bridges leave it disabled.
    /// </summary>
    public bool HasReadAll =>
        ReadAllSchema == ZapFastSummarySource.ReadAllSchema
        && !string.IsNullOrWhiteSpace(CommandPipe);

    public static ZapFastDiscovery? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var json = File.ReadAllText(path);
            var dto = JsonSerializer.Deserialize<DiscoveryDto>(json);
            if (dto is null
                || dto.Schema != ZapFastSummarySource.ProtocolSchema
                || string.IsNullOrWhiteSpace(dto.Pipe)
                || string.IsNullOrWhiteSpace(dto.Token)
                || dto.Token.Length < 32)
            {
                return null;
            }

            return new ZapFastDiscovery(
                dto.Pipe,
                dto.CommandPipe ?? string.Empty,
                dto.Token,
                dto.EventPipe,
                dto.OwnerMutex,
                dto.EventSchema,
                dto.OwnershipSchema,
                dto.ReadAllSchema);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class DiscoveryDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("pipe")]
        public string? Pipe { get; set; }

        [JsonPropertyName("command_pipe")]
        public string? CommandPipe { get; set; }

        [JsonPropertyName("event_pipe")]
        public string? EventPipe { get; set; }

        [JsonPropertyName("owner_mutex")]
        public string? OwnerMutex { get; set; }

        [JsonPropertyName("event_schema")]
        public int EventSchema { get; set; }

        [JsonPropertyName("ownership_schema")]
        public int OwnershipSchema { get; set; }

        [JsonPropertyName("read_all_schema")]
        public int ReadAllSchema { get; set; }

        [JsonPropertyName("token")]
        public string? Token { get; set; }
    }
}
