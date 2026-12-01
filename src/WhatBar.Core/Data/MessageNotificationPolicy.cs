using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>Why a live event did not become a WhatBar message notification.</summary>
public enum NotificationSuppressionReason
{
    None,
    InvalidEvent,
    NotificationsDisabled,
    HostNotReady,
    BridgeNotAuthorized,
    AccountChanged,
    StaleEvent,
    UnknownChat,
    ChatLocked,
    ChatRead,
    MutedChat,
    ActiveChat,
    ExcludedByFilter,
    Duplicate,
}

/// <summary>
/// WhatBar's presentation filters for one conversation. A custom-pin override
/// admits a muted/archived row to the list, but never bypasses S-013 (muted
/// message toasts) or a locked/unauthorized chat.
/// </summary>
public readonly record struct NotificationFilter(
    bool ExcludeMuted = false,
    bool ExcludeArchived = false,
    bool CustomPinsOverrideFilters = false,
    bool IsLocalPin = false,
    bool ExcludedByWhitelist = false)
{
    public static NotificationFilter IncludeAll => new();
}

/// <summary>The pure result of evaluating one live event against current state.</summary>
public readonly record struct NotificationEligibility(
    bool IsCandidate,
    NotificationSuppressionReason Reason)
{
    public static NotificationEligibility Candidate =>
        new(true, NotificationSuppressionReason.None);

    public static NotificationEligibility Suppress(NotificationSuppressionReason reason) =>
        new(false, reason);
}

/// <summary>Whether WhatBar may ask ZapFast for message-toast ownership.</summary>
public readonly record struct OwnershipEligibility(bool Eligible, string Reason)
{
    public static OwnershipEligibility Allowed => new(true, string.Empty);

    public static OwnershipEligibility Denied(string reason) => new(false, reason);
}

/// <summary>
/// Fail-closed rules for message notifications. History, unread-count changes
/// and reconnection never produce an event or a candidate; only an explicit
/// live event with stable identities can pass. The active-chat rule uses
/// positive foreground evidence only and is not user-configurable.
/// </summary>
public static class MessageNotificationPolicy
{
    public static OwnershipEligibility EvaluateOwnership(
        WhatsAppSnapshot snapshot,
        bool bridgeAdvertisesEvents,
        bool hostReady)
    {
        if (!bridgeAdvertisesEvents)
        {
            return OwnershipEligibility.Denied(
                "ZapFast does not advertise the notification event contract");
        }

        if (!hostReady)
        {
            return OwnershipEligibility.Denied("WhatBar is not ready for native notifications");
        }

        if (snapshot.Availability != WhatsAppAvailability.Connected || snapshot.Account is null)
        {
            return OwnershipEligibility.Denied("ZapFast is not authorized");
        }

        if (snapshot.Generation <= 0)
        {
            return OwnershipEligibility.Denied("No current ZapFast generation");
        }

        return OwnershipEligibility.Allowed;
    }

    public static NotificationEligibility Evaluate(
        IncomingMessageEvent message,
        WhatsAppSnapshot snapshot,
        MessageNotificationSettings settings,
        bool hostReady,
        bool alreadySeen,
        NotificationFilter filter = default)
    {
        if (message.Schema != ZapFastSummarySource.ProtocolSchema
            || !message.HasStableIdentity
            || message.Generation <= 0
            || message.Timestamp.ToUnixTimeSeconds() <= 0)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.InvalidEvent);
        }

        if (!settings.Enabled)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.NotificationsDisabled);
        }

        if (!hostReady)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.HostNotReady);
        }

        if (snapshot.Availability != WhatsAppAvailability.Connected
            || snapshot.Account is null)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.BridgeNotAuthorized);
        }

        if (!string.Equals(
                message.AccountId,
                snapshot.Account.AccountId,
                StringComparison.Ordinal))
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.AccountChanged);
        }

        var chat = snapshot.Chats.FirstOrDefault(row =>
            string.Equals(row.ChatId, message.ChatId, StringComparison.Ordinal));
        if (chat is null)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.UnknownChat);
        }

        if (chat.Locked)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.ChatLocked);
        }

        if (!IsChatIncluded(chat, filter))
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.ExcludedByFilter);
        }

        if (chat.UnreadCount == 0 && !chat.MarkedUnread)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.ChatRead);
        }

        // S-020: positive evidence only. The event's own foreground snapshot
        // and the latest authoritative snapshot are both checked.
        var eventShowsChat = message.Foreground
            && string.Equals(
                message.ForegroundChatId,
                message.ChatId,
                StringComparison.Ordinal);
        var snapshotShowsChat = snapshot.Foreground
            && string.Equals(
                snapshot.ForegroundChatId,
                message.ChatId,
                StringComparison.Ordinal);
        if (eventShowsChat || snapshotShowsChat)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.ActiveChat);
        }

        // S-013: a muted chat is silent unless the user opted in. A pin
        // override affects row visibility, never this gate.
        if ((message.Muted || chat.Muted) && !settings.NotifyMutedChats)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.MutedChat);
        }

        if (alreadySeen)
        {
            return NotificationEligibility.Suppress(
                NotificationSuppressionReason.Duplicate);
        }

        return NotificationEligibility.Candidate;
    }

    /// <summary>
    /// The presentation filters for an already-eligible chat. A custom pin
    /// override admits a muted or archived row, but it never changes S-013 or
    /// authorizes a locked chat.
    /// </summary>
    public static bool IsChatIncluded(ChatSummary chat, NotificationFilter filter)
    {
        if (filter.ExcludedByWhitelist)
        {
            return false;
        }

        var overridden = filter.CustomPinsOverrideFilters && filter.IsLocalPin;
        if (filter.ExcludeMuted && chat.Muted && !overridden)
        {
            return false;
        }

        if (filter.ExcludeArchived && chat.Archived && !overridden)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Checks whether an already-shown candidate must be withdrawn because the
    /// current snapshot, settings or presentation filters no longer authorize
    /// it. Active-foreground and duplicate checks deliberately do not retract
    /// an existing notification here; read, lock, account, filter and mute
    /// transitions do.
    /// </summary>
    public static NotificationSuppressionReason CurrentSuppression(
        IncomingMessageEvent message,
        WhatsAppSnapshot snapshot,
        MessageNotificationSettings settings,
        NotificationFilter filter)
    {
        if (!message.HasStableIdentity)
        {
            return NotificationSuppressionReason.InvalidEvent;
        }

        if (!settings.Enabled)
        {
            return NotificationSuppressionReason.NotificationsDisabled;
        }

        if (snapshot.Availability != WhatsAppAvailability.Connected
            || snapshot.Account is null)
        {
            return NotificationSuppressionReason.BridgeNotAuthorized;
        }

        if (!string.Equals(
                message.AccountId,
                snapshot.Account.AccountId,
                StringComparison.Ordinal))
        {
            return NotificationSuppressionReason.AccountChanged;
        }

        var chat = snapshot.Chats.FirstOrDefault(row =>
            string.Equals(row.ChatId, message.ChatId, StringComparison.Ordinal));
        if (chat is null)
        {
            return NotificationSuppressionReason.UnknownChat;
        }

        if (chat.Locked)
        {
            return NotificationSuppressionReason.ChatLocked;
        }

        if (!IsChatIncluded(chat, filter))
        {
            return NotificationSuppressionReason.ExcludedByFilter;
        }

        if (chat.UnreadCount == 0 && !chat.MarkedUnread)
        {
            return NotificationSuppressionReason.ChatRead;
        }

        if ((message.Muted || chat.Muted) && !settings.NotifyMutedChats)
        {
            return NotificationSuppressionReason.MutedChat;
        }

        return NotificationSuppressionReason.None;
    }
}
