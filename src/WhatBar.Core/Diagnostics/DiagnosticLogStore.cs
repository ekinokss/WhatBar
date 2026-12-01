using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Core.Diagnostics;

/// <summary>
/// The only diagnostic event categories WhatBar may retain. They are fixed
/// categorical names; no message content, identity or raw payload can be
/// supplied by a caller.
/// </summary>
public enum DiagnosticEvent
{
    Start,
    Stop,
    BridgeConnected,
    BridgeReconnecting,
    BridgeDisconnected,
    BridgeLocked,
    SnapshotApplied,
    OwnershipAcquired,
    OwnershipLost,
    MessageShown,
    MessageSuppressed,
    SettingsCommitted,
    Export,
    Error,
}

public enum DiagnosticOutcome
{
    Ok,
    Rejected,
    Failed,
    Unavailable,
}

public enum DiagnosticExportStatus
{
    Exported,
    NoLogs,
    Failed,
}

public sealed record DiagnosticExportResult(
    DiagnosticExportStatus Status,
    string? Path,
    string Message);

public sealed record DiagnosticStateResult(bool Success, string Message);

public sealed record DiagnosticAvailability(
    bool Enabled,
    bool HasRecords,
    long Bytes,
    string? Failure = null);

/// <summary>
/// A small WhatBar-owned technical log. Limits are fixed at seven days and
/// 256 KiB; records are pruned on write and before export, with no background
/// timer. All writes, exports and deletion share one semaphore so an in-flight
/// write cannot recreate a file after a committed disable.
/// </summary>
public sealed class DiagnosticLogStore : IAsyncDisposable
{
    public static readonly TimeSpan DefaultMaxAge = TimeSpan.FromDays(7);
    public const long DefaultMaxBytes = 256 * 1024;
    public const int MaxOutstandingWrites = 32;
    private const int MaintenanceWriteInterval = 64;
    private static readonly TimeSpan MaintenanceInterval = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase),
        },
    };

    private readonly string _directory;
    private readonly string _path;
    private readonly string _exportDirectory;
    private readonly TimeSpan _maxAge;
    private readonly long _maxBytes;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _enabled;
    private bool _disposed;
    private int _pendingWrites;
    private int _writesSinceMaintenance;
    private DateTimeOffset _lastMaintenance;
    private string? _failure;

    public DiagnosticLogStore(
        string directory,
        TimeSpan? maxAge = null,
        long maxBytes = 0,
        Func<DateTimeOffset>? clock = null,
        string? exportDirectory = null)
    {
        _directory = directory;
        _path = System.IO.Path.Combine(directory, "diagnostics.jsonl");
        _exportDirectory = exportDirectory ?? System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "WhatBar");
        _maxAge = maxAge ?? DefaultMaxAge;
        _maxBytes = maxBytes > 0 ? maxBytes : DefaultMaxBytes;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _lastMaintenance = _clock();
    }

    public string InternalPath => _path;

    public bool Enabled => Volatile.Read(ref _enabled);

    public void Log(DiagnosticEvent diagnosticEvent, DiagnosticOutcome outcome = DiagnosticOutcome.Ok)
    {
        if (!Enabled)
        {
            return;
        }

        if (Interlocked.Increment(ref _pendingWrites) > MaxOutstandingWrites)
        {
            Interlocked.Decrement(ref _pendingWrites);
            return;
        }

        _ = WriteAndReleaseAsync(diagnosticEvent, outcome);
    }

    private async Task WriteAndReleaseAsync(
        DiagnosticEvent diagnosticEvent,
        DiagnosticOutcome outcome)
    {
        try
        {
            await WriteAsync(diagnosticEvent, outcome).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Logging is best effort and may never fault product behavior.
        }
        finally
        {
            Interlocked.Decrement(ref _pendingWrites);
        }
    }

    /// <summary>
    /// Writes one allowlisted categorical record. Unknown enum values and
    /// disabled logging are no-ops. The caller never supplies free text.
    /// </summary>
    public async Task<bool> WriteAsync(
        DiagnosticEvent diagnosticEvent,
        DiagnosticOutcome outcome = DiagnosticOutcome.Ok,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(typeof(DiagnosticEvent), diagnosticEvent)
            || !Enum.IsDefined(typeof(DiagnosticOutcome), outcome)
            || !Enabled)
        {
            return false;
        }

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        try
        {
            if (_disposed || !_enabled)
            {
                return false;
            }

            Directory.CreateDirectory(_directory);
            var record = new DiagnosticRecord(_clock().ToString("o"), diagnosticEvent, outcome);
            await File.AppendAllTextAsync(
                _path,
                JsonSerializer.Serialize(record, JsonOptions) + "\n",
                cancellationToken).ConfigureAwait(false);

            var now = _clock();
            _writesSinceMaintenance++;
            var length = new FileInfo(_path).Length;
            if (length > _maxBytes
                || _writesSinceMaintenance >= MaintenanceWriteInterval
                || now - _lastMaintenance >= MaintenanceInterval)
            {
                if (!MaintainLocked(now))
                {
                    DisableWithFailureLocked(
                        "Diagnostic retention could not be enforced; logging stopped.");
                    return false;
                }
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception)
        {
            // A failed write is fail-closed: stop retaining rather than grow
            // without a bound or silently retry forever.
            DisableWithFailureLocked(
                "Diagnostic storage could not be written; logging stopped.");
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Applies a committed settings transition. Turning off stops writes and
    /// deletes all WhatBar-owned retained records before returning. Unsaved
    /// drafts never call this method.
    /// </summary>
    public async Task<DiagnosticStateResult> SetCommittedEnabledAsync(
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(false, "Diagnostic state was not changed.");
        }

        try
        {
            if (_disposed)
            {
                return new(false, "Diagnostic storage is closed.");
            }

            if (enabled)
            {
                Directory.CreateDirectory(_directory);
                _enabled = true;
                _failure = null;
                _writesSinceMaintenance = 0;
                var now = _clock();
                _lastMaintenance = now;
                if (File.Exists(_path) && !MaintainLocked(now))
                {
                    DisableWithFailureLocked(
                        "Diagnostic retention could not be enforced; logging stopped.");
                    return new(false, _failure!);
                }

                return new(true, "Diagnostic logging is on.");
            }

            _enabled = false;
            _failure = null;
            var deleted = DeleteOwnedRecordsLocked();
            if (!deleted)
            {
                _failure =
                    "Diagnostic logging is off, but retained records could not be fully deleted.";
                return new(false, _failure);
            }

            return new(true, "Diagnostic logging is off and retained records were deleted.");
        }
        catch (Exception)
        {
            _enabled = false;
            _failure =
                "Diagnostic logging is off, but retained records could not be fully deleted.";
            return new(false, _failure);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Creates a user-requested local text export. It reads only the fixed
    /// categorical fields and writes a new file; it never uploads anything.
    /// </summary>
    public async Task<DiagnosticExportResult> ExportAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(DiagnosticExportStatus.Failed, null, "Export was cancelled.");
        }

        try
        {
            if (!File.Exists(_path))
            {
                return new(DiagnosticExportStatus.NoLogs, null, "No retained diagnostic records.");
            }

            if (_enabled && !MaintainLocked(_clock()))
            {
                return new(
                    DiagnosticExportStatus.Failed,
                    null,
                    _failure ?? "Diagnostic retention could not be enforced.");
            }

            var records = ReadAllowedRecordsLocked();
            if (records.Count == 0)
            {
                return new(DiagnosticExportStatus.NoLogs, null, "No retained diagnostic records.");
            }

            Directory.CreateDirectory(_exportDirectory);
            var exportPath = System.IO.Path.Combine(
                _exportDirectory,
                $"WhatBar-diagnostics-{_clock():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.log");
            var lines = records.Select(record =>
                JsonSerializer.Serialize(record, JsonOptions));
            await File.WriteAllLinesAsync(
                exportPath,
                lines,
                cancellationToken).ConfigureAwait(false);

            return new(DiagnosticExportStatus.Exported, exportPath, "Diagnostic records exported locally.");
        }
        catch (OperationCanceledException)
        {
            return new(DiagnosticExportStatus.Failed, null, "Export was cancelled.");
        }
        catch (Exception)
        {
            return new(DiagnosticExportStatus.Failed, null, "Diagnostic records could not be exported.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<DiagnosticAvailability> GetAvailabilityAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(Enabled, false, 0, _failure);
        }
        catch (ObjectDisposedException)
        {
            return new(false, false, 0, _failure ?? "Diagnostic storage is closed.");
        }

        try
        {
            if (!File.Exists(_path))
            {
                return new(_enabled, false, 0, _failure);
            }

            var length = new FileInfo(_path).Length;
            return new(_enabled, length > 0, length, _failure);
        }
        catch (Exception)
        {
            return new(_enabled, false, 0, _failure ?? "Diagnostic storage is unavailable.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            _enabled = false;
            _disposed = true;
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private bool DeleteOwnedRecordsLocked()
    {
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }

            var temporary = _path + ".tmp";
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }

            return !File.Exists(_path) && !File.Exists(temporary);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// One bounded maintenance pass: drop expired records and oldest records
    /// until the file fits. It is called at enable, export and after a
    /// write interval or size breach, never for every snapshot.
    /// </summary>
    private bool MaintainLocked(DateTimeOffset now)
    {
        _writesSinceMaintenance = 0;
        _lastMaintenance = now;
        if (!File.Exists(_path))
        {
            return true;
        }

        var records = ReadAllowedRecordsLocked();
        var cutoff = now - _maxAge;
        var kept = records
            .Where(record => record.At >= cutoff)
            .ToList();
        var changed = kept.Count != records.Count
            || new FileInfo(_path).Length > _maxBytes;
        while (kept.Count > 0 && SerializedSize(kept) > _maxBytes)
        {
            kept.RemoveAt(0);
            changed = true;
        }

        if (!changed)
        {
            return true;
        }

        return RewriteLocked(kept);
    }

    private void DisableWithFailureLocked(string message)
    {
        _enabled = false;
        _failure = message;
    }

    private List<DiagnosticRecord> ReadAllowedRecordsLocked()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        var records = new List<DiagnosticRecord>();
        foreach (var line in File.ReadLines(_path))
        {
            if (TryParseAllowed(line, out var record))
            {
                records.Add(record);
            }
        }

        return records;
    }

    private static bool TryParseAllowed(string line, out DiagnosticRecord record)
    {
        record = null!;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!root.TryGetProperty("at", out var atElement)
                || !root.TryGetProperty("event", out var eventElement)
                || !root.TryGetProperty("outcome", out var outcomeElement)
                || !DateTimeOffset.TryParse(
                    atElement.GetString(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var at)
                || !Enum.TryParse<DiagnosticEvent>(
                    eventElement.GetString(),
                    ignoreCase: true,
                    out var diagnosticEvent)
                || !Enum.IsDefined(typeof(DiagnosticEvent), diagnosticEvent)
                || !Enum.TryParse<DiagnosticOutcome>(
                    outcomeElement.GetString(),
                    ignoreCase: true,
                    out var outcome)
                || !Enum.IsDefined(typeof(DiagnosticOutcome), outcome))
            {
                return false;
            }

            record = new DiagnosticRecord(at.ToString("o"), diagnosticEvent, outcome);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private bool RewriteLocked(List<DiagnosticRecord> records)
    {
        var temporary = _path + ".tmp";
        try
        {
            if (records.Count == 0)
            {
                if (File.Exists(_path))
                {
                    File.Delete(_path);
                }

                return !File.Exists(_path);
            }

            File.WriteAllLines(
                temporary,
                records.Select(record => JsonSerializer.Serialize(record, JsonOptions)));
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (IOException)
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch (Exception)
            {
            }

            return false;
        }
        catch (UnauthorizedAccessException)
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch (Exception)
            {
            }

            return false;
        }
    }

    private long SerializedSize(List<DiagnosticRecord> records) =>
        records.Sum(record =>
            JsonSerializer.Serialize(record, JsonOptions).Length + 1L);

    private sealed record DiagnosticRecord(
        [property: JsonPropertyName("at")] string Timestamp,
        [property: JsonPropertyName("event")] DiagnosticEvent Event,
        [property: JsonPropertyName("outcome")] DiagnosticOutcome Outcome)
    {
        [JsonIgnore]
        public DateTimeOffset At => DateTimeOffset.Parse(
            Timestamp,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);
    }
}
