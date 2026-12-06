using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WhatBar.Core.Models;
using WhatBar.Widget.UI;
using Windows.Storage;
using Windows.System;
using Windows.UI;

namespace WhatBar.Widget.Standalone;

/// <summary>
/// The normal-launch surface of the packaged widget. It is deliberately a
/// status and setup window, not a second installer: it never downloads,
/// installs, starts or updates anything.
/// </summary>
public sealed class StandaloneSetupWindow : Window
{
    private const string WidBarStoreUri = "ms-windows-store://pdp/?productid=9PKLDNM83TP9";
    private const string WidBarWebUri = "https://apps.microsoft.com/detail/9PKLDNM83TP9";
    private const string BackendDocsUri =
        "https://github.com/ekinokss/WhatBar/blob/main/docs/public/BACKEND-RELEASE.md";
    private const string PrivacyUri =
        "https://github.com/ekinokss/WhatBar/blob/main/docs/public/PRIVACY.md";
    private const string SupportUri = "https://github.com/ekinokss/WhatBar/issues";

    private readonly TextBlock _widBarStatus;
    private readonly TextBlock _widBarDetail;
    private readonly TextBlock _backendStatus;
    private readonly TextBlock _backendDetail;
    private readonly TextBlock _widgetStatus;
    private readonly TextBlock _widgetDetail;
    private readonly Button _refresh;
    private readonly Button _getWidBar;
    private readonly Button _openWidBar;
    private DemoWindow? _demo;

    private bool _refreshStarted;

    public StandaloneSetupWindow()
    {
        StandaloneDiagnostics.Log("StandaloneSetupWindow ctor");
        Title = "WhatBar";
        ResizeForDisplay();
        StandaloneDiagnostics.Log("StandaloneSetupWindow resized");

        var root = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };

        var content = new StackPanel
        {
            MaxWidth = 600,
            Padding = new Thickness(30, 24, 30, 30),
            Spacing = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        root.Content = content;

        content.Children.Add(BuildHeader());
        content.Children.Add(BuildStatusCard(
            "WidBar",
            out _widBarStatus,
            out _widBarDetail,
            out _));
        content.Children.Add(BuildStatusCard(
            "ZapFast backend",
            out _backendStatus,
            out _backendDetail,
            out _));
        content.Children.Add(BuildStatusCard(
            "WhatBar widget",
            out _widgetStatus,
            out _widgetDetail,
            out _));

        _refresh = new Button
        {
            Content = "Refresh status",
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _refresh.Click += async (_, _) => await RefreshAsync();
        content.Children.Add(_refresh);

        _getWidBar = new Button { Content = "Get WidBar from Microsoft Store" };
        _getWidBar.Click += async (_, _) => await OpenAsync(WidBarStoreUri, WidBarWebUri);
        _openWidBar = new Button { Content = "Open WidBar" };
        _openWidBar.Click += async (_, _) => await OpenAsync("widbar://open", WidBarWebUri);
        content.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _getWidBar, _openWidBar },
        });

        var demo = new Button
        {
            Content = "Preview demo",
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
        };
        demo.Click += (_, _) => ShowDemo();
        content.Children.Add(demo);

        content.Children.Add(new TextBlock
        {
            Text = "The demo uses synthetic conversations only. It does not connect to WhatsApp, ZapFast, a named pipe or your account.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        });

        content.Children.Add(BuildDisclosure());
        content.Children.Add(BuildFooter());

        Content = root;
        Closed += (_, _) => _demo?.Close();
        StandaloneDiagnostics.Log("StandaloneSetupWindow content assigned");
    }

    private void ResizeForDisplay()
    {
        try
        {
            var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var dpi = GetDpiForWindow(handle);
            var scale = dpi > 0 ? dpi / 96.0 : 1.0;
            var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            var work = display.WorkArea;
            var width = Math.Clamp((int)(640 * scale), 480, work.Width - 32);
            var height = Math.Clamp((int)(700 * scale), 420, work.Height - 32);
            AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
        }
        catch
        {
            AppWindow.Resize(new Windows.Graphics.SizeInt32(640, 700));
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public void BeginRefresh()
    {
        if (_refreshStarted)
        {
            return;
        }
        _refreshStarted = true;
        _ = RefreshAsync();
    }

    private UIElement BuildHeader()
    {
        var header = new StackPanel { Spacing = 8 };
        header.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children =
            {
                Ui.WhatBarMark(38),
                new TextBlock
                {
                    Text = "WhatBar",
                    Style = (Style)Application.Current.Resources["WhatBarTitleText"],
                    FontSize = 28,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        });
        header.Children.Add(new TextBlock
        {
            Text = "Unread WhatsApp conversations from ZapFast, on your WidBar taskbar.",
            Style = (Style)Application.Current.Resources["WhatBarBodyText"],
            TextWrapping = TextWrapping.Wrap,
        });
        header.Children.Add(new TextBlock
        {
            Text = "WhatBar is the widget. It is not a WhatsApp client and does not own a WhatsApp session.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        });
        return header;
    }

    private UIElement BuildStatusCard(
        string title,
        out TextBlock status,
        out TextBlock detail,
        out StackPanel actions)
    {
        var card = new Border
        {
            Padding = new Thickness(16, 14, 16, 14),
            CornerRadius = new CornerRadius(10),
            Background = Ui.Brush("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Ui.Brush("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
        };

        var layout = new StackPanel { Spacing = 6 };
        layout.Children.Add(new TextBlock
        {
            Text = title,
            Style = (Style)Application.Current.Resources["WhatBarRowTitleText"],
        });
        status = new TextBlock
        {
            Text = "Checking...",
            Style = (Style)Application.Current.Resources["WhatBarBodyText"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        };
        detail = new TextBlock
        {
            Text = string.Empty,
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        };
        actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 0),
        };
        layout.Children.Add(status);
        layout.Children.Add(detail);
        layout.Children.Add(actions);
        card.Child = layout;
        AutomationProperties.SetName(card, title + " status");
        return card;
    }

    private UIElement BuildDisclosure()
    {
        var border = new Border
        {
            Padding = new Thickness(14, 12, 14, 12),
            CornerRadius = new CornerRadius(8),
            Background = Ui.Tinted(Ui.CautionAmber, 22),
        };
        var text = new StackPanel { Spacing = 6 };
        text.Children.Add(new TextBlock
        {
            Text = "Unofficial integration",
            Style = (Style)Application.Current.Resources["WhatBarRowTitleText"],
        });
        text.Children.Add(new TextBlock
        {
            Text = "WhatBar is not affiliated with, endorsed by or supported by WhatsApp, Meta, ZapFast or WidBar. ZapFast uses an unofficial WhatsApp client; account enforcement is external and opaque. WhatBar and the compatible backend are not ban-proof. Do not use a primary account unless you understand and accept that risk.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        });
        border.Child = text;
        return border;
    }

    private UIElement BuildFooter()
    {
        var panel = new StackPanel { Spacing = 8 };
        var links = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
        };
        links.Children.Add(LinkButton("Privacy", PrivacyUri));
        links.Children.Add(LinkButton("Support", SupportUri));
        links.Children.Add(LinkButton("Backend setup", BackendDocsUri));
        var licenses = new Button
        {
            Content = "Licenses",
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
        };
        licenses.Click += async (_, _) => await ShowLicensesAsync();
        links.Children.Add(licenses);
        panel.Children.Add(links);
        panel.Children.Add(new TextBlock
        {
            Text = "The compatible ZapFast backend and its setup utility are unsigned. Windows may warn that the publisher is unknown. Compare the published SHA-256 checksums with the exact files you downloaded; a GitHub attestation helps only when it covers those exact hashes. WhatBar never downloads or executes external software.",
            Style = (Style)Application.Current.Resources["WhatBarCaptionText"],
            TextWrapping = TextWrapping.Wrap,
        });
        return panel;
    }

    private static Button LinkButton(string label, string uri)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
        };
        button.Click += async (_, _) => await OpenAsync(uri, uri);
        return button;
    }

    private async Task RefreshAsync()
    {
        StandaloneDiagnostics.Log("RefreshAsync start");
        _refresh.IsEnabled = false;
        _refresh.Content = "Checking...";
        try
        {
            var state = await Task.Run(async () => await StandaloneInventory.ReadAsync());
            StandaloneDiagnostics.Log("RefreshAsync inventory read");
            ApplyWidBar(state);
            ApplyBackend(state);
            ApplyWidget(state);
            StandaloneDiagnostics.Log("RefreshAsync applied");
        }
        catch (Exception error)
        {
            StandaloneDiagnostics.Log("RefreshAsync failed: " + error);
        }
        finally
        {
            _refresh.Content = "Refresh status";
            _refresh.IsEnabled = true;
        }
    }

    private void ApplyWidBar(StandaloneInventory state)
    {
        if (state.WidBarError is { } error)
        {
            _widBarStatus.Text = "Status unavailable";
            _widBarDetail.Text = error + " WidBar may still be installed and the widget remains installed. Refresh status to retry.";
            _getWidBar.Visibility = Visibility.Collapsed;
            _openWidBar.IsEnabled = false;
            return;
        }

        _widBarStatus.Text = state.WidBarInstalled
            ? "Installed" + (string.IsNullOrWhiteSpace(state.WidBarVersion)
                ? string.Empty
                : " \u00b7 " + state.WidBarVersion)
            : "Not found";
        _widBarDetail.Text = state.WidBarInstalled
            ? "WidBar hosts the taskbar preview and flyout. Add WhatBar from WidBar's Layout page."
            : "Install WidBar from the Microsoft Store, then refresh this window. WhatBar remains installed and becomes discoverable when WidBar is present.";
        _getWidBar.Visibility = state.WidBarInstalled ? Visibility.Collapsed : Visibility.Visible;
        _openWidBar.IsEnabled = state.WidBarInstalled;
    }

    private void ApplyBackend(StandaloneInventory state)
    {
        if (!state.BackendInstalled)
        {
            _backendStatus.Text = "Not found";
            _backendDetail.Text = "Live data needs the separate ZapFast compatibility backend from GitHub Releases. The backend is unsigned; compare its published SHA-256 checksum before running the setup utility. A GitHub attestation applies only if one covers that exact artifact.";
            return;
        }

        var otherProcessOwnsProbe = state.OtherWidgetProcessActive
            && state.BridgeAvailability is null
            && state.BackendRunning
            && state.DiscoveryPresent;
        var connection = state.BridgeAvailability switch
        {
            WhatsAppAvailability.Connected => "connected",
            WhatsAppAvailability.Locked => "locked",
            WhatsAppAvailability.Reconnecting => state.BackendRunning
                ? "connecting"
                : "not running",
            WhatsAppAvailability.Disconnected => state.BackendRunning
                ? "running, WhatsApp not linked"
                : "not running",
            _ => otherProcessOwnsProbe
                ? "running, another WhatBar process active"
                : state.BackendRunning ? "running, bridge unavailable" : "not running",
        };
        _backendStatus.Text = "Installed" +
            (string.IsNullOrWhiteSpace(state.BackendVersion) ? string.Empty : " \u00b7 " + state.BackendVersion) +
            " \u00b7 " + connection;
        _backendDetail.Text = !state.DiscoveryPresent
            ? "The backend is installed but has not published its discovery file. Start ZapFast with the WhatBar bridge; the setup utility never starts it for you."
            : otherProcessOwnsProbe
                ? "The backend discovery file is present. Another WhatBar process, normally the WidBar widget, is active; this status window did not open the snapshot pipe, so it did not replace that connection. Live WhatsApp state is shown in the widget."
                : "The backend discovery file is present. WhatBar reads only the authenticated local snapshot; navigation and mark-all-read remain explicit click actions.";
    }

    private void ApplyWidget(StandaloneInventory state)
    {
        _widgetStatus.Text = "Installed · " + state.WidgetVersion;
        _widgetDetail.Text = "Package: " + state.WidgetPackageName +
            " · Plugin: " + state.PluginId +
            ". Add WhatBar from WidBar's Layout page after WidBar is installed.";
    }

    private void ShowDemo()
    {
        if (_demo is not null)
        {
            _demo.Activate();
            return;
        }

        _demo = new DemoWindow();
        _demo.Closed += (_, _) => _demo = null;
        _demo.Activate();
    }

    private async Task ShowLicensesAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Licenses and third-party notices",
            Content = new TextBlock
            {
                Text = "WhatBar is MIT-licensed. The exact third-party notices and dependency license texts are bundled locally in the Licenses folder. Microsoft runtime components remain under Microsoft's own terms.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Open bundled notices",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };

        ContentDialogResult result;
        try
        {
            result = await dialog.ShowAsync();
        }
        catch
        {
            return;
        }
        if (result != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            var file = await StorageFile.GetFileFromApplicationUriAsync(
                new Uri("ms-appx:///Licenses/notices.html"));
            if (!await Launcher.LaunchFileAsync(file))
            {
                await ShowLicenseOpenErrorAsync();
            }
        }
        catch
        {
            await ShowLicenseOpenErrorAsync();
        }
    }

    private async Task ShowLicenseOpenErrorAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Licenses",
            Content = new TextBlock
            {
                Text = "The bundled notices could not be opened. The license and notice files are in the Licenses folder of the WhatBar package.",
                TextWrapping = TextWrapping.Wrap,
            },
            CloseButtonText = "Close",
            XamlRoot = Content.XamlRoot,
        };
        try
        {
            await dialog.ShowAsync();
        }
        catch
        {
        }
    }

    private static async Task OpenAsync(string primary, string fallback)
    {
        try
        {
            if (await Launcher.LaunchUriAsync(new Uri(primary)))
            {
                return;
            }
        }
        catch
        {
        }

        try
        {
            await Launcher.LaunchUriAsync(new Uri(fallback));
        }
        catch
        {
        }
    }
}
