using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>
/// Remembers the row order established by an open flyout. A full reopen or an
/// explicit order change resets it, so the next projection recomputes the sort.
/// Automatic snapshot updates keep existing rows in place and only insert or
/// remove affected rows (S-038).
/// </summary>
public sealed class ConversationOrderState
{
    private static readonly char Unit = '\u001f';
    private static readonly char Part = '\u001e';

    private string? _key;
    private IReadOnlyList<string> _order = Array.Empty<string>();

    /// <summary>
    /// The established order to reconcile against, or <c>null</c> when the
    /// account or an ordering choice changed and a full sort is required.
    /// </summary>
    public IReadOnlyList<string>? PreviousOrder(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings,
        IReadOnlyList<string> localPins)
    {
        var key = BuildKey(snapshot.Account?.AccountId, settings, localPins);
        return string.Equals(key, _key, StringComparison.Ordinal)
            ? _order
            : null;
    }

    /// <summary>Stores the order actually rendered for the current state.</summary>
    public void Remember(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings,
        IReadOnlyList<string> localPins,
        IReadOnlyList<ChatSummary> arranged)
    {
        _key = BuildKey(snapshot.Account?.AccountId, settings, localPins);
        _order = arranged.Select(chat => chat.ChatId).ToArray();
    }

    /// <summary>Forgets the established order; the next projection sorts fully.</summary>
    public void Reset()
    {
        _key = null;
        _order = Array.Empty<string>();
    }

    private static string BuildKey(
        string? accountId,
        WhatBarSettings settings,
        IReadOnlyList<string> localPins) =>
        string.Join(
            Unit,
            accountId ?? string.Empty,
            settings.SortMode.ToString(),
            settings.AlwaysPrioritizeCustomPins ? "1" : "0",
            settings.PinPrecedence.ToString(),
            (settings.ChatWhitelist ?? ChatWhitelist.Empty).SignatureFor(accountId),
            string.Join(Part, localPins));
}
