using System.Diagnostics;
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
/// Consumer onboarding surface. It is the Store app's normal launch view: it
/// explains each dependency, offers one primary action per card, and refreshes
/// itself when the user returns from the Store, the browser or the external
/// authenticated setup app. It never downloads or executes the unsigned
/// backend itself; that remains in the separately downloaded setup app.
/// </summary>
public sealed class StandaloneSetupWindow : Window
{
    private const string WidBarStoreUri = "ms-windows-store://pdp/?productid=9PKLDNM83TP9";
    private const string WidBarWebUri = "https://apps.microsoft.com/detail/9PKLDNM83TP9";
    private const string WidBarOpenUri = "widbar://open";
    private const string ReleasePageUri = "https://github.com/ekinokss/WhatBar/releases";
    private const string BackendDocsUri =
        "https://github.com/ekinokss/WhatBar/blob/main/docs/public/BACKEND-RELEASE.md";
    private const string PrivacyUri =
        "https://github.com/ekinokss/WhatBar/blob/main/docs/public/PRIVACY.md";
    private const string SupportUri = "https://github.com/ekinokss/WhatBar/issues";
    private const string DotNetUri = "https://dotnet.microsoft.com/download/dotnet/10.0";
    private const string VcRuntimeUri = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist";

    private readonly TextBlock _summaryTitle;
    private readonly TextBlock _summaryDetail;
    private readonly ProgressBar _summaryProgress;
    private readonly TextBlock _widBarStatus;
    private readonly TextBlock _widBarDetail;
    private readonly StackPanel _widBarActions;
    private readonly TextBlock _backendStatus;
    private readonly TextBlock _backendDetail;
    private readonly StackPanel _backendActions;
    private readonly TextBlock _widgetStatus;
    private readonly TextBlock _widgetDetail;
    private readonly StackPanel _widgetActions;
    private readonly Button _refresh;
    private readonly TextBlock _lastChecked;
    private DemoWindow? _demo;
    private OnboardingInventory? _state;
    private bool _refreshStarted;
    private bool _refreshing;
    private DateTimeOffset _lastActivationRefresh = DateTimeOffset.MinValue;

    public StandaloneSetupWindow()
    {
        StandaloneDiagnostics.Log("OnboardingWindow ctor");
        Title = "WhatBar";
        ResizeForDisplay();

        var root = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        var content = new StackPanel
        {
            MaxWidth = 820,
            Padding = new Thickness(32, 28, 32, 36),
            Spacing = 16,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        root.Content = content;

        content.Children.Add(BuildHeader());
        content.Children.Add(BuildSummary(out _summaryTitle, out _summaryDetail, out _summaryProgress));
        content.Children.Add(BuildCard(
            "1. WidBar",
            "\uE8FC",
            "WidBar hosts the taskbar preview and flyout.",
            out _widBarStatus,
            out _widBarDetail,
            out _widBarActions));
        content.Children.Add(BuildCard(
            "2. Compatible ZapFast",
            "\uE8F2",
            "The backend connects WhatBar to your WhatsApp session.",
            out _backendStatus,
            out _backendDetail,
            out _backendActions));
        content.Children.Add(BuildCard(
            "3. WhatBar",
            "\uE7F4",
            "The widget itself is installed from the Microsoft Store.",
            out _widgetStatus,
            out _widgetDetail,
            out _widgetActions));
        content.Children.Add(BuildDemoCard());
        content.Children.Add(BuildDisclosure());
        content.Children.Add(BuildFooter(out _refresh, out _lastChecked));

        Content = root;
        Closed += (_, _) => _demo?.Close();
        Activated += OnActivated;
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
            var width = Math.Clamp((int)(840 * scale), 560, work.Width - 32);
            var height = Math.Clamp((int)(800 * scale), 520, work.Height - 32);
            AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
        }
        catch
        {
            AppWindow.Resize(new Windows.Graphics.SizeInt32(840, 900));
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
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

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated
            || !_refreshStarted
            || _refreshing)
        {
            return;
        }
        // Returning from the Store, browser or setup app should refresh, but
        // focus changes inside the window should not cause a network request.
        if (DateTimeOffset.UtcNow - _lastActivationRefresh < TimeSpan.FromSeconds(2))
        {
            return;
        }
        _lastActivationRefresh = DateTimeOffset.UtcNow;
        _ = RefreshAsync();
    }

    private UIElement BuildHeader()
    {
        var header = new StackPanel { Spacing = 8 };
        header.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Children =
            {
                Ui.WhatBarMark(44),
                new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "WhatBar",
                            Style = (Style)Application.Current.Resources["WhatBarTitleText"],
                            FontSize = 30,
                            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        },
                        new TextBlock
                        {
                            Text = "WhatsApp on your Windows taskbar",
                            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
                            FontSize = 13,
                        },
                    },
                },
            },
        });
        header.Children.Add(new TextBlock
        {
            Text = "A quiet notification companion for WidBar. WhatBar is the widget; it does not own a WhatsApp "
                + "session, send messages or read chats.",
            Style = (Style)Application.Current.Resources["WhatBarBodyText"],
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 760,
        });
        return header;
    }

    private UIElement BuildSummary(
        out TextBlock title,
        out TextBlock detail,
        out ProgressBar progress)
    {
        var border = CardBorder();
        var layout = new StackPanel { Spacing = 8 };
        title = new TextBlock
        {
            Text = "Checking your setup...",
            Style = (Style)Application.Current.Resources["WhatBarTitleText"],
            FontSize = 20,
        };
        detail = new TextBlock
        {
            Text = "Reading Microsoft Store, ZapFast and backend state.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        };
        progress = new ProgressBar
        {
            Minimum = 0,
            Maximum = 3,
            Value = 0,
            Height = 4,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = Ui.Brush("AccentFillColorDefaultBrush"),
        };
        layout.Children.Add(title);
        layout.Children.Add(detail);
        layout.Children.Add(progress);
        border.Child = layout;
        return border;
    }

    private UIElement BuildCard(
        string title,
        string glyph,
        string subtitle,
        out TextBlock status,
        out TextBlock detail,
        out StackPanel actions)
    {
        var border = CardBorder();
        var layout = new StackPanel { Spacing = 8 };

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = Ui.Icon(glyph, 20, Ui.Brush("AccentTextFillColorPrimaryBrush"));
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 10, 0);
        header.Children.Add(icon);
        var titlePanel = new StackPanel { Spacing = 1 };
        titlePanel.Children.Add(new TextBlock
        {
            Text = title,
            Style = (Style)Application.Current.Resources["WhatBarRowTitleText"],
            FontSize = 15,
        });
        titlePanel.Children.Add(new TextBlock
        {
            Text = subtitle,
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
        });
        Grid.SetColumn(titlePanel, 1);
        header.Children.Add(titlePanel);
        status = new TextBlock
        {
            Text = "Checking...",
            Style = (Style)Application.Current.Resources["WhatBarBodyText"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            TextAlignment = TextAlignment.Right,
            MaxWidth = 260,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetColumn(status, 2);
        header.Children.Add(status);
        layout.Children.Add(header);

        detail = new TextBlock
        {
            Text = string.Empty,
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        };
        layout.Children.Add(detail);
        actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 0),
        };
        layout.Children.Add(actions);
        border.Child = layout;
        AutomationProperties.SetName(border, title);
        return border;
    }

    private UIElement BuildDemoCard()
    {
        var border = CardBorder();
        var layout = new StackPanel { Spacing = 8 };
        layout.Children.Add(new TextBlock
        {
            Text = "Preview WhatBar without an account",
            Style = (Style)Application.Current.Resources["WhatBarRowTitleText"],
            FontSize = 15,
        });
        layout.Children.Add(new TextBlock
        {
            Text = "The demo uses synthetic conversations only. It does not connect to WhatsApp, ZapFast, a named pipe or your account.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        });
        var demo = new Button
        {
            Content = "Try the demo",
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            Margin = new Thickness(0, 4, 0, 0),
        };
        AutomationProperties.SetName(demo, "Try the account-free WhatBar demo");
        demo.Click += (_, _) => ShowDemo();
        layout.Children.Add(demo);
        border.Child = layout;
        return border;
    }

    private UIElement BuildDisclosure()
    {
        var border = new Border
        {
            Padding = new Thickness(16, 14, 16, 14),
            CornerRadius = new CornerRadius(10),
            Background = Ui.Tinted(Ui.CautionAmber, 20),
            BorderBrush = Ui.Tinted(Ui.CautionAmber, 60),
            BorderThickness = new Thickness(1),
        };
        var text = new StackPanel { Spacing = 4 };
        text.Children.Add(new TextBlock
        {
            Text = "Unsigned backend and unofficial WhatsApp client",
            Style = (Style)Application.Current.Resources["WhatBarRowTitleText"],
        });
        text.Children.Add(new TextBlock
        {
            Text = "The compatible ZapFast backend and its setup app are unsigned. Windows may warn that the publisher "
                + "is unknown, and Smart App Control may block them. WhatBar does not bypass SmartScreen or Smart App "
                + "Control. A GitHub attestation proves the exact artifact's build provenance; it is not an Authenticode "
                + "publisher signature. ZapFast uses an unofficial WhatsApp client and is not ban-proof. Do not use a "
                + "primary account unless you understand and accept that risk.",
            Style = (Style)Application.Current.Resources["WhatBarSecondaryText"],
            TextWrapping = TextWrapping.Wrap,
        });
        border.Child = text;
        return border;
    }

    private UIElement BuildFooter(out Button refresh, out TextBlock lastChecked)
    {
        var panel = new StackPanel { Spacing = 10 };
        var links = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
        };
        links.Children.Add(LinkButton("Privacy", PrivacyUri));
        links.Children.Add(LinkButton("Support", SupportUri));
        links.Children.Add(LinkButton("Setup guide", BackendDocsUri));
        links.Children.Add(LinkButton("Licenses", null, () => _ = ShowLicensesAsync()));
        links.Children.Add(LinkButton("Diagnostics", null, OpenDiagnostics));
        panel.Children.Add(links);

        var refreshRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
        };
        refresh = new Button { Content = "Refresh status" };
        AutomationProperties.SetName(refresh, "Refresh installation and update status");
        refresh.Click += async (_, _) => await RefreshAsync();
        refreshRow.Children.Add(refresh);
        lastChecked = new TextBlock
        {
            Text = string.Empty,
            Style = (Style)Application.Current.Resources["WhatBarCaptionText"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        refreshRow.Children.Add(lastChecked);
        panel.Children.Add(refreshRow);
        return panel;
    }

    private static Button LinkButton(string label, string? uri, Action? action = null)
    {
        var button = new Button
        {
            Content = label,
            Padding = new Thickness(6, 2, 6, 2),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(0),
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
        };
        if (uri is not null)
        {
            button.Click += async (_, _) => await OpenAsync(uri, uri);
        }
        else if (action is not null)
        {
            button.Click += (_, _) => action();
        }
        return button;
    }

    private static Border CardBorder() => new()
    {
        Padding = new Thickness(18, 15, 18, 15),
        CornerRadius = new CornerRadius(12),
        Background = Ui.Brush("CardBackgroundFillColorDefaultBrush"),
        BorderBrush = Ui.Brush("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1),
    };

    private async Task RefreshAsync()
    {
        if (_refreshing)
        {
            return;
        }
        _refreshing = true;
        _refresh.IsEnabled = false;
        _refresh.Content = "Checking...";
        try
        {
            var state = await Task.Run(async () => await OnboardingInventory.ReadAsync());
            _state = state;
            Apply(state);
            _lastChecked.Text = "Last checked " + DateTimeOffset.Now.ToString("t");
        }
        catch (Exception error)
        {
            StandaloneDiagnostics.Log("Onboarding refresh failed: " + error.GetType().Name);
            _lastChecked.Text = "Status could not be refreshed. Try again.";
        }
        finally
        {
            _refresh.Content = "Refresh status";
            _refresh.IsEnabled = true;
            _refreshing = false;
        }
    }

    private void Apply(OnboardingInventory state)
    {
        var connected = state.BridgeAvailability == WhatsAppAvailability.Connected;
        var steps = (state.WidBarInstalled ? 1 : 0)
            + (state.BackendReady ? 1 : 0)
            + (state.WhatBarInstalled ? 1 : 0);
        _summaryProgress.Value = steps;
        _summaryTitle.Text = steps == 3
            ? (connected ? "WhatBar is ready" : "WhatBar is installed")
            : $"{steps} of 3 steps complete";
        _summaryDetail.Text = steps switch
        {
            3 when connected => "WidBar, the compatible backend and WhatBar are connected. Add WhatBar to WidBar if you have not already.",
            3 => "WidBar, the compatible backend and WhatBar are installed. Open ZapFast and link WhatsApp to connect.",
            2 when !state.WidBarInstalled => "Install WidBar from the Microsoft Store to finish setup.",
            2 when !state.BackendReady => "Finish the compatible ZapFast setup to connect your WhatsApp session.",
            2 => "Add WhatBar to WidBar's Layout page to finish setup.",
            1 when state.WidBarInstalled => "Next: set up the compatible ZapFast backend.",
            1 => "Next: install WidBar from the Microsoft Store.",
            _ => "Start with WidBar, then install the compatible backend.",
        };

        ApplyWidBar(state);
        ApplyBackend(state);
        ApplyWidget(state);
    }

    private void ApplyWidBar(OnboardingInventory state)
    {
        _widBarActions.Children.Clear();
        if (state.WidBarError is { } error)
        {
            _widBarStatus.Text = "Status unavailable";
            _widBarDetail.Text = error + " Refresh to retry.";
            _widBarActions.Children.Add(ActionButton("Refresh", () => _ = RefreshAsync()));
            return;
        }
        _widBarStatus.Text = state.WidBarInstalled
            ? "Installed" + (string.IsNullOrWhiteSpace(state.WidBarVersion) ? string.Empty : " " + state.WidBarVersion)
            : "Not installed";
        _widBarDetail.Text = state.WidBarInstalled
            ? "WidBar hosts the taskbar preview and flyout. Open it to add WhatBar from the Layout page."
            : "WidBar is the taskbar host. Install it from the official Microsoft Store listing, then return here.";
        if (state.WidBarInstalled)
        {
            _widBarActions.Children.Add(ActionButton("Open WidBar", OpenWidBar, accent: true));
        }
        else
        {
            _widBarActions.Children.Add(ActionButton("Install WidBar", InstallWidBar, accent: true));
        }
    }

    private void ApplyBackend(OnboardingInventory state)
    {
        _backendActions.Children.Clear();
        if (!state.Prerequisites.Ready)
        {
            _backendStatus.Text = "Prerequisites needed";
            _backendDetail.Text = state.Prerequisites.DotNetDetail + " " + state.Prerequisites.VcDetail
                + " Install them from Microsoft, then return here; status refreshes automatically.";
            _backendActions.Children.Add(ActionButton("Install prerequisites", InstallPrerequisites, accent: true));
            return;
        }
        if (state.JournalInterrupted)
        {
            _backendStatus.Text = "Setup interrupted";
            _backendDetail.Text = (state.JournalDetail ?? "A previous setup did not complete.") +
                " Resume the journaled setup from the setup app; account data and the recovery backup are preserved.";
            _backendActions.Children.Add(ActionButton("Resume setup", LaunchSetup, accent: true));
            return;
        }
        if (state.Conflicts)
        {
            _backendStatus.Text = "Needs attention";
            _backendDetail.Text = "More than one ZapFast installation was found. WhatBar never removes installations "
                + "automatically. Review the exact plan in the setup app with Advanced options.";
            _backendActions.Children.Add(ActionButton("Review installations", LaunchSetup, accent: true));
            return;
        }
        if (state.ManagedInstalled)
        {
            var connection = state.BridgeAvailability switch
            {
                WhatsAppAvailability.Connected => "connected",
                WhatsAppAvailability.Locked => "locked",
                WhatsAppAvailability.Reconnecting => "connecting",
                WhatsAppAvailability.Disconnected => state.ManagedRunning ? "WhatsApp not linked" : "not running",
                _ => state.ManagedRunning ? "running" : "not running",
            };
            _backendStatus.Text = "Managed" + (state.ManagedVersion is null ? string.Empty : " " + state.ManagedVersion)
                + (state.ManagedRevision > 1 ? " (revision " + state.ManagedRevision + ")" : string.Empty)
                + " - " + connection;
            if (state.OtherWidgetProcessActive)
            {
                _backendDetail.Text = "The backend is installed and the WhatBar widget is active. Open ZapFast to "
                    + "refresh the connection; the widget reads only the local authenticated snapshot.";
            }
            else
            {
                _backendDetail.Text = state.DiscoveryPresent
                    ? "The backend is installed. Open ZapFast to sign in or bring its window forward."
                    : "The backend is installed but has not published its bridge discovery file. Open ZapFast to start it.";
            }
            _backendActions.Children.Add(ActionButton("Open ZapFast", OpenZapFast, accent: true));
            if (state.UpdateAvailable && state.LatestRelease is { } latest)
            {
                _backendActions.Children.Add(ActionButton("Update to " + latest.Tag, LaunchSetup));
            }
            else if (state.LatestRelease is { } current)
            {
                _backendActions.Children.Add(ActionButton("Up to date (" + current.Tag + ")", () => { }));
            }
            else if (state.ReleaseError is not null)
            {
                _backendActions.Children.Add(ActionButton("Check again", () => _ = RefreshAsync()));
            }
            return;
        }
        if (state.Official.Count > 0)
        {
            var official = state.Official[0];
            _backendStatus.Text = "Official ZapFast" + (official.Version is null ? string.Empty : " " + official.Version);
            _backendDetail.Text = "An official ZapFast installation was detected. The one-time migration replaces its "
                + "program files with the compatible backend, preserves your WhatsApp account and settings, and creates "
                + "a verified recovery backup first. The setup app will show the exact confirmation.";
            _backendActions.Children.Add(ActionButton("Migrate existing ZapFast", LaunchSetup, accent: true));
            return;
        }
        _backendStatus.Text = state.LatestRelease is null ? "Not installed" : "Install available";
        _backendDetail.Text = state.LatestRelease is { } release
            ? "Install the compatible ZapFast " + release.Tag + " backend. The setup app downloads and verifies the "
                + "published SHA-256 and GitHub attestation, backs up your archive/session data, installs the backend, "
                + "registers startup and starts ZapFast."
            : state.ReleaseError ?? "No compatible backend release is available for this WhatBar version. Check again shortly.";
        _backendActions.Children.Add(ActionButton(
            state.LatestRelease is null ? "Check again" : "Install compatible ZapFast",
            state.LatestRelease is null ? (Action)(() => _ = RefreshAsync()) : LaunchSetup,
            accent: true));
    }

    private void ApplyWidget(OnboardingInventory state)
    {
        _widgetActions.Children.Clear();
        _widgetStatus.Text = state.WhatBarInstalled
            ? "Installed " + state.WhatBarVersion
            : "Not installed";
        _widgetDetail.Text = state.WhatBarInstalled
            ? "Package " + state.WhatBarPackageName + ". Add WhatBar to WidBar's Layout page; its taskbar preview "
                + "appears after the backend is connected."
            : "WhatBar is normally installed from the Microsoft Store. This window is running a development copy.";
        if (state.WidBarInstalled && state.WhatBarInstalled)
        {
            _widgetActions.Children.Add(ActionButton("Add WhatBar in WidBar", OpenWidBar, accent: !state.BackendReady));
        }
        if (state.ManagedInstalled && state.BackendReady)
        {
            _widgetActions.Children.Add(ActionButton("Finish in WidBar", OpenWidBar));
        }
    }

    private Button ActionButton(string text, Action action, bool accent = false)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(14, 6, 14, 6),
        };
        if (accent)
        {
            button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        }
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => action();
        return button;
    }

    private void InstallPrerequisites()
    {
        var dialog = new ContentDialog
        {
            Title = "Microsoft prerequisites",
            Content = new TextBlock
            {
                Text = "The compatible ZapFast backend needs two Microsoft components:\n\n"
                    + "- Microsoft .NET 10 Desktop Runtime 10.0.x (x64)\n"
                    + "- Microsoft Visual C++ 2015-2022 Redistributable (x64)\n\n"
                    + "Install the missing component from Microsoft, then return to this window. Status refreshes automatically.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Get .NET 10 Desktop Runtime",
            SecondaryButtonText = "Get Visual C++",
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        _ = ShowPrerequisiteDialogAsync(dialog);
    }

    private async Task ShowPrerequisiteDialogAsync(ContentDialog dialog)
    {
        ContentDialogResult result;
        try
        {
            result = await dialog.ShowAsync();
        }
        catch
        {
            return;
        }
        if (result == ContentDialogResult.Primary)
        {
            await OpenAsync(DotNetUri, DotNetUri);
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await OpenAsync(VcRuntimeUri, VcRuntimeUri);
        }
    }

    private async void LaunchSetup()
    {
        var state = _state;
        if (state is null)
        {
            return;
        }
        if (state.SetupInstalled && state.SetupPath is { } setup)
        {
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(setup);
                if (await Launcher.LaunchFileAsync(file))
                {
                    _lastChecked.Text = "Setup opened. Return here when it finishes.";
                    return;
                }
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
            {
                StandaloneDiagnostics.Log("Launcher setup failed: " + error.GetType().Name);
            }
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + setup + "\"",
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(setup)!,
                });
                _lastChecked.Text = "Setup opened. Return here when it finishes.";
                return;
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
            {
                StandaloneDiagnostics.Log("Explorer setup launch failed: " + error.GetType().Name);
            }
        }
        await ShowHandoffAsync(state);
    }

    private async Task ShowHandoffAsync(OnboardingInventory state)
    {
        var release = state.LatestRelease?.ReleaseUrl ?? ReleasePageUri;
        var dialog = new ContentDialog
        {
            Title = "Download the WhatBar setup app",
            Content = new TextBlock
            {
                Text = "Microsoft Store apps must not download and run an unsigned external installer directly. "
                    + "Open the official release page, download the backend ZIP, and run the included WhatBar "
                    + "setup app. It verifies the release, prepares recovery and installs the backend. Return here "
                    + "afterwards; status refreshes automatically.\n\n"
                    + "The backend is unsigned. Compare the published SHA-256 and attestation; neither is an "
                    + "Authenticode publisher signature.",
                TextWrapping = TextWrapping.Wrap,
            },
            PrimaryButtonText = "Open release page",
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
        if (result == ContentDialogResult.Primary)
        {
            await OpenAsync(release, ReleasePageUri);
        }
    }

    private void OpenZapFast()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var exe = Path.Combine(local, "Programs", "WhatBar", "ZapFast", "zapfast.exe");
            if (!File.Exists(exe))
            {
                _ = ShowMessageAsync("ZapFast is not installed", "Install the compatible ZapFast backend first.");
                return;
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                UseShellExecute = true,
            });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
        {
            _ = ShowMessageAsync("ZapFast could not be opened", error.Message);
        }
    }

    private void InstallWidBar()
    {
        _ = OpenAsync(WidBarStoreUri, WidBarWebUri);
    }

    private void OpenWidBar()
    {
        _ = OpenAsync(WidBarOpenUri, WidBarWebUri);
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

    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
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

    private async Task ShowLicensesAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Licenses and third-party notices",
            Content = new TextBlock
            {
                Text = "WhatBar is MIT-licensed. The exact third-party notices and dependency license texts are bundled "
                    + "locally in the Licenses folder. Microsoft runtime components remain under Microsoft's own terms.",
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
            var file = await StorageFile.GetFileFromApplicationUriAsync(new Uri("ms-appx:///Licenses/notices.html"));
            if (!await Launcher.LaunchFileAsync(file))
            {
                await ShowMessageAsync("Licenses", "The bundled notices could not be opened. They are in the Licenses folder of the WhatBar package.");
            }
        }
        catch
        {
            await ShowMessageAsync("Licenses", "The bundled notices could not be opened. They are in the Licenses folder of the WhatBar package.");
        }
    }

    private void OpenDiagnostics()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var directory = Path.Combine(local, "WhatBar");
            Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            _ = ShowMessageAsync("Diagnostics", "The diagnostics folder could not be opened: " + error.Message);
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
