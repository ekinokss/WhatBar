#if WHATBAR_M3E3_PROBE
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using WhatBar.Core.Data;

namespace WhatBar.Widget.Notifications;

/// <summary>
/// Probe-only file locations. A disposable widget/host build uses these; the
/// production build does not compile this file. Set WHATBAR_PROBE_ROOT when a
/// packaged app's temporary directory is redirected away from the parent
/// harness; otherwise the process temporary directory is used.
/// </summary>
internal static class ProbePaths
{
    public static string Root { get; } =
        Environment.GetEnvironmentVariable("WHATBAR_PROBE_ROOT")
        ?? Path.Combine(Path.GetTempPath(), "WhatBarM3E3Probe");

    public static string JournalDirectory => Path.Combine(Root, "journal");

    public static string BridgePath(string instanceId) =>
        Path.Combine(Root, $"bridge-{Safe(instanceId)}.json");

    public static string CommandPipe(string instanceId) =>
        $"whatbar-m3e3-probe-{Safe(instanceId)}";

    public static string JournalPath(string instanceId) =>
        Path.Combine(JournalDirectory, $"probe-{Safe(instanceId)}.jsonl");

    public static string Safe(string value) =>
        new(value.Select(character =>
            char.IsLetterOrDigit(character) ? character : '_').ToArray());
}

/// <summary>
/// Recording sink for the disposable host probe. It never calls the Windows
/// notification platform; every request is appended to an instance journal.
/// </summary>
internal sealed class ProbeToastSink : IMessageToastSink
{
    private readonly string _instanceId;
    private readonly string _path;
    private readonly object _gate = new();
    private string? _failure;

    public ProbeToastSink(string instanceId)
    {
        _instanceId = instanceId;
        try
        {
            Directory.CreateDirectory(ProbePaths.JournalDirectory);
            _path = ProbePaths.JournalPath(instanceId);
        }
        catch (Exception exception)
        {
            _path = string.Empty;
            _failure = exception.Message;
        }
    }

    public bool IsReady => _failure is null;

    public string? UnavailableReason => _failure;

    public bool Show(MessageToast toast) => Append(new
    {
        type = "show",
        instance = _instanceId,
        at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        account_id = toast.AccountId,
        chat_id = toast.ChatId,
        tag = toast.Tag,
        group = toast.Group,
        title = toast.Title,
        body = toast.Body,
        timestamp = toast.Timestamp.ToUnixTimeSeconds(),
        silent = toast.Silent,
    });

    public Task RemoveAsync(
        string tag,
        string group,
        CancellationToken cancellationToken = default)
    {
        _ = Append(new
        {
            type = "remove",
            instance = _instanceId,
            at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            tag,
            group,
        });
        return Task.CompletedTask;
    }

    public Task RemoveGroupAsync(
        string group,
        CancellationToken cancellationToken = default)
    {
        _ = Append(new
        {
            type = "remove-group",
            instance = _instanceId,
            at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            group,
        });
        return Task.CompletedTask;
    }

    private bool Append(object record)
    {
        if (_failure is not null || string.IsNullOrEmpty(_path))
        {
            return false;
        }

        try
        {
            var json = JsonSerializer.Serialize(record);
            lock (_gate)
            {
                for (var attempt = 0; ; attempt++)
                {
                    try
                    {
                        File.AppendAllText(_path, json + "\n", Encoding.UTF8);
                        return true;
                    }
                    catch (IOException) when (attempt < 20)
                    {
                        // The parent harness may be reading the journal.
                        Thread.Sleep(10);
                    }
                }
            }
        }
        catch (Exception exception)
        {
            _failure = exception.Message;
            return false;
        }
    }
}

internal sealed record ProbeCommand(
    string Command,
    string? Account,
    string? Chat,
    string? Settings);

/// <summary>
/// Probe-only command pipe for a single plugin instance. It exercises the same
/// MainPlugin activation/cleanup/stop paths as a real toast click or host
/// shutdown; it is never compiled into production.
/// </summary>
internal sealed class ProbeCommandServer : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly Func<ProbeCommand, Task<string>> _handler;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    public ProbeCommandServer(
        string pipeName,
        Func<ProbeCommand, Task<string>> handler)
    {
        _pipeName = pipeName;
        _handler = handler;
    }

    public void Start()
    {
        _loop ??= Task.Run(() => LoopAsync(_stop.Token));
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _stop.Dispose();
    }

    private async Task<string> RunHandlerAsync(ProbeCommand command)
    {
        try
        {
            return await _handler(command).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return "error";
        }
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        ProbeLog("loop start");
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 10,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                ProbeLog("listening");
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                ProbeLog("accepted");
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                return;
            }
            catch (Exception exception)
            {
                ProbeLog($"listen failed: {exception.GetType().Name}: {exception.Message}");
                pipe?.Dispose();
                try
                {
                    await Task.Delay(50, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            var connection = pipe;
            _ = Task.Run(
                () => HandleConnectionAsync(connection, cancellationToken),
                CancellationToken.None);
        }
    }

    private void ProbeLog(string message)
    {
        try
        {
            Directory.CreateDirectory(ProbePaths.Root);
            File.AppendAllText(
                Path.Combine(
                    ProbePaths.Root,
                    $"command-{ProbePaths.Safe(_pipeName)}.log"),
                $"{DateTimeOffset.UtcNow:O} {message}\n");
        }
        catch (Exception)
        {
        }
    }

    private async Task HandleConnectionAsync(
        NamedPipeServerStream pipe,
        CancellationToken cancellationToken)
    {
        await using (pipe.ConfigureAwait(false))
        {
            try
            {
                using var reader = new StreamReader(
                    pipe,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 8 * 1024,
                    leaveOpen: true);
                using var writer = new StreamWriter(
                    pipe,
                    new UTF8Encoding(false),
                    bufferSize: 1024,
                    leaveOpen: true)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };

                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null || line.Length > 64 * 1024)
                {
                    return;
                }

                ProbeCommand? command;
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;
                    command = new ProbeCommand(
                        root.TryGetProperty("command", out var kind)
                            ? kind.GetString() ?? string.Empty
                            : string.Empty,
                        root.TryGetProperty("account", out var account)
                            ? account.GetString()
                            : null,
                        root.TryGetProperty("chat", out var chat)
                            ? chat.GetString()
                            : null,
                        root.TryGetProperty("settings", out var settings)
                            ? settings.GetString()
                            : null);
                }
                catch (JsonException)
                {
                    command = null;
                }

                var result = command is null
                    ? "invalid"
                    : await RunHandlerAsync(command).ConfigureAwait(false);
                ProbeLog($"command {command?.Command ?? "invalid"} -> {result}");
                await writer.WriteLineAsync(result).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
            catch (Exception exception)
            {
                ProbeLog($"handle failed: {exception.GetType().Name}: {exception.Message}");
            }
        }
    }
}
#endif
