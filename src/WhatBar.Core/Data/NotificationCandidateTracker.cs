using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>One eligible live message waiting for a native message toast.</summary>
public sealed record MessageNotificationCandidate(
    IncomingMessageEvent Message,
    long AccountGeneration,
    bool GroupedByChat);

/// <summary>
/// A previously eligible message that must no longer be shown. The native
/// toast layer retracts by exact account/chat/message identity; a stale
/// snapshot generation can never retract a newer toast.
/// </summary>
public sealed record NotificationRetraction(
    string AccountId,
    string ChatId,
    string MessageId,
    long Generation,
    NotificationSuppressionReason Reason,
    DateTimeOffset Timestamp = default);

/// <summary>
/// Tracks eligible message notifications for the current account epoch. It is
/// deliberately transport-free and presentation-free: M3E1 proves delivery and
/// eligibility, while native toast creation belongs to M3E2. Grouping replaces
/// a pending candidate for the same chat (S-017). Read, lock, disconnect and
/// account changes retract pending candidates (S-019 and privacy rules).
/// </summary>
public sealed class NotificationCandidateTracker
{
    private const int SeenLimit = 1024;

    private readonly object _gate = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenOrder = new();
    private readonly Dictionary<string, MessageNotificationCandidate> _pending =
        new(StringComparer.Ordinal);

    private string? _accountId;
    private long _generation;

    public event EventHandler<MessageNotificationCandidate>? CandidateAdded;
    public event EventHandler<NotificationRetraction>? CandidateRetracted;

    public IReadOnlyList<MessageNotificationCandidate> Pending
    {
        get
        {
            lock (_gate)
            {
                return _pending.Values.ToArray();
            }
        }
    }

    /// <summary>
    /// Applies authoritative state after every accepted snapshot. Pending
    /// candidates for a read, missing, locked, disconnected or other-account
    /// chat are retracted in that order; an older snapshot cannot retract a
    /// candidate from a newer generation.
    /// </summary>
    public IReadOnlyList<NotificationRetraction> ObserveSnapshot(
        WhatsAppSnapshot snapshot,
        MessageNotificationSettings? settings = null,
        Func<string, NotificationFilter>? filterForChat = null)
    {
        List<NotificationRetraction> retracted;
        lock (_gate)
        {
            retracted = [];
            var account = snapshot.Account?.AccountId;
            if (snapshot.Availability != WhatsAppAvailability.Connected
                || account is null)
            {
                retracted.AddRange(ClearLocked(
                    NotificationSuppressionReason.BridgeNotAuthorized));
                _accountId = null;
                _generation = snapshot.Generation;
            }
            else
            {
                if (_accountId is not null
                    && !string.Equals(_accountId, account, StringComparison.Ordinal))
                {
                    retracted.AddRange(ClearLocked(
                        NotificationSuppressionReason.AccountChanged));
                    _seen.Clear();
                    _seenOrder.Clear();
                }

                _accountId = account;
                _generation = snapshot.Generation;

                foreach (var (key, candidate) in _pending.ToArray())
                {
                    if (!string.Equals(
                            candidate.Message.AccountId,
                            account,
                            StringComparison.Ordinal))
                    {
                        retracted.Add(Remove(
                            key,
                            NotificationSuppressionReason.AccountChanged));
                        continue;
                    }

                    // A stale snapshot is evidence about an older world. It may
                    // not remove a candidate delivered by a newer generation.
                    if (snapshot.Generation < candidate.Message.Generation)
                    {
                        continue;
                    }

                    if (settings is not null)
                    {
                        var filter = filterForChat?.Invoke(candidate.Message.ChatId)
                            ?? NotificationFilter.IncludeAll;
                        var reason = MessageNotificationPolicy.CurrentSuppression(
                            candidate.Message,
                            snapshot,
                            settings,
                            filter);
                        if (reason != NotificationSuppressionReason.None)
                        {
                            retracted.Add(Remove(key, reason));
                        }

                        continue;
                    }

                    var chat = snapshot.Chats.FirstOrDefault(row =>
                        string.Equals(
                            row.ChatId,
                            candidate.Message.ChatId,
                            StringComparison.Ordinal));
                    if (chat is null)
                    {
                        retracted.Add(Remove(
                            key,
                            NotificationSuppressionReason.UnknownChat));
                    }
                    else if (chat.Locked)
                    {
                        retracted.Add(Remove(
                            key,
                            NotificationSuppressionReason.ChatLocked));
                    }
                    else if (chat.UnreadCount == 0 && !chat.MarkedUnread)
                    {
                        retracted.Add(Remove(
                            key,
                            NotificationSuppressionReason.ChatRead));
                    }
                }
            }
        }

        Raise(retracted);
        return retracted;
    }

    /// <summary>
    /// Evaluates one live event against the latest snapshot without changing
    /// state. This is the decision M3E2 will use before creating a native toast.
    /// </summary>
    public NotificationEligibility Evaluate(
        IncomingMessageEvent message,
        WhatsAppSnapshot snapshot,
        MessageNotificationSettings settings,
        bool hostReady,
        NotificationFilter filter = default)
    {
        bool alreadySeen;
        lock (_gate)
        {
            alreadySeen = _seen.Contains(Key(message));
        }

        return MessageNotificationPolicy.Evaluate(
            message,
            snapshot,
            settings,
            hostReady,
            alreadySeen,
            filter);
    }

    /// <summary>
    /// Evaluates and remembers one event. Only a candidate is retained, and a
    /// grouped chat keeps only its newest candidate. Returning a suppression
    /// reason never creates a toast, so every failure fails closed.
    /// </summary>
    public NotificationEligibility Offer(
        IncomingMessageEvent message,
        WhatsAppSnapshot snapshot,
        MessageNotificationSettings settings,
        bool hostReady,
        NotificationFilter filter = default)
    {
        MessageNotificationCandidate added;
        lock (_gate)
        {
            var eligibility = MessageNotificationPolicy.Evaluate(
                message,
                snapshot,
                settings,
                hostReady,
                _seen.Contains(Key(message)),
                filter);
            if (!eligibility.IsCandidate)
            {
                if (eligibility.Reason != NotificationSuppressionReason.Duplicate
                    && message.HasStableIdentity)
                {
                    RememberLocked(Key(message));
                }

                return eligibility;
            }

            RememberLocked(Key(message));
            // S-017 is fixed: one pending notification per conversation.
            var key = $"chat:{message.AccountId}:{message.ChatId}";
            added = new MessageNotificationCandidate(
                message,
                _generation,
                GroupedByChat: true);
            _pending[key] = added;
        }

        RaiseCandidate(added);
        return NotificationEligibility.Candidate;
    }

    /// <summary>Drops every pending candidate; used on shutdown and ownership loss.</summary>
    public IReadOnlyList<NotificationRetraction> Clear(
        NotificationSuppressionReason reason = NotificationSuppressionReason.BridgeNotAuthorized)
    {
        List<NotificationRetraction> retracted;
        lock (_gate)
        {
            retracted = ClearLocked(reason);
        }

        Raise(retracted);
        return retracted;
    }

    private List<NotificationRetraction> ClearLocked(NotificationSuppressionReason reason)
    {
        var retracted = new List<NotificationRetraction>(_pending.Count);
        foreach (var key in _pending.Keys.ToArray())
        {
            retracted.Add(Remove(key, reason));
        }

        return retracted;
    }

    private NotificationRetraction Remove(
        string key,
        NotificationSuppressionReason reason)
    {
        var candidate = _pending[key];
        _pending.Remove(key);
        return new NotificationRetraction(
            candidate.Message.AccountId,
            candidate.Message.ChatId,
            candidate.Message.MessageId,
            candidate.Message.Generation,
            reason,
            candidate.Message.Timestamp);
    }

    private void Raise(IReadOnlyList<NotificationRetraction> retracted)
    {
        // Raised after releasing the lock so a subscriber may call back in.
        foreach (var entry in retracted)
        {
            try
            {
                CandidateRetracted?.Invoke(this, entry);
            }
            catch (Exception)
            {
                // A presentation-layer failure must not stop eligibility or
                // leave the tracker half-updated.
            }
        }
    }

    private void RaiseCandidate(MessageNotificationCandidate candidate)
    {
        try
        {
            CandidateAdded?.Invoke(this, candidate);
        }
        catch (Exception)
        {
            // M3E1 has no native presenter. Even in M3E2 a handler failure
            // must not break event delivery.
        }
    }

    private void RememberLocked(string key)
    {
        if (!_seen.Add(key))
        {
            return;
        }

        _seenOrder.Enqueue(key);
        while (_seenOrder.Count > SeenLimit)
        {
            _seen.Remove(_seenOrder.Dequeue());
        }
    }

    private static string Key(IncomingMessageEvent message) =>
        $"{message.AccountId}\u001f{message.ChatId}\u001f{message.MessageId}";
}
