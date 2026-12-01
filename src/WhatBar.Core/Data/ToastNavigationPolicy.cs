using WhatBar.Core.Models;

namespace WhatBar.Core.Data;

/// <summary>An exact, currently authorized toast-navigation target.</summary>
public sealed record ToastNavigationTarget(
    string AccountId,
    string ChatId,
    long Generation);

/// <summary>
/// Resolves a toast click against the current authoritative snapshot. The
/// toast's historical generation is never reused; the target carries the
/// generation that is current at activation. A missing, locked, cross-account
/// or disconnected target resolves to null, so the caller does nothing.
/// </summary>
public static class ToastNavigationPolicy
{
    public static ToastNavigationTarget? Resolve(
        WhatsAppSnapshot snapshot,
        string accountId,
        string chatId)
    {
        if (!snapshot.IsConnected
            || snapshot.Account is null
            || snapshot.Generation <= 0
            || string.IsNullOrWhiteSpace(accountId)
            || string.IsNullOrWhiteSpace(chatId))
        {
            return null;
        }

        if (!string.Equals(
                snapshot.Account.AccountId,
                accountId,
                StringComparison.Ordinal))
        {
            return null;
        }

        var chat = snapshot.Chats.FirstOrDefault(row =>
            string.Equals(row.ChatId, chatId, StringComparison.Ordinal));
        if (chat is null || chat.Locked)
        {
            return null;
        }

        return new ToastNavigationTarget(
            accountId,
            chatId,
            snapshot.Generation);
    }
}
