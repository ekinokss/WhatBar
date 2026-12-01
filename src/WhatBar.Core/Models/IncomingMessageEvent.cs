namespace WhatBar.Core.Models;

/// <summary>
/// One genuine live incoming message offered by ZapFast's one-way event pipe.
/// It carries identity and eligibility evidence only: no body, sender name,
/// avatar, preview or attachment. A bridge that cannot supply a stable
/// account/chat/message identity is rejected before any notification exists.
/// </summary>
public sealed record IncomingMessageEvent(
    int Schema,
    long Sequence,
    long Generation,
    string AccountId,
    string ChatId,
    string MessageId,
    DateTimeOffset Timestamp,
    bool Foreground,
    string? ForegroundChatId,
    bool Muted,
    bool Archived,
    bool Group)
{
    /// <summary>
    /// All toast actions need an exact, account-scoped identity. A missing
    /// identity fails closed; it is never replaced with a generated value.
    /// </summary>
    public bool HasStableIdentity =>
        !string.IsNullOrWhiteSpace(AccountId)
        && !string.IsNullOrWhiteSpace(ChatId)
        && !string.IsNullOrWhiteSpace(MessageId);
}

/// <summary>
/// The current message-toast ownership state. ZapFast owns its own message
/// toasts until a verified WhatBar lease is live. Call alerts are outside this
/// state and always remain ZapFast-owned.
/// </summary>
public sealed record NotificationOwnershipState(
    bool Owned,
    string Reason,
    string? AccountId = null,
    long Generation = 0)
{
    public static NotificationOwnershipState NotOwned(string reason) =>
        new(false, reason);

    public static NotificationOwnershipState Acquired(
        string accountId,
        long generation) =>
        new(true, "message notifications owned", accountId, generation);
}
