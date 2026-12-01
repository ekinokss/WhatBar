using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Core.Data;

/// <summary>
/// The only three truthful results of one exact-call request. Accepted means
/// accepted for dispatch, never that the call was answered or declined.
/// Unknown means a timeout or connection failure happened after the request
/// may have been dispatched; it must never be retried automatically.
/// </summary>
public enum CallActionOutcome
{
    Rejected,
    AcceptedForDispatch,
    OutcomeUnknown,
}

public sealed record CallActionDispatchResult(
    CallActionOutcome Outcome,
    string? Error)
{
    public bool Accepted => Outcome == CallActionOutcome.AcceptedForDispatch;

    public static CallActionDispatchResult Rejected(string? error = null) =>
        new(CallActionOutcome.Rejected, error);

    public static CallActionDispatchResult AcceptedForDispatch() =>
        new(CallActionOutcome.AcceptedForDispatch, null);

    public static CallActionDispatchResult Unknown(string? error = null) =>
        new(CallActionOutcome.OutcomeUnknown, error);
}

/// <summary>
/// Sends one exact-call action to ZapFast's existing command pipe. The caller
/// supplies the opaque call id and token from the current call projection plus
/// the numeric generation. ZapFast validates all of them against its live
/// call; this client never retries and has no generic action method.
/// </summary>
public sealed class ZapFastCallActionClient
{
    private readonly string _discoveryPath;
    private readonly TimeSpan _timeout;

    public ZapFastCallActionClient(
        string? discoveryPath = null,
        TimeSpan? timeout = null)
    {
        _discoveryPath = discoveryPath ?? ZapFastSummarySource.DefaultDiscoveryPath;
        _timeout = timeout ?? TimeSpan.FromSeconds(3);
    }

    public async Task<CallActionDispatchResult> SendAsync(
        string accountId,
        string callId,
        string token,
        long generation,
        bool answer,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId)
            || string.IsNullOrWhiteSpace(callId)
            || string.IsNullOrWhiteSpace(token)
            || generation <= 0)
        {
            return CallActionDispatchResult.Rejected("Invalid call action request");
        }

        var discovery = ZapFastDiscovery.TryRead(_discoveryPath);
        if (discovery is null)
        {
            return CallActionDispatchResult.Rejected("ZapFast bridge is unavailable");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        var connected = false;
        try
        {
            await using var pipe = new NamedPipeClientStream(
                ".",
                discovery.CommandPipe,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);
            await pipe.ConnectAsync(1500, timeout.Token).ConfigureAwait(false);
            connected = true;

            using var writer = new StreamWriter(
                pipe,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                bufferSize: 1024,
                leaveOpen: true)
            {
                AutoFlush = true,
                NewLine = "\n",
            };
            await writer
                .WriteLineAsync($"{ZapFastSummarySource.HandshakePrefix}{discovery.Token}")
                .ConfigureAwait(false);
            await writer
                .WriteLineAsync(JsonSerializer.Serialize(new
                {
                    schema = 1,
                    type = "call",
                    account_id = accountId,
                    call_id = callId,
                    token,
                    generation,
                    action = answer ? "answer" : "decline",
                }))
                .ConfigureAwait(false);
            await writer.FlushAsync(timeout.Token).ConfigureAwait(false);

            using var reader = new StreamReader(
                pipe,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 1024,
                leaveOpen: true);
            var line = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (line is null)
            {
                return CallActionDispatchResult.Unknown("ZapFast closed the command pipe");
            }

            var response = JsonSerializer.Deserialize<CallActionResponseDto>(line);
            if (response is null)
            {
                return CallActionDispatchResult.Unknown("Invalid call action response");
            }

            return response.Outcome?.ToLowerInvariant() switch
            {
                "accepted" => CallActionDispatchResult.AcceptedForDispatch(),
                "rejected" => CallActionDispatchResult.Rejected(response.Error),
                "unknown" => CallActionDispatchResult.Unknown(response.Error),
                _ => response.Ok
                    ? CallActionDispatchResult.AcceptedForDispatch()
                    // An old or malformed response cannot prove that nothing
                    // was dispatched, so it is never a definite rejection.
                    : CallActionDispatchResult.Unknown(
                        response.Error ?? "Call action result is unknown"),
            };
        }
        catch (OperationCanceledException)
        {
            return connected
                ? CallActionDispatchResult.Unknown("ZapFast did not respond")
                : CallActionDispatchResult.Rejected("ZapFast did not respond");
        }
        catch (JsonException)
        {
            return connected
                ? CallActionDispatchResult.Unknown("Invalid call action response")
                : CallActionDispatchResult.Rejected("Invalid call action response");
        }
        catch (IOException exception)
        {
            return connected
                ? CallActionDispatchResult.Unknown(exception.Message)
                : CallActionDispatchResult.Rejected(exception.Message);
        }
        catch (UnauthorizedAccessException)
        {
            return CallActionDispatchResult.Rejected(
                "ZapFast command pipe is not accessible");
        }
    }

    private sealed class CallActionResponseDto
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("outcome")]
        public string? Outcome { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }
}
