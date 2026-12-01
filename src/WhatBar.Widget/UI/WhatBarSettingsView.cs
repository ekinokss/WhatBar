using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using WidBar.SDK;
using WhatBar.Core.Diagnostics;
using WhatBar.Core.Models;
using WhatBar.Core.Pins;
using WhatBar.Core.Settings;

namespace WhatBar.Widget.UI;

/// <summary>
/// The native WidBar settings page. It edits the host's pending settings JSON
/// on every change, so the taskbar preview and flyout follow drafts. The host's
/// Save persists the JSON; Cancel calls back with the original JSON, which the
/// plugin reapplies. No preference is written to local storage here.
/// </summary>
public sealed class WhatBarSettingsView : StackPanel
{
    private readonly IWidgetSettingsContext _context;
    private readonly DiagnosticLogStore? _diagnostics;
    private readonly Action? _onClosed;
    private readonly PinController? _pins;
    private ComboBox _previewLines = null!;
    private ComboBox _pinPrecedence = null!;
    private ComboBox _timestampFormat = null!;
    private TextBlock _sortNote = null!;
    private TextBlock _diagnosticStatus = null!;
    private TextBox _whitelistSearch = null!;
    private ListView _whitelistList = null!;
    private TextBlock _whitelistCount = null!;
    private TextBlock _whitelistSummary = null!;
    private bool _pinsSubscribed;
    private WhatBarSettings _draft;

    public WhatBarSettingsView(
        WhatBarSettings initial,
        IWidgetSettingsContext context,
        DiagnosticLogStore? diagnostics = null,
        Action? onClosed = null,
        PinController? pins = null)
    {
        _context = context;
        _diagnostics = diagnostics;
        _onClosed = onClosed;
        _pins = pins;
        _draft = initial.Normalize();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        BuildContent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_pins is not null && !_pinsSubscribed)
        {
            _pins.AuthorizedChatsChanged += OnAuthorizedChatsChanged;
            _pinsSubscribed = true;
        }

        RefreshWhitelistPicker();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_pins is not null && _pinsSubscribed)
        {
            _pins.AuthorizedChatsChanged -= OnAuthorizedChatsChanged;
            _pinsSubscribed = false;
        }

        _onClosed?.Invoke();
    }

    private void OnAuthorizedChatsChanged(object? sender, EventArgs e)
    {
        var dispatcher = DispatcherQueue;
        if (dispatcher is null)
        {
            return;
        }

        if (!dispatcher.HasThreadAccess)
        {
            dispatcher.TryEnqueue(RefreshWhitelistPicker);
            return;
        }

        RefreshWhitelistPicker();
    }

    /// <summary>
    /// Builds the page for the current draft. Restore-defaults calls it again
    /// so every visible control shows the staged defaults immediately.
    /// </summary>
    private void BuildContent()
    {
        Children.Clear();
        Spacing = 18;
        MaxWidth = 760;
        HorizontalAlignment = HorizontalAlignment.Left;

        AddSection(
            "Conversations",
            "Choose which unread conversations may appear in the badge and flyout.");
        AddToggle(
            "Exclude muted conversations",
            "Muted chats stay out of WhatBar. WhatsApp's mute state is unchanged.",
            _draft.ExcludeMuted,
            value => _draft = _draft with { ExcludeMuted = value });
        AddToggle(
            "Exclude archived conversations",
            "Archived chats stay out of WhatBar. WhatsApp's archive state is unchanged.",
            _draft.ExcludeArchived,
            value => _draft = _draft with { ExcludeArchived = value });
        AddToggle(
            "Confirm before marking all chats as read",
            "Ask before the global action that marks every unlocked unread WhatsApp chat read, including muted and archived chats.",
            _draft.ConfirmMarkAllRead,
            value => _draft = _draft with { ConfirmMarkAllRead = value });
        AddPrivacyNote();
        AddSeparator();

        AddChatWhitelistSection();
        AddSeparator();

        AddSection(
            "Notifications",
            "Message toasts are a development preview. They remain off until the separate development gate is enabled, and they require Windows notification permission.");
        AddToggle(
            "Enable Windows message notifications",
            "Show one native Windows notification for an eligible incoming message. This saved preference defaults on, but the development gate remains off by default.",
            _draft.EnableWindowsMessageNotifications,
            value => _draft = _draft with
            {
                EnableWindowsMessageNotifications = value,
            });
        AddToggle(
            "Notify for muted chats",
            "Muted conversations remain silent unless this is on. A custom pin does not change this gate.",
            _draft.NotifyForMutedChats,
            value => _draft = _draft with { NotifyForMutedChats = value });
        AddToggle(
            "Play notification sounds",
            "When off, message notifications request silent native audio. When on, Windows decides whether to play its normal notification sound. ZapFast call tones are unchanged.",
            _draft.PlayNotificationSounds,
            value => _draft = _draft with { PlayNotificationSounds = value });
        Children.Add(Ui.Text(
            "Notifications always group and update by conversation. Content is generic and never includes a message body or sender name.",
            "WhatBarCaptionText",
            wrap: true));
        AddSeparator();

#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
        AddSection(
            "Calls",
            "Call alerts are read-only in this preview. ZapFast remains the call engine; Answer and Decline are not enabled here.");
        AddToggle(
            "Show incoming-call alerts",
            "Allow WhatBar to present a call alert when ZapFast reports an authorized incoming call. Turning this off never declines or changes the call.",
            _draft.ShowIncomingCallAlerts,
            value => _draft = _draft with { ShowIncomingCallAlerts = value });
        AddToggle(
            "Show caller details",
            "Show a ZapFast-authorized caller or group name. Locked chats and locked ZapFast stay anonymous regardless of this setting.",
            _draft.ShowCallerDetails,
            value => _draft = _draft with { ShowCallerDetails = value });
        AddSeparator();
#endif

        AddSection(
            "Pins",
            "Pins are local to WhatBar and never change WhatsApp pin state.");
        AddToggle(
            "Custom pins override chat filters",
            "Show pinned muted or archived conversations in the unread badge and flyout. Pinning never reveals locked conversations.",
            _draft.CustomPinsOverrideFilters,
            value => _draft = _draft with { CustomPinsOverrideFilters = value });
        AddToggle(
            "Keep pinned chats visible when read",
            "Show fully read pinned conversations in a separate Pinned shortcuts section.",
            _draft.KeepPinnedChatsVisibleWhenRead,
            value => _draft = _draft with { KeepPinnedChatsVisibleWhenRead = value });
        AddToggle(
            "Show pinned shortcut count",
            "Show the number of read shortcuts beside the section header.",
            _draft.ShowPinnedShortcutCount,
            value => _draft = _draft with { ShowPinnedShortcutCount = value });
        AddSeparator();

        AddSection(
            "Sorting",
            "Choose how unread conversations are ordered. Read shortcuts always stay in their own section after them.");
        AddCombo(
            "Sort conversations",
            new[]
            {
                "Pinned first, then newest",
                "Newest first",
                "Oldest unread first",
                "Most unread messages first",
            },
            (int)_draft.SortMode,
            index =>
            {
                _draft = _draft with { SortMode = (ConversationSortMode)index };
                UpdateSortDependents();
            });
        Children.Add(Ui.Text(
            "Pinned first follows the pin precedence below. The other modes order eligible unread rows by their key.",
            "WhatBarCaptionText",
            wrap: true));
        _sortNote = Ui.Text(
            "ZapFast does not expose the first unread message time, so Oldest unread first uses the pinned-first order.",
            "WhatBarCaptionText",
            wrap: true);
        Children.Add(_sortNote);
        AddToggle(
            "Always prioritize custom pins",
            "In newest, oldest-unread and most-unread sorts, list WhatBar pins first in their saved manual order. Off means every row follows the selected sort.",
            _draft.AlwaysPrioritizeCustomPins,
            value => _draft = _draft with { AlwaysPrioritizeCustomPins = value });
        _pinPrecedence = AddCombo(
            "Pin precedence",
            new[] { "WhatBar pins first", "WhatsApp pins first" },
            (int)_draft.PinPrecedence,
            index => _draft = _draft with
            {
                PinPrecedence = index == 1
                    ? PinPrecedence.WhatsAppFirst
                    : PinPrecedence.WhatBarFirst,
            });
        Children.Add(Ui.Text(
            "Only applies to pinned-first sort. A conversation pinned in both systems appears once, in the leading group.",
            "WhatBarCaptionText",
            wrap: true));
        UpdateSortDependents();
        AddSeparator();

        AddSection(
            "Badge",
            "Choose what the unread number on the taskbar represents.");
        AddCombo(
            "Unread badge counts",
            new[] { "Conversations", "Messages" },
            (int)_draft.BadgeUnit,
            index => _draft = _draft with
            {
                BadgeUnit = index == 1 ? BadgeUnit.Messages : BadgeUnit.Conversations,
            });
        AddSeparator();

        AddSection(
            "Rows",
            "Adjust the flyout conversation rows. These choices do not change WhatsApp state.");
        AddCombo(
            "Row density",
            new[] { "Compact", "Comfortable" },
            (int)_draft.RowDensity,
            index => _draft = _draft with
            {
                RowDensity = index == 1 ? RowDensity.Comfortable : RowDensity.Compact,
            });
        AddToggle(
            "Show message previews",
            "Show the latest message text in the flyout.",
            _draft.ShowMessagePreviews,
            value =>
            {
                _draft = _draft with { ShowMessagePreviews = value };
                _previewLines.IsEnabled = value;
            });
        AddToggle(
            "Show group-message sender",
            "Prefix a group preview with the latest sender's push name when ZapFast supplies one. It is omitted when unavailable, for your own messages, for direct chats and for locked chats.",
            _draft.ShowGroupMessageSender,
            value => _draft = _draft with { ShowGroupMessageSender = value });
        _previewLines = AddCombo(
            "Preview lines",
            new[] { "1 line", "2 lines" },
            _draft.PreviewLines - 1,
            index => _draft = _draft with { PreviewLines = index + 1 });
        _previewLines.IsEnabled = _draft.ShowMessagePreviews;
        AddToggle(
            "Show conversation avatars",
            "Show the generated conversation initials beside each row.",
            _draft.ShowAvatars,
            value => _draft = _draft with { ShowAvatars = value });
        AddToggle(
            "Show timestamps",
            "Show when each conversation last had activity.",
            _draft.ShowTimestamps,
            value =>
            {
                _draft = _draft with { ShowTimestamps = value };
                _timestampFormat.IsEnabled = value;
            });
        _timestampFormat = AddCombo(
            "Timestamp format",
            new[] { "Adaptive (relative)", "Absolute (local time/date)" },
            _draft.TimestampFormat == TimestampFormat.Absolute ? 1 : 0,
            index => _draft = _draft with
            {
                TimestampFormat = index == 1
                    ? TimestampFormat.Absolute
                    : TimestampFormat.Adaptive,
            });
        _timestampFormat.IsEnabled = _draft.ShowTimestamps;
        AddToggle(
            "Show per-chat unread counts",
            "Show the green count badge on each conversation row.",
            _draft.ShowPerChatUnreadCounts,
            value => _draft = _draft with { ShowPerChatUnreadCounts = value });
        AddSeparator();

        AddSection(
            "Diagnostics",
            "Optional technical records for troubleshooting. Default off.");
        AddToggle(
            "Enable diagnostic logging",
            "Records only fixed technical categories, never message text, names, phone numbers, account/chat/message identifiers, tokens or raw payloads. Turning this off deletes WhatBar-owned retained records when Save commits; Cancel keeps them.",
            _draft.EnableDiagnosticLogging,
            value => _draft = _draft with { EnableDiagnosticLogging = value });
        Children.Add(Ui.Text(
            "Retention is fixed at seven days or 256 KiB, whichever is reached first. Export creates a local text file and never uploads it.",
            "WhatBarCaptionText",
            wrap: true));
        var export = new Button
        {
            Content = "Export diagnostic logs",
            HorizontalAlignment = HorizontalAlignment.Left,
            IsEnabled = _diagnostics is not null,
        };
        export.Click += async (_, _) => await ExportDiagnosticsAsync();
        Children.Add(export);
        _diagnosticStatus = Ui.Text(
            _diagnostics is null
                ? "Diagnostic storage is unavailable in this build."
                : "Diagnostic status has not been read yet.",
            "WhatBarCaptionText",
            wrap: true);
        Children.Add(_diagnosticStatus);
        if (_diagnostics is not null)
        {
            _ = RefreshDiagnosticStatusAsync();
        }

        AddSeparator();
        Children.Add(Ui.Text(
            "Changes preview immediately. Save keeps them; Cancel restores the previous settings.",
            "WhatBarCaptionText",
            wrap: true));
        AddSeparator();

        var reset = new Button
        {
            Content = "Restore default settings",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        reset.Click += async (_, _) => await RestoreDefaultsAsync();
        Children.Add(reset);
        Children.Add(Ui.Text(
            "Restores WhatBar's display, sorting, whitelist and notification preferences. Custom pins and their manual order are kept. Save commits; Cancel discards.",
            "WhatBarCaptionText",
            wrap: true));
    }

    private async Task ExportDiagnosticsAsync()
    {
        var diagnostics = _diagnostics;
        if (diagnostics is null)
        {
            _diagnosticStatus.Text = "Diagnostic storage is unavailable in this build.";
            return;
        }

        _diagnosticStatus.Text = "Exporting retained diagnostic records...";
        var result = await diagnostics.ExportAsync();
        if (result.Status == DiagnosticExportStatus.Exported)
        {
            await RefreshDiagnosticStatusAsync($"Exported locally to {result.Path}.");
        }
        else
        {
            _diagnosticStatus.Text = result.Message;
        }
    }

    private async Task RefreshDiagnosticStatusAsync(string? prefix = null)
    {
        var diagnostics = _diagnostics;
        if (diagnostics is null)
        {
            return;
        }

        var availability = await diagnostics.GetAvailabilityAsync();
        if (!string.IsNullOrWhiteSpace(availability.Failure))
        {
            _diagnosticStatus.Text = availability.HasRecords
                ? $"{availability.Failure} {availability.Bytes} bytes remain."
                : availability.Failure;
            return;
        }

        var state = availability.Enabled ? "on" : "off";
        var records = availability.HasRecords
            ? $"{availability.Bytes} bytes retained."
            : "No retained diagnostic records.";
        _diagnosticStatus.Text = string.IsNullOrWhiteSpace(prefix)
            ? $"Diagnostic logging is {state}. {records}"
            : $"{prefix} Diagnostic logging is {state}. {records}";
    }

    private async Task RestoreDefaultsAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Restore default settings?",
            Content = "WhatBar preferences return to their defaults. The chat whitelist is cleared. Custom pins and their manual order are kept.",
            PrimaryButtonText = "Restore defaults",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        _draft = WhatBarSettings.Default;
        BuildContent();
        SaveDraft();
    }

    private void AddChatWhitelistSection()
    {
        AddSection(
            "Chat whitelist",
            "Empty means track every eligible conversation. With selections, WhatBar tracks only the selected conversations for their account. Muting, archiving and locked-chat privacy still apply, and Mark all as read always affects the whole account.");

        _whitelistCount = Ui.Text(
            "Selected: 0",
            "WhatBarCaptionText",
            wrap: true);
        AutomationProperties.SetAutomationId(_whitelistCount, "ChatWhitelistCount");
        Children.Add(_whitelistCount);

        _whitelistSummary = Ui.Text(
            "No whitelist is active. All eligible conversations are tracked.",
            "WhatBarCaptionText",
            wrap: true);
        AutomationProperties.SetAutomationId(_whitelistSummary, "ChatWhitelistSummary");
        Children.Add(_whitelistSummary);

        _whitelistSearch = new TextBox
        {
            Header = "Search conversations",
            PlaceholderText = "Search by name or chat id",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(_whitelistSearch, "ChatWhitelistSearch");
        _whitelistSearch.TextChanged += (_, _) => RefreshWhitelistPicker();
        Children.Add(_whitelistSearch);

        _whitelistList = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            MaxHeight = 300,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = CreateWhitelistTemplate(),
        };
        AutomationProperties.SetAutomationId(_whitelistList, "ChatWhitelistList");
        Children.Add(new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            BorderBrush = Ui.Brush("DividerStrokeColorDefaultBrush"),
            Child = _whitelistList,
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        var clear = new Button
        {
            Content = "Clear whitelist",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(clear, "ChatWhitelistClear");
        clear.Click += (_, _) =>
        {
            _draft = _draft with { ChatWhitelist = ChatWhitelist.Empty };
            SaveDraft();
            RefreshWhitelistPicker();
        };
        actions.Children.Add(clear);
        Children.Add(actions);

        var whitelistStatus = Ui.Text(
            "Muted, archived and locked conversations still follow the existing filters. The whitelist never reveals a locked chat. Message notifications, when enabled, also follow this list. Mark all as read continues to cover every authorized conversation, including ones outside this list.",
            "WhatBarCaptionText",
            wrap: true);
        AutomationProperties.SetAutomationId(whitelistStatus, "ChatWhitelistStatus");
        Children.Add(whitelistStatus);

        RefreshWhitelistPicker();
    }

    private void RefreshWhitelistPicker()
    {
        if (_whitelistList is null || _whitelistSearch is null)
        {
            return;
        }

        var current = _pins?.Current ?? new PinView(null, Array.Empty<ChatSummary>());
        var accountId = current.AccountId;
        var enabled = !string.IsNullOrWhiteSpace(accountId);
        _whitelistSearch.IsEnabled = enabled;
        _whitelistList.IsEnabled = enabled;
        _whitelistList.ItemsSource = BuildWhitelistItems(
            accountId,
            current.AuthorizedChats,
            _draft.ChatWhitelist,
            _whitelistSearch.Text);
        UpdateWhitelistSummary(accountId);
    }

    private List<WhitelistItem> BuildWhitelistItems(
        string? accountId,
        IReadOnlyList<ChatSummary> authorized,
        ChatWhitelist whitelist,
        string? query)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            return new List<WhitelistItem>();
        }

        var byId = new Dictionary<string, ChatSummary>(StringComparer.Ordinal);
        foreach (var chat in authorized)
        {
            if (!chat.Locked && !string.IsNullOrWhiteSpace(chat.ChatId))
            {
                byId.TryAdd(chat.ChatId, chat);
            }
        }

        var selected = whitelist.ForAccount(accountId);
        var unavailable = selected
            .Where(id => !byId.ContainsKey(id))
            .ToArray();
        var duplicateNames = byId.Values
            .Select(chat => chat.DisplayName)
            .Concat(unavailable.Select(_ => "Unavailable conversation"))
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var items = new List<WhitelistItem>();
        foreach (var chat in byId.Values)
        {
            var status = WhitelistStatus(chat);
            if (duplicateNames.Contains(chat.DisplayName))
            {
                status = $"{status} \u00b7 {chat.ChatId}";
            }

            items.Add(new WhitelistItem(
                accountId,
                chat.ChatId,
                chat.DisplayName,
                status,
                available: true,
                selected.Contains(chat.ChatId, StringComparer.Ordinal),
                SetWhitelistSelection));
        }

        foreach (var id in unavailable)
        {
            items.Add(new WhitelistItem(
                accountId,
                id,
                "Unavailable conversation",
                $"Saved selection; not currently authorized by the bridge. \u00b7 {id}",
                available: false,
                selected: true,
                SetWhitelistSelection));
        }

        var needle = query?.Trim();
        if (!string.IsNullOrWhiteSpace(needle))
        {
            items = items
                .Where(item => item.DisplayName.Contains(
                        needle,
                        StringComparison.OrdinalIgnoreCase)
                    || item.ChatId.Contains(
                        needle,
                        StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return items
            .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ChatId, StringComparer.Ordinal)
            .ToList();
    }

    private static DataTemplate CreateWhitelistTemplate()
    {
        const string xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <StackPanel Margin="4,2,4,4" Spacing="1">
                <CheckBox Content="{Binding DisplayName}"
                          IsChecked="{Binding Selected, Mode=TwoWay}"
                          MinWidth="0"
                          HorizontalAlignment="Stretch"
                          AutomationProperties.Name="{Binding AccessibleName}" />
                <TextBlock Text="{Binding Status}"
                           FontSize="12"
                           TextWrapping="Wrap"
                           Opacity="0.8" />
              </StackPanel>
            </DataTemplate>
            """;
        return (DataTemplate)XamlReader.Load(xaml);
    }

    private void SetWhitelistSelection(WhitelistItem item, bool selected)
    {
        if (string.IsNullOrWhiteSpace(item.AccountId))
        {
            return;
        }

        _draft = _draft with
        {
            ChatWhitelist = _draft.ChatWhitelist.WithSelection(
                item.AccountId,
                item.ChatId,
                selected),
        };
        SaveDraft();
        UpdateWhitelistSummary(item.AccountId);
        if (!item.Available && !selected)
        {
            // Removing a saved selection that is not currently authorized:
            // rebuild so its unavailable row disappears.
            RefreshWhitelistPicker();
        }
    }

    private void UpdateWhitelistSummary(string? accountId)
    {
        var whitelist = _draft.ChatWhitelist;
        var active = whitelist.IsActive;
        var count = string.IsNullOrWhiteSpace(accountId)
            ? whitelist.TotalCount
            : whitelist.CountForAccount(accountId);
        _whitelistCount.Text = string.IsNullOrWhiteSpace(accountId)
            ? $"Selected across saved accounts: {count}"
            : $"Selected for this account: {count}";

        if (!active)
        {
            _whitelistSummary.Text =
                "No whitelist is active. All eligible conversations are tracked under the current mute and archive filters.";
            return;
        }

        if (string.IsNullOrWhiteSpace(accountId))
        {
            _whitelistSummary.Text =
                $"Whitelist is active with {count} saved selection(s). ZapFast is not connected, so saved selections remain and no conversations are tracked until the account is available.";
            return;
        }

        _whitelistSummary.Text = count == 0
            ? "Whitelist is active, but no conversations are selected for this account. WhatBar tracks no conversations for it and never falls back to all conversations."
            : $"Whitelist is active. Only these {count} selected conversation(s) are tracked for this account.";
    }

    private static string WhitelistStatus(ChatSummary chat)
    {
        var parts = new List<string>
        {
            chat.UnreadCount > 0 || chat.MarkedUnread ? "Unread" : "Read",
        };
        if (chat.Group)
        {
            parts.Add("Group");
        }

        if (chat.Muted)
        {
            parts.Add("muted");
        }

        if (chat.Archived)
        {
            parts.Add("archived");
        }

        return string.Join(" \u00b7 ", parts);
    }

    private void AddSection(string title, string description)
    {
        var section = new StackPanel { Spacing = 2 };
        section.Children.Add(new TextBlock
        {
            Text = title,
            Style = Ui.Style("WhatBarRowTitleText"),
            FontSize = 16,
        });
        section.Children.Add(Ui.Text(description, "WhatBarCaptionText", wrap: true));
        Children.Add(section);
    }

    private void AddToggle(
        string header,
        string description,
        bool value,
        Action<bool> update)
    {
        var toggle = new ToggleSwitch
        {
            Header = header,
            IsOn = value,
            OnContent = "On",
            OffContent = "Off",
        };
        toggle.Toggled += (_, _) =>
        {
            update(toggle.IsOn);
            SaveDraft();
        };

        var block = new StackPanel { Spacing = 2 };
        block.Children.Add(toggle);
        block.Children.Add(Ui.Text(description, "WhatBarCaptionText", wrap: true));
        Children.Add(block);
    }

    private ComboBox AddCombo(
        string header,
        IReadOnlyList<string> items,
        int selectedIndex,
        Action<int> update)
    {
        var combo = new ComboBox
        {
            Header = header,
            MinWidth = 220,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        foreach (var item in items)
        {
            combo.Items.Add(item);
        }

        combo.SelectedIndex = selectedIndex;
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0)
            {
                return;
            }

            update(combo.SelectedIndex);
            SaveDraft();
        };

        Children.Add(combo);
        return combo;
    }

    private void UpdateSortDependents()
    {
        var pinnedFirst = _draft.SortMode == ConversationSortMode.PinnedFirst;
        _pinPrecedence.IsEnabled = pinnedFirst;
        _sortNote.Visibility = _draft.SortMode == ConversationSortMode.OldestUnread
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void AddPrivacyNote()
    {
        Children.Add(new Border
        {
            Padding = new Thickness(12, 10, 12, 10),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Tinted(Ui.NeutralGray, 22),
            Child = Ui.Text(
                "Individually locked conversations always stay hidden. No WhatBar setting can unlock them or reveal their details.",
                "WhatBarCaptionText",
                wrap: true),
        });
    }

    private void AddSeparator() =>
        Children.Add(new Border
        {
            Height = 1,
            Margin = new Thickness(0, 2, 0, 2),
            Background = Ui.Brush("DividerStrokeColorDefaultBrush"),
        });

    private void SaveDraft() => _context.SaveSettings(_draft.ToJson());

    private sealed class WhitelistItem : INotifyPropertyChanged
    {
        private readonly Action<WhitelistItem, bool>? _selectionChanged;
        private bool _selected;

        public WhitelistItem(
            string accountId,
            string chatId,
            string displayName,
            string status,
            bool available,
            bool selected,
            Action<WhitelistItem, bool>? selectionChanged)
        {
            AccountId = accountId;
            ChatId = chatId;
            DisplayName = displayName;
            Status = status;
            Available = available;
            _selected = selected;
            _selectionChanged = selectionChanged;
        }

        public string AccountId { get; }

        public string ChatId { get; }

        public string DisplayName { get; }

        public string Status { get; }

        public bool Available { get; }

        public string AccessibleName => $"{DisplayName}, {ChatId}";

        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value)
                {
                    return;
                }

                _selected = value;
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(Selected)));
                _selectionChanged?.Invoke(this, value);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
