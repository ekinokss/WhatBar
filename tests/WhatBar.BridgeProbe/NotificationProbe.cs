using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.BridgeProbe;

/// <summary>
/// M3E1 synthetic verification: the real summary and notification sources run
/// against a local fixture that speaks the full snapshot/command/event
/// contract. No WhatsApp account, installed ZapFast or native toast is used.
/// </summary>
internal static class NotificationProbe
{
    private static int _eventSequence;

    public static async Task<string?> RunAsync(string root)
    {
        var directory = Path.Combine(root, "notifications");
        Directory.CreateDirectory(directory);
        var discovery = Path.Combine(directory, "bridge.json");

        await using var server = new NotificationFixtureServer(discovery);
        server.Publish(Fixture(1, foreground: false, foregroundChat: null, alphaUnread: 1));

        await using var summaries = new ZapFastSummarySource(
            discovery,
            TimeSpan.FromMilliseconds(100));
        summaries.Start();
        if (!await WaitAsync(
                () => summaries.Current is
                {
                    Availability: WhatsAppAvailability.Connected,
                    Account.AccountId: "fixture-account",
                    Chats.Count: > 0,
                },
                "connected notification fixture").ConfigureAwait(false))
        {
            return "notification fixture did not deliver a connected snapshot";
        }

        if (summaries.Current.NotificationOwner != "zapfast"
            || summaries.Current.Foreground)
        {
            return "the initial snapshot did not report ZapFast message ownership and no foreground";
        }

        var ready = true;
        var tracker = new NotificationCandidateTracker();
        var received = new ConcurrentQueue<IncomingMessageEvent>();
        await using var notifications = new ZapFastNotificationSource(
            () => summaries.Current,
            discovery,
            TimeSpan.FromMilliseconds(100));
        notifications.EventReceived += (_, message) =>
        {
            received.Enqueue(message);
            _ = tracker.Offer(
                message,
                summaries.Current,
                MessageNotificationSettings.Default,
                ready);
        };
        notifications.Start(() => ready);

        if (!await WaitAsync(
                () => notifications.Ownership.Owned && server.HasSubscriber,
                "verified message ownership").ConfigureAwait(false))
        {
            return $"ownership was not granted: {notifications.Ownership.Reason}";
        }

        if (server.OwnerRequests.Count != 1
            || server.OwnerRequests[0].AccountId != "fixture-account"
            || server.OwnerRequests[0].Generation != 1
            || !server.OwnerRequests[0].Ready)
        {
            return "the ownership request did not carry the current account, generation and readiness";
        }

        // A genuine live event reaches the real consumer with exact identities.
        server.SendEvent(WireEvent(1, "alpha", "m1", foreground: false, foregroundChat: null));
        if (!await WaitAsync(() => received.Count == 1, "the first live event").ConfigureAwait(false))
        {
            return "the live event did not reach WhatBar";
        }

        var first = received.Single();
        if (first.AccountId != "fixture-account"
            || first.ChatId != "alpha"
            || first.MessageId != "m1"
            || first.Schema != 1
            || first.Generation != 1)
        {
            return "the delivered event lost its account/chat/message identity";
        }

        if (tracker.Pending.Count != 1
            || tracker.Pending[0].Message.MessageId != "m1")
        {
            return "the eligible live event did not become one pending candidate";
        }

        // Re-delivery of the same identity is not a second notification.
        server.SendEvent(WireEvent(1, "alpha", "m1", foreground: false, foregroundChat: null));
        await Task.Delay(200).ConfigureAwait(false);
        if (tracker.Pending.Count != 1)
        {
            return "a duplicate event created a second candidate";
        }

        // A grouped chat replaces its pending candidate; it never stacks.
        server.SendEvent(WireEvent(1, "alpha", "m2", foreground: false, foregroundChat: null));
        if (!await WaitAsync(
                () => tracker.Pending.Count == 1
                    && tracker.Pending[0].Message.MessageId == "m2",
                "grouped replacement").ConfigureAwait(false))
        {
            return "S-017 grouping did not replace the pending candidate for the same chat";
        }

        // S-020: positive foreground evidence from the event suppresses.
        var active = MessageNotificationPolicy.Evaluate(
            Event(1, "alpha", "m3", foreground: true, foregroundChat: "alpha"),
            summaries.Current,
            MessageNotificationSettings.Default,
            hostReady: true,
            alreadySeen: false);
        if (active.IsCandidate
            || active.Reason != NotificationSuppressionReason.ActiveChat)
        {
            return "an event for the positively foreground chat was not suppressed";
        }

        // S-020 also uses the authoritative snapshot when the event is stale.
        server.Publish(Fixture(2, foreground: true, foregroundChat: "alpha", alphaUnread: 1));
        if (!await WaitAsync(
                () => summaries.Current.Generation == 2 && summaries.Current.Foreground,
                "foreground snapshot").ConfigureAwait(false))
        {
            return "the foreground snapshot did not arrive";
        }

        var activeBySnapshot = MessageNotificationPolicy.Evaluate(
            Event(2, "alpha", "a1", foreground: false, foregroundChat: null),
            summaries.Current,
            MessageNotificationSettings.Default,
            hostReady: true,
            alreadySeen: false);
        if (activeBySnapshot.IsCandidate
            || activeBySnapshot.Reason != NotificationSuppressionReason.ActiveChat)
        {
            return "the authoritative foreground chat did not suppress its own event";
        }

        // S-013: muted chats are silent by default and eligible when opted in.
        var mutedDefault = MessageNotificationPolicy.Evaluate(
            Event(2, "bravo", "b2", foreground: false, foregroundChat: null),
            summaries.Current,
            MessageNotificationSettings.Default,
            hostReady: true,
            alreadySeen: false);
        if (mutedDefault.IsCandidate
            || mutedDefault.Reason != NotificationSuppressionReason.MutedChat)
        {
            return "a muted chat notified while S-013 was off";
        }

        var mutedOptIn = MessageNotificationPolicy.Evaluate(
            Event(2, "bravo", "b2", foreground: false, foregroundChat: null),
            summaries.Current,
            MessageNotificationSettings.Default with { NotifyMutedChats = true },
            hostReady: true,
            alreadySeen: false);
        if (!mutedOptIn.IsCandidate)
        {
            return "S-013 did not admit an eligible muted-chat event";
        }

        var notificationsOff = MessageNotificationPolicy.Evaluate(
            Event(2, "echo", "e1", foreground: false, foregroundChat: null),
            summaries.Current,
            MessageNotificationSettings.Default with { Enabled = false },
            hostReady: true,
            alreadySeen: false);
        if (notificationsOff.IsCandidate
            || notificationsOff.Reason != NotificationSuppressionReason.NotificationsDisabled)
        {
            return "S-010 off still produced a candidate";
        }

        var notReady = MessageNotificationPolicy.Evaluate(
            Event(2, "echo", "e1", foreground: false, foregroundChat: null),
            summaries.Current,
            MessageNotificationSettings.Default,
            hostReady: false,
            alreadySeen: false);
        if (notReady.IsCandidate
            || notReady.Reason != NotificationSuppressionReason.HostNotReady)
        {
            return "an unready WhatBar still produced a candidate";
        }

        // A locked chat is never authorized, even when an event names it.
        var lockedChat = MessageNotificationPolicy.Evaluate(
            Event(2, "delta", "d1", foreground: false, foregroundChat: null),
            summaries.Current,
            MessageNotificationSettings.Default,
            hostReady: true,
            alreadySeen: false);
        if (lockedChat.IsCandidate
            || lockedChat.Reason != NotificationSuppressionReason.ChatLocked)
        {
            return "a locked chat produced a candidate";
        }

        // S-019: authoritative read state retracts the pending candidate.
        server.Publish(Fixture(3, foreground: false, foregroundChat: null, alphaUnread: 0));
        if (!await WaitAsync(
                () => summaries.Current.Generation == 3,
                "read snapshot").ConfigureAwait(false))
        {
            return "the read snapshot did not arrive";
        }

        var retractions = tracker.ObserveSnapshot(summaries.Current);
        if (tracker.Pending.Count != 0
            || !retractions.Any(entry =>
                entry.ChatId == "alpha"
                && entry.MessageId == "m2"
                && entry.Reason == NotificationSuppressionReason.ChatRead))
        {
            return "S-019 did not retract the read chat's pending candidate";
        }

        // A stale snapshot cannot retract a newer candidate.
        var newer = Event(9, "alpha", "m9", foreground: false, foregroundChat: null);
        var staleTracker = new NotificationCandidateTracker();
        if (!staleTracker.Offer(
                newer,
                TrackerSnapshot(9, alphaUnread: 1),
                MessageNotificationSettings.Default,
                hostReady: true).IsCandidate)
        {
            return "the newer stale-check candidate was not accepted";
        }

        _ = staleTracker.ObserveSnapshot(TrackerSnapshot(4, alphaUnread: 1));
        if (staleTracker.Pending.Count != 1)
        {
            return "an older snapshot retracted a newer candidate";
        }

        // No second WhatBar instance may take the same lease.
        if (!Mutex.TryOpenExisting(server.OwnerMutexName, out var liveness))
        {
            return "the first owner did not hold the discovery file's liveness mutex";
        }

        liveness.Dispose();
        await using (var second = new ZapFastNotificationSource(
            () => summaries.Current,
            discovery,
            TimeSpan.FromMilliseconds(100)))
        {
            second.Start(() => true);
            if (!await WaitAsync(
                    () => second.Ownership.Reason.Contains(
                        "another WhatBar instance",
                        StringComparison.Ordinal),
                    "the second-instance refusal").ConfigureAwait(false))
            {
                return $"a second WhatBar instance was not refused the message-toast lease ({second.Ownership.Reason})";
            }
        }

        if (server.OwnerRequests.Count != 1)
        {
            return "a second instance sent an overlapping ownership request";
        }

        // A pending candidate on another chat is cleared by the lock epoch.
        server.SendEvent(WireEvent(3, "echo", "e2", foreground: false, foregroundChat: null));
        if (!await WaitAsync(
                () => tracker.Pending.Count == 1,
                "a pending candidate before the lock").ConfigureAwait(false))
        {
            return "the lock-clearing candidate did not arrive";
        }

        // A lock drops ownership and closes the live subscription.
        server.Publish(new
        {
            schema = 1,
            sequence = 10,
            generated_at = 1_700_000_010,
            state = "locked",
            locked = true,
            account = (object?)null,
            chats = Array.Empty<object>(),
            foreground = false,
            foreground_chat = (string?)null,
            notification_owner = "zapfast",
        });
        // The real bridge closes the event connection on a privacy transition.
        server.DropSubscriber();
        if (!await WaitAsync(
                () => !notifications.Ownership.Owned
                    && !server.HasSubscriber
                    && summaries.Current.Availability == WhatsAppAvailability.Locked,
                "ownership revocation on lock").ConfigureAwait(false))
        {
            return "a lock did not revoke message ownership";
        }

        var lockRetractions = tracker.ObserveSnapshot(summaries.Current);
        if (tracker.Pending.Count != 0
            || lockRetractions.Count == 0
            || lockRetractions.Any(entry =>
                entry.Reason != NotificationSuppressionReason.BridgeNotAuthorized))
        {
            return "a lock left pending candidates or retracted them for the wrong reason";
        }

        // Back to connected under the same account and ownership returns.
        server.Publish(Fixture(11, foreground: false, foregroundChat: null, alphaUnread: 1));
        if (!await WaitAsync(
                () => notifications.Ownership.Owned && server.HasSubscriber,
                "ownership recovery").ConfigureAwait(false))
        {
            return "ownership did not recover after unlock";
        }

        // Readiness is verified before every handoff.
        var activeLease = server.ActiveLease;
        ready = false;
        server.DropSubscriber();
        if (!await WaitAsync(
                () => !notifications.Ownership.Owned,
                "ownership loss after the event pipe drops").ConfigureAwait(false))
        {
            return "a dropped event pipe left ownership active";
        }

        if (!await WaitAsync(
                () => server.ReleaseRequests.Any(release =>
                    release.Accepted && release.Lease == activeLease),
                "a lease-qualified release").ConfigureAwait(false))
        {
            return $"WhatBar did not release the exact active lease {activeLease}";
        }

        var requestsBefore = server.OwnerRequests.Count;
        await Task.Delay(400).ConfigureAwait(false);
        if (server.OwnerRequests.Count != requestsBefore
            || notifications.Ownership.Owned)
        {
            return "WhatBar requested ownership while its native path was not ready";
        }

        // A fixture-denied generation fails closed and never subscribes.
        server.DenyOwnership = "Stale ownership request";
        ready = true;
        if (!await WaitAsync(
                () => !notifications.Ownership.Owned
                    && notifications.Ownership.Reason == "Stale ownership request",
                "the denied ownership").ConfigureAwait(false))
        {
            return $"a denied ownership did not fail closed: {notifications.Ownership.Reason}";
        }

        if (server.HasSubscriber)
        {
            return "a denied ownership still opened an event subscription";
        }

        server.DenyOwnership = null;
        if (!await WaitAsync(
                () => notifications.Ownership.Owned && server.HasSubscriber,
                "ownership after a denial clears").ConfigureAwait(false))
        {
            return "ownership did not recover after the denial cleared";
        }

        // A changed account drops the old lease; the fixture then refuses so
        // the retry loop cannot mask the transition.
        server.DenyOwnership = "Account changed";
        server.Publish(new
        {
            schema = 1,
            sequence = 20,
            generated_at = 1_700_000_020,
            state = "connected",
            locked = false,
            account = new { id = "other-account", label = "Other", multiple = true },
            chats = new[]
            {
                new
                {
                    id = "other-chat",
                    name = "Other chat",
                    preview = "Other preview",
                    last_activity = 1_700_000_020,
                    unread = 1,
                    marked_unread = false,
                    muted = false,
                    archived = false,
                    locked = false,
                    pinned = false,
                    pinned_at = 0,
                },
            },
            foreground = false,
            foreground_chat = (string?)null,
            notification_owner = "zapfast",
        });
        server.DropSubscriber();
        if (!await WaitAsync(
                () => !notifications.Ownership.Owned
                    && notifications.Ownership.Reason == "Account changed",
                "the account-change revocation").ConfigureAwait(false))
        {
            return $"an account change did not revoke message ownership ({notifications.Ownership.Reason})";
        }

        if (summaries.Current.Account?.AccountId != "other-account"
            || summaries.Current.Chats.Any(chat => chat.ChatId == "alpha"))
        {
            return "the account-change snapshot retained the previous account's rows";
        }

        return null;
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        Console.Error.WriteLine($"timed out waiting for {what}");
        return false;
    }

    private static WhatsAppSnapshot TrackerSnapshot(long sequence, int alphaUnread) =>
        new(
            SummarySourceKind.ZapFast,
            WhatsAppAvailability.Connected,
            new AccountSummary("fixture-account", "Test Account"),
            new[]
            {
                new ChatSummary(
                    "alpha",
                    "Alpha",
                    "preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    alphaUnread),
                new ChatSummary(
                    "bravo",
                    "Bravo muted",
                    "preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    2,
                    Muted: true),
                new ChatSummary(
                    "delta",
                    "Delta locked",
                    "preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    3,
                    Locked: true),
                new ChatSummary(
                    "echo",
                    "Echo marked",
                    string.Empty,
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    0,
                    MarkedUnread: true),
            },
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
            sequence);

    private static object Fixture(
        long sequence,
        bool foreground,
        string? foregroundChat,
        int alphaUnread) => new
    {        schema = 1,
        sequence,
        generated_at = 1_700_000_000 + sequence,
        state = "connected",
        locked = false,
        account = new { id = "fixture-account", label = "Test Account", multiple = false },
        chats = new object[]
        {
            Chat("alpha", "Alpha", "preview", 5, alphaUnread),
            Chat("bravo", "Bravo muted", "preview", 4, 2, muted: true),
            Chat("delta", "Delta locked", "preview", 3, 3, locked: true),
            Chat("echo", "Echo marked", string.Empty, 2, 0, marked: true),
        },
        foreground,
        foreground_chat = foregroundChat,
        notification_owner = "zapfast",
    };

    private static object Chat(
        string id,
        string name,
        string preview,
        long activity,
        int unread,
        bool muted = false,
        bool marked = false,
        bool locked = false) => new
    {
        id,
        name,
        preview,
        last_activity = 1_700_000_000 + activity,
        unread,
        marked_unread = marked,
        muted,
        archived = false,
        locked,
        pinned = false,
        pinned_at = 0,
    };

    private static object WireEvent(
        long generation,
        string chat,
        string message,
        bool foreground,
        string? foregroundChat) => new
    {
        schema = 1,
        type = "incoming",
        sequence = Interlocked.Increment(ref _eventSequence),
        generation,
        account_id = "fixture-account",
        chat_id = chat,
        message_id = message,
        timestamp = 1_700_000_000,
        foreground,
        foreground_chat = foregroundChat,
        muted = chat == "bravo",
        archived = false,
        group = false,
    };

    private static IncomingMessageEvent Event(
        long generation,
        string chat,
        string message,
        bool foreground,
        string? foregroundChat) =>
        new(
            1,
            1,
            generation,
            "fixture-account",
            chat,
            message,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
            foreground,
            foregroundChat,
            chat == "bravo",
            false,
            false);
}

/// <summary>
/// A local stand-in for the ZapFast bridge. It implements the same three pipes
/// and discovery fields; it never touches WhatsApp. Synthetic only.
/// </summary>
internal sealed class NotificationFixtureServer : IAsyncDisposable
{
    private readonly string _discoveryPath;
    private readonly object _gate = new();
    private readonly List<StreamWriter> _snapshotClients = new();
    private readonly ConcurrentQueue<OwnerRequestRecord> _ownerRequests = new();
    private readonly ConcurrentQueue<NavigationRecord> _navigation = new();
    private readonly ConcurrentQueue<CallActionRecord> _callActions = new();
    private readonly string _token = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    private readonly string _pipe = $"whatbar-notify-{Guid.NewGuid():N}";
    private readonly string _commandPipe;
    private readonly string _eventPipe;
    private readonly string _ownerMutex;
    private readonly CancellationTokenSource _stop = new();

    private NamedPipeServerStream? _snapshotListener;
    private NamedPipeServerStream? _commandListener;
    private NamedPipeServerStream? _eventListener;
    private StreamWriter? _eventWriter;
    private Task? _snapshotAccept;
    private Task? _commandAccept;
    private Task? _eventAccept;
    private string _latest = "{}";
    private long _leaseCounter;
    private long _activeLease;
    private long _eventSubscriptions;
    private readonly ConcurrentQueue<ReleaseRecord> _releases = new();

    public NotificationFixtureServer(string discoveryPath)
    {
        _discoveryPath = discoveryPath;
        _commandPipe = $"{_pipe}-cmd";
        _eventPipe = $"{_pipe}-event";
        _ownerMutex = $"Local\\whatbar-notify-{Guid.NewGuid():N}";
        Start();
    }

    public bool HasSubscriber
    {
        get
        {
            lock (_gate)
            {
                return _eventWriter is not null;
            }
        }
    }

    public IReadOnlyList<OwnerRequestRecord> OwnerRequests => _ownerRequests.ToArray();

    public IReadOnlyList<NavigationRecord> NavigationRequests => _navigation.ToArray();

    public IReadOnlyList<CallActionRecord> CallActionRequests => _callActions.ToArray();

    public event Action<CallActionRecord>? CallActionReceived;

    public IReadOnlyList<ReleaseRecord> ReleaseRequests => _releases.ToArray();

    public long EventSubscriptions
    {
        get
        {
            lock (_gate)
            {
                return _eventSubscriptions;
            }
        }
    }

    public long ActiveLease
    {
        get
        {
            lock (_gate)
            {
                return _activeLease;
            }
        }
    }

    /// <summary>Response for a call action; set null to close without one.</summary>
    public string? CallActionResponse { get; set; } =
        "{\"ok\":true,\"outcome\":\"accepted\",\"error\":null}";

    /// <summary>Delay before a call action response, for timeout races.</summary>
    public int CallActionDelayMs { get; set; }

    public string OwnerMutexName => _ownerMutex;

    public string? DenyOwnership { get; set; }

    public void Publish(object snapshot)
    {
        var json = JsonSerializer.Serialize(snapshot);
        lock (_gate)
        {
            _latest = json;
            foreach (var client in _snapshotClients.ToArray())
            {
                try
                {
                    client.WriteLine(json);
                    client.Flush();
                }
                catch (Exception exception)
                    when (exception is IOException
                        or InvalidOperationException)
                {
                    _snapshotClients.Remove(client);
                    try
                    {
                        client.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }
            }
        }
    }

    public void SendEvent(object message)
    {
        var json = JsonSerializer.Serialize(message);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (true)
        {
            lock (_gate)
            {
                if (_eventWriter is not null)
                {
                    try
                    {
                        _eventWriter.WriteLine(json);
                        _eventWriter.Flush();
                        return;
                    }
                    catch (Exception exception)
                        when (exception is IOException
                            or InvalidOperationException)
                    {
                        _eventWriter.Dispose();
                        _eventWriter = null;
                    }
                }
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new InvalidOperationException("no event subscriber");
            }

            Thread.Sleep(20);
        }
    }

    public void DropSubscriber()
    {
        lock (_gate)
        {
            try
            {
                _eventWriter?.Dispose();
            }
            catch (Exception exception)
                when (exception is IOException or ObjectDisposedException)
            {
            }

            _eventWriter = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _snapshotListener?.Dispose();
        _commandListener?.Dispose();
        _eventListener?.Dispose();
        DropSubscriber();
        lock (_gate)
        {
            foreach (var client in _snapshotClients)
            {
                client.Dispose();
            }

            _snapshotClients.Clear();
        }

        foreach (var task in new[] { _snapshotAccept, _commandAccept, _eventAccept })
        {
            if (task is not null)
            {
                try
                {
                    await task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
                catch (IOException)
                {
                }
            }
        }

        _stop.Dispose();
        try
        {
            File.Delete(_discoveryPath);
        }
        catch (IOException)
        {
        }
    }

    private void Start()
    {
        _snapshotListener = NewPipe(_pipe);
        _commandListener = NewPipe(_commandPipe);
        _eventListener = NewPipe(_eventPipe);
        Directory.CreateDirectory(Path.GetDirectoryName(_discoveryPath)!);
        File.WriteAllText(_discoveryPath, JsonSerializer.Serialize(new
        {
            schema = 1,
            pipe = _pipe,
            command_pipe = _commandPipe,
            event_pipe = _eventPipe,
            owner_mutex = _ownerMutex,
            event_schema = 1,
            ownership_schema = 1,
            token = _token,
            pid = Environment.ProcessId,
        }));

        _snapshotAccept = Task.Run(() => SnapshotLoopAsync(_stop.Token));
        _commandAccept = Task.Run(() => CommandLoopAsync(_stop.Token));
        _eventAccept = Task.Run(() => EventLoopAsync(_stop.Token));
    }

    private async Task SnapshotLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var listener = _snapshotListener;
            if (listener is null)
            {
                return;
            }

            try
            {
                await listener.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                var reader = new StreamReader(listener, Encoding.UTF8, leaveOpen: true);
                var handshake = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (!string.Equals(handshake, $"WHATBAR/1 {_token}", StringComparison.Ordinal))
                {
                    listener.Dispose();
                    _snapshotListener = NewPipe(_pipe);
                    continue;
                }

                var writer = new StreamWriter(
                    listener,
                    new UTF8Encoding(false),
                    leaveOpen: false)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };
                lock (_gate)
                {
                    writer.WriteLine(_latest);
                    _snapshotClients.Add(writer);
                }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (await reader.ReadLineAsync(cancellationToken)
                                   .ConfigureAwait(false) is not null)
                        {
                        }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (IOException)
                    {
                    }
                    finally
                    {
                        lock (_gate)
                        {
                            _snapshotClients.Remove(writer);
                        }
                    }
                }, cancellationToken);

                _snapshotListener = NewPipe(_pipe);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                _snapshotListener = NewPipe(_pipe);
            }
        }
    }

    private async Task CommandLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var listener = _commandListener;
            if (listener is null)
            {
                return;
            }

            try
            {
                await listener.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                var reader = new StreamReader(listener, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(
                    listener,
                    new UTF8Encoding(false),
                    leaveOpen: false)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };

                var handshake = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (!string.Equals(handshake, $"WHATBAR/1 {_token}", StringComparison.Ordinal))
                {
                    _commandListener = NewPipe(_commandPipe);
                    continue;
                }

                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    _commandListener = NewPipe(_commandPipe);
                    continue;
                }

                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                var type = root.TryGetProperty("type", out var typeElement)
                    ? typeElement.GetString()
                    : "navigation";
                if (type == "ownership")
                {
                    var account = root.TryGetProperty("account_id", out var accountElement)
                        ? accountElement.GetString() ?? string.Empty
                        : string.Empty;
                    var generation = root.TryGetProperty("generation", out var generationElement)
                        ? generationElement.GetInt64()
                        : 0;
                    var ready = root.TryGetProperty("ready", out var readyElement)
                        && readyElement.GetBoolean();
                    _ownerRequests.Enqueue(new OwnerRequestRecord(
                        account,
                        generation,
                        ready));

                    if (DenyOwnership is not null)
                    {
                        writer.WriteLine(JsonSerializer.Serialize(new
                        {
                            schema = 1,
                            type = "owner",
                            granted = false,
                            owner = "zapfast",
                            reason = DenyOwnership,
                        }));
                    }
                    else
                    {
                        lock (_gate)
                        {
                            _leaseCounter++;
                            _activeLease = _leaseCounter;
                        }

                        writer.WriteLine(JsonSerializer.Serialize(new
                        {
                            schema = 1,
                            type = "owner",
                            granted = true,
                            owner = "whatbar",
                            account_id = account,
                            generation,
                            lease = _leaseCounter,
                        }));
                    }
                }
                else if (type == "release")
                {
                    var lease = root.TryGetProperty("lease", out var leaseElement)
                        ? leaseElement.GetInt64()
                        : 0;
                    var accepted = false;
                    lock (_gate)
                    {
                        if (lease != 0 && lease == _activeLease)
                        {
                            _activeLease = 0;
                            accepted = true;
                        }
                    }

                    _releases.Enqueue(new ReleaseRecord(lease, accepted));
                    writer.WriteLine(JsonSerializer.Serialize(new
                    {
                        schema = 1,
                        type = "owner",
                        granted = false,
                        owner = "zapfast",
                        reason = accepted
                            ? "released"
                            : "release ignored: not the active lease",
                    }));
                }
                else
                {
                    var account = root.TryGetProperty("account_id", out var accountElement)
                        ? accountElement.GetString() ?? string.Empty
                        : string.Empty;
                    var chat = root.TryGetProperty("chat_id", out var chatElement)
                        ? chatElement.GetString() ?? string.Empty
                        : string.Empty;
                    var generation = root.TryGetProperty("generation", out var generationElement)
                        ? generationElement.GetInt64()
                        : 0;
                    if (type == "call")
                    {
                        var callId = root.TryGetProperty("call_id", out var callIdElement)
                            ? callIdElement.GetString() ?? string.Empty
                            : string.Empty;
                        var token = root.TryGetProperty("token", out var tokenElement)
                            ? tokenElement.GetString() ?? string.Empty
                            : string.Empty;
                        var action = root.TryGetProperty("action", out var actionElement)
                            ? actionElement.GetString() ?? string.Empty
                            : string.Empty;
                        _callActions.Enqueue(new CallActionRecord(
                            account,
                            callId,
                            token,
                            generation,
                            action == "answer"));
                        CallActionReceived?.Invoke(new CallActionRecord(
                            account,
                            callId,
                            token,
                            generation,
                            action == "answer"));
                        if (CallActionDelayMs > 0)
                        {
                            await Task.Delay(CallActionDelayMs, cancellationToken)
                                .ConfigureAwait(false);
                        }

                        if (CallActionResponse is not null)
                        {
                            writer.WriteLine(CallActionResponse);
                        }
                    }
                    else
                    {
                        _navigation.Enqueue(new NavigationRecord(account, chat, generation));
                        writer.WriteLine("{\"ok\":true,\"error\":null}");
                    }
                }

                _commandListener = NewPipe(_commandPipe);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                _commandListener = NewPipe(_commandPipe);
            }
            catch (Exception)
            {
                _commandListener = NewPipe(_commandPipe);
            }
        }
    }

    private async Task EventLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var listener = _eventListener;
            if (listener is null)
            {
                return;
            }

            try
            {
                await listener.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                var reader = new StreamReader(listener, Encoding.UTF8, leaveOpen: false);
                var handshake = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                var subscribe = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                using var writer = new StreamWriter(
                    listener,
                    new UTF8Encoding(false),
                    leaveOpen: false)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };

                if (!string.Equals(handshake, $"WHATBAR/1 {_token}", StringComparison.Ordinal)
                    || subscribe is null)
                {
                    _eventListener = NewPipe(_eventPipe);
                    continue;
                }

                using var document = JsonDocument.Parse(subscribe);
                var root = document.RootElement;
                var type = root.TryGetProperty("type", out var typeElement)
                    ? typeElement.GetString()
                    : null;
                var account = root.TryGetProperty("account_id", out var accountElement)
                    ? accountElement.GetString() ?? string.Empty
                    : string.Empty;
                var generation = root.TryGetProperty("generation", out var generationElement)
                    ? generationElement.GetInt64()
                    : 0;
                var lease = root.TryGetProperty("lease", out var leaseElement)
                    ? leaseElement.GetInt64()
                    : 0;
                var leaseOk = false;
                lock (_gate)
                {
                    leaseOk = lease != 0 && lease == _activeLease;
                }

                if (type != "subscribe" || DenyOwnership is not null || !leaseOk)
                {
                    writer.WriteLine(JsonSerializer.Serialize(new
                    {
                        schema = 1,
                        type = "owner",
                        granted = false,
                        owner = "zapfast",
                        reason = DenyOwnership ?? "Invalid or stale event subscription",
                    }));
                    _eventListener = NewPipe(_eventPipe);
                    continue;
                }

                writer.WriteLine(JsonSerializer.Serialize(new
                {
                    schema = 1,
                    type = "owner",
                    granted = true,
                    owner = "whatbar",
                    account_id = account,
                    generation,
                    lease,
                }));
                lock (_gate)
                {
                    _eventWriter = writer;
                    _eventSubscriptions++;
                }

                // Keep the subscriber's lifetime tied to its pipe. Reading
                // the inbound side also detects a clean client close.
                try
                {
                    while (await reader.ReadLineAsync(cancellationToken)
                               .ConfigureAwait(false) is not null)
                    {
                    }
                }
                catch (OperationCanceledException)
                {
                }
                catch (IOException)
                {
                }

                lock (_gate)
                {
                    if (ReferenceEquals(_eventWriter, writer))
                    {
                        _eventWriter = null;
                    }
                }

                _eventListener = NewPipe(_eventPipe);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                _eventListener = NewPipe(_eventPipe);
            }
            catch (JsonException)
            {
                _eventListener = NewPipe(_eventPipe);
            }
        }
    }

    private static NamedPipeServerStream NewPipe(string name)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            name,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            0,
            0,
            security);
    }
}

internal sealed record OwnerRequestRecord(string AccountId, long Generation, bool Ready);

internal sealed record ReleaseRecord(long Lease, bool Accepted);

internal sealed record CallActionRecord(
    string AccountId,
    string CallId,
    string Token,
    long Generation,
    bool Answer);
