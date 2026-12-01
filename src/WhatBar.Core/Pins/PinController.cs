using WhatBar.Core.Models;

namespace WhatBar.Core.Pins;

/// <summary>
/// Binds the persisted pin order to the active account and the authorized chat
/// metadata already present in the current bridge snapshot. Pins are retained
/// when a chat is read, filtered or absent; only the IDs are stored. Every
/// mutation is account-qualified so a control rendered for an older account
/// cannot change the current account's pins.
/// </summary>
public sealed class PinController
{
    private readonly PinStore _store;

    // The bridge pump publishes account transitions from its own thread while
    // the UI thread reads rows and pin state. The gate keeps a transition from
    // being observed halfway and never wraps a Changed callback, which would
    // re-enter the UI on the wrong thread.
    private readonly object _gate = new();

    private IReadOnlyList<ChatSummary> _authorized = Array.Empty<ChatSummary>();
    private string? _accountId;
    private string _authorizedKey = string.Empty;

    public PinController(PinStore store)
    {
        _store = store;
    }

    public event EventHandler? Changed;

    /// <summary>
    /// Raised when the bound account or its authorized chat identities/names
    /// change. A settings picker may subscribe and dispatch to its UI thread;
    /// ordinary pin consumers can keep using <see cref="Changed"/>.
    /// </summary>
    public event EventHandler? AuthorizedChatsChanged;

    public string? AccountId
    {
        get
        {
            lock (_gate)
            {
                return _accountId;
            }
        }
    }

    public bool CanPin
    {
        get
        {
            lock (_gate)
            {
                return !string.IsNullOrWhiteSpace(_accountId);
            }
        }
    }

    /// <summary>One consistent account and authorized-chat pair for a render.</summary>
    public PinView Current
    {
        get
        {
            lock (_gate)
            {
                return new PinView(_accountId, _authorized);
            }
        }
    }

    public bool ShortcutsExpanded => _store.ShortcutsExpanded;

    public IReadOnlyList<string> OrderedChatIds
    {
        get
        {
            lock (_gate)
            {
                return _store.ForAccount(_accountId);
            }
        }
    }

    /// <summary>
    /// The ordered pins for the snapshot's own account. A snapshot captured
    /// before an account, lock or disconnect transition must not be projected
    /// with the new account's pins, so the account must still match.
    /// </summary>
    public IReadOnlyList<string> OrderedChatIdsFor(WhatsAppSnapshot snapshot) =>
        OrderedChatIdsFor(snapshot.Account?.AccountId);

    public IReadOnlyList<string> OrderedChatIdsFor(string? accountId)
    {
        lock (_gate)
        {
            return MatchesLocked(accountId)
                ? _store.ForAccount(_accountId)
                : Array.Empty<string>();
        }
    }

    /// <summary>
    /// Authorized read and unread metadata for the current account, without
    /// locked rows. Used only by the on-demand pin picker.
    /// </summary>
    public IReadOnlyList<ChatSummary> AuthorizedChats
    {
        get
        {
            lock (_gate)
            {
                return _accountId is null ? Array.Empty<ChatSummary>() : _authorized;
            }
        }
    }

    public void Update(string? accountId, IEnumerable<ChatSummary> chats)
    {
        var next = string.IsNullOrWhiteSpace(accountId) ? null : accountId;
        var authorized = next is null
            ? Array.Empty<ChatSummary>()
            : chats
                .Where(chat => !chat.Locked && !string.IsNullOrWhiteSpace(chat.ChatId))
                .ToArray();
        var key = next is null
            ? string.Empty
            : next + '\u001f' + string.Join(
                '\u001e',
                authorized
                    .OrderBy(chat => chat.ChatId, StringComparer.Ordinal)
                    .Select(chat => chat.ChatId + '\u001d' + chat.DisplayName));

        bool changed;
        lock (_gate)
        {
            changed = !string.Equals(_authorizedKey, key, StringComparison.Ordinal);
            _accountId = next;
            _authorized = authorized;
            _authorizedKey = key;
        }

        if (changed)
        {
            AuthorizedChatsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsPinned(string chatId)
    {
        lock (_gate)
        {
            return _accountId is not null && _store.IsPinned(_accountId, chatId);
        }
    }

    /// <summary>
    /// Pin membership as rendered for a specific account. A row from an older
    /// snapshot must not borrow the current account's pin state.
    /// </summary>
    public bool IsPinned(string accountId, string chatId)
    {
        lock (_gate)
        {
            return MatchesLocked(accountId) && _store.IsPinned(accountId, chatId);
        }
    }

    /// <summary>
    /// True only while <paramref name="accountId"/> is still the bound account.
    /// Rows rendered for an older snapshot must not offer pin controls.
    /// </summary>
    public bool IsCurrent(string? accountId)
    {
        lock (_gate)
        {
            return MatchesLocked(accountId);
        }
    }

    public bool Pin(string accountId, string chatId) =>
        Mutate(accountId, () => _store.Pin(accountId, chatId));

    public bool Unpin(string accountId, string chatId) =>
        Mutate(accountId, () => _store.Unpin(accountId, chatId));

    public bool Move(string accountId, string chatId, int delta) =>
        Mutate(accountId, () => _store.Move(accountId, chatId, delta));

    public bool SetShortcutsExpanded(bool expanded)
    {
        lock (_gate)
        {
            if (_store.ShortcutsExpanded == expanded)
            {
                return true;
            }

            if (!_store.SetShortcutsExpanded(expanded))
            {
                return false;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool Mutate(string accountId, Func<bool> change)
    {
        lock (_gate)
        {
            if (!MatchesLocked(accountId) || !change())
            {
                return false;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool MatchesLocked(string? accountId) =>
        !string.IsNullOrWhiteSpace(accountId)
        && string.Equals(_accountId, accountId, StringComparison.Ordinal);
}

/// <summary>One immutable account and authorized-chat pair for a UI render.</summary>
public sealed record PinView(string? AccountId, IReadOnlyList<ChatSummary> AuthorizedChats);
