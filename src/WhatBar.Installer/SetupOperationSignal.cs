using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Installer;

/// <summary>
/// Cross-process cancellation and progress boundary for the consumer setup.
/// The installer publishes a machine-readable phase before it mutates anything;
/// the setup UI may request cancellation by creating a file. The installer
/// checks that request only at safe boundaries and never after a journaled
/// mutation or recovery has started.
/// </summary>
public sealed class SetupOperationSignal : IDisposable
{
    public const int CurrentSchema = 1;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    private readonly string? statePath;
    private readonly string? cancelPath;
    private readonly string? operation;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Timer? poller;

    public SetupOperationSignal(string? statePath, string? cancelPath, string? operation)
    {
        this.statePath = string.IsNullOrWhiteSpace(statePath) ? null : Path.GetFullPath(statePath);
        this.cancelPath = string.IsNullOrWhiteSpace(cancelPath) ? null : Path.GetFullPath(cancelPath);
        this.operation = operation;
        if (this.cancelPath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(this.cancelPath)!);
            poller = new Timer(
                _ =>
                {
                    try
                    {
                        if (File.Exists(this.cancelPath))
                        {
                            cancellation.Cancel();
                        }
                    }
                    catch (IOException)
                    {
                        // A transient sharing error is retried on the next tick.
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // The request cannot be observed; leave the operation
                        // running rather than pretending it was cancelled.
                    }
                },
                null,
                dueTime: 150,
                period: 150);
        }
    }

    public CancellationToken Token => cancellation.Token;

    public bool MutationStarted { get; private set; }

    public event Action? MutationStarting;

    public bool IsCancellationRequested =>
        cancelPath is not null && File.Exists(cancelPath);

    public void ThrowIfCancellationRequested()
    {
        if (!MutationStarted && (IsCancellationRequested || cancellation.IsCancellationRequested))
        {
            throw new SetupCancelledException(
                "Cancelled before the backend installation mutation started.");
        }
    }

    public void MarkMutationStarted(string phase)
    {
        MutationStarted = true;
        Write(phase, null);
        if (statePath is not null && Read(statePath)?.MutationStarted != true)
        {
            MutationStarted = false;
            throw new InvalidOperationException(
                "The setup cancellation boundary could not be published; refusing to start a journaled mutation.");
        }
        MutationStarting?.Invoke();
    }

    public void Write(string phase, string? message)
    {
        if (statePath is null)
        {
            return;
        }
        try
        {
            var snapshot = new SetupOperationSnapshot(
                CurrentSchema,
                phase,
                MutationStarted,
                operation,
                message,
                DateTimeOffset.UtcNow);
            var directory = Path.GetDirectoryName(statePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            var temporary = statePath + ".new";
            File.WriteAllText(temporary, JsonSerializer.Serialize(snapshot, JsonOptions));
            File.Move(temporary, statePath, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Progress reporting must not turn a completed mutation into a
            // reported failure. The journal remains the authority.
        }
    }

    public static SetupOperationSnapshot? Read(string? statePath)
    {
        if (string.IsNullOrWhiteSpace(statePath))
        {
            return null;
        }
        try
        {
            using var stream = new FileStream(
                statePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schema", out var schema)
                || schema.GetInt32() != CurrentSchema
                || !root.TryGetProperty("phase", out var phase)
                || phase.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            return new SetupOperationSnapshot(
                CurrentSchema,
                phase.GetString() ?? string.Empty,
                root.TryGetProperty("mutation_started", out var mutation)
                    && mutation.ValueKind == JsonValueKind.True,
                root.TryGetProperty("operation", out var operation) && operation.ValueKind == JsonValueKind.String
                    ? operation.GetString()
                    : null,
                root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                    ? message.GetString()
                    : null,
                root.TryGetProperty("updated_utc", out var updated) && updated.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(updated.GetString(), out var timestamp)
                    ? timestamp
                    : DateTimeOffset.MinValue);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static void RequestCancellation(string cancelPath)
    {
        var full = Path.GetFullPath(cancelPath);
        var directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(full, DateTimeOffset.UtcNow.ToString("O"));
    }

    public static void Clear(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        poller?.Dispose();
        cancellation.Dispose();
    }
}

public sealed record SetupOperationSnapshot(
    int Schema,
    string Phase,
    bool MutationStarted,
    string? Operation,
    string? Message,
    DateTimeOffset UpdatedUtc)
{
    public bool IsMutating => MutationStarted
        || Phase is "mutating" or "recovering" or "completed" or "committed";
}

public sealed class SetupCancelledException(string message) : OperationCanceledException(message);
