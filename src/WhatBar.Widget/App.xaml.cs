using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using WidBar.SDK;
using WidBar.SDK.Hosting;
using WhatBar.Core.Data;
using WhatBar.Widget.Notifications;
using WhatBar.Widget.Standalone;

namespace WhatBar.Widget;

// Entry point of the widget process. WidBar owns the taskbar placement and
// hosts the preview and flyout windows; WhatBar only supplies the content.
public partial class App : WidgetHostApplication
{
    private StandaloneSetupWindow? _standalone;

    public App()
    {
        InitializeComponent();
    }

    protected override IWidgetPlugin CreatePlugin() => new MainPlugin();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        StandaloneDiagnostics.Log("OnLaunched");
        // A normal Start-menu launch is not a widget-host launch. Show the
        // WhatBar status/setup surface and never touch the notification or
        // bridge lifecycle in this mode.
        if (!IsWidBarHostLaunch())
        {
            ShowStandalone();
            return;
        }
        StandaloneDiagnostics.Log("WidBar host launch");

#if WHATBAR_M3E3_PROBE
        // The M3E3 recording sink never touches the native notification
        // platform. Run the real WidBar host path only.
        base.OnLaunched(args);
        return;
#else
        if (!NotificationFeatureGate.Enabled)
        {
            base.OnLaunched(args);
            return;
        }

        // Register before reading activation args so the Windows App SDK can
        // report a notification click instead of an ordinary launch.
        _ = NativeNotificationRouter.TryRegister(out _);

        if (NativeNotificationRouter.TryReadColdActivation(out var activation))
        {
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            _ = Task.Run(async () =>
            {
                try
                {
                    await NavigateColdAsync(activation).ConfigureAwait(false);
                }
                finally
                {
                    dispatcher?.TryEnqueue(() => Application.Current.Exit());
                }
            });
            return;
        }

        base.OnLaunched(args);
#endif
    }

    private void ShowStandalone()
    {
        try
        {
            StandaloneDiagnostics.Log("ShowStandalone start");
            _standalone = new StandaloneSetupWindow();
            StandaloneDiagnostics.Log("ShowStandalone window created");
            _standalone.Closed += (_, _) =>
            {
                _standalone = null;
                Application.Current.Exit();
            };
            _standalone.Activate();
            _standalone.BeginRefresh();
            StandaloneDiagnostics.Log("ShowStandalone activated");
        }
        catch (Exception error)
        {
            StandaloneDiagnostics.Log("ShowStandalone failed: " + error.GetType().Name);
            Application.Current.Exit();
        }
    }

    /// <summary>
    /// A toast clicked while the widget process is not running gets one bounded
    /// snapshot read and the same exact-chat navigation boundary. It never
    /// requests message-toast ownership and exits even when the target is no
    /// longer authorized.
    /// </summary>
    private static async Task NavigateColdAsync(ToastActivation activation)
    {
        await using var source = new ZapFastSummarySource();
        source.Start();
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (DateTime.UtcNow < deadline)
        {
            var target = ToastNavigationPolicy.Resolve(
                source.Current,
                activation.AccountId,
                activation.ChatId);
            if (target is not null)
            {
                await source
                    .OpenChatAsync(target.AccountId, target.ChatId, target.Generation)
                    .ConfigureAwait(false);
                return;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }
    }
}
