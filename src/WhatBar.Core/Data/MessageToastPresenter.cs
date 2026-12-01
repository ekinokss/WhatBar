using System.Security.Cryptography;
using System.Text;
using WhatBar.Core.Models;

namespace WhatBar.Core.Data;

/// <summary>A native toast request. It contains no message body or chat name.</summary>
public sealed record MessageToast(
    string Tag,
    string Group,
    string Title,
    string Body,
    string InstanceId,
    string AccountId,
    string ChatId,
    DateTimeOffset Timestamp,
    bool Silent = false);

/// <summary>
/// The platform boundary for message toasts. The Windows implementation uses
/// <c>AppNotificationManager</c>; tests use a recording sink. A successful
/// Show only means the platform accepted the request, never that Windows
/// displayed it.
/// </summary>
public interface IMessageToastSink
{
    bool IsReady { get; }

    string? UnavailableReason { get; }

    bool Show(MessageToast toast);

    Task RemoveAsync(string tag, string group, CancellationToken cancellationToken = default);

    Task RemoveGroupAsync(string group, CancellationToken cancellationToken = default);
}

/// <summary>
/// A queued presentation's retirement token. The global epoch changes on lock,
/// account switch, disconnect or ownership loss. The candidate generation is
/// compared with a per-chat retirement watermark so an older withdrawal does
/// not cancel a newer authorized candidate.
/// </summary>
public readonly record struct PresentationTicket(
    long Epoch,
    long Generation,
    string ChatKey);

/// <summary>
/// One native notification per account/chat (or per message when grouping is
/// off), with generation-aware withdrawal. Every instance owns a distinct
/// notification group, so cleanup can never remove another WhatBar instance's
/// toasts under the shared package identity. Queued presentations carry the
/// epoch they were created under; retirement invalidates them before they can
/// reach the sink.
/// </summary>
public sealed class MessageToastPresenter : IAsyncDisposable
{
    private const int MaxShownPerChat = 4;
    private const int MaxChatRetirements = 256;

    private readonly IMessageToastSink _sink;
    private readonly string _instanceId;
    private readonly bool _synthetic;
    private readonly SemaphoreSlim _operations = new(1, 1);
    private readonly object _state = new();
    private readonly Dictionary<string, List<Shown>> _shown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChatRetirement> _chatRetiredThrough = new(StringComparer.Ordinal);
    private long _retirementOrder;
    private long _epoch;
    private bool _failed;
    private bool _disposed;

    public MessageToastPresenter(
        IMessageToastSink sink,
        string instanceId,
        bool synthetic = false,
        bool playSound = true)
    {
        _sink = sink;
        _instanceId = instanceId;
        _synthetic = synthetic;
        PlaySound = playSound;
        Group = MessageToastTags.InstanceGroup(instanceId);
    }

    /// <summary>The instance-qualified OS notification group.</summary>
    public string Group { get; }

    /// <summary>
    /// S-016: when false the native request is silent. When true Windows
    /// chooses the normal notification sound; WhatBar never plays its own.
    /// </summary>
    public bool PlaySound { get; set; } = true;

    /// <summary>Raised once when the native presenter can no longer be trusted.</summary>
    public event EventHandler<string>? Failed;

    public bool IsReady => !_failed && !_disposed && _sink.IsReady;

    /// <summary>
    /// Captures the presenter's current retirement epoch and the candidate
    /// generation. A show queued with this ticket is refused after a global
    /// retirement (lock, account switch, disconnect, ownership loss) or after
    /// a per-chat withdrawal that reaches this generation.
    /// </summary>
    public PresentationTicket CaptureTicket(
        string accountId,
        string chatId,
        long generation) =>
        new(
            Volatile.Read(ref _epoch),
            generation,
            ChatKey(accountId, chatId));

    public string? UnavailableReason => _failed
        ? "The native message-toast presenter failed."
        : _sink.UnavailableReason;

    /// <summary>True when at least one toast is believed to be in the OS queue.</summary>
    public bool HasShownNotifications
    {
        get
        {
            lock (_state)
            {
                return _shown.Count > 0;
            }
        }
    }

    public Task<bool> ShowAsync(
        MessageNotificationCandidate candidate,
        CancellationToken cancellationToken = default) =>
        ShowAsync(
            candidate,
            CaptureTicket(
                candidate.Message.AccountId,
                candidate.Message.ChatId,
                candidate.Message.Generation),
            cancellationToken);

    public async Task<bool> ShowAsync(
        MessageNotificationCandidate candidate,
        PresentationTicket ticket,
        CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        var message = candidate.Message;
        var chatKey = ChatKey(message.AccountId, message.ChatId);
        try
        {
            await _operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        try
        {
            // The ticket was captured before the candidate waited. Retirement
            // (lock, account switch, disconnect, ownership loss or a per-chat
            // withdrawal) must win over a delayed presentation.
            if (!string.Equals(ticket.ChatKey, chatKey, StringComparison.Ordinal)
                || ticket.Epoch != Volatile.Read(ref _epoch))
            {
                return false;
            }

            lock (_state)
            {
                if (IsRetiredLocked(
                        chatKey,
                        ticket.Generation,
                        message.Timestamp))
                {
                    return false;
                }
            }

            if (!IsReady)
            {
                Fail(_sink.UnavailableReason ?? "The native presenter is not ready.");
                return false;
            }

            var tag = candidate.GroupedByChat
                ? MessageToastTags.ChatTag(message.AccountId, message.ChatId)
                : MessageToastTags.MessageTag(
                    message.AccountId,
                    message.ChatId,
                    message.MessageId);

            lock (_state)
            {
                if (_shown.TryGetValue(chatKey, out var existing)
                    && existing.Count > 0
                    && existing.Max(entry => entry.Generation) > message.Generation)
                {
                    return false;
                }
            }

            var kind = message.Group
                ? "New WhatsApp group message"
                : "New WhatsApp message";
            if (_synthetic)
            {
                kind = "[SYNTHETIC] " + kind;
            }

            var body = _synthetic
                ? "Synthetic test notification. Open WhatBar to view the conversation."
                : "Open WhatBar to view the conversation.";

            var toast = new MessageToast(
                tag,
                Group,
                kind,
                body,
                _instanceId,
                message.AccountId,
                message.ChatId,
                message.Timestamp,
                !PlaySound);

            if (!_sink.Show(toast))
            {
                Fail(_sink.UnavailableReason ?? "The native presenter rejected the toast.");
                return false;
            }

            string? evicted = null;
            lock (_state)
            {
                if (!_shown.TryGetValue(chatKey, out var entries))
                {
                    entries = [];
                    _shown[chatKey] = entries;
                }

                if (candidate.GroupedByChat)
                {
                    entries.Clear();
                }

                entries.Add(new Shown(
                    message.Generation,
                    message.MessageId,
                    tag,
                    message.Timestamp));
                if (!candidate.GroupedByChat && entries.Count > MaxShownPerChat)
                {
                    evicted = entries[0].Tag;
                    entries.RemoveAt(0);
                }
            }

            if (evicted is not null)
            {
                await _sink
                    .RemoveAsync(evicted, Group, cancellationToken)
                    .ConfigureAwait(false);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            Fail(exception.Message);
            return false;
        }
        finally
        {
            _operations.Release();
        }
    }

    public async Task RetractAsync(
        NotificationRetraction retraction,
        CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        var chatKey = ChatKey(retraction.AccountId, retraction.ChatId);
        lock (_state)
        {
            RetireThroughLocked(
                chatKey,
                retraction.Generation,
                retraction.Timestamp);
        }

        try
        {
            await _operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            List<Shown> removal;
            lock (_state)
            {
                if (!_shown.TryGetValue(chatKey, out var entries) || entries.Count == 0)
                {
                    // No tracked toast in this process. Remove both possible
                    // exact tags; the tracker already rejected older
                    // generations before producing this withdrawal.
                    removal =
                    [
                        new Shown(
                            retraction.Generation,
                            retraction.MessageId,
                            MessageToastTags.ChatTag(
                                retraction.AccountId,
                                retraction.ChatId),
                            DateTimeOffset.MinValue),
                        new Shown(
                            retraction.Generation,
                            retraction.MessageId,
                            MessageToastTags.MessageTag(
                                retraction.AccountId,
                                retraction.ChatId,
                                retraction.MessageId),
                            DateTimeOffset.MinValue),
                    ];
                }
                else
                {
                    var newest = entries
                        .OrderByDescending(entry => entry.Generation)
                        .ThenByDescending(entry => entry.Timestamp)
                        .First();
                    if (newest.Generation > retraction.Generation)
                    {
                        // A newer authorized notification must not be removed
                        // by a delayed older transition.
                        return;
                    }

                    if (newest.Generation == retraction.Generation)
                    {
                        if (retraction.Timestamp != default
                            && newest.Timestamp > retraction.Timestamp)
                        {
                            return;
                        }

                        if (!string.Equals(
                                newest.MessageId,
                                retraction.MessageId,
                                StringComparison.Ordinal)
                            && (retraction.Timestamp == default
                                || newest.Timestamp >= retraction.Timestamp))
                        {
                            // Same generation but a different, newer message:
                            // never withdraw it for the older message's state.
                            return;
                        }
                    }

                    removal = entries.ToList();
                    _shown.Remove(chatKey);
                }
            }

            foreach (var tag in removal
                         .Select(entry => entry.Tag)
                         .Distinct(StringComparer.Ordinal))
            {
                await _sink
                    .RemoveAsync(tag, Group, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Fail(exception.Message);
        }
        finally
        {
            _operations.Release();
        }
    }

    /// <summary>
    /// Invalidates all queued presentation work, then removes only this
    /// instance's group. Other WhatBar instances keep their notifications.
    /// </summary>
    public async Task RetractAllAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        Interlocked.Increment(ref _epoch);
        try
        {
            await _operations.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            lock (_state)
            {
                _shown.Clear();
            }

            await _sink.RemoveGroupAsync(Group, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Fail(exception.Message);
        }
        finally
        {
            _operations.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await RetractAllAsync().ConfigureAwait(false);
        _disposed = true;
        lock (_state)
        {
            _shown.Clear();
            _chatRetiredThrough.Clear();
        }

        _operations.Dispose();
    }

    private void RetireThroughLocked(
        string chatKey,
        long generation,
        DateTimeOffset timestamp)
    {
        if (!_chatRetiredThrough.TryGetValue(chatKey, out var current)
            || generation > current.Generation
            || (generation == current.Generation
                && timestamp > current.Timestamp))
        {
            _chatRetiredThrough[chatKey] = new ChatRetirement(
                generation,
                timestamp,
                ++_retirementOrder);
        }

        // The watermark only needs to outlive queued work and the next
        // snapshot generation. Keep the state bounded for long-running
        // accounts that touch many conversations.
        while (_chatRetiredThrough.Count > MaxChatRetirements)
        {
            var oldest = _chatRetiredThrough.MinBy(entry => entry.Value.Order);
            if (oldest.Key is null)
            {
                break;
            }

            _chatRetiredThrough.Remove(oldest.Key);
        }
    }

    private bool IsRetiredLocked(
        string chatKey,
        long generation,
        DateTimeOffset timestamp)
    {
        if (!_chatRetiredThrough.TryGetValue(chatKey, out var retired))
        {
            return false;
        }

        if (generation < retired.Generation)
        {
            return true;
        }

        if (generation > retired.Generation)
        {
            return false;
        }

        return retired.Timestamp == default
            || timestamp <= retired.Timestamp;
    }

    private void Fail(string reason)
    {
        if (_failed || _disposed)
        {
            return;
        }

        _failed = true;
        try
        {
            Failed?.Invoke(this, reason);
        }
        catch (Exception)
        {
            // A failure observer must not break the presenter boundary.
        }
    }

    private static string ChatKey(string accountId, string chatId) =>
        $"{accountId}\u001f{chatId}";

    private sealed record Shown(
        long Generation,
        string MessageId,
        string Tag,
        DateTimeOffset Timestamp);

    private sealed record ChatRetirement(
        long Generation,
        DateTimeOffset Timestamp,
        long Order);
}

/// <summary>Stable, bounded OS tag/group identities for message toasts.</summary>
public static class MessageToastTags
{
    public static string ChatTag(string accountId, string chatId) =>
        Hash($"chat\n{accountId}\n{chatId}");

    public static string MessageTag(
        string accountId,
        string chatId,
        string messageId) =>
        Hash($"message\n{accountId}\n{chatId}\n{messageId}");

    /// <summary>
    /// A per-widget-instance group. Windows tags are limited to 16 alphanumeric
    /// characters; the group stays well below its limit and scopes removal to
    /// one instance under the shared package identity.
    /// </summary>
    public static string InstanceGroup(string instanceId) =>
        "wbi" + Hash($"instance\n{instanceId}");

    private static string Hash(string value) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16]
        .ToLowerInvariant();
}
