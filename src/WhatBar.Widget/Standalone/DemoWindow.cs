using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;
using WhatBar.Widget.UI;
using Windows.UI;

namespace WhatBar.Widget.Standalone;

/// <summary>
/// Account-free demonstration. It hosts the real preview and flyout controls
/// over a <see cref="DemoSession"/>; the session owns only a mock source and a
/// temporary pin store. No real discovery file, pipe, notification activation,
/// navigation or mark-all-read path is reachable from this window.
/// </summary>
public sealed class DemoWindow : Window
{
    private readonly DemoSession _session;
    private readonly WhatsAppPreviewView _preview;
    private readonly WhatsAppFlyoutView _flyout;
    private readonly TextBlock _status;

    public DemoWindow()
    {
        Title = "WhatBar — Demo";
        AppWindow.Resize(new Windows.Graphics.SizeInt32(860, 720));

        _session = new DemoSession();
        var settings = WhatBarSettings.Default;
        var initial = Project(_session.Current, settings);
        _preview = new WhatsAppPreviewView(initial, settings);
        _flyout = new WhatsAppFlyoutView(
            _session.Source,
            initial,
            settings,
            Array.Empty<ChatSummary>(),
            _session.Pins);
        _status = new TextBlock
        {
            Text = "SIMULATED DATA — no WhatsApp, ZapFast, account, named pipe or notification activation.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        };

        var root = new Grid
        {
            Padding = new Thickness(24),
            RowSpacing = 14,
            ColumnSpacing = 18,
        };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Spacing = 4 };
        header.Children.Add(new TextBlock
        {
            Text = "WhatBar demo",
            Style = (Style)Application.Current.Resources["WhatBarTitleText"],
            FontSize = 24,
        });
        header.Children.Add(_status);
        root.Children.Add(header);

        var previewPanel = BuildPreviewPanel();
        Grid.SetRow(previewPanel, 1);
        root.Children.Add(previewPanel);

        var flyoutPanel = BuildFlyoutPanel();
        Grid.SetRow(flyoutPanel, 1);
        Grid.SetColumn(flyoutPanel, 1);
        root.Children.Add(flyoutPanel);

        var footer = new TextBlock
        {
            Text = "Demo actions are inert. Navigation and mark-all-read are disabled, no real bridge is read, and the temporary demo data is deleted when this window closes.",
            Style = (Style)Application.Current.Resources["WhatBarCaptionText"],
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(footer, 2);
        Grid.SetColumnSpan(footer, 2);
        root.Children.Add(footer);

        Content = root;
        _session.Source.SnapshotChanged += OnSnapshotChanged;
        Closed += (_, _) => _ = CloseAsync();
    }

    private FrameworkElement BuildPreviewPanel()
    {
        var card = new Border
        {
            Padding = new Thickness(16),
            CornerRadius = new CornerRadius(12),
            Background = Ui.Brush("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Ui.Brush("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
        };
        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(new TextBlock
        {
            Text = "Taskbar preview",
            Style = (Style)Application.Current.Resources["WhatBarRowTitleText"],
        });
        panel.Children.Add(new TextBlock
        {
            Text = "How the widget looks in a taskbar slot.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        });

        var taskbar = new Border
        {
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Solid(Color.FromArgb(255, 32, 32, 32)),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var strip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { _preview },
        };
        taskbar.Child = strip;
        panel.Children.Add(taskbar);
        panel.Children.Add(new TextBlock
        {
            Text = "Operational states are shown honestly; a disconnected backend never looks like an authoritative zero.",
            Style = (Style)Application.Current.Resources["WhatBarCaptionText"],
            TextWrapping = TextWrapping.Wrap,
        });
        card.Child = panel;
        return card;
    }

    private FrameworkElement BuildFlyoutPanel()
    {
        var card = new Border
        {
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Background = Ui.Brush("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Ui.Brush("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            MinHeight = 520,
        };
        var host = new Grid();
        host.Children.Add(_flyout);
        card.Child = host;
        AutomationProperties.SetName(card, "Demo flyout");
        return card;
    }

    private void OnSnapshotChanged(object? sender, WhatsAppSnapshot snapshot)
    {
        if (DispatcherQueue is null)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            var settings = WhatBarSettings.Default;
            var projected = Project(snapshot, settings);
            _preview.Apply(projected, settings);
            _flyout.Apply(projected, settings, Array.Empty<ChatSummary>());
        });
    }

    private static WhatsAppSnapshot Project(
        WhatsAppSnapshot snapshot,
        WhatBarSettings settings)
    {
        var projected = SummaryPolicy.Project(snapshot, settings);
        return projected;
    }

    private async Task CloseAsync()
    {
        _session.Source.SnapshotChanged -= OnSnapshotChanged;
        await _session.DisposeAsync().ConfigureAwait(false);
    }
}
