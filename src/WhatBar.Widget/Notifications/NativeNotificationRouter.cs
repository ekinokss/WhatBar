using Microsoft.Windows.AppNotifications;
using WhatBar.Core.Data;

namespace WhatBar.Widget.Notifications;

/// <summary>A toast activation identifies a conversation, never a message body.</summary>
public sealed record ToastActivation(string InstanceId, string AccountId, string ChatId);

/// <summary>
/// One process-wide bridge between the Windows App SDK notification singleton
/// and the plugin instance that created a toast. Registration is required for
/// click delivery; if it fails, the presenter is unavailable and WhatBar never
/// asks ZapFast for message-toast ownership.
/// </summary>
public static class NativeNotificationRouter
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, Action<ToastActivation>> Handlers =
        new(StringComparer.Ordinal);

    private static bool _registered;
    private static string? _failure;

    public static bool TryRegister(out string? error)
    {
        lock (Gate)
        {
            if (_registered)
            {
                error = null;
                return true;
            }

            if (_failure is not null)
            {
                error = _failure;
                return false;
            }

            try
            {
                AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
                AppNotificationManager.Default.Register();
                _registered = true;
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                try
                {
                    AppNotificationManager.Default.NotificationInvoked -=
                        OnNotificationInvoked;
                }
                catch (Exception)
                {
                }

                _failure = exception.Message;
                error = _failure;
                return false;
            }
        }
    }

    public static bool TryRegisterInstance(
        string instanceId,
        Action<ToastActivation> handler,
        out string? error)
    {
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            error = "The widget instance id is missing.";
            return false;
        }

        if (!TryRegister(out error))
        {
            return false;
        }

        lock (Gate)
        {
            Handlers[instanceId] = handler;
        }

        return true;
    }

    public static void UnregisterInstance(string instanceId)
    {
        lock (Gate)
        {
            Handlers.Remove(instanceId);
        }
    }

    /// <summary>
    /// Parses a notification activation from the process activation args.
    /// Returns false for a normal launch. The caller handles a cold activation
    /// as a one-shot navigation and exits without starting the host.
    /// </summary>
    public static bool TryReadColdActivation(out ToastActivation activation)
    {
        activation = null!;
        try
        {
            var args = Microsoft.Windows.AppLifecycle.AppInstance
                .GetCurrent()
                .GetActivatedEventArgs();
            if (args.Kind != Microsoft.Windows.AppLifecycle.ExtendedActivationKind.AppNotification
                || args.Data is not AppNotificationActivatedEventArgs notification)
            {
                return false;
            }

            var parsed = Parse(notification);
            if (parsed is null)
            {
                return false;
            }

            activation = parsed;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static ToastActivation? Parse(AppNotificationActivatedEventArgs args)
    {
        if (!args.Arguments.TryGetValue("instance", out var instance)
            || !args.Arguments.TryGetValue("account", out var account)
            || !args.Arguments.TryGetValue("chat", out var chat)
            || string.IsNullOrWhiteSpace(instance)
            || string.IsNullOrWhiteSpace(account)
            || string.IsNullOrWhiteSpace(chat))
        {
            return null;
        }

        return new ToastActivation(instance, account, chat);
    }

    private static void OnNotificationInvoked(
        AppNotificationManager sender,
        AppNotificationActivatedEventArgs args)
    {
        var activation = Parse(args);
        if (activation is null)
        {
            return;
        }

        Action<ToastActivation>? handler;
        lock (Gate)
        {
            Handlers.TryGetValue(activation.InstanceId, out handler);
        }

        try
        {
            handler?.Invoke(activation);
        }
        catch (Exception)
        {
            // A broken handler must not crash the notification bridge.
        }
    }
}
