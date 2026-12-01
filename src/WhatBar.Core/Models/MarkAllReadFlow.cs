namespace WhatBar.Core.Models;

/// <summary>What activating the global read control should do next.</summary>
public enum MarkAllReadIntent
{
    None,
    Confirm,
    Execute,
}

/// <summary>
/// Deterministic presentation rules for the user-initiated global read. The
/// bridge and source remain the authority for whether an operation may run;
/// this only keeps the flyout's enablement, confirmation and result text
/// consistent and testable without a UI host.
/// </summary>
public static class MarkAllReadFlow
{
    public static bool IsAvailable(
        WhatsAppSnapshot snapshot,
        bool supported,
        bool pending,
        bool demo)
    {
        return supported
            && !pending
            && !demo
            && snapshot.Availability == WhatsAppAvailability.Connected
            && snapshot.Account is not null
            && snapshot.Generation > 0;
    }

    public static MarkAllReadIntent OnActivate(bool available, bool confirm, bool pending)
    {
        if (!available || pending)
        {
            return MarkAllReadIntent.None;
        }

        return confirm ? MarkAllReadIntent.Confirm : MarkAllReadIntent.Execute;
    }

    public static string Describe(MarkAllReadResult result) =>
        result.State switch
        {
            MarkAllReadState.Completed => result.Marked == 0
                ? "No unread chats to mark."
                : $"Marked {result.Marked} chats read.",
            MarkAllReadState.Partial => DescribePartial(result),
            MarkAllReadState.Uncertain => result.Error
                ?? "The outcome is uncertain. The count will update if ZapFast completes it.",
            _ => result.Error ?? "ZapFast rejected the request.",
        };

    private static string DescribePartial(MarkAllReadResult result)
    {
        var details = new List<string>();
        if (result.LockedSkipped > 0)
        {
            details.Add($"{result.LockedSkipped} locked");
        }

        if (result.Skipped > 0)
        {
            details.Add($"{result.Skipped} unavailable");
        }

        if (result.SyncFailed > 0)
        {
            details.Add($"{result.SyncFailed} could not be queued for sync");
        }

        var text = details.Count == 0
            ? $"Marked {result.Marked} chats read."
            : $"Marked {result.Marked} chats read; {string.Join(", ", details)}.";
        return result.Error is { } error ? $"{text} {error}." : text;
    }
}
