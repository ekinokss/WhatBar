using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>
/// WhatBar's presentation policy. It turns one authoritative source snapshot
/// into the rows and badge total the widget may show under the current user
/// preferences. Locked conversations are always excluded; no setting can make
/// them visible. This policy is independent of the bridge transport.
/// </summary>
public static class SummaryPolicy
{
    /// <summary>
    /// Applies the committed or draft presentation settings to a complete
    /// source snapshot. Non-connected states never retain account or row data.
    /// <paramref name="previousOrder"/> keeps the established order of an open
    /// flyout: existing rows stay put and newly eligible rows are inserted at
    /// their sorted position.
    /// </summary>
    public static WhatsAppSnapshot Project(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings,
        IReadOnlyList<string>? localPins = null,
        IReadOnlyList<string>? previousOrder = null)
    {
        if (snapshot.Availability != WhatsAppAvailability.Connected)
        {
            return snapshot with
            {
                Account = null,
                Chats = Array.Empty<ChatSummary>(),
                HiddenUnreadConversationCount = 0,
            };
        }

        var pins = localPins ?? Array.Empty<string>();
        var pinSet = new HashSet<string>(pins, StringComparer.Ordinal);
        var accountId = snapshot.Account?.AccountId;
        var whitelist = (settings.ChatWhitelist ?? ChatWhitelist.Empty).Normalize();
        var tracked = whitelist.IsActive
            ? snapshot.Chats
                .Where(chat => whitelist.IsSelected(accountId, chat.ChatId))
                .ToArray()
            : snapshot.Chats.ToArray();
        var eligible = Eligible(tracked, settings, pins, previousOrder);
        var hidden = tracked.Count(chat =>
            !chat.Locked
            && (chat.UnreadCount > 0 || chat.MarkedUnread)
            && !(settings.CustomPinsOverrideFilters && pinSet.Contains(chat.ChatId))
            && ((settings.ExcludeMuted && chat.Muted)
                || (settings.ExcludeArchived && chat.Archived)));

        return snapshot with
        {
            Chats = eligible,
            HiddenUnreadConversationCount = hidden,
        };
    }

    public static IReadOnlyList<ChatSummary> Eligible(
        IEnumerable<ChatSummary> chats,
        WhatBarSettings settings) =>
        Eligible(chats, settings, Array.Empty<string>());

    public static IReadOnlyList<ChatSummary> Eligible(
        IEnumerable<ChatSummary> chats,
        WhatBarSettings settings,
        IReadOnlyList<string> localPins,
        IReadOnlyList<string>? previousOrder = null)
    {
        var pinIndex = BuildPinIndex(localPins);
        var eligible = Deduplicate(chats)
            .Where(chat => !chat.Locked)
            .Where(chat => IsFilterIncluded(
                chat,
                settings,
                pinIndex.ContainsKey(chat.ChatId)))
            .Where(chat => chat.UnreadCount > 0 || chat.MarkedUnread)
            .ToList();

        var target = Sort(eligible, settings, pinIndex);
        return previousOrder is { Count: > 0 }
            ? Reconcile(target, previousOrder)
            : target;
    }

    /// <summary>
    /// ZapFast exposes no reliable timestamp for the first currently unread
    /// inbound message, so the approved oldest-unread mode keeps its saved
    /// choice but uses the visible pinned-first fallback (S-021).
    /// </summary>
    public static bool IsSortModeSupported(ConversationSortMode mode) =>
        mode != ConversationSortMode.OldestUnread;

    /// <summary>
    /// Full deterministic sort for a complete reopen or an explicit sort
    /// change. Equal keys fall back to the stable account-scoped chat id.
    /// </summary>
    private static IReadOnlyList<ChatSummary> Sort(
        IReadOnlyList<ChatSummary> eligible,
        WhatBarSettings settings,
        IReadOnlyDictionary<string, int> pinIndex)
    {
        if (settings.SortMode is ConversationSortMode.PinnedFirst
            or ConversationSortMode.OldestUnread)
        {
            return SortPinnedFirst(eligible, settings.PinPrecedence, pinIndex);
        }

        var ordered = SortByMode(eligible, settings.SortMode);
        if (!settings.AlwaysPrioritizeCustomPins)
        {
            return ordered;
        }

        var pinned = eligible
            .Where(chat => pinIndex.ContainsKey(chat.ChatId))
            .OrderBy(chat => pinIndex[chat.ChatId])
            .ToArray();
        if (pinned.Length == 0)
        {
            return ordered;
        }

        return pinned
            .Concat(ordered.Where(chat => !pinIndex.ContainsKey(chat.ChatId)))
            .ToArray();
    }

    /// <summary>
    /// Both pin classes lead, ordered by S-026. A chat pinned in both systems
    /// is classified once, into the winning class, so it appears only once.
    /// </summary>
    private static IReadOnlyList<ChatSummary> SortPinnedFirst(
        IReadOnlyList<ChatSummary> eligible,
        PinPrecedence precedence,
        IReadOnlyDictionary<string, int> pinIndex)
    {
        var localAll = eligible
            .Where(chat => pinIndex.ContainsKey(chat.ChatId))
            .OrderBy(chat => pinIndex[chat.ChatId])
            .ToArray();
        var whatsAppAll = eligible
            .Where(chat => chat.Pinned)
            .OrderByDescending(chat => chat.PinnedAt)
            .ThenByDescending(chat => chat.LastActivity)
            .ThenBy(chat => chat.ChatId, StringComparer.Ordinal)
            .ToArray();
        var unpinned = eligible
            .Where(chat => !chat.Pinned && !pinIndex.ContainsKey(chat.ChatId))
            .OrderByDescending(chat => chat.LastActivity)
            .ThenBy(chat => chat.ChatId, StringComparer.Ordinal)
            .ToArray();

        var ordered = new List<ChatSummary>(eligible.Count);
        if (precedence == PinPrecedence.WhatsAppFirst)
        {
            ordered.AddRange(whatsAppAll);
            ordered.AddRange(localAll.Where(chat => !chat.Pinned));
        }
        else
        {
            ordered.AddRange(localAll);
            ordered.AddRange(whatsAppAll.Where(chat => !pinIndex.ContainsKey(chat.ChatId)));
        }

        ordered.AddRange(unpinned);
        return ordered;
    }

    private static IReadOnlyList<ChatSummary> SortByMode(
        IReadOnlyList<ChatSummary> eligible,
        ConversationSortMode mode) =>
        mode == ConversationSortMode.MostUnread
            ? eligible
                .OrderByDescending(chat => chat.UnreadCount)
                .ThenByDescending(chat => chat.LastActivity)
                .ThenBy(chat => chat.ChatId, StringComparer.Ordinal)
                .ToArray()
            : eligible
                .OrderByDescending(chat => chat.LastActivity)
                .ThenBy(chat => chat.ChatId, StringComparer.Ordinal)
                .ToArray();

    /// <summary>
    /// Keeps the established order of rows that remain eligible and inserts
    /// newly eligible rows before the first established row that sorts after
    /// them. No existing row moves because of an automatic activity update.
    /// </summary>
    private static IReadOnlyList<ChatSummary> Reconcile(
        IReadOnlyList<ChatSummary> target,
        IReadOnlyList<string> previousOrder)
    {
        var byId = new Dictionary<string, ChatSummary>(StringComparer.Ordinal);
        var targetIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < target.Count; index++)
        {
            byId.TryAdd(target[index].ChatId, target[index]);
            targetIndex.TryAdd(target[index].ChatId, index);
        }

        var result = new List<ChatSummary>(target.Count);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in previousOrder)
        {
            if (byId.TryGetValue(id, out var chat) && placed.Add(id))
            {
                result.Add(chat);
            }
        }

        foreach (var chat in target)
        {
            if (!placed.Add(chat.ChatId))
            {
                continue;
            }

            var index = targetIndex[chat.ChatId];
            var insertAt = result.Count;
            for (var position = 0; position < result.Count; position++)
            {
                if (targetIndex[result[position].ChatId] > index)
                {
                    insertAt = position;
                    break;
                }
            }

            result.Insert(insertAt, chat);
        }

        return result;
    }

    private static Dictionary<string, int> BuildPinIndex(
        IReadOnlyList<string> localPins)
    {
        var pinIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < localPins.Count; index++)
        {
            if (!string.IsNullOrWhiteSpace(localPins[index]))
            {
                pinIndex.TryAdd(localPins[index], index);
            }
        }

        return pinIndex;
    }

    private static List<ChatSummary> Deduplicate(IEnumerable<ChatSummary> chats)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unique = new List<ChatSummary>();
        foreach (var chat in chats)
        {
            if (!string.IsNullOrWhiteSpace(chat.ChatId) && seen.Add(chat.ChatId))
            {
                unique.Add(chat);
            }
        }

        return unique;
    }

    /// <summary>
    /// Fully read WhatBar-only pinned conversations for the separate read
    /// shortcut section. They are never included in unread rows or badge totals.
    /// Only name/avatar data is used by the UI; this method returns the
    /// authorized summary for the existing exact-chat action.
    /// </summary>
    public static IReadOnlyList<ChatSummary> ReadShortcuts(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings,
        IReadOnlyList<string>? localPins = null)
    {
        if (snapshot.Availability != WhatsAppAvailability.Connected
            || snapshot.IsDemo
            || snapshot.Account is null
            || !settings.KeepPinnedChatsVisibleWhenRead
            || localPins is null
            || localPins.Count == 0)
        {
            return Array.Empty<ChatSummary>();
        }

        var byId = new Dictionary<string, ChatSummary>(StringComparer.Ordinal);
        var whitelist = (settings.ChatWhitelist ?? ChatWhitelist.Empty).Normalize();
        foreach (var chat in snapshot.Chats)
        {
            if (!chat.Locked
                && whitelist.Allows(
                    snapshot.Account?.AccountId,
                    chat.ChatId))
            {
                byId.TryAdd(chat.ChatId, chat);
            }
        }

        var shortcuts = new List<ChatSummary>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in localPins)
        {
            if (!seen.Add(id) || !byId.TryGetValue(id, out var chat))
            {
                continue;
            }

            if (chat.UnreadCount == 0
                && !chat.MarkedUnread
                && IsFilterIncluded(chat, settings, isLocalPin: true))
            {
                // S-062/S-065: the shortcut surface shows only an authorized
                // name and optional avatar. Drop the already-read preview and
                // sender at the policy boundary so no caller can render them.
                shortcuts.Add(chat with
                {
                    Preview = string.Empty,
                    SenderName = null,
                });
            }
        }

        return shortcuts;
    }

    private static bool IsFilterIncluded(
        ChatSummary chat,
        WhatBarSettings settings,
        bool isLocalPin) =>
        !(settings.ExcludeMuted
            && chat.Muted
            && !(settings.CustomPinsOverrideFilters && isLocalPin))
        && !(settings.ExcludeArchived
            && chat.Archived
            && !(settings.CustomPinsOverrideFilters && isLocalPin));

    /// <summary>
    /// The badge total for already-projected rows. Conversation mode counts
    /// eligible chats, including marked-unread rows with no messages; message
    /// mode sums their unread message counts.
    /// </summary>
    public static int CountUnread(
        IEnumerable<ChatSummary> chats,
        BadgeUnit unit) =>
        unit == BadgeUnit.Messages
            ? chats.Sum(chat => Math.Max(0, chat.UnreadCount))
            : chats.Count(chat => chat.UnreadCount > 0 || chat.MarkedUnread);
}
