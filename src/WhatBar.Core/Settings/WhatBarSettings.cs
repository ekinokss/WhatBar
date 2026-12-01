using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.Core.Settings;

/// <summary>Which total the taskbar badge presents (S-004).</summary>
public enum BadgeUnit
{
    Conversations,
    Messages,
}

/// <summary>Flyout row spacing (S-031).</summary>
public enum RowDensity
{
    Compact,
    Comfortable,
}

/// <summary>Conversation ordering choices (S-021).</summary>
public enum ConversationSortMode
{
    /// <summary>Pinned first, then newest; the default (S-021).</summary>
    PinnedFirst,

    /// <summary>Latest conversation activity first.</summary>
    Newest,

    /// <summary>
    /// Earliest currently unread inbound message first. ZapFast does not
    /// expose that key, so this mode preserves the choice and uses the
    /// explicitly explained pinned-first fallback.
    /// </summary>
    OldestUnread,

    /// <summary>Most unread messages first.</summary>
    MostUnread,
}

/// <summary>Which pin class leads in pinned-first sort (S-026).</summary>
public enum PinPrecedence
{
    /// <summary>WhatBar pins first; the default.</summary>
    WhatBarFirst,

    /// <summary>WhatsApp pins first.</summary>
    WhatsAppFirst,
}

/// <summary>How conversation-row timestamps are written (S-036).</summary>
public enum TimestampFormat
{
    /// <summary>Relative labels for recent activity, localized clock/date later; the default.</summary>
    Adaptive,

    /// <summary>Localized clock/date without relative durations.</summary>
    Absolute,
}

/// <summary>
/// WhatBar's persisted presentation preferences. Defaults preserve the
/// Milestone 2 behavior: mute and archive exclusions on, conversation badge,
/// compact rows, previews on with one line, and all standard row fields shown.
/// Locked conversations are deliberately not configurable here.
/// </summary>
public sealed record WhatBarSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public bool ExcludeMuted { get; init; } = true;

    public bool ExcludeArchived { get; init; } = true;

    /// <summary>
    /// Optional account-scoped conversation whitelist. Empty preserves the
    /// existing unrestricted behavior; any selection restricts WhatBar to the
    /// selected conversations for each account.
    /// </summary>
    public ChatWhitelist ChatWhitelist { get; init; } = ChatWhitelist.Empty;

    /// <summary>Ask before the user-initiated global mark-all-read.</summary>
    public bool ConfirmMarkAllRead { get; init; } = true;

    public bool CustomPinsOverrideFilters { get; init; }

    public bool KeepPinnedChatsVisibleWhenRead { get; init; }

    public bool ShowPinnedShortcutCount { get; init; } = true;

    /// <summary>Conversation ordering for the unread rows (S-021).</summary>
    public ConversationSortMode SortMode { get; init; } = ConversationSortMode.PinnedFirst;

    /// <summary>
    /// Outside pinned-first sort, lead with WhatBar pins in manual order
    /// (S-023, default on).
    /// </summary>
    public bool AlwaysPrioritizeCustomPins { get; init; } = true;

    /// <summary>Which pin class leads pinned-first sort (S-026).</summary>
    public PinPrecedence PinPrecedence { get; init; } = PinPrecedence.WhatBarFirst;

    public BadgeUnit BadgeUnit { get; init; } = BadgeUnit.Conversations;

    public RowDensity RowDensity { get; init; } = RowDensity.Compact;

    public bool ShowMessagePreviews { get; init; } = true;

    /// <summary>S-035: prefix a group preview with the latest sender when known.</summary>
    public bool ShowGroupMessageSender { get; init; } = true;

    public int PreviewLines { get; init; } = 1;

    public bool ShowAvatars { get; init; } = true;

    public bool ShowTimestamps { get; init; } = true;

    /// <summary>S-036: adaptive relative labels or localized absolute values.</summary>
    public TimestampFormat TimestampFormat { get; init; } = TimestampFormat.Adaptive;

    public bool ShowPerChatUnreadCounts { get; init; } = true;

    /// <summary>
    /// S-010 saved preference. Native delivery additionally requires the
    /// default-off development feature gate and OS permission.
    /// </summary>
    public bool EnableWindowsMessageNotifications { get; init; } = true;

    /// <summary>S-013: muted chats remain silent unless this is on.</summary>
    public bool NotifyForMutedChats { get; init; }

    /// <summary>
    /// S-016: request silent native message toast audio when off. On leaves
    /// sound to Windows policy; it never plays a custom sound.
    /// </summary>
    public bool PlayNotificationSounds { get; init; } = true;

    /// <summary>S-053: opt-in, privacy-filtered technical diagnostic records.</summary>
    public bool EnableDiagnosticLogging { get; init; }

    /// <summary>S-042: WhatBar may present an authorized incoming-call alert.</summary>
    public bool ShowIncomingCallAlerts { get; init; } = true;

    /// <summary>S-043: caller identity may appear when ZapFast authorizes it.</summary>
    public bool ShowCallerDetails { get; init; } = true;

    public static WhatBarSettings Default => new();

    public static WhatBarSettings FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Default;
        }

        try
        {
            return (JsonSerializer.Deserialize<WhatBarSettings>(json, JsonOptions)
                    ?? Default)
                .Normalize();
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    public string ToJson() => JsonSerializer.Serialize(Normalize(), JsonOptions);

    public WhatBarSettings Normalize() => this with
    {
        SortMode = Enum.IsDefined(typeof(ConversationSortMode), SortMode)
            ? SortMode
            : ConversationSortMode.PinnedFirst,
        PinPrecedence = Enum.IsDefined(typeof(PinPrecedence), PinPrecedence)
            ? PinPrecedence
            : PinPrecedence.WhatBarFirst,
        TimestampFormat = Enum.IsDefined(typeof(TimestampFormat), TimestampFormat)
            ? TimestampFormat
            : TimestampFormat.Adaptive,
        BadgeUnit = Enum.IsDefined(BadgeUnit) ? BadgeUnit : BadgeUnit.Conversations,
        RowDensity = Enum.IsDefined(RowDensity) ? RowDensity : RowDensity.Compact,
        PreviewLines = PreviewLines == 2 ? 2 : 1,
        ChatWhitelist = (ChatWhitelist ?? ChatWhitelist.Empty).Normalize(),
    };
}
