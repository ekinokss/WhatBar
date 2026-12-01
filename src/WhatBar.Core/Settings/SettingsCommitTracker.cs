namespace WhatBar.Core.Settings;

/// <summary>
/// Distinguishes a host draft from a committed settings callback using the
/// documented WidBar lifecycle: <c>IWidgetContext.SettingsJson</c> changes only
/// when the host applies committed settings, while an ordinary draft still
/// carries the previous committed JSON (and Cancel restores that JSON).
/// </summary>
public sealed class SettingsCommitTracker
{
    public SettingsCommitTracker(string? committedJson)
    {
        Committed = WhatBarSettings.FromJson(committedJson);
    }

    public WhatBarSettings Committed { get; private set; }

    public SettingsCommitObservation Observe(
        string draftJson,
        string? hostCommittedJson)
    {
        var draft = WhatBarSettings.FromJson(draftJson);
        var hostCommitted = WhatBarSettings.FromJson(hostCommittedJson);
        if (draft != hostCommitted)
        {
            return new(
                false,
                draft,
                false,
                Committed.EnableDiagnosticLogging);
        }

        var previous = Committed;
        Committed = hostCommitted;
        return new(
            true,
            draft,
            previous.EnableDiagnosticLogging != hostCommitted.EnableDiagnosticLogging,
            hostCommitted.EnableDiagnosticLogging);
    }
}

public sealed record SettingsCommitObservation(
    bool IsCommitted,
    WhatBarSettings Settings,
    bool DiagnosticsChanged,
    bool DiagnosticsEnabled);
