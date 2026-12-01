using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.BridgeProbe;

/// <summary>
/// Focused pure-policy checks for the M6B chat whitelist. These run in the
/// existing BridgeProbe selftest and touch no bridge, account or settings file.
/// </summary>
internal static class WhitelistProbe
{
    private static readonly DateTimeOffset Base = DateTimeOffset.UnixEpoch;

    public static string? Run()
    {
        if (!CheckEmptyAndDefaults(out var error))
        {
            return error;
        }

        if (!CheckSettingsPersistence(out error))
        {
            return error;
        }

        if (!CheckCoreFiltering(out error))
        {
            return error;
        }

        if (!CheckAccountIsolationAndUnavailable(out error))
        {
            return error;
        }

        if (!CheckPrivacyFilters(out error))
        {
            return error;
        }

        if (!CheckPinsAndOrdering(out error))
        {
            return error;
        }

        return null;
    }

    private static bool CheckEmptyAndDefaults(out string error)
    {
        var empty = ChatWhitelist.Empty;
        if (empty.IsActive
            || empty.TotalCount != 0
            || !empty.Allows("account-a", "alpha")
            || empty.ForAccount("account-a").Count != 0)
        {
            error = "an empty whitelist was not unrestricted";
            return false;
        }

        var snapshot = Snapshot("account-a", Chat("alpha", "Ada", 3), Chat("bravo", "Bea", 2));
        var baseline = SummaryPolicy.Project(snapshot, WhatBarSettings.Default);
        var explicitEmpty = SummaryPolicy.Project(
            snapshot,
            WhatBarSettings.Default with { ChatWhitelist = ChatWhitelist.Empty });
        if (!Ids(baseline.Chats).SequenceEqual(Ids(explicitEmpty.Chats))
            || SummaryPolicy.CountUnread(baseline.Chats, BadgeUnit.Messages)
                != SummaryPolicy.CountUnread(explicitEmpty.Chats, BadgeUnit.Messages)
            || baseline.HiddenUnreadConversationCount != explicitEmpty.HiddenUnreadConversationCount)
        {
            error = "the empty whitelist changed the existing projection";
            return false;
        }

        var oldSettings = WhatBarSettings.FromJson("{\"excludeMuted\":false}");
        if (oldSettings.ChatWhitelist.IsActive
            || oldSettings.ChatWhitelist.TotalCount != 0)
        {
            error = "settings without a whitelist did not default to empty";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool CheckSettingsPersistence(out string error)
    {
        var whitelist = ChatWhitelist.Empty
            .WithSelection("account-a", "alpha", true)
            .WithSelection("account-a", "bravo", true)
            .WithSelection("account-b", "shared", true);
        if (!whitelist.IsActive
            || whitelist.CountForAccount("account-a") != 2
            || whitelist.CountForAccount("account-b") != 1
            || !whitelist.IsSelected("account-a", "alpha")
            || whitelist.IsSelected("account-a", "shared"))
        {
            error = "whitelist selections were not account-scoped";
            return false;
        }

        var settings = new WhatBarSettings
        {
            ExcludeMuted = false,
            ChatWhitelist = whitelist,
        };
        var roundTripped = WhatBarSettings.FromJson(settings.ToJson());
        if (roundTripped != settings
            || roundTripped.ChatWhitelist.CountForAccount("account-a") != 2
            || !roundTripped.ChatWhitelist.IsSelected("account-b", "shared"))
        {
            error = "the whitelist did not survive settings JSON round-trip";
            return false;
        }

        var serialized = settings.ToJson();
        if (serialized.Contains("\"isActive\"", StringComparison.Ordinal)
            || serialized.Contains("\"totalCount\"", StringComparison.Ordinal))
        {
            error = "computed whitelist properties leaked into settings JSON";
            return false;
        }

        // Record equality must compare the selection content, not the
        // collection reference, or the host's draft/commit tracker never sees
        // a draft equal to its committed value.
        var reordered = new ChatWhitelist
        {
            Accounts = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["account-a"] = new[] { "bravo", "alpha" },
                ["account-b"] = new[] { "shared" },
            },
        }.Normalize();
        if (!reordered.Equals(whitelist)
            || settings != (settings with { ChatWhitelist = reordered }))
        {
            error = "whitelist equality depended on selection order or identity";
            return false;
        }

        var malformed = WhatBarSettings.FromJson(
            "{\"chatWhitelist\":{\"accounts\":{\"account-a\":[\"alpha\",\"alpha\",\"\"]}}}");
        if (malformed.ChatWhitelist.CountForAccount("account-a") != 1
            || !malformed.ChatWhitelist.IsSelected("account-a", "alpha"))
        {
            error = "duplicate or blank whitelist ids were not normalized";
            return false;
        }

        if (WhatBarSettings.FromJson("{\"chatWhitelist\":null}").ChatWhitelist.IsActive
            || WhatBarSettings.FromJson("not json").ChatWhitelist.IsActive
            || WhatBarSettings.FromJson(
                "{\"chatWhitelist\":{\"accounts\":{\"account-a\":\"alpha\"}}}")
                .ChatWhitelist.IsActive)
        {
            error = "invalid whitelist JSON did not default safely";
            return false;
        }

        // Settings are owned per widget instance. A second instance's
        // whitelist must not change the first instance's selections.
        var otherInstance = settings with
        {
            ChatWhitelist = ChatWhitelist.Empty
                .WithSelection("account-a", "gamma", true),
        };
        if (settings.ChatWhitelist.IsSelected("account-a", "gamma")
            || otherInstance.ChatWhitelist.IsSelected("account-a", "alpha")
            || !settings.ChatWhitelist.IsSelected("account-a", "alpha"))
        {
            error = "separate widget settings shared whitelist state";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool CheckCoreFiltering(out string error)
    {
        var alpha = Chat("alpha", "Ada", 3, group: true, minute: 10);
        var beta = Chat("beta", "Bea", 2, group: true, minute: 9);
        var gamma = Chat("gamma", "Cara", 0, minute: 8);
        var delta = Chat("delta", "Ada", 1, group: true, minute: 7);
        var snapshot = Snapshot("account-a", alpha, beta, gamma, delta);
        var settings = WhatBarSettings.Default with
        {
            ChatWhitelist = ChatWhitelist.Empty
                .WithSelection("account-a", "alpha", true)
                .WithSelection("account-a", "delta", true),
        };
        var projected = SummaryPolicy.Project(snapshot, settings);
        if (!Same(Ids(projected.Chats), "alpha", "delta")
            || SummaryPolicy.CountUnread(projected.Chats, BadgeUnit.Conversations) != 2
            || SummaryPolicy.CountUnread(projected.Chats, BadgeUnit.Messages) != 4)
        {
            error = "a populated whitelist did not track exactly its selected groups";
            return false;
        }

        // A selected read conversation becomes visible when it becomes unread.
        var readSettings = settings with
        {
            ChatWhitelist = ChatWhitelist.Empty.WithSelection("account-a", "gamma", true),
        };
        var readProjection = SummaryPolicy.Project(snapshot, readSettings);
        if (readProjection.Chats.Count != 0)
        {
            error = "a selected read conversation appeared before it was unread";
            return false;
        }

        var gammaUnread = gamma with { UnreadCount = 2 };
        var unreadProjection = SummaryPolicy.Project(
            Snapshot("account-a", alpha, beta, gammaUnread, delta),
            readSettings);
        if (!Same(Ids(unreadProjection.Chats), "gamma")
            || SummaryPolicy.CountUnread(unreadProjection.Chats, BadgeUnit.Messages) != 2)
        {
            error = "a selected conversation did not transition from read to unread";
            return false;
        }

        // A non-whitelisted arrival must not change tracked rows or totals.
        var betaArrival = beta with { UnreadCount = 7 };
        var arrivalProjection = SummaryPolicy.Project(
            Snapshot("account-a", alpha, betaArrival, gamma, delta),
            settings);
        if (!Same(Ids(arrivalProjection.Chats), "alpha", "delta")
            || SummaryPolicy.CountUnread(arrivalProjection.Chats, BadgeUnit.Messages) != 4
            || arrivalProjection.HiddenUnreadConversationCount != 0)
        {
            error = "a non-whitelisted arrival changed tracked counts";
            return false;
        }

        // Duplicate names must not merge identities; the id is the identity.
        var duplicateProjection = SummaryPolicy.Project(
            snapshot,
            settings with
            {
                ChatWhitelist = ChatWhitelist.Empty.WithSelection("account-a", "delta", true),
            });
        if (!Same(Ids(duplicateProjection.Chats), "delta")
            || duplicateProjection.Chats[0].DisplayName != "Ada")
        {
            error = "duplicate display names merged distinct whitelist identities";
            return false;
        }

        // Renaming keeps the selected stable id.
        var renamed = delta with { DisplayName = "Ada renamed" };
        var renamedProjection = SummaryPolicy.Project(
            Snapshot("account-a", alpha, beta, gamma, renamed),
            settings with
            {
                ChatWhitelist = ChatWhitelist.Empty.WithSelection("account-a", "delta", true),
            });
        if (!Same(Ids(renamedProjection.Chats), "delta")
            || renamedProjection.Chats[0].DisplayName != "Ada renamed")
        {
            error = "a rename lost the stable whitelist identity";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool CheckAccountIsolationAndUnavailable(out string error)
    {
        var shared = Chat("shared", "Shared", 2, minute: 3);
        var onlyA = ChatWhitelist.Empty.WithSelection("account-a", "shared", true);
        var settingsA = WhatBarSettings.Default with { ChatWhitelist = onlyA };
        if (SummaryPolicy.Project(Snapshot("account-b", shared), settingsA).Chats.Count != 0)
        {
            error = "a whitelist selection leaked to another account";
            return false;
        }

        var both = onlyA.WithSelection("account-b", "shared", true);
        if (SummaryPolicy.Project(
                Snapshot("account-b", shared),
                settingsA with { ChatWhitelist = both })
            .Chats.Count != 1)
        {
            error = "an account-specific selection was not honored for that account";
            return false;
        }

        // A missing id stays saved and remains restrictive; an unrelated chat
        // must not make the populated whitelist fall back to unrestricted.
        var missing = ChatWhitelist.Empty
            .WithSelection("account-a", "ghost", true)
            .WithSelection("account-a", "alpha", true);
        var missingSettings = WhatBarSettings.Default with { ChatWhitelist = missing };
        var withoutGhost = SummaryPolicy.Project(
            Snapshot("account-a", Chat("alpha", "Ada", 1)),
            missingSettings);
        if (!Same(Ids(withoutGhost.Chats), "alpha")
            || missing.ForAccount("account-a").Count != 2
            || !missing.IsSelected("account-a", "ghost"))
        {
            error = "a temporarily unavailable selection was removed or unrestricted";
            return false;
        }

        var noMatches = SummaryPolicy.Project(
            Snapshot("account-a", Chat("alpha", "Ada", 4), Chat("beta", "Bea", 2)),
            WhatBarSettings.Default with
            {
                ChatWhitelist = ChatWhitelist.Empty.WithSelection("account-a", "ghost", true),
            });
        if (noMatches.Chats.Count != 0
            || SummaryPolicy.CountUnread(noMatches.Chats, BadgeUnit.Conversations) != 0
            || noMatches.HiddenUnreadConversationCount != 0)
        {
            error = "a populated whitelist with no matches fell back to unrestricted tracking";
            return false;
        }

        var restored = SummaryPolicy.Project(
            Snapshot("account-a", Chat("ghost", "Ghost", 1)),
            WhatBarSettings.Default with
            {
                ChatWhitelist = ChatWhitelist.Empty.WithSelection("account-a", "ghost", true),
            });
        if (!Same(Ids(restored.Chats), "ghost"))
        {
            error = "a returning conversation did not recover its saved selection";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool CheckPrivacyFilters(out string error)
    {
        var muted = Chat("muted", "Muted", 2, muted: true);
        var archived = Chat("archived", "Archived", 2, archived: true);
        var locked = Chat("locked", "Locked", 3, locked: true);
        var snapshot = Snapshot("account-a", muted, archived, locked);
        var selected = WhatBarSettings.Default with
        {
            ChatWhitelist = ChatWhitelist.Empty
                .WithSelection("account-a", "muted", true)
                .WithSelection("account-a", "archived", true)
                .WithSelection("account-a", "locked", true),
        };
        var excluded = SummaryPolicy.Project(snapshot, selected);
        if (excluded.Chats.Count != 0
            || excluded.HiddenUnreadConversationCount != 2)
        {
            error = "mute/archive/lock exclusions were not preserved for whitelist rows";
            return false;
        }

        var relaxed = SummaryPolicy.Project(
            snapshot,
            selected with { ExcludeMuted = false, ExcludeArchived = false });
        if (!Same(Ids(relaxed.Chats), "muted", "archived")
            || relaxed.Chats.Any(chat => chat.Locked))
        {
            error = "relaxed filters included a locked whitelist row";
            return false;
        }

        var notificationChat = Chat("notification", "Notification", 1);
        if (MessageNotificationPolicy.IsChatIncluded(
                notificationChat,
                new NotificationFilter(ExcludedByWhitelist: true))
            || MessageNotificationPolicy.IsChatIncluded(
                notificationChat,
                new NotificationFilter(
                    CustomPinsOverrideFilters: true,
                    IsLocalPin: true,
                    ExcludedByWhitelist: true))
            || !MessageNotificationPolicy.IsChatIncluded(
                notificationChat,
                NotificationFilter.IncludeAll))
        {
            error = "the whitelist did not gate message notification presentation";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool CheckPinsAndOrdering(out string error)
    {
        var readAlpha = Chat("read-alpha", "Read Alpha", 0, minute: 2);
        var readBeta = Chat("read-beta", "Read Beta", 0, minute: 1);
        var settings = WhatBarSettings.Default with
        {
            KeepPinnedChatsVisibleWhenRead = true,
            ChatWhitelist = ChatWhitelist.Empty.WithSelection("account-a", "read-alpha", true),
        };
        var shortcuts = SummaryPolicy.ReadShortcuts(
            Snapshot("account-a", readAlpha, readBeta),
            settings,
            new[] { "read-alpha", "read-beta" });
        if (!Same(Ids(shortcuts), "read-alpha"))
        {
            error = "a pin outside the whitelist remained visible";
            return false;
        }

        var order = new ConversationOrderState();
        order.Remember(
            Snapshot("account-a", readAlpha, readBeta),
            settings,
            Array.Empty<string>(),
            shortcuts);
        if (order.PreviousOrder(
                Snapshot("account-a", readAlpha, readBeta),
                settings,
                Array.Empty<string>())
            is null)
        {
            error = "the whitelist key did not retain an unchanged order";
            return false;
        }

        if (order.PreviousOrder(
                Snapshot("account-a", readAlpha, readBeta),
                settings with
                {
                    ChatWhitelist = ChatWhitelist.Empty
                        .WithSelection("account-a", "read-beta", true),
                },
                Array.Empty<string>())
            is not null)
        {
            error = "a whitelist change did not reset the open-flyout order";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static WhatsAppSnapshot Snapshot(string account, params ChatSummary[] chats) =>
        new(
            SummarySourceKind.ZapFast,
            WhatsAppAvailability.Connected,
            new AccountSummary(account, "Synthetic account"),
            chats,
            Base,
            1);

    private static ChatSummary Chat(
        string id,
        string name,
        int unread,
        bool muted = false,
        bool archived = false,
        bool locked = false,
        bool group = false,
        int minute = 0) =>
        new(
            id,
            name,
            "Synthetic preview",
            Base.AddMinutes(minute),
            unread,
            Muted: muted,
            Archived: archived,
            Locked: locked,
            Group: group);

    private static IEnumerable<string> Ids(IEnumerable<ChatSummary> chats) =>
        chats.Select(chat => chat.ChatId);

    private static bool Same(IEnumerable<string> ids, params string[] expected) =>
        ids.OrderBy(id => id, StringComparer.Ordinal)
            .SequenceEqual(expected.OrderBy(id => id, StringComparer.Ordinal));
}
