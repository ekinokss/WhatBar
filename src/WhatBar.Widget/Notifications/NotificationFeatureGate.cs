namespace WhatBar.Widget.Notifications;

/// <summary>
/// The separate, default-off development gate for native message toasts. A
/// normal build compiles this false: it does not register notification
/// activation, request message-toast ownership, or show a toast. The
/// disposable M3E2 probe build defines the constant true.
/// </summary>
internal static class NotificationFeatureGate
{
#if WHATBAR_M3E2_PROBE || WHATBAR_M3E3_PROBE
    public static readonly bool Enabled = true;
#else
    public static readonly bool Enabled = false;
#endif
}
