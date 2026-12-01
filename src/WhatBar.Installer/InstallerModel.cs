namespace WhatBar.Installer;

/// <summary>How the compatibility build is installed, if at all.</summary>
public enum ZapFastKind
{
    None,
    OfficialMsi,
    Portable,
    Compatibility,
}

public sealed record PackageInfo(
    string Name,
    string Version,
    string Publisher,
    string InstallLocation,
    bool IsWidBarHost);

public sealed record ProcessInfo(string Name, string? Path);

public sealed record UninstallEntry(
    string DisplayName,
    string DisplayVersion,
    string? InstallLocation,
    string? ProductCode,
    string? UninstallString);

public sealed record StartupEntry(
    string Source,
    string Name,
    string Command,
    string? TargetPath,
    string? Arguments);

public sealed record StartupShortcut(
    string Name,
    string Path,
    string? TargetPath,
    string? Arguments);

public sealed record ZapFastInstallation(
    ZapFastKind Kind,
    Version? Version,
    string? ExecutablePath,
    string? InstallFolder,
    string? ProductCode,
    bool Running,
    string? PortableExecutablePath = null);

public sealed record WidBarState(bool Installed, Version? Version, string? PackageName);

public sealed record WhatBarState(bool Installed, Version? Version, string? PackageFullName, string? Publisher);

public sealed record JournalState(string Status, string StartedUtc, IReadOnlyList<string> CompletedActions)
{
    public bool Interrupted => Status is "in_progress" or "failed";
}

public enum PlanActionKind
{
    Block,
    OpenWidBarStore,
    InstallWhatBar,
    UpdateWhatBar,
    InstallZapFast,
    ReplaceOfficialZapFast,
    RemoveOfficialStartup,
    WriteStartup,
    RemoveStartup,
    PreserveData,
    UninstallWhatBar,
    UninstallZapFast,
    ResumeJournal,
    ClearJournal,
    Report,
    NoOp,
}

public sealed record PlanAction(
    PlanActionKind Kind,
    string Description,
    bool Mutates,
    string? Target = null);

public sealed record InstallPlan(
    bool CanApply,
    IReadOnlyList<PlanAction> Actions,
    IReadOnlyList<string> Blockers);

public sealed record InstallRequest
{
    public string? WhatBarMsixPath { get; init; }
    public string? ZapFastSourceDirectory { get; init; }
    public bool Apply { get; init; }
    public bool ReplaceOfficial { get; init; }
    public bool NoStartup { get; init; }
    public bool Uninstall { get; init; }
    public bool UninstallWhatBar { get; init; }
    public bool UninstallZapFast { get; init; }
    public bool RecoverResume { get; init; }
    public bool RecoverClear { get; init; }
    public bool Recover { get; init; }
}

public sealed record DetectedState(
    WidBarState WidBar,
    WhatBarState WhatBar,
    ZapFastInstallation ZapFast,
    IReadOnlyList<StartupEntry> RunEntries,
    IReadOnlyList<StartupShortcut> StartupShortcuts,
    JournalState? Journal);
