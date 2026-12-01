using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>
/// Opt-in local consumer of ZapFast's one-way live message event pipe. It asks
/// for message-toast ownership only when ZapFast is connected and unlocked,
/// WhatBar's native notification path reports ready, and the bridge advertises
/// the full event contract. It holds the discovery file's named mutex as a
/// liveness signal, keeps the grant's unique lease id for its subscription and
/// release, and fails closed on every error: a dead, slow or unready WhatBar
/// never leaves ZapFast silenced. Queue acceptance is not a native-display
/// receipt; M3E2 owns presenter readiness and display failure handling.
///
/// It never connects to WhatsApp, reads history, polls for messages, creates a
/// notification itself, or handles calls. Call alerts stay ZapFast-owned.
/// </summary>
public sealed class ZapFastNotificationSource : IAsyncDisposable
{
    private readonly string _discoveryPath;
    private readonly Func<WhatsAppSnapshot> _snapshot;
    private readonly TimeSpan _retryDelay;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _startGate = new();

    private Task? _pump;
    private NotificationOwnershipState _ownership =
        NotificationOwnershipState.NotOwned("not started");
    private int _disposed;

    public ZapFastNotificationSource(
        Func<WhatsAppSnapshot> snapshot,
        string? discoveryPath = null,
        TimeSpan? retryDelay = null)
    {
        _snapshot = snapshot;
        _discoveryPath = discoveryPath ?? ZapFastSummarySource.DefaultDiscoveryPath;
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);
    }

    /// <summary>
    /// One genuine live incoming message. Raised on the pump thread; consumers
    /// must marshal to their UI thread. No body or preview is ever included.
    /// </summary>
    public event EventHandler<IncomingMessageEvent>? EventReceived;

    /// <summary>Raised whenever the message-toast lease starts or ends.</summary>
    public event EventHandler<NotificationOwnershipState>? OwnershipChanged;

    public NotificationOwnershipState Ownership => Volatile.Read(ref _ownership);

    public void Start(Func<bool> hostReady)
    {
        ArgumentNullException.ThrowIfNull(hostReady);
        lock (_startGate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            _pump ??= Task.Run(() => PumpAsync(hostReady, _stop.Token));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        if (_pump is not null)
        {
            try
            {
                await _pump.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _stop.Dispose();
    }

    private async Task PumpAsync(
        Func<bool> hostReady,
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var discovery = ZapFastDiscovery.TryRead(_discoveryPath);
            var snapshot = _snapshot();
            var eligibility = MessageNotificationPolicy.EvaluateOwnership(
                snapshot,
                discovery?.HasEventContract == true,
                hostReady());

            if (!eligibility.Eligible)
            {
                SetOwnership(NotificationOwnershipState.NotOwned(eligibility.Reason));
                await DelayAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            var endedOwned = false;
            try
            {
                endedOwned = await OwnAndReadAsync(discovery!, snapshot, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                // A closed pipe, a replaced discovery file or an unreadable
                // frame all mean the same: drop ownership and retry.
            }

            if (endedOwned)
            {
                SetOwnership(NotificationOwnershipState.NotOwned(
                    "ZapFast message ownership ended"));
            }
            if (!cancellationToken.IsCancellationRequested)
            {
                await DelayAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        SetOwnership(NotificationOwnershipState.NotOwned("WhatBar stopped"));
    }

    /// <summary>
    /// Returns true only when this attempt actually acquired the lease, so the
    /// pump can distinguish a specific refusal from a lease that ended.
    /// </summary>
    private async Task<bool> OwnAndReadAsync(
        ZapFastDiscovery discovery,
        WhatsAppSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        // The named mutex is the same-user, cross-process single-owner and
        // liveness signal ZapFast checks with OpenMutex. A second WhatBar
        // instance loses `createdNew` and must not steal the lease.
        using var mutex = new Mutex(
            initiallyOwned: false,
            discovery.OwnerMutex!,
            out var createdNew);
        if (!createdNew)
        {
            SetOwnership(NotificationOwnershipState.NotOwned(
                "another WhatBar instance owns message notifications"));
            return false;
        }

        var accountId = snapshot.Account!.AccountId;
        var generation = snapshot.Generation;
        var granted = false;
        long lease = 0;
        try
        {
            var grant = await SendCommandAsync(
                discovery,
                new OwnershipRequestDto
                {
                    Schema = ZapFastSummarySource.ProtocolSchema,
                    Type = "ownership",
                    AccountId = accountId,
                    Generation = generation,
                    Ready = true,
                },
                cancellationToken).ConfigureAwait(false);

            if (grant is not { Granted: true }
                || !string.Equals(grant.Owner, "whatbar", StringComparison.Ordinal)
                || !string.Equals(grant.AccountId, accountId, StringComparison.Ordinal)
                || grant.Generation != generation
                || grant.Lease <= 0)
            {
                SetOwnership(NotificationOwnershipState.NotOwned(
                    grant?.Reason ?? "ZapFast refused message ownership"));
                return false;
            }

            lease = grant.Lease;
            granted = true;

            await using var pipe = new NamedPipeClientStream(
                ".",
                discovery.EventPipe!,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);
            await pipe.ConnectAsync(1500, cancellationToken).ConfigureAwait(false);

            using var writer = new StreamWriter(
                pipe,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                bufferSize: 512,
                leaveOpen: true)
            {
                AutoFlush = true,
                NewLine = "\n",
            };
            await writer
                .WriteLineAsync($"{ZapFastSummarySource.HandshakePrefix}{discovery.Token}")
                .ConfigureAwait(false);
            var subscribe = JsonSerializer.Serialize(new SubscribeRequestDto
            {
                Schema = ZapFastSummarySource.ProtocolSchema,
                Type = "subscribe",
                AccountId = accountId,
                Generation = generation,
                Lease = lease,
            });
            await writer.WriteLineAsync(subscribe).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

            using var reader = new StreamReader(
                pipe,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 16 * 1024,
                leaveOpen: true);

            using var ackTimeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ackTimeout.CancelAfter(TimeSpan.FromSeconds(3));
            var ackLine = await reader.ReadLineAsync(ackTimeout.Token).ConfigureAwait(false);
            var ack = ackLine is null ? null : ParseOwner(ackLine);
            if (ack is not { Granted: true }
                || !string.Equals(ack.Owner, "whatbar", StringComparison.Ordinal)
                || ack.Lease != lease)
            {
                SetOwnership(NotificationOwnershipState.NotOwned(
                    ack?.Reason ?? "ZapFast did not confirm the event subscription"));
                return false;
            }

            SetOwnership(NotificationOwnershipState.Acquired(accountId, generation));

            long lastSequence = 0;
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                if (line.Length == 0 || line.Length > 64 * 1024)
                {
                    continue;
                }

                if (TryParseRevoke(line, out var revokeReason))
                {
                    SetOwnership(NotificationOwnershipState.NotOwned(
                        revokeReason ?? "ZapFast revoked message ownership"));
                    return false;
                }

                if (!TryParseEvent(line, out var message, out var sequence)
                    || sequence <= lastSequence)
                {
                    continue;
                }

                lastSequence = sequence;
                if (!string.Equals(message.AccountId, accountId, StringComparison.Ordinal))
                {
                    SetOwnership(NotificationOwnershipState.NotOwned("Account changed"));
                    return false;
                }

                try
                {
                    EventReceived?.Invoke(this, message);
                }
                catch (Exception)
                {
                    // Presentation failures never stop the bridge pump.
                }
            }
        }
        finally
        {
            if (granted)
            {
                await TryReleaseAsync(discovery, lease).ConfigureAwait(false);
            }
        }

        return true;
    }

    private static async Task<OwnerGrantDto?> SendCommandAsync(
        ZapFastDiscovery discovery,
        OwnershipRequestDto request,
        CancellationToken cancellationToken)
    {
        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        await using var pipe = new NamedPipeClientStream(
            ".",
            discovery.CommandPipe,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        await pipe.ConnectAsync(1500, timeout.Token).ConfigureAwait(false);

        using var writer = new StreamWriter(
            pipe,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 512,
            leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n",
        };
        await writer
            .WriteLineAsync($"{ZapFastSummarySource.HandshakePrefix}{discovery.Token}")
            .ConfigureAwait(false);
        await writer.WriteLineAsync(JsonSerializer.Serialize(request)).ConfigureAwait(false);
        await writer.FlushAsync(timeout.Token).ConfigureAwait(false);

        using var reader = new StreamReader(
            pipe,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 1024,
            leaveOpen: true);
        var line = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
        return line is null ? null : ParseOwner(line);
    }

    private static async Task TryReleaseAsync(ZapFastDiscovery discovery, long lease)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await using var pipe = new NamedPipeClientStream(
                ".",
                discovery.CommandPipe,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);
            await pipe.ConnectAsync(500, timeout.Token).ConfigureAwait(false);

            using var writer = new StreamWriter(
                pipe,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                bufferSize: 512,
                leaveOpen: true)
            {
                AutoFlush = true,
                NewLine = "\n",
            };
            await writer
                .WriteLineAsync($"{ZapFastSummarySource.HandshakePrefix}{discovery.Token}")
                .ConfigureAwait(false);
            await writer
                .WriteLineAsync(JsonSerializer.Serialize(new ReleaseRequestDto
                {
                    Schema = ZapFastSummarySource.ProtocolSchema,
                    Type = "release",
                    Lease = lease,
                }))
                .ConfigureAwait(false);
            await writer.FlushAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A best-effort release only. The mutex and socket teardown still
            // make ZapFast fail closed.
        }
    }

    private static OwnerGrantDto? ParseOwner(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<OwnerGrantDto>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryParseRevoke(string json, out string? reason)
    {
        reason = null;
        try
        {
            var dto = JsonSerializer.Deserialize<OwnerGrantDto>(json);
            if (dto is null
                || !string.Equals(dto.Type, "owner", StringComparison.Ordinal)
                || dto.Granted)
            {
                return false;
            }

            reason = dto.Reason;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryParseEvent(
        string json,
        out IncomingMessageEvent message,
        out long sequence)
    {
        message = null!;
        sequence = 0;
        IncomingEventDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<IncomingEventDto>(json);
        }
        catch (JsonException)
        {
            return false;
        }

        if (dto is null
            || dto.Schema != ZapFastSummarySource.ProtocolSchema
            || !string.Equals(dto.Type, "incoming", StringComparison.Ordinal)
            || dto.Sequence <= 0
            || dto.Generation <= 0
            || dto.Timestamp <= 0
            || string.IsNullOrWhiteSpace(dto.AccountId)
            || string.IsNullOrWhiteSpace(dto.ChatId)
            || string.IsNullOrWhiteSpace(dto.MessageId))
        {
            return false;
        }

        DateTimeOffset timestamp;
        try
        {
            timestamp = DateTimeOffset.FromUnixTimeSeconds(dto.Timestamp);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        sequence = dto.Sequence;
        message = new IncomingMessageEvent(
            dto.Schema,
            dto.Sequence,
            dto.Generation,
            dto.AccountId,
            dto.ChatId,
            dto.MessageId,
            timestamp,
            dto.Foreground,
            dto.ForegroundChat,
            dto.Muted,
            dto.Archived,
            dto.Group);
        return true;
    }

    private void SetOwnership(NotificationOwnershipState state)
    {
        var previous = Interlocked.Exchange(ref _ownership, state);
        if (previous != state)
        {
            try
            {
                OwnershipChanged?.Invoke(this, state);
            }
            catch (Exception)
            {
                // A consumer must not break ownership bookkeeping.
            }
        }
    }

    private Task DelayAsync(CancellationToken cancellationToken) =>
        Task.Delay(_retryDelay, cancellationToken);

    private sealed class OwnershipRequestDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("account_id")]
        public string? AccountId { get; set; }

        [JsonPropertyName("generation")]
        public long Generation { get; set; }

        [JsonPropertyName("ready")]
        public bool Ready { get; set; }
    }

    private sealed class SubscribeRequestDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("account_id")]
        public string? AccountId { get; set; }

        [JsonPropertyName("generation")]
        public long Generation { get; set; }

        [JsonPropertyName("lease")]
        public long Lease { get; set; }
    }

    private sealed class ReleaseRequestDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("lease")]
        public long Lease { get; set; }
    }

    private sealed class OwnerGrantDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("granted")]
        public bool Granted { get; set; }

        [JsonPropertyName("owner")]
        public string? Owner { get; set; }

        [JsonPropertyName("account_id")]
        public string? AccountId { get; set; }

        [JsonPropertyName("generation")]
        public long Generation { get; set; }

        [JsonPropertyName("lease")]
        public long Lease { get; set; }

        [JsonPropertyName("reason")]
        public string? Reason { get; set; }
    }

    private sealed class IncomingEventDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("sequence")]
        public long Sequence { get; set; }

        [JsonPropertyName("generation")]
        public long Generation { get; set; }

        [JsonPropertyName("account_id")]
        public string? AccountId { get; set; }

        [JsonPropertyName("chat_id")]
        public string? ChatId { get; set; }

        [JsonPropertyName("message_id")]
        public string? MessageId { get; set; }

        [JsonPropertyName("timestamp")]
        public long Timestamp { get; set; }

        [JsonPropertyName("foreground")]
        public bool Foreground { get; set; }

        [JsonPropertyName("foreground_chat")]
        public string? ForegroundChat { get; set; }

        [JsonPropertyName("muted")]
        public bool Muted { get; set; }

        [JsonPropertyName("archived")]
        public bool Archived { get; set; }

        [JsonPropertyName("group")]
        public bool Group { get; set; }
    }
}
