using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.Widget.UI;

/// <summary>
/// The compact taskbar surface: a WhatsApp-style mark plus an unread badge.
/// A disconnected, reconnecting or locked state replaces the number with a
/// status mark, so an unavailable connection never looks like zero unread.
/// The badge total follows the selected conversation/message unit.
/// </summary>
public sealed class WhatsAppPreviewView : Grid
{
    private readonly Border _bubble;
    private readonly Border _badge;
    private readonly TextBlock _badgeCount;
    private readonly FontIcon _badgeIcon;

    public WhatsAppPreviewView(WhatsAppSnapshot snapshot, WhatBarSettings settings)
    {
        Width = 46;
        Height = 30;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Background = new SolidColorBrush(Colors.Transparent);

        _bubble = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = Ui.Solid(Ui.WhatsAppGreen),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Icon("\uE8BD", 14, Ui.Solid(Colors.White)),
        };

        _badgeCount = new TextBlock
        {
            Foreground = Ui.Solid(Colors.White),
            FontSize = 9,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        _badgeIcon = new FontIcon
        {
            FontSize = 9,
            Foreground = Ui.Solid(Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };

        var badgeContent = new Grid();
        badgeContent.Children.Add(_badgeCount);
        badgeContent.Children.Add(_badgeIcon);

        _badge = new Border
        {
            MinWidth = 15,
            Height = 15,
            Padding = new Thickness(2, 0, 2, 0),
            CornerRadius = new CornerRadius(7.5),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Ui.Solid(Colors.White),
            Background = Ui.Solid(Ui.BadgeRed),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Child = badgeContent,
            Visibility = Visibility.Collapsed,
        };

        Children.Add(_bubble);
        Children.Add(_badge);

        Apply(snapshot, settings);
    }

    public void Apply(WhatsAppSnapshot snapshot, WhatBarSettings settings)
    {
        var connected = snapshot.Availability == WhatsAppAvailability.Connected;
        var count = SummaryPolicy.CountUnread(snapshot.Chats, settings.BadgeUnit);
        _bubble.Background = Ui.Solid(connected ? Ui.WhatsAppGreen : Ui.NeutralGray);

        _badgeCount.Visibility = Visibility.Collapsed;
        _badgeIcon.Visibility = Visibility.Collapsed;

        switch (snapshot.Availability)
        {
            case WhatsAppAvailability.Connected when count > 0:
                _badge.Visibility = Visibility.Visible;
                _badge.Background = Ui.Solid(Ui.BadgeRed);
                _badgeCount.Text = count > 99 ? "99+" : count.ToString();
                _badgeCount.Visibility = Visibility.Visible;
                break;

            case WhatsAppAvailability.Connected:
                // Authoritative zero: no number, no synthetic warning.
                _badge.Visibility = Visibility.Collapsed;
                break;

            case WhatsAppAvailability.Reconnecting:
                _badge.Visibility = Visibility.Visible;
                _badge.Background = Ui.Solid(Ui.CautionAmber);
                _badgeIcon.Glyph = "\uE895"; // Sync
                _badgeIcon.Visibility = Visibility.Visible;
                break;

            case WhatsAppAvailability.Disconnected:
                _badge.Visibility = Visibility.Visible;
                _badge.Background = Ui.Solid(Ui.CriticalRed);
                _badgeIcon.Glyph = "\uE7BA"; // Warning
                _badgeIcon.Visibility = Visibility.Visible;
                break;

            case WhatsAppAvailability.Locked:
                _badge.Visibility = Visibility.Visible;
                _badge.Background = Ui.Solid(Ui.NeutralGray);
                _badgeIcon.Glyph = "\uE72E"; // Lock
                _badgeIcon.Visibility = Visibility.Visible;
                break;
        }

        var prefix = snapshot.IsDemo ? "WhatBar demo" : "WhatBar";
        var unit = settings.BadgeUnit == BadgeUnit.Messages
            ? (count == 1 ? "message" : "messages")
            : (count == 1 ? "conversation" : "conversations");
        var name = snapshot switch
        {
            { Availability: WhatsAppAvailability.Connected } when count > 0 =>
                $"{prefix}: {count} unread {unit}",
            { Availability: WhatsAppAvailability.Connected } =>
                $"{prefix}: no unread {unit}",
            { Availability: WhatsAppAvailability.Reconnecting } =>
                $"{prefix}: reconnecting to WhatsApp",
            { Availability: WhatsAppAvailability.Disconnected } =>
                $"{prefix}: WhatsApp disconnected",
            { Availability: WhatsAppAvailability.Locked } =>
                $"{prefix}: ZapFast is locked",
            _ => prefix,
        };

        AutomationProperties.SetName(this, name);
        // No preview tooltip: WidBar draws the flyout above the taskbar, and a
        // tooltip on the preview would cover the flyout's own footer.
    }
}
