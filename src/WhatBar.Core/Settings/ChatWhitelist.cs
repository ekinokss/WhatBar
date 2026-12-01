using System.Text.Json.Serialization;

namespace WhatBar.Core.Settings;

/// <summary>
/// Account-scoped selected conversation identities for WhatBar's optional
/// chat whitelist. The store is empty by default, which preserves the existing
/// unrestricted behavior. Once any account has a selection, the whitelist is
/// active globally and only selected conversations are tracked; an account
/// with no selections tracks nothing rather than falling back to everything.
///
/// Only stable bridge chat ids are stored. Display names, previews and message
/// data are never persisted here, so renames and duplicate names do not change
/// the selection. Unknown ids are retained: a conversation that is temporarily
/// absent from a snapshot becomes eligible again when it returns.
/// </summary>
public sealed class ChatWhitelist : IEquatable<ChatWhitelist>
{
    public static ChatWhitelist Empty { get; } = new();

    /// <summary>
    /// Account id to selected chat ids. The JSON shape is intentionally simple
    /// and optional so settings files written before this feature still load.
    /// </summary>
    public Dictionary<string, string[]>? Accounts { get; init; } =
        new(StringComparer.Ordinal);

    /// <summary>Whether any account has at least one selected conversation.</summary>
    [JsonIgnore]
    public bool IsActive =>
        Accounts is not null
        && Accounts.Values.Any(ids => ids is { Length: > 0 });

    /// <summary>Selected conversations across every account.</summary>
    [JsonIgnore]
    public int TotalCount =>
        Accounts?.Values.Sum(ids => ids?.Length ?? 0) ?? 0;

    /// <summary>
    /// Selected ids for one account. A blank account, an account with no
    /// selections and an inactive whitelist all return an empty list; callers
    /// must use <see cref="IsActive"/> to distinguish unrestricted from a
    /// populated whitelist with no selection for this account.
    /// </summary>
    public IReadOnlyList<string> ForAccount(string? accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId)
            || Accounts is null
            || !Accounts.TryGetValue(accountId, out var ids)
            || ids is null)
        {
            return Array.Empty<string>();
        }

        return ids;
    }

    public int CountForAccount(string? accountId) => ForAccount(accountId).Count;

    public bool IsSelected(string? accountId, string chatId) =>
        !string.IsNullOrWhiteSpace(chatId)
        && ForAccount(accountId).Contains(chatId, StringComparer.Ordinal);

    /// <summary>
    /// Whether one conversation is tracked. An inactive whitelist allows every
    /// conversation; an active whitelist allows only an explicit selection.
    /// </summary>
    public bool Allows(string? accountId, string chatId) =>
        !IsActive || IsSelected(accountId, chatId);

    /// <summary>
    /// Returns a normalized copy with one selection changed. Other accounts
    /// are preserved, so switching accounts never drops saved selections.
    /// </summary>
    public ChatWhitelist WithSelection(
        string? accountId,
        string chatId,
        bool selected)
    {
        if (string.IsNullOrWhiteSpace(accountId) || string.IsNullOrWhiteSpace(chatId))
        {
            return Normalize();
        }

        var accounts = CloneAccounts();
        var ids = accounts.TryGetValue(accountId, out var existing)
            ? existing.ToList()
            : new List<string>();
        if (selected)
        {
            if (!ids.Contains(chatId, StringComparer.Ordinal))
            {
                ids.Add(chatId);
            }
        }
        else
        {
            ids.RemoveAll(id => string.Equals(id, chatId, StringComparison.Ordinal));
        }

        if (ids.Count == 0)
        {
            accounts.Remove(accountId);
        }
        else
        {
            accounts[accountId] = ids.ToArray();
        }

        return new ChatWhitelist { Accounts = accounts }.Normalize();
    }

    /// <summary>
    /// A stable, order-independent signature for one account. Used to reset
    /// open-flyout row ordering when the active whitelist changes.
    /// </summary>
    public string SignatureFor(string? accountId)
    {
        if (!IsActive)
        {
            return "0";
        }

        var ids = ForAccount(accountId)
            .OrderBy(id => id, StringComparer.Ordinal);
        return "1:" + string.Join("\u001f", ids);
    }

    /// <summary>
    /// Drops blank accounts and ids, duplicate ids and empty accounts, and
    /// restores an ordinal-comparing dictionary. Malformed optional JSON
    /// entries are ignored rather than turning the whole settings file into
    /// defaults.
    /// </summary>
    public ChatWhitelist Normalize()
    {
        if (Accounts is null || Accounts.Count == 0)
        {
            return Empty;
        }

        var normalized = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (rawAccount, rawIds) in Accounts)
        {
            var account = rawAccount?.Trim();
            if (string.IsNullOrWhiteSpace(account) || rawIds is null)
            {
                continue;
            }

            var ids = new List<string>();
            foreach (var rawId in rawIds)
            {
                var id = rawId?.Trim();
                if (!string.IsNullOrWhiteSpace(id)
                    && !ids.Contains(id, StringComparer.Ordinal))
                {
                    ids.Add(id);
                }
            }

            if (ids.Count > 0)
            {
                normalized[account] = ids.ToArray();
            }
        }

        return normalized.Count == 0
            ? Empty
            : new ChatWhitelist { Accounts = normalized };
    }

    public bool Equals(ChatWhitelist? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        var mine = Accounts ?? new Dictionary<string, string[]>();
        var theirs = other.Accounts ?? new Dictionary<string, string[]>();
        if (mine.Count != theirs.Count)
        {
            return false;
        }

        foreach (var (account, ids) in mine)
        {
            if (!theirs.TryGetValue(account, out var otherIds)
                || ids is null
                || otherIds is null
                || ids.Length != otherIds.Length)
            {
                return false;
            }

            var set = new HashSet<string>(ids, StringComparer.Ordinal);
            if (set.Count != otherIds.Length
                || otherIds.Any(id => !set.Contains(id)))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as ChatWhitelist);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        if (Accounts is null)
        {
            return hash.ToHashCode();
        }

        foreach (var account in Accounts.Keys.OrderBy(id => id, StringComparer.Ordinal))
        {
            hash.Add(account, StringComparer.Ordinal);
            if (Accounts[account] is { } ids)
            {
                foreach (var id in ids.OrderBy(value => value, StringComparer.Ordinal))
                {
                    hash.Add(id, StringComparer.Ordinal);
                }
            }
        }

        return hash.ToHashCode();
    }

    private Dictionary<string, string[]> CloneAccounts()
    {
        var clone = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (Accounts is null)
        {
            return clone;
        }

        foreach (var (account, ids) in Accounts)
        {
            if (!string.IsNullOrWhiteSpace(account) && ids is not null)
            {
                clone[account] = ids.ToArray();
            }
        }

        return clone;
    }
}
