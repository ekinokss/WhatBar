using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Installer;

/// <summary>
/// A small, atomic installation journal. It is written before the first
/// mutation and updated after every completed action, so an interrupted run is
/// detectable on the next start.
/// </summary>
public static class InstallJournal
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public sealed class Record
    {
        public int Schema { get; set; } = 1;
        public string Status { get; set; } = "in_progress";
        public string StartedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");
        public List<string> CompletedActions { get; set; } = [];
        public List<string> RemainingActions { get; set; } = [];
    }

    public static Record? Read(IInstallerEnvironment environment)
    {
        var text = environment.ReadJournal();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<Record>(text, JsonOptions);
        }
        catch (JsonException)
        {
            // A corrupt journal is still an interrupted installation; the
            // caller must recover explicitly rather than assume a clean state.
            return new Record { Status = "failed", RemainingActions = ["journal is unreadable"] };
        }
    }

    public static JournalState? ReadState(IInstallerEnvironment environment)
    {
        var record = Read(environment);
        return record is null
            ? null
            : new JournalState(record.Status, record.StartedUtc, record.CompletedActions);
    }

    public static void Write(IInstallerEnvironment environment, Record record)
    {
        var json = JsonSerializer.Serialize(record, JsonOptions);
        environment.WriteJournal(json);
    }
}
