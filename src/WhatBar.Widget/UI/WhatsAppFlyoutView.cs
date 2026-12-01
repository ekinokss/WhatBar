using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Pins;
using WhatBar.Core.Settings;
using Windows.UI;

namespace WhatBar.Widget.UI;

/// <summary>
/// The native WidBar flyout content. It renders one complete
/// <see cref="WhatsAppSnapshot"/> at a time and never keeps rows from a
/// previous state.
/// </summary>
public sealed class WhatsAppFlyoutView : Grid
{
    private readonly IWhatsAppSummarySource _source;
    private readonly MockWhatsAppSummarySource? _mockSource;
    private readonly PinController _pins;

    private readonly Border _statusDot;
    private readonly TextBlock _statusText;
    private readonly TextBlock _summaryText;
    private readonly Grid _content;
    private readonly TextBlock _actionHint;
    private readonly Button _managePins;
    private readonly ComboBox? _scenario;

    private WhatsAppSnapshot _current;
    private IReadOnlyList<ChatSummary> _shortcuts = Array.Empty<ChatSummary>();
    private WhatBarSettings _settings;
    private bool _syncingScenario;
    private bool _navigationPending;
    private bool _pickerOpen;
    private ScrollViewer? _listScroll;
    private double _savedScrollOffset;
    private bool _resetScrollOnNextRender;
    private Button _markAllRead = null!;
    private Button _markAllReadConfirm = null!;
    private Border _markAllReadConfirmation = null!;
    private bool _markAllReadPending;
    private bool _markAllReadConfirmationOpen;
    private string? _markAllReadConfirmationAccount;
    private string? _markAllReadMessage;
    private Color? _markAllReadMessageColor;

    public WhatsAppFlyoutView(
        IWhatsAppSummarySource source,
        WhatsAppSnapshot initial,
        WhatBarSettings settings,
        IReadOnlyList<ChatSummary> shortcuts,
        PinController pins)
    {
        _source = source;
        _mockSource = source as MockWhatsAppSummarySource;
        _pins = pins;
        _current = initial;
        _shortcuts = shortcuts;
        _settings = settings.Normalize();

        // The flyout background is supplied by WidBar; keep this transparent.
        Background = new SolidColorBrush(Colors.Transparent);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = BuildHeader(out _statusDot, out _statusText, out _summaryText);
        Children.Add(header);

        if (_mockSource is not null)
        {
            var banner = BuildDemoBanner(out _scenario);
            Grid.SetRow(banner, 1);
            Children.Add(banner);
        }

        _markAllReadConfirmation = BuildMarkAllReadConfirmation();
        Grid.SetRow(_markAllReadConfirmation, 1);
        Children.Add(_markAllReadConfirmation);

        _content = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Grid.SetRow(_content, 2);
        Children.Add(_content);

        var footer = BuildFooter(out _actionHint, out _managePins);
        Grid.SetRow(footer, 3);
        Children.Add(footer);

        Apply(initial, _settings, shortcuts);
    }

    public void Apply(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings,
        IReadOnlyList<ChatSummary> shortcuts)
    {
        _current = snapshot;
        _shortcuts = shortcuts;
        _settings = settings.Normalize();

        if (_mockSource is not null && _scenario is not null)
        {
            _syncingScenario = true;
            _scenario.SelectedIndex = (int)_mockSource.Scenario;
            _syncingScenario = false;
        }

        var connected = snapshot.Availability == WhatsAppAvailability.Connected;
        var pinReady = connected
            && !snapshot.IsDemo
            && _pins.IsCurrent(snapshot.Account?.AccountId);
        if (!pinReady)
        {
            _pickerOpen = false;
        }

        _managePins.IsEnabled = pinReady;
        (_statusDot.Background, _statusText.Text) = snapshot.Availability switch
        {
            WhatsAppAvailability.Connected => (
                Ui.Solid(Ui.WhatsAppGreen),
                snapshot.Account is { Multiple: true } account
                    ? $"{account.DisplayName} · Connected"
                    : "Connected"),
            WhatsAppAvailability.Reconnecting => (
                Ui.Solid(Ui.CautionAmber),
                "Reconnecting to WhatsApp…"),
            WhatsAppAvailability.Disconnected => (
                Ui.Solid(Ui.CriticalRed),
                "WhatsApp disconnected"),
            WhatsAppAvailability.Locked => (
                Ui.Solid(Ui.NeutralGray),
                "ZapFast is locked"),
            _ => (Ui.Solid(Ui.NeutralGray), "WhatsApp status unknown"),
        };

        var unread = SummaryPolicy.CountUnread(snapshot.Chats, _settings.BadgeUnit);
        var unit = _settings.BadgeUnit == BadgeUnit.Messages
            ? (unread == 1 ? "message" : "messages")
            : (unread == 1 ? "chat" : "chats");
        _summaryText.Text = !connected
            ? string.Empty
            : unread > 0
                ? $"{unread} unread {unit}"
                : snapshot.Chats.Count > 0
                    ? "Marked unread"
                    : "No unread";

        _actionHint.Text = snapshot.IsDemo
            ? "Demo rows cannot open ZapFast."
            : _markAllReadMessage ?? "Click a conversation to open it in ZapFast.";
        _actionHint.ClearValue(TextBlock.ForegroundProperty);
        if (_markAllReadMessageColor is { } color)
        {
            _actionHint.Foreground = Ui.Solid(color);
        }

        var markAllReadAvailable = MarkAllReadFlow.IsAvailable(
            snapshot,
            _source.SupportsMarkAllRead,
            _markAllReadPending,
            snapshot.IsDemo);
        _markAllRead.IsEnabled = markAllReadAvailable;
        if (!markAllReadAvailable && _markAllReadConfirmationOpen)
        {
            _markAllReadConfirmationOpen = false;
            _markAllReadConfirmation.Visibility = Visibility.Collapsed;
        }
        if (_markAllReadConfirmationOpen
            && !string.Equals(
                snapshot.Account?.AccountId,
                _markAllReadConfirmationAccount,
                StringComparison.Ordinal))
        {
            CloseMarkAllReadConfirmation();
        }

        RenderContent(snapshot);
    }

    /// <summary>
    /// A reopened flyout recomputes the full sort and starts at the top
    /// (S-038); the plugin resets its row-order memory at the same time.
    /// </summary>
    public void ResetForOpen() => _resetScrollOnNextRender = true;

    private Grid BuildHeader(
        out Border statusDot,
        out TextBlock statusText,
        out TextBlock summaryText)
    {
        var header = new Grid
        {
            Padding = new Thickness(18, 16, 18, 10),
            ColumnSpacing = 10,
        };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var mark = Ui.WhatsAppMark(38);
        mark.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(mark);

        var title = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var titleLine = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        titleLine.Children.Add(Ui.Text("WhatBar", "WhatBarTitleText"));

        if (_mockSource is not null)
        {
            titleLine.Children.Add(new Border
            {
                Padding = new Thickness(6, 2, 6, 2),
                CornerRadius = new CornerRadius(4),
                Background = Ui.Solid(Ui.CautionAmber),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "DEMO",
                    Foreground = Ui.Solid(Colors.White),
                    FontSize = 9,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    CharacterSpacing = 60,
                },
            });
        }

        title.Children.Add(titleLine);

        var statusLine = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
        };
        statusDot = new Border
        {
            Width = 7,
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            Background = Ui.Solid(Ui.WhatsAppGreen),
            VerticalAlignment = VerticalAlignment.Center,
        };
        statusText = Ui.Text(string.Empty, "WhatBarSecondaryText");
        statusLine.Children.Add(statusDot);
        statusLine.Children.Add(statusText);
        title.Children.Add(statusLine);

        Grid.SetColumn(title, 1);
        header.Children.Add(title);

        summaryText = Ui.Text(string.Empty, "WhatBarSecondaryText");
        summaryText.VerticalAlignment = VerticalAlignment.Center;
        summaryText.HorizontalAlignment = HorizontalAlignment.Right;
        summaryText.TextAlignment = TextAlignment.Right;

        var checks = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var firstCheck = Ui.Icon("\uE73E", 12, Ui.Solid(Ui.NeutralGray));
        firstCheck.Margin = new Thickness(0, 0, -4, 0);
        checks.Children.Add(firstCheck);
        checks.Children.Add(Ui.Icon("\uE73E", 12, Ui.Solid(Ui.NeutralGray)));

        _markAllRead = new Button
        {
            Content = checks,
            Style = Ui.Style("WhatBarPinButton"),
            Padding = new Thickness(6, 3, 6, 3),
            MinWidth = 30,
            Height = 28,
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(_markAllRead, "Mark all WhatsApp chats as read");
        ToolTipService.SetToolTip(_markAllRead, "Mark all WhatsApp chats as read");
        _markAllRead.Click += (_, _) => OnMarkAllReadClicked();

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        right.Children.Add(_markAllRead);
        right.Children.Add(summaryText);
        Grid.SetColumn(right, 2);
        header.Children.Add(right);

        return header;
    }

    private Border BuildMarkAllReadConfirmation()
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(Ui.Text(
            "Mark all WhatsApp chats as read?",
            "WhatBarRowTitleText",
            wrap: true));
        panel.Children.Add(Ui.Text(
            "This includes muted and archived conversations, even if they aren't shown in WhatBar.",
            "WhatBarCaptionText",
            wrap: true));

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        var cancel = ActionButton(
            "Cancel",
            "Cancel marking all chats read",
            CloseMarkAllReadConfirmation);
        var confirm = ActionButton(
            "Mark all as read",
            "Confirm marking all WhatsApp chats as read",
            () => _ = ExecuteMarkAllReadAsync());
        _markAllReadConfirm = confirm;
        actions.Children.Add(cancel);
        actions.Children.Add(confirm);
        panel.Children.Add(actions);

        return new Border
        {
            Padding = new Thickness(18, 8, 18, 10),
            Background = Ui.Tinted(Ui.CautionAmber, 26),
            BorderThickness = new Thickness(0, 1, 0, 1),
            BorderBrush = Ui.Tinted(Ui.CautionAmber, 70),
            Visibility = Visibility.Collapsed,
            Child = panel,
        };
    }

    private void OnMarkAllReadClicked()
    {
        var intent = MarkAllReadFlow.OnActivate(
            _markAllRead.IsEnabled,
            _settings.ConfirmMarkAllRead,
            _markAllReadPending);
        if (intent == MarkAllReadIntent.None)
        {
            return;
        }

        _markAllReadMessage = null;
        _markAllReadMessageColor = null;
        if (intent == MarkAllReadIntent.Confirm)
        {
            _markAllReadConfirmationAccount = _current.Account?.AccountId;
            _markAllReadConfirmationOpen = true;
            _markAllReadConfirmation.Visibility = Visibility.Visible;
            _markAllReadConfirm.Focus(FocusState.Programmatic);
            return;
        }

        _ = ExecuteMarkAllReadAsync();
    }

    private void CloseMarkAllReadConfirmation()
    {
        _markAllReadConfirmationOpen = false;
        _markAllReadConfirmation.Visibility = Visibility.Collapsed;
    }

    private async Task ExecuteMarkAllReadAsync()
    {
        if (_markAllReadPending)
        {
            return;
        }
        CloseMarkAllReadConfirmation();
        var snapshot = _current;
        var accountId = snapshot.Account?.AccountId;
        if (!_source.SupportsMarkAllRead
            || snapshot.Availability != WhatsAppAvailability.Connected
            || accountId is null
            || snapshot.Generation <= 0)
        {
            return;
        }

        _markAllReadPending = true;
        _markAllReadMessage = "Marking all WhatsApp chats as read\u2026";
        _markAllReadMessageColor = Ui.NeutralGray;
        _markAllRead.IsEnabled = false;
        _actionHint.Text = _markAllReadMessage;
        _actionHint.Foreground = Ui.Solid(Ui.NeutralGray);

        MarkAllReadResult result;
        try
        {
            result = await _source.MarkAllReadAsync(accountId, snapshot.Generation);
        }
        catch (Exception)
        {
            result = MarkAllReadResult.Uncertain(
                "WhatBar could not reach ZapFast. The count will update if its state changes.");
        }
        finally
        {
            _markAllReadPending = false;
        }

        _markAllReadMessage = MarkAllReadFlow.Describe(result);
        switch (result.State)
        {
            case MarkAllReadState.Completed:
                _markAllReadMessageColor = Ui.WhatsAppGreen;
                break;
            case MarkAllReadState.Partial:
            case MarkAllReadState.Uncertain:
                _markAllReadMessageColor = Ui.CautionAmber;
                break;
            default:
                _markAllReadMessageColor = Ui.CriticalRed;
                break;
        }

        _actionHint.Text = _markAllReadMessage;
        _actionHint.Foreground = Ui.Solid(_markAllReadMessageColor ?? Ui.NeutralGray);
        _markAllRead.IsEnabled = MarkAllReadFlow.IsAvailable(
            _current,
            _source.SupportsMarkAllRead,
            pending: false,
            _current.IsDemo);
    }

    private Border BuildDemoBanner(out ComboBox scenario)
    {
        var banner = new Border
        {
            Margin = new Thickness(14, 0, 14, 8),
            Padding = new Thickness(10, 8, 10, 8),
            CornerRadius = new CornerRadius(8),
            // A translucent amber plate, legible over every WidBar material.
            Background = Ui.Tinted(Ui.CautionAmber, 26),
        };

        var layout = new Grid { ColumnSpacing = 10 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labels = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(new TextBlock
        {
            Text = "SIMULATED DATA",
            Foreground = Ui.Solid(Ui.CautionAmber),
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 50,
        });
        labels.Children.Add(Ui.Text("No WhatsApp connection", "WhatBarCaptionText"));
        layout.Children.Add(labels);

        scenario = new ComboBox
        {
            Width = 158,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var label in MockWhatsAppSummarySource.ScenarioLabels)
        {
            scenario.Items.Add(label);
        }

        scenario.SelectedIndex = (int)(_mockSource?.Scenario ?? MockScenario.Unread);
        scenario.SelectionChanged += OnScenarioChanged;
        ToolTipService.SetToolTip(
            scenario,
            "Switch the simulated state. No WhatsApp or ZapFast data is requested.");

        Grid.SetColumn(scenario, 1);
        layout.Children.Add(scenario);
        banner.Child = layout;
        return banner;
    }

    private Border BuildFooter(out TextBlock actionHint, out Button managePins)
    {
        var footer = new Border
        {
            Padding = new Thickness(18, 7, 18, 9),
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = Ui.Brush("DividerStrokeColorDefaultBrush"),
        };

        var lines = new StackPanel { Spacing = 4 };
        managePins = new Button
        {
            Content = "Pin a conversation…",
            Style = Ui.Style("WhatBarPinButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(managePins, "Pin a conversation");
        ToolTipService.SetToolTip(
            managePins,
            "Choose an authorized conversation to pin in WhatBar.");
        managePins.Click += (_, _) =>
        {
            if (!_pins.IsCurrent(_current.Account?.AccountId))
            {
                return;
            }

            _pickerOpen = !_pickerOpen;
            RenderContent(_current);
        };
        lines.Children.Add(managePins);
        lines.Children.Add(Ui.Text(
            _mockSource is null
                ? "ZapFast live source"
                : "Simulated data · ZapFast integration pending",
            "WhatBarCaptionText"));
        actionHint = Ui.Text(string.Empty, "WhatBarCaptionText");
        actionHint.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(actionHint, AutomationLiveSetting.Polite);
        lines.Children.Add(actionHint);
        footer.Child = lines;
        return footer;
    }

    private void RenderContent(WhatsAppSnapshot snapshot)
    {
        if (_listScroll is not null)
        {
            _savedScrollOffset = _listScroll.VerticalOffset;
            _listScroll = null;
        }

        _content.Children.Clear();

        if (snapshot.Availability == WhatsAppAvailability.Reconnecting)
        {
            _content.Children.Add(BuildState(
                "\uE895",
                Ui.CautionAmber,
                "Reconnecting to WhatsApp…",
                snapshot.IsDemo
                    ? "Conversations and unread counts stay hidden until the connection is trusted again."
                    : "Conversations and unread counts stay hidden until ZapFast reconnects."));
            return;
        }

        if (snapshot.Availability == WhatsAppAvailability.Disconnected)
        {
            _content.Children.Add(BuildState(
                "\uE7BA",
                Ui.CriticalRed,
                "WhatsApp disconnected",
                snapshot.IsDemo
                    ? "Conversations and unread counts are hidden while WhatsApp is unavailable. This demo does not attempt a connection."
                    : "Conversations and unread counts are hidden while ZapFast is unavailable. WhatBar does not open its own connection."));
            return;
        }

        if (snapshot.Availability == WhatsAppAvailability.Locked)
        {
            _content.Children.Add(BuildState(
                "\uE72E",
                Ui.NeutralGray,
                "ZapFast is locked",
                "Chat names, previews and counts stay hidden while ZapFast's app lock is on."));
            return;
        }

        if (snapshot.Chats.Count == 0)
        {
            var state = BuildState(
                snapshot.HiddenUnreadConversationCount > 0 ? "\uE71C" : "\uE73E",
                snapshot.HiddenUnreadConversationCount > 0
                    ? Ui.CautionAmber
                    : Ui.WhatsAppGreen,
                snapshot.HiddenUnreadConversationCount > 0
                    ? "Unread chats are hidden"
                    : "All caught up",
                snapshot.HiddenUnreadConversationCount > 0
                    ? $"{snapshot.HiddenUnreadConversationCount} unread conversation"
                        + $"{(snapshot.HiddenUnreadConversationCount == 1 ? " is" : "s are")} "
                        + "hidden by your mute or archive filters. Change them in WhatBar settings."
                    : snapshot.IsDemo
                        ? "No unread conversations in this simulated snapshot."
                        : "No unread conversations.");

            if (SummaryPolicy.IsSortModeSupported(_settings.SortMode)
                && _shortcuts.Count == 0)
            {
                _content.Children.Add(state);
            }
            else
            {
                var page = new StackPanel { Spacing = 0 };
                AddSortNoteIfNeeded(page);
                page.Children.Add(state);
                if (_shortcuts.Count > 0)
                {
                    page.Children.Add(BuildShortcutsSection(snapshot));
                }

                _content.Children.Add(BuildListScroll(page));
            }

            AddPickerIfOpen();
            return;
        }

        var list = new StackPanel
        {
            Padding = new Thickness(8, 0, 8, 8),
            Spacing = 0,
        };

        foreach (var chat in snapshot.Chats)
        {
            list.Children.Add(BuildChatRow(
                chat,
                snapshot.IsDemo,
                snapshot.Account?.AccountId ?? string.Empty,
                snapshot.Generation));
        }

        FrameworkElement content = list;
        if (!SummaryPolicy.IsSortModeSupported(_settings.SortMode)
            || _shortcuts.Count > 0)
        {
            var page = new StackPanel { Spacing = 0 };
            AddSortNoteIfNeeded(page);
            page.Children.Add(list);
            if (_shortcuts.Count > 0)
            {
                page.Children.Add(BuildShortcutsSection(snapshot));
            }

            content = page;
        }

        _content.Children.Add(BuildListScroll(content));

        AddPickerIfOpen();
    }

    private void AddSortNoteIfNeeded(StackPanel page)
    {
        if (!SummaryPolicy.IsSortModeSupported(_settings.SortMode))
        {
            page.Children.Add(BuildSortNote());
        }
    }

    private FrameworkElement BuildSortNote() =>
        new Border
        {
            Margin = new Thickness(8, 2, 8, 6),
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Tinted(Ui.CautionAmber, 22),
            Child = Ui.Text(
                "Oldest unread is unavailable because ZapFast does not expose the first unread message time. Showing pinned-first order.",
                "WhatBarCaptionText",
                wrap: true),
        };

    private ScrollViewer BuildListScroll(FrameworkElement content)
    {
        var restore = _resetScrollOnNextRender ? 0 : _savedScrollOffset;
        _resetScrollOnNextRender = false;
        var scroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        scroll.Loaded += (_, _) =>
        {
            void Restore() => scroll.ChangeView(null, restore, null, true);
            if (scroll.DispatcherQueue is { } dispatcher)
            {
                dispatcher.TryEnqueue(Restore);
            }
            else
            {
                Restore();
            }
        };
        _listScroll = scroll;
        return scroll;
    }

    private void AddPickerIfOpen()
    {
        if (_pickerOpen)
        {
            _content.Children.Add(BuildPicker());
        }
    }

    private FrameworkElement BuildShortcutsSection(WhatsAppSnapshot snapshot)
    {
        var section = new StackPanel
        {
            Spacing = 2,
            Padding = new Thickness(8, 4, 8, 8),
        };
        var expanded = _pins.ShortcutsExpanded;
        var countText = _settings.ShowPinnedShortcutCount
            ? $"Pinned shortcuts ({_shortcuts.Count})"
            : "Pinned shortcuts";
        var headerContent = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        headerContent.Children.Add(new FontIcon
        {
            Glyph = expanded ? "\uE70D" : "\uE70E",
            FontSize = 10,
            Foreground = Ui.Solid(Ui.NeutralGray),
        });
        headerContent.Children.Add(new TextBlock
        {
            Text = countText,
            Style = Ui.Style("WhatBarRowTitleText"),
            FontSize = 12,
        });
        var header = new Button
        {
            Content = headerContent,
            Style = Ui.Style("WhatBarPinButton"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(
            header,
            $"Pinned shortcuts, {(expanded ? "expanded" : "collapsed")}, {_shortcuts.Count} shortcuts");
        header.Click += (_, _) =>
            ApplyPinChange(() => _pins.SetShortcutsExpanded(!_pins.ShortcutsExpanded));
        section.Children.Add(header);

        if (expanded)
        {
            foreach (var chat in _shortcuts)
            {
                section.Children.Add(BuildShortcutRow(snapshot, chat));
            }
        }

        return section;
    }

    private FrameworkElement BuildShortcutRow(
        WhatsAppSnapshot snapshot,
        ChatSummary chat)
    {
        var row = new Grid { ColumnSpacing = 10 };
        var textColumn = 0;
        if (_settings.ShowAvatars)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Ui.Avatar(chat.DisplayName));
            textColumn = 1;
        }

        row.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });
        var name = Ui.Text(chat.DisplayName, "WhatBarRowTitleText");
        name.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(name, textColumn);
        row.Children.Add(name);

        var button = new Button
        {
            Style = Ui.Style("WhatBarChatRowButton"),
            Content = row,
            MinHeight = 40,
            Padding = new Thickness(10, 7, 10, 7),
        };
        AutomationProperties.SetName(button, $"{chat.DisplayName}, pinned shortcut");
        ToolTipService.SetToolTip(button, "Open this conversation in ZapFast.");
        button.Click += async (_, _) =>
        {
            if (snapshot.IsDemo)
            {
                _actionHint.Text = "Demo rows cannot open ZapFast.";
                return;
            }

            var accountId = snapshot.Account?.AccountId ?? string.Empty;
            await OpenShortcutAsync(accountId, chat, snapshot.Generation, button);
        };
        return button;
    }

    private async Task OpenShortcutAsync(
        string accountId,
        ChatSummary chat,
        long generation,
        Button button)
    {
        if (_navigationPending)
        {
            return;
        }

        _navigationPending = true;
        _content.IsHitTestVisible = false;
        button.IsEnabled = false;
        _actionHint.ClearValue(TextBlock.ForegroundProperty);
        _actionHint.Text = $"Opening {chat.DisplayName}…";
        try
        {
            var result = await _source.OpenChatAsync(accountId, chat.ChatId, generation);
            if (result.Success)
            {
                _actionHint.Text = "Opened in ZapFast.";
            }
            else
            {
                _actionHint.Foreground = Ui.Solid(Ui.CriticalRed);
                _actionHint.Text = result.Error ?? "ZapFast could not open that conversation.";
            }
        }
        catch (Exception)
        {
            _actionHint.Foreground = Ui.Solid(Ui.CriticalRed);
            _actionHint.Text = "ZapFast navigation failed.";
        }
        finally
        {
            _navigationPending = false;
            _content.IsHitTestVisible = true;
            button.IsEnabled = true;
        }
    }

    private void ApplyPinChange(Func<bool> change)
    {
        if (!change())
        {
            // Covers both a failed disk write and a control rendered for a
            // retired account; neither change was saved.
            _actionHint.Foreground = Ui.Solid(Ui.CriticalRed);
            _actionHint.Text = "Pin change was not saved.";
        }
    }

    private FrameworkElement BuildPicker()
    {
        var current = _pins.Current;
        var accountId = current.AccountId ?? string.Empty;
        var byId = new Dictionary<string, ChatSummary>(StringComparer.Ordinal);
        foreach (var chat in current.AuthorizedChats)
        {
            if (!chat.Locked)
            {
                byId.TryAdd(chat.ChatId, chat);
            }
        }

        var ordered = new List<ChatSummary>();
        foreach (var id in _pins.OrderedChatIdsFor(current.AccountId))
        {
            if (byId.Remove(id, out var chat))
            {
                ordered.Add(chat);
            }
        }

        ordered.AddRange(byId.Values.OrderBy(
            chat => chat.DisplayName,
            StringComparer.OrdinalIgnoreCase));

        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = "Pin a conversation",
            Style = Ui.Style("WhatBarRowTitleText"),
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var close = ActionButton(
            "Back",
            "Close conversation picker",
            () =>
            {
                _pickerOpen = false;
                RenderContent(_current);
            });
        Grid.SetColumn(close, 1);
        header.Children.Add(close);

        var body = new StackPanel { Spacing = 2 };
        if (ordered.Count == 0)
        {
            body.Children.Add(Ui.Text(
                "No authorized conversations are available.",
                "WhatBarCaptionText",
                wrap: true));
        }
        else
        {
            foreach (var chat in ordered)
            {
                body.Children.Add(BuildPickerRow(chat, accountId));
            }
        }

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(header);
        panel.Children.Add(new ScrollViewer
        {
            Content = body,
            MaxHeight = 300,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        });

        return new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Ui.Brush("DividerStrokeColorDefaultBrush"),
            Background = Ui.Tinted(Ui.NeutralGray, 245),
            Child = panel,
        };
    }

    private FrameworkElement BuildPickerRow(ChatSummary chat, string accountId)
    {
        var pinned = _pins.IsPinned(accountId, chat.ChatId);
        var unread = chat.UnreadCount > 0 || chat.MarkedUnread;
        var status = pinned
            ? "Pinned"
            : unread ? "Unread" : "Read";
        if (chat.Muted)
        {
            status += " · muted";
        }

        if (chat.Archived)
        {
            status += " · archived";
        }

        var labels = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
        };
        labels.Children.Add(Ui.Text(chat.DisplayName, "WhatBarRowTitleText"));
        labels.Children.Add(Ui.Text(status, "WhatBarCaptionText"));

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        actions.Children.Add(ActionButton(
            pinned ? "Unpin" : "Pin",
            pinned ? $"Unpin {chat.DisplayName}" : $"Pin {chat.DisplayName}",
            () => ApplyPinChange(() => pinned
                ? _pins.Unpin(accountId, chat.ChatId)
                : _pins.Pin(accountId, chat.ChatId))));

        if (pinned)
        {
            var order = _pins.OrderedChatIdsFor(accountId);
            var position = -1;
            for (var index = 0; index < order.Count; index++)
            {
                if (string.Equals(order[index], chat.ChatId, StringComparison.Ordinal))
                {
                    position = index;
                    break;
                }
            }

            var up = ActionButton(
                "Up",
                $"Move {chat.DisplayName} up",
                () => ApplyPinChange(() => _pins.Move(accountId, chat.ChatId, -1)));
            up.IsEnabled = position > 0;
            actions.Children.Add(up);

            var down = ActionButton(
                "Down",
                $"Move {chat.DisplayName} down",
                () => ApplyPinChange(() => _pins.Move(accountId, chat.ChatId, 1)));
            down.IsEnabled = position >= 0 && position < order.Count - 1;
            actions.Children.Add(down);
        }

        var row = new Grid
        {
            ColumnSpacing = 8,
            Padding = new Thickness(6, 4, 6, 4),
        };
        row.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(labels, 0);
        Grid.SetColumn(actions, 1);
        row.Children.Add(labels);
        row.Children.Add(actions);
        return row;
    }

    private FrameworkElement BuildChatRow(
        ChatSummary chat,
        bool isDemo,
        string accountId,
        long generation)
    {
        var comfortable = _settings.RowDensity == RowDensity.Comfortable;
        var row = new Grid { ColumnSpacing = comfortable ? 12 : 10 };

        var textColumn = 0;
        if (_settings.ShowAvatars)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Ui.Avatar(chat.DisplayName));
            textColumn = 1;
        }

        row.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });

        var text = new StackPanel
        {
            Spacing = comfortable ? 2 : 1,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        text.Children.Add(Ui.Text(chat.DisplayName, "WhatBarRowTitleText"));

        var previewText = ChatPreviewPolicy.Format(chat, _settings);
        var showPreview = !string.IsNullOrWhiteSpace(previewText);
        if (showPreview)
        {
            var preview = Ui.Text(previewText, "WhatBarSecondaryText");
            preview.TextWrapping = TextWrapping.Wrap;
            preview.MaxLines = _settings.PreviewLines;
            preview.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(preview);
        }

        Grid.SetColumn(text, textColumn);
        row.Children.Add(text);

        var showCount = _settings.ShowPerChatUnreadCounts && chat.UnreadCount > 0;
        if (_settings.ShowTimestamps || showCount)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var meta = new StackPanel
            {
                Spacing = 3,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            if (_settings.ShowTimestamps)
            {
                var timestamp = Ui.Text(
                    TimestampPolicy.Format(
                        chat.LastActivity,
                        _settings.TimestampFormat,
                        DateTimeOffset.Now),
                    "WhatBarCaptionText");
                timestamp.HorizontalAlignment = HorizontalAlignment.Right;
                meta.Children.Add(timestamp);
            }

            if (showCount)
            {
                meta.Children.Add(Ui.UnreadBadge(chat.UnreadCount));
            }

            Grid.SetColumn(meta, textColumn + 1);
            row.Children.Add(meta);
        }

        var button = new Button
        {
            Style = Ui.Style("WhatBarChatRowButton"),
            Content = row,
            Padding = new Thickness(
                comfortable ? 12 : 10,
                comfortable ? 12 : 7,
                comfortable ? 12 : 10,
                comfortable ? 12 : 7),
            MinHeight = comfortable ? 56 : 0,
        };
        var accessibleName = chat.DisplayName;
        if (showCount)
        {
            accessibleName += $", {chat.UnreadCount} unread";
        }

        if (showPreview)
        {
            accessibleName += $": {previewText}";
        }

        AutomationProperties.SetName(button, accessibleName);
        ToolTipService.SetToolTip(
            button,
            isDemo
                ? "Demo conversation. No WhatsApp or ZapFast connection."
                : "Open this conversation in ZapFast.");
        button.Click += async (_, _) =>
        {
            if (isDemo)
            {
                _actionHint.Text = "Demo rows cannot open ZapFast.";
                return;
            }

            if (_navigationPending)
            {
                return;
            }

            _navigationPending = true;
            _content.IsHitTestVisible = false;
            button.IsEnabled = false;
            _actionHint.ClearValue(TextBlock.ForegroundProperty);
            _actionHint.Text = $"Opening {chat.DisplayName}…";
            try
            {
                var result = await _source.OpenChatAsync(accountId, chat.ChatId, generation);
                if (result.Success)
                {
                    _actionHint.Text = "Opened in ZapFast.";
                }
                else
                {
                    _actionHint.Foreground = Ui.Solid(Ui.CriticalRed);
                    _actionHint.Text = result.Error ?? "ZapFast could not open that conversation.";
                }
            }
            catch (Exception)
            {
                _actionHint.Foreground = Ui.Solid(Ui.CriticalRed);
                _actionHint.Text = "ZapFast navigation failed.";
            }
            finally
            {
                _navigationPending = false;
                _content.IsHitTestVisible = true;
                button.IsEnabled = true;
            }
        };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
        };

        if (isDemo || !_pins.IsCurrent(accountId))
        {
            return button;
        }

        var pinned = _pins.IsPinned(accountId, chat.ChatId);
        actions.Children.Add(ActionButton(
            pinned ? "Unpin" : "Pin",
            pinned ? $"Unpin {chat.DisplayName}" : $"Pin {chat.DisplayName}",
            () => ApplyPinChange(() => pinned
                ? _pins.Unpin(accountId, chat.ChatId)
                : _pins.Pin(accountId, chat.ChatId))));

        if (pinned)
        {
            var order = _pins.OrderedChatIdsFor(accountId);
            var position = -1;
            for (var index = 0; index < order.Count; index++)
            {
                if (string.Equals(order[index], chat.ChatId, StringComparison.Ordinal))
                {
                    position = index;
                    break;
                }
            }

            var up = ActionButton(
                "Up",
                $"Move {chat.DisplayName} up",
                () => ApplyPinChange(() => _pins.Move(accountId, chat.ChatId, -1)));
            up.IsEnabled = position > 0;
            actions.Children.Add(up);

            var down = ActionButton(
                "Down",
                $"Move {chat.DisplayName} down",
                () => ApplyPinChange(() => _pins.Move(accountId, chat.ChatId, 1)));
            down.IsEnabled = position >= 0 && position < order.Count - 1;
            actions.Children.Add(down);
        }

        var container = new Grid { ColumnSpacing = 2 };
        container.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
        });
        container.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(button, 0);
        Grid.SetColumn(actions, 1);
        container.Children.Add(button);
        container.Children.Add(actions);
        return container;
    }

    private static Button ActionButton(
        string text,
        string accessibleName,
        Action action)
    {
        var button = new Button
        {
            Content = text,
            Style = Ui.Style("WhatBarPinButton"),
        };
        AutomationProperties.SetName(button, accessibleName);
        button.Click += (_, _) => action();
        return button;
    }

    private static StackPanel BuildState(
        string glyph,
        Color accent,
        string title,
        string message)
    {
        var panel = new StackPanel
        {
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(28, 20, 28, 28),
        };

        panel.Children.Add(new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(32),
            Background = Ui.Tinted(accent, 28),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = Ui.Icon(glyph, 28, Ui.Solid(accent)),
        });

        panel.Children.Add(Ui.Text(title, "WhatBarStateTitleText"));
        panel.Children.Add(new TextBlock
        {
            Text = message,
            Style = Ui.Style("WhatBarStateMessageText"),
        });

        return panel;
    }

    private void OnScenarioChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingScenario || _mockSource is null || _scenario is null)
        {
            return;
        }

        var index = _scenario.SelectedIndex;
        if (index < 0 || index >= MockWhatsAppSummarySource.ScenarioLabels.Count)
        {
            return;
        }

        _mockSource.SetScenario((MockScenario)index);
    }
}
