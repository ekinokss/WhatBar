using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Installer;

/// <summary>
/// Versioned installation journal. Schema 2 records the operation identity,
/// authorized actions, component identities and the exact directory
/// transition in progress. A journal is written before the first mutation and
/// updated after every completed transition.
/// </summary>
public static class InstallJournal
{
    public const int CurrentSchema = 2;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public sealed class ActionRecord
    {
        public string Id { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string? Target { get; set; }
        public string? Identity { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    public sealed class TransitionRecord
    {
        public string Kind { get; set; } = string.Empty;
        public string Phase { get; set; } = string.Empty;
        public string ActionId { get; set; } = string.Empty;
        public string? Source { get; set; }
        public string? Destination { get; set; }
        public string? Backup { get; set; }
        public string? Identity { get; set; }
        public string? PreviousIdentity { get; set; }
    }

    public sealed class ComponentRecord
    {
        public string? MsixName { get; set; }
        public string? MsixPublisher { get; set; }
        public string? MsixVersion { get; set; }
        public string? MsixSha256 { get; set; }
        public string? PayloadVersion { get; set; }
        public string? PayloadTreeSha256 { get; set; }
        public string? PayloadManifestSha256 { get; set; }
        public string? OfficialProductCode { get; set; }
        public string? StartupCommand { get; set; }
        public string? RecoveryPlanPath { get; set; }
        public string? RecoveryPlanSha256 { get; set; }
        public string? RecoveryPlanArchiveSha256 { get; set; }
        public string? RecoveryPlanKeySha256 { get; set; }
        public string? UpdaterSha256 { get; set; }
        public string? UpdaterVersion { get; set; }
        public string? SetupSha256 { get; set; }
        public string? SetupVersion { get; set; }
    }

    public sealed class Record
    {
        public int Schema { get; set; } = CurrentSchema;
        public string OperationId { get; set; } = Guid.NewGuid().ToString("N");
        public string Operation { get; set; } = "unknown";
        public string Status { get; set; } = "in_progress";
        public string StartedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");
        public string UpdatedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");
        public string PlanFingerprint { get; set; } = string.Empty;
        public List<ActionRecord> AuthorizedActions { get; set; } = [];
        public List<string> CompletedActions { get; set; } = [];
        public TransitionRecord? Transition { get; set; }
        public ComponentRecord Components { get; set; } = new();

        [JsonIgnore]
        public bool Unsupported { get; set; }

        [JsonIgnore]
        public bool Corrupt { get; set; }

        [JsonIgnore]
        public bool CanResume => !Unsupported && !Corrupt && Schema == CurrentSchema
            && !string.IsNullOrWhiteSpace(OperationId)
            && !string.IsNullOrWhiteSpace(Operation)
            && Operation != "unknown";
    }

    public static Record? Read(IInstallerEnvironment environment) =>
        ReadText(environment.ReadJournal());

    public static Record? ReadText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var schema = root.TryGetProperty("schema", out var schemaElement) && schemaElement.TryGetInt32(out var value)
                ? value
                : 0;
            if (schema != CurrentSchema)
            {
                return new Record
                {
                    Schema = schema,
                    Status = "failed",
                    Operation = "unknown",
                    Unsupported = true,
                };
            }
            var record = JsonSerializer.Deserialize<Record>(text, JsonOptions);
            if (record is null)
            {
                return CorruptRecord();
            }
            record.Schema = schema;
            return record;
        }
        catch (JsonException)
        {
            return CorruptRecord();
        }
    }

    public static JournalState? ReadState(IInstallerEnvironment environment) =>
        ReadStateText(environment.ReadJournal());

    public static JournalState? ReadStateText(string? text)
    {
        var record = ReadText(text);
        return record is null
            ? null
            : new JournalState(
                record.Schema,
                record.Status,
                record.StartedUtc,
                record.OperationId,
                record.Operation,
                record.CompletedActions,
                record.Unsupported,
                record.Corrupt,
                record.CanResume);
    }

    public static void Write(IInstallerEnvironment environment, Record record)
    {
        record.UpdatedUtc = DateTimeOffset.UtcNow.ToString("O");
        environment.WriteJournal(JsonSerializer.Serialize(record, JsonOptions));
    }

    /// <summary>
    /// Binds a reviewed recovery plan to the exact journal document it was
    /// planned from. Hashing the document covers the operation identity, status,
    /// authorized and completed actions, transition and component identities.
    /// It also gives corrupt or unsupported journals a stable identity, which a
    /// parsed-record fingerprint cannot provide because those reads synthesize
    /// placeholder records.
    /// </summary>
    public static string ComputeAuthorizationFingerprint(string journalText) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(journalText)));

    private static Record CorruptRecord() => new()
    {
        Schema = CurrentSchema,
        Status = "failed",
        Operation = "corrupt",
        Corrupt = true,
        AuthorizedActions = [],
        CompletedActions = [],
    };
}
