using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WhatBar.Core.Models;

namespace WhatBar.Core.Data;

/// <summary>
/// Connects to the local named-pipe bridge in a ZapFast fork. Snapshot reads
/// are read-only; the only request this class may send is a user-clicked exact
/// conversation open. It never launches ZapFast, opens WhatsApp, reads its
/// archive, sends a message or marks messages read. A missing or interrupted
/// bridge is reported as disconnected and retried; no stale rows survive the
/// transition.
/// </summary>
public sealed class ZapFastSummarySource : IWhatsAppSummarySource
{
    public const int ProtocolSchema = 1;
    public const int ReadAllSchema = 1;
    public const string HandshakePrefix = "WHATBAR/1 ";

    private readonly string _discoveryPath;
    private readonly TimeSpan _reconnectDelay;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _startGate = new();

    private Task? _pump;
    private WhatsAppSnapshot _current;
    private long _lastSequence;
    private string? _announcedState;
    private volatile bool _supportsMarkAllRead;

    public ZapFastSummarySource(string? discoveryPath = null, TimeSpan? reconnectDelay = null)
    {
        _discoveryPath = discoveryPath ?? DefaultDiscoveryPath;
        _reconnectDelay = reconnectDelay ?? TimeSpan.FromSeconds(1);
        _current = Offline(WhatsAppAvailability.Disconnected);
    }

    public static string DefaultDiscoveryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WhatBar",
        "zapfast-bridge.json");

    public WhatsAppSnapshot Current => Volatile.Read(ref _current);

    public bool SupportsMarkAllRead => _supportsMarkAllRead;

    public event EventHandler<WhatsAppSnapshot>? SnapshotChanged;

    public void Start()
    {
        lock (_startGate)
        {
            _pump ??= Task.Run(() => PumpAsync(_stop.Token));
        }
    }

    public async Task<ChatOpenResult> OpenChatAsync(
        string accountId,
        string chatId,
        long generation,
        CancellationToken cancellationToken = default)
    {
        var snapshot = Current;
        if (snapshot.Availability != WhatsAppAvailability.Connected
            || snapshot.Account is null)
        {
            return ChatOpenResult.Failed("ZapFast is not available.");
        }

        if (!string.Equals(accountId, snapshot.Account.AccountId, StringComparison.Ordinal))
        {
            return ChatOpenResult.Failed("Account changed.");
        }

        // The generation belongs to the rendered row, not to whatever the
        // source holds when the click is handled. A newer or older snapshot
        // makes that row stale.
        if (generation <= 0 || generation != snapshot.Generation)
        {
            return ChatOpenResult.Failed("This conversation list is out of date.");
        }

        if (snapshot.Chats.All(chat => chat.ChatId != chatId))
        {
            return ChatOpenResult.Failed("That conversation is no longer available.");
        }

        var discovery = TryReadDiscovery();
        if (discovery is null || string.IsNullOrWhiteSpace(discovery.CommandPipe))
        {
            return ChatOpenResult.Failed("ZapFast navigation is unavailable.");
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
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
            await writer.WriteLineAsync($"{HandshakePrefix}{discovery.Token}").ConfigureAwait(false);
            var request = JsonSerializer.Serialize(new
            {
                schema = ProtocolSchema,
                account_id = snapshot.Account.AccountId,
                chat_id = chatId,
                generation = generation,
            });
            await writer.WriteLineAsync(request).ConfigureAwait(false);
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
                return ChatOpenResult.Failed("ZapFast did not answer.");
            }

            var response = JsonSerializer.Deserialize<NavigationResponseDto>(line);
            return response?.Ok == true
                ? ChatOpenResult.Opened()
                : ChatOpenResult.Failed(response?.Error ?? "ZapFast could not open that conversation.");
        }
        catch (OperationCanceledException)
        {
            return ChatOpenResult.Failed("ZapFast did not respond.");
        }
        catch (TimeoutException)
        {
            return ChatOpenResult.Failed("ZapFast navigation is unavailable.");
        }
        catch (IOException)
        {
            return ChatOpenResult.Failed("ZapFast navigation is unavailable.");
        }
        catch (JsonException)
        {
            return ChatOpenResult.Failed("ZapFast returned an invalid navigation result.");
        }
    }

    public async Task<MarkAllReadResult> MarkAllReadAsync(
        string accountId,
        long generation,
        CancellationToken cancellationToken = default)
    {
        var snapshot = Current;
        if (snapshot.Availability != WhatsAppAvailability.Connected
            || snapshot.Account is null)
        {
            return MarkAllReadResult.Rejected("ZapFast is not available.");
        }

        if (!string.Equals(accountId, snapshot.Account.AccountId, StringComparison.Ordinal))
        {
            return MarkAllReadResult.Rejected("Account changed.");
        }

        if (generation <= 0 || generation != snapshot.Generation)
        {
            return MarkAllReadResult.Rejected("This conversation list is out of date.");
        }

        var discovery = TryReadDiscovery();
        if (discovery is null
            || !discovery.HasReadAll
            || string.IsNullOrWhiteSpace(discovery.CommandPipe))
        {
            return MarkAllReadResult.Rejected("This ZapFast build does not support marking all chats read.");
        }

        var requestId = Guid.NewGuid().ToString("N");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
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
            await writer.WriteLineAsync($"{HandshakePrefix}{discovery.Token}").ConfigureAwait(false);
            var request = JsonSerializer.Serialize(new
            {
                schema = ReadAllSchema,
                type = "read_all",
                account_id = snapshot.Account.AccountId,
                generation,
                request_id = requestId,
            });
            await writer.WriteLineAsync(request).ConfigureAwait(false);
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
                return MarkAllReadResult.Uncertain("ZapFast did not confirm the operation.");
            }

            var response = JsonSerializer.Deserialize<ReadAllResponseDto>(line);
            if (response is null
                || response.Schema != ReadAllSchema
                || !string.Equals(response.RequestId, requestId, StringComparison.Ordinal))
            {
                return MarkAllReadResult.Uncertain("ZapFast returned an invalid read result.");
            }

            return response.State?.ToLowerInvariant() switch
            {
                "completed" => new MarkAllReadResult(
                    MarkAllReadState.Completed,
                    response.Marked,
                    response.LockedSkipped,
                    response.Skipped,
                    response.SyncFailed,
                    response.PendingSync),
                "partial" => new MarkAllReadResult(
                    MarkAllReadState.Partial,
                    response.Marked,
                    response.LockedSkipped,
                    response.Skipped,
                    response.SyncFailed,
                    response.PendingSync,
                    response.Error),
                "rejected" => MarkAllReadResult.Rejected(
                    response.Error ?? "ZapFast rejected the request."),
                "uncertain" => MarkAllReadResult.Uncertain(
                    response.Error ?? "ZapFast could not confirm the operation."),
                _ => MarkAllReadResult.Uncertain("ZapFast returned an unknown read result."),
            };
        }
        catch (OperationCanceledException)
        {
            return MarkAllReadResult.Uncertain("ZapFast did not confirm the operation.");
        }
        catch (TimeoutException)
        {
            return MarkAllReadResult.Uncertain("ZapFast did not confirm the operation.");
        }
        catch (IOException)
        {
            return MarkAllReadResult.Uncertain("ZapFast stopped responding; the outcome is uncertain.");
        }
        catch (JsonException)
        {
            return MarkAllReadResult.Uncertain("ZapFast returned an invalid read result.");
        }
    }

    public async ValueTask DisposeAsync()
    {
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

    private async Task PumpAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var discovery = TryReadDiscovery();
            if (discovery is null)
            {
                Announce(Offline(WhatsAppAvailability.Disconnected));
                await DelayAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            Announce(Offline(WhatsAppAvailability.Reconnecting));
            try
            {
                await ReadBridgeAsync(discovery, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                // A closed pipe, a replaced discovery file or an unreadable
                // frame all mean the same: retire the rows and retry.
            }

            Announce(Offline(WhatsAppAvailability.Disconnected));
            await DelayAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReadBridgeAsync(ZapFastDiscovery discovery, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeClientStream(
            ".",
            discovery.Pipe,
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
        await writer.WriteLineAsync($"{HandshakePrefix}{discovery.Token}").ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

        using var reader = new StreamReader(
            pipe,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 16 * 1024,
            leaveOpen: true);

        // A new connection may belong to a restarted bridge whose sequence
        // starts again; accept its first complete snapshot.
        _lastSequence = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                return;
            }

            if (line.Length == 0 || line.Length > 1024 * 1024)
            {
                continue;
            }

            if (BridgeFrame.TryParse(line, out var snapshot) && IsFresh(snapshot))
            {
                _lastSequence = snapshot.Generation;
                Announce(snapshot);
            }
        }
    }

    private bool IsFresh(WhatsAppSnapshot snapshot)
    {
        // The producer's sequence is global and monotonic for a bridge
        // process, including lock, disconnect and account changes. Reject any
        // older frame even when its account differs: a stale authorized frame
        // must never overwrite a newer locked or disconnected snapshot.
        return snapshot.Generation > _lastSequence;
    }

    private ZapFastDiscovery? TryReadDiscovery()
    {
        var discovery = ZapFastDiscovery.TryRead(_discoveryPath);
        _supportsMarkAllRead = discovery?.HasReadAll == true;
        return discovery;
    }

    private void Announce(WhatsAppSnapshot snapshot)
    {
        var stateKey = $"{snapshot.Availability}:{snapshot.Generation}:{snapshot.Account?.AccountId}:{snapshot.Chats.Count}:{snapshot.Foreground}:{snapshot.ForegroundChatId}:{snapshot.NotificationOwner}:{CallKey(snapshot.Call)}";
        if (stateKey == _announcedState)
        {
            return;
        }

        _announcedState = stateKey;
        Volatile.Write(ref _current, snapshot);
        SnapshotChanged?.Invoke(this, snapshot);
    }

    private static string CallKey(CallSummary? call) => call is null
        ? "none"
        : $"{call.State}:{call.Generation}:{call.Incoming}:{call.Video}:{call.ChatId}:{call.CallerName}:{call.Outcome}:{call.Anonymous}:{call.CallId}:{call.ActionToken}";

    private WhatsAppSnapshot Offline(WhatsAppAvailability availability) => new(
        SummarySourceKind.ZapFast,
        availability,
        null,
        Array.Empty<ChatSummary>(),
        DateTimeOffset.Now);

    private Task DelayAsync(CancellationToken cancellationToken) =>
        Task.Delay(_reconnectDelay, cancellationToken);

    private sealed class NavigationResponseDto
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }

    private sealed class ReadAllResponseDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("request_id")]
        public string? RequestId { get; set; }

        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("marked")]
        public int Marked { get; set; }

        [JsonPropertyName("locked_skipped")]
        public int LockedSkipped { get; set; }

        [JsonPropertyName("skipped")]
        public int Skipped { get; set; }

        [JsonPropertyName("sync_failed")]
        public int SyncFailed { get; set; }

        [JsonPropertyName("pending_sync")]
        public int PendingSync { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }
}

/// <summary>Parses the newline-delimited snapshots from the ZapFast bridge.</summary>
internal static class BridgeFrame
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static bool TryParse(string json, out WhatsAppSnapshot snapshot)
    {
        snapshot = null!;
        SnapshotDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<SnapshotDto>(json, Options);
        }
        catch (JsonException)
        {
            return false;
        }

        if (dto is null || dto.Schema != ZapFastSummarySource.ProtocolSchema)
        {
            return false;
        }

        var locked = dto.Locked
            || string.Equals(dto.State, "locked", StringComparison.OrdinalIgnoreCase);
        if (locked)
        {
            snapshot = new WhatsAppSnapshot(
                SummarySourceKind.ZapFast,
                WhatsAppAvailability.Locked,
                null,
                Array.Empty<ChatSummary>(),
                DateTimeOffset.Now,
                dto.Sequence)
            {
                Call = ToCall(dto.Call, forceAnonymous: true),
            };
            return true;
        }

        var availability = dto.State?.ToLowerInvariant() switch
        {
            "connected" => WhatsAppAvailability.Connected,
            "reconnecting" => WhatsAppAvailability.Reconnecting,
            "disconnected" => WhatsAppAvailability.Disconnected,
            "locked" => WhatsAppAvailability.Locked,
            _ => WhatsAppAvailability.Reconnecting,
        };

        var account = availability == WhatsAppAvailability.Connected && dto.Account is not null
            ? new AccountSummary(dto.Account.Id, dto.Account.Label, dto.Account.Multiple)
            : null;

        var chats = availability == WhatsAppAvailability.Connected
            ? (dto.Chats ?? Array.Empty<ChatDto>()).Select(ToSummary).ToArray()
            : Array.Empty<ChatSummary>();

        snapshot = new WhatsAppSnapshot(
            SummarySourceKind.ZapFast,
            availability,
            account,
            chats,
            DateTimeOffset.Now,
            dto.Sequence)
        {
            Foreground = availability == WhatsAppAvailability.Connected && dto.Foreground,
            ForegroundChatId = availability == WhatsAppAvailability.Connected
                ? dto.ForegroundChat
                : null,
            NotificationOwner = string.Equals(
                dto.NotificationOwner,
                "whatbar",
                StringComparison.OrdinalIgnoreCase)
                ? "whatbar"
                : "zapfast",
            Call = ToCall(
                dto.Call,
                forceAnonymous: availability != WhatsAppAvailability.Connected),
        };
        return true;
    }

    private static CallSummary? ToCall(CallDto? call, bool forceAnonymous)
    {
        if (call is null || call.Schema != 1 || call.Generation <= 0)
        {
            return null;
        }

        var state = call.State?.ToLowerInvariant() switch
        {
            "ringing" => CallState.Ringing,
            "active" => CallState.Active,
            "ended" => CallState.Ended,
            _ => CallState.Unknown,
        };
        if (state == CallState.Unknown)
        {
            return new CallSummary(
                CallState.Unknown,
                call.Generation,
                call.Direction == "incoming",
                call.Video,
                Anonymous: true);
        }

        var incoming = string.Equals(
            call.Direction,
            "incoming",
            StringComparison.OrdinalIgnoreCase);
        var anonymous = forceAnonymous || call.Anonymous;
        return new CallSummary(
            state,
            call.Generation,
            incoming,
            call.Video,
            anonymous ? null : call.Chat,
            anonymous ? null : call.Caller,
            anonymous ? null : call.Outcome,
            anonymous,
            string.IsNullOrWhiteSpace(call.Id) ? null : call.Id,
            anonymous && forceAnonymous ? null : call.Token);
    }

    private static ChatSummary ToSummary(ChatDto chat) => new(
        chat.Id,
        chat.Name,
        chat.Preview,
        DateTimeOffset.FromUnixTimeSeconds(chat.LastActivity),
        Math.Max(0, chat.Unread),
        chat.MarkedUnread,
        chat.Muted,
        chat.Archived,
        chat.Locked,
        chat.Pinned,
        chat.PinnedAt,
        chat.Group,
        string.IsNullOrWhiteSpace(chat.Sender) ? null : chat.Sender);

    private sealed class SnapshotDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("sequence")]
        public long Sequence { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("locked")]
        public bool Locked { get; set; }

        [JsonPropertyName("account")]
        public AccountDto? Account { get; set; }

        [JsonPropertyName("chats")]
        public ChatDto[]? Chats { get; set; }

        [JsonPropertyName("foreground")]
        public bool Foreground { get; set; }

        [JsonPropertyName("foreground_chat")]
        public string? ForegroundChat { get; set; }

        [JsonPropertyName("notification_owner")]
        public string? NotificationOwner { get; set; }

        [JsonPropertyName("call")]
        public CallDto? Call { get; set; }
    }

    private sealed class CallDto
    {
        [JsonPropertyName("schema")]
        public int Schema { get; set; }

        [JsonPropertyName("generation")]
        public long Generation { get; set; }

        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("token")]
        public string? Token { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("direction")]
        public string? Direction { get; set; }

        [JsonPropertyName("video")]
        public bool Video { get; set; }

        [JsonPropertyName("chat")]
        public string? Chat { get; set; }

        [JsonPropertyName("caller")]
        public string? Caller { get; set; }

        [JsonPropertyName("outcome")]
        public string? Outcome { get; set; }

        [JsonPropertyName("anonymous")]
        public bool Anonymous { get; set; }
    }

    private sealed class AccountDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("label")]
        public string Label { get; set; } = string.Empty;

        [JsonPropertyName("multiple")]
        public bool Multiple { get; set; }
    }

    private sealed class ChatDto
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("preview")]
        public string Preview { get; set; } = string.Empty;

        [JsonPropertyName("last_activity")]
        public long LastActivity { get; set; }

        [JsonPropertyName("unread")]
        public int Unread { get; set; }

        [JsonPropertyName("marked_unread")]
        public bool MarkedUnread { get; set; }

        [JsonPropertyName("muted")]
        public bool Muted { get; set; }

        [JsonPropertyName("archived")]
        public bool Archived { get; set; }

        [JsonPropertyName("locked")]
        public bool Locked { get; set; }

        [JsonPropertyName("pinned")]
        public bool Pinned { get; set; }

        [JsonPropertyName("pinned_at")]
        public long PinnedAt { get; set; }

        [JsonPropertyName("group")]
        public bool Group { get; set; }

        /// <summary>
        /// The latest group-message push name, when ZapFast supplied one.
        /// Absence means there is no safe prefix; never substitute an id.
        /// </summary>
        [JsonPropertyName("sender")]
        public string? Sender { get; set; }
    }
}
