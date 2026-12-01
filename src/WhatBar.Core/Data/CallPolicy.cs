using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>
/// Decides whether one replacement snapshot may expose a call and which
/// fields are safe. Identity is cleared on app lock, account uncertainty, an
/// unknown chat, a locked chat or when S-043 is off.
/// </summary>
public static class CallPolicy
{
    public static CallSummary? Project(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings)
    {
        var call = snapshot.Call;
        if (call is null
            || !settings.ShowIncomingCallAlerts
            || call.State == CallState.Unknown
            || snapshot.Availability is WhatsAppAvailability.Disconnected
                or WhatsAppAvailability.Reconnecting)
        {
            return null;
        }

        var chat = call.ChatId is null
            ? null
            : snapshot.Chats.FirstOrDefault(row =>
                string.Equals(row.ChatId, call.ChatId, StringComparison.Ordinal));
        var anonymous = call.Anonymous
            || !settings.ShowCallerDetails
            || snapshot.Availability != WhatsAppAvailability.Connected
            || chat is null
            || chat.Locked;

        return anonymous
            ? call with { ChatId = null, CallerName = null, Anonymous = true }
            : call with { Anonymous = false };
    }

    public static string Title(WhatsAppSnapshot snapshot, CallSummary call)
    {
        if (call.Anonymous || call.ChatId is null)
        {
            return call.State == CallState.Ended
                ? "Call ended"
                : "Incoming call";
        }

        var chat = snapshot.Chats.FirstOrDefault(row =>
            string.Equals(row.ChatId, call.ChatId, StringComparison.Ordinal));
        return chat?.DisplayName ?? "Incoming call";
    }

    /// <summary>
    /// The account-independent lifecycle key used to avoid reopening one call
    /// alert. ZapFast supplies an opaque call id that changes for every new
    /// call, even when a new call reuses the same numeric generation.
    /// </summary>
    public static string? AutoOpenKey(WhatsAppSnapshot snapshot, CallSummary call) =>
        !string.IsNullOrWhiteSpace(call.CallId)
            ? call.CallId
            : $"{snapshot.Account?.AccountId}\u001f{call.Generation}\u001f{call.ChatId}\u001f{call.ActionToken}";

    public static bool ShouldAutoOpen(
        WhatsAppSnapshot snapshot,
        CallSummary? call,
        string? previousKey,
        out string? key)
    {
        key = null;
        if (call is not { State: CallState.Ringing, Incoming: true })
        {
            return false;
        }

        key = AutoOpenKey(snapshot, call);
        if (string.Equals(key, previousKey, StringComparison.Ordinal))
        {
            key = null;
            return false;
        }

        return true;
    }

    public static string Status(CallSummary call) => call.State switch
    {
        CallState.Ringing => call.Video
            ? "Incoming video call"
            : "Incoming voice call",
        CallState.Active => "Call in progress in ZapFast",
        CallState.Ended => "Call ended",
        _ => "Call status unavailable",
    };
}
