using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using WhatBar.Core.Data;

namespace WhatBar.Widget.Notifications;

/// <summary>
/// The packaged Windows App SDK sink. It preserves the package/AppUserModelID
/// identity from the MSIX manifest and uses tag/group replacement so one chat
/// has one current toast. <c>Show</c> only submits the request; it never claims
/// that Windows displayed it.
/// </summary>
public sealed class WindowsAppNotificationSink : IMessageToastSink
{
    private readonly DispatcherQueue? _dispatcher;
    private string? _failure;

    public WindowsAppNotificationSink(DispatcherQueue? dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public bool IsReady
    {
        get
        {
            if (_failure is not null)
            {
                return false;
            }

            try
            {
                return AppNotificationManager.Default.Setting
                    == AppNotificationSetting.Enabled;
            }
            catch (Exception exception)
            {
                _failure = exception.Message;
                return false;
            }
        }
    }

    public string? UnavailableReason
    {
        get
        {
            if (_failure is not null)
            {
                return _failure;
            }

            try
            {
                return AppNotificationManager.Default.Setting switch
                {
                    AppNotificationSetting.Enabled => null,
                    AppNotificationSetting.DisabledForUser =>
                        "Windows notifications are disabled for this user.",
                    AppNotificationSetting.DisabledForApplication =>
                        "Windows notifications are disabled for this app.",
                    AppNotificationSetting.DisabledByGroupPolicy =>
                        "Windows notifications are blocked by group policy.",
                    AppNotificationSetting.DisabledByManifest =>
                        "The package manifest disables app notifications.",
                    AppNotificationSetting.Unsupported =>
                        "App notifications are unsupported on this system.",
                    _ => "Windows notifications are unavailable.",
                };
            }
            catch (Exception exception)
            {
                return exception.Message;
            }
        }
    }

    public bool Show(MessageToast toast)
    {
        if (!IsReady)
        {
            return false;
        }

        return RunOnDispatcher(() =>
        {
            try
            {
                var builder = new AppNotificationBuilder()
                    .AddArgument("instance", toast.InstanceId)
                    .AddArgument("account", toast.AccountId)
                    .AddArgument("chat", toast.ChatId)
                    .AddText(toast.Title)
                    .AddText(toast.Body)
                    .SetTag(toast.Tag)
                    .SetGroup(toast.Group)
                    .SetTimeStamp(toast.Timestamp);
                if (toast.Silent)
                {
                    // S-016 off: the native request asks the system to mute
                    // audio. WhatBar never plays a sound of its own.
                    builder.MuteAudio();
                }

                AppNotificationManager.Default.Show(builder.BuildNotification());
                return true;
            }
            catch (Exception exception)
            {
                _failure = exception.Message;
                return false;
            }
        });
    }

    public async Task RemoveAsync(
        string tag,
        string group,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await AppNotificationManager.Default
                .RemoveByTagAndGroupAsync(tag, group)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _failure = exception.Message;
        }
    }

    public async Task RemoveGroupAsync(
        string group,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await AppNotificationManager.Default
                .RemoveByGroupAsync(group)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            _failure = exception.Message;
        }
    }

    /// <summary>
    /// AppNotificationManager is normally agile, but marshalling to the widget
    /// UI thread is cheap and avoids holding a platform call on the bridge
    /// pump. The wait is strictly bounded; a busy or gone UI thread fails the
    /// toast and therefore revokes ownership.
    /// </summary>
    private bool RunOnDispatcher(Func<bool> action)
    {
        if (_dispatcher is null || _dispatcher.HasThreadAccess)
        {
            return action();
        }

        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcher.TryEnqueue(() =>
            {
                try
                {
                    if (_failure is not null)
                    {
                        completion.TrySetResult(false);
                        return;
                    }

                    completion.TrySetResult(action());
                }
                catch (Exception exception)
                {
                    _failure = exception.Message;
                    completion.TrySetResult(false);
                }
            }))
        {
            return false;
        }

        if (!completion.Task.Wait(TimeSpan.FromSeconds(1)))
        {
            _failure = "The widget UI thread did not process the toast request in time.";
            return false;
        }

        return completion.Task.Result;
    }
}
