namespace WhatBar.Core.Models;

/// <summary>Where a snapshot came from. Mock data must never look synchronized.</summary>
public enum SummarySourceKind
{
    Mock,
    ZapFast,
}

/// <summary>
/// The authoritative state of the WhatsApp connection. Unknown is deliberately
/// not represented as zero unread; the UI must show a warning instead.
/// </summary>
public enum WhatsAppAvailability
{
    Connected,
    Reconnecting,
    Disconnected,
    Locked,
}

/// <summary>
/// One account-scoped conversation row. The flags are produced by ZapFast and
/// still filtered by <see cref="Data.SummaryPolicy"/> before display.
/// </summary>
public sealed record ChatSummary(
    string ChatId,
    string DisplayName,
    string Preview,
    DateTimeOffset LastActivity,
    int UnreadCount,
    bool MarkedUnread = false,
    bool Muted = false,
    bool Archived = false,
    bool Locked = false,
    bool Pinned = false,
    long PinnedAt = 0,
    bool Group = false,
    string? SenderName = null);

/// <summary>The active account identity, never shown while locked or unknown.</summary>
public sealed record AccountSummary(string AccountId, string DisplayName, bool Multiple = false);

/// <summary>
/// One safe call projection. <see cref="Anonymous"/> means the display must
/// omit every identity field, even if a stale source sent one.
/// </summary>
public enum CallState
{
    Unknown = 0,
    Ringing = 1,
    Active = 2,
    Ended = 3,
}

/// <summary>
/// A replacement call value carried by one authoritative snapshot. It is not
/// an event: the snapshot generation retires older call states.
/// </summary>
public sealed record CallSummary(
    CallState State,
    long Generation,
    bool Incoming,
    bool Video,
    string? ChatId = null,
    string? CallerName = null,
    string? Outcome = null,
    bool Anonymous = true,
    string? CallId = null,
    string? ActionToken = null);

/// <summary>
/// A complete, immutable view of one account at one generation. A replacement
/// snapshot retires every value from the previous one, so no row can leak
/// across accounts or connection states.
/// </summary>
public sealed record WhatsAppSnapshot(
    SummarySourceKind Source,
    WhatsAppAvailability Availability,
    AccountSummary? Account,
    IReadOnlyList<ChatSummary> Chats,
    DateTimeOffset CapturedAt,
    long Generation = 0)
{
    /// <summary>
    /// Unread conversations hidden by the current mute/archive preferences.
    /// Used only to avoid claiming an authoritative zero; locked chats are
    /// never counted here.
    /// </summary>
    public int HiddenUnreadConversationCount { get; init; }

    /// <summary>
    /// Positive ZapFast foreground evidence: its window is up and focused and
    /// the chat view is showing. A selected chat in a hidden or unfocused
    /// window is never foreground evidence.
    /// </summary>
    public bool Foreground { get; init; }

    /// <summary>The chat actually on screen, or null when no chat is showing.</summary>
    public string? ForegroundChatId { get; init; }

    /// <summary>
    /// Who owns message toasts right now: <c>zapfast</c> by default,
    /// <c>whatbar</c> only while a verified local lease is live. Call alerts
    /// are always ZapFast-owned and are not represented here.
    /// </summary>
    public string NotificationOwner { get; init; } = "zapfast";

    /// <summary>
    /// The current call projection for this account, or null when there is no
    /// call. It is replaced with each snapshot; an older snapshot is rejected
    /// before it can revive a call that has ended.
    /// </summary>
    public CallSummary? Call { get; init; }

    public bool IsDemo => Source == SummarySourceKind.Mock;

    public bool IsConnected => Availability == WhatsAppAvailability.Connected;

    /// <summary>
    /// The conversation badge total for the rows in this (already projected)
    /// view. A marked-unread chat with no pending messages still counts.
    /// An unavailable or untrusted connection exposes no numeric value.
    /// </summary>
    public int UnreadConversationCount => IsConnected
        ? Chats.Count(chat => chat.UnreadCount > 0 || chat.MarkedUnread)
        : 0;
}
