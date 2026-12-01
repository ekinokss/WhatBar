namespace WhatBar.Core.Settings;

/// <summary>
/// Message-toast preferences needed by the notification eligibility policy.
/// They are deliberately separate from <see cref="WhatBarSettings"/> until the
/// notification UI milestone: S-010 defaults on, S-013 defaults off, and S-020
/// active-chat suppression is a contract rule, not a user choice.
/// </summary>
public sealed record MessageNotificationSettings
{
    /// <summary>S-010: message toasts are on by default.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// S-013: a muted chat produces a message toast only when this is on.
    /// Visibility through a pin override does not change this gate.
    /// </summary>
    public bool NotifyMutedChats { get; init; }

    public static MessageNotificationSettings Default => new();
}
