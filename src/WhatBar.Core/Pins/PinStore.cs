using System.Text.Json;

namespace WhatBar.Core.Pins;

/// <summary>
/// Minimal, account-scoped WhatBar pin storage. Only account identifiers and
/// stable ChatIds are written; names, previews and message data are not.
///
/// WidBar exposes the committed settings JSON read-only outside its settings
/// window, so flyout pin mutations cannot be committed through a draft. The
/// host does provide a persistent per-instance DataDirectory, which is used
/// here instead. Settings drafts never write to this store.
///
/// Mutations return false when the atomic write fails and roll their in-memory
/// change back, so memory and disk never claim different persisted states.
/// </summary>
public sealed class PinStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly Dictionary<string, List<string>> _accounts =
        new(StringComparer.Ordinal);

    public PinStore(string dataDirectory)
    {
        _path = Path.Combine(dataDirectory, "pins.json");
        Load();
    }

    public bool ShortcutsExpanded { get; private set; } = true;

    public IReadOnlyList<string> ForAccount(string? accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId)
            || !_accounts.TryGetValue(accountId, out var pins))
        {
            return Array.Empty<string>();
        }

        return pins.ToArray();
    }

    public bool IsPinned(string accountId, string chatId) =>
        _accounts.TryGetValue(accountId, out var pins)
        && pins.Contains(chatId, StringComparer.Ordinal);

    public bool Pin(string accountId, string chatId)
    {
        if (string.IsNullOrWhiteSpace(accountId)
            || string.IsNullOrWhiteSpace(chatId))
        {
            return false;
        }

        var createdAccount = !_accounts.TryGetValue(accountId, out var existing);
        if (createdAccount)
        {
            existing = new List<string>();
            _accounts[accountId] = existing;
        }

        var pins = existing!;
        if (pins.Contains(chatId, StringComparer.Ordinal))
        {
            return true;
        }

        pins.Add(chatId);
        if (TrySave())
        {
            return true;
        }

        pins.RemoveAt(pins.Count - 1);
        if (createdAccount && pins.Count == 0)
        {
            _accounts.Remove(accountId);
        }

        return false;
    }

    public bool Unpin(string accountId, string chatId)
    {
        if (!_accounts.TryGetValue(accountId, out var pins))
        {
            return true;
        }

        var index = pins.FindIndex(pin =>
            string.Equals(pin, chatId, StringComparison.Ordinal));
        if (index < 0)
        {
            return true;
        }

        pins.RemoveAt(index);
        if (TrySave())
        {
            return true;
        }

        pins.Insert(index, chatId);
        return false;
    }

    public bool Move(string accountId, string chatId, int delta)
    {
        if (delta == 0 || !_accounts.TryGetValue(accountId, out var pins))
        {
            return true;
        }

        var index = pins.FindIndex(pin =>
            string.Equals(pin, chatId, StringComparison.Ordinal));
        var target = index + delta;
        if (index < 0 || target < 0 || target >= pins.Count)
        {
            return true;
        }

        (pins[index], pins[target]) = (pins[target], pins[index]);
        if (TrySave())
        {
            return true;
        }

        (pins[index], pins[target]) = (pins[target], pins[index]);
        return false;
    }

    public bool SetShortcutsExpanded(bool expanded)
    {
        if (ShortcutsExpanded == expanded)
        {
            return true;
        }

        ShortcutsExpanded = expanded;
        if (TrySave())
        {
            return true;
        }

        ShortcutsExpanded = !expanded;
        return false;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var file = JsonSerializer.Deserialize<PinFile>(
                File.ReadAllText(_path),
                JsonOptions);
            if (file is null || file.Schema != 1)
            {
                return;
            }

            ShortcutsExpanded = file.ShortcutsExpanded;
            if (file.Accounts is null)
            {
                return;
            }

            foreach (var (accountId, ids) in file.Accounts)
            {
                if (string.IsNullOrWhiteSpace(accountId) || ids is null)
                {
                    continue;
                }

                var normalized = new List<string>();
                foreach (var id in ids)
                {
                    if (!string.IsNullOrWhiteSpace(id)
                        && !normalized.Contains(id, StringComparer.Ordinal))
                    {
                        normalized.Add(id);
                    }
                }

                if (normalized.Count > 0)
                {
                    _accounts[accountId] = normalized;
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (JsonException)
        {
        }
    }

    private bool TrySave()
    {
        var temporary = _path + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(
                new PinFile
                {
                    Schema = 1,
                    ShortcutsExpanded = ShortcutsExpanded,
                    Accounts = _accounts,
                },
                JsonOptions);

            File.WriteAllText(temporary, json);
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (IOException)
        {
            TryDelete(temporary);
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            TryDelete(temporary);
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class PinFile
    {
        public int Schema { get; set; } = 1;

        public bool ShortcutsExpanded { get; set; } = true;

        public Dictionary<string, List<string>>? Accounts { get; set; }
    }
}
