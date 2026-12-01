using WhatBar.Core.Models;

namespace WhatBar.Core.Data;

/// <summary>
/// The only boundary between WhatBar's UI and WhatsApp data. Milestone 1 ships
/// <see cref="MockWhatsAppSummarySource"/>; Milestone 2 replaces it with an
/// adapter over the chosen ZapFast bridge without changing the views.
/// </summary>
public interface IWhatsAppSummarySource : IAsyncDisposable
{
    /// <summary>The latest complete snapshot. Never partially updated.</summary>
    WhatsAppSnapshot Current { get; }

    /// <summary>
    /// Whether the connected bridge advertises the authenticated global
    /// mark-all-read command. Older bridges keep the action disabled.
    /// </summary>
    bool SupportsMarkAllRead { get; }

    /// <summary>
    /// Raised for every replacement snapshot. Implementations must raise this
    /// on the widget's UI thread, or the subscriber must marshal it.
    /// </summary>
    event EventHandler<WhatsAppSnapshot>? SnapshotChanged;

    /// <summary>Starts listening. Must not create a WhatsApp connection.</summary>
    void Start();

    /// <summary>
    /// Requests that ZapFast mark every unlocked unread chat read, using the
    /// exact active-account generation the user confirmed. The implementation
    /// must send one authenticated request and must never optimistically alter
    /// <see cref="Current"/>; authoritative snapshots remain the source of
    /// unread counts.
    /// </summary>
    Task<MarkAllReadResult> MarkAllReadAsync(
        string accountId,
        long generation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests that ZapFast open the exact authorized conversation. Only a
    /// user click may call this, using the generation captured when that row
    /// was rendered. The implementation must reject a generation that no
    /// longer matches the current authorized snapshot, must not mark messages
    /// read itself and must not send a message.
    /// </summary>
    Task<ChatOpenResult> OpenChatAsync(
        string accountId,
        string chatId,
        long generation,
        CancellationToken cancellationToken = default);
}
