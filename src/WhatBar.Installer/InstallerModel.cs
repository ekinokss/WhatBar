namespace WhatBar.Installer;

/// <summary>How a discovered backend is installed.</summary>
public enum ZapFastKind
{
    None,
    OfficialMsi,
    Portable,
    Compatibility,
    UnverifiedMsi,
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
    string? UninstallString,
    string? Publisher,
    bool WindowsInstaller,
    string Source);

public sealed record MsiProductInfo(
    string ProductName,
    string Publisher,
    string Version,
    string InstallLocation);

public sealed record MsixIdentity(
    string Name,
    string Publisher,
    string Version,
    string Architecture);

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
    string? Publisher,
    bool Running,
    string? PortableExecutablePath = null,
    string? PayloadTreeHash = null,
    string? Identity = null);

public sealed record ZapFastInventory(
    IReadOnlyList<ZapFastInstallation> Official,
    IReadOnlyList<ZapFastInstallation> Compatibility,
    IReadOnlyList<ZapFastInstallation> Portable,
    IReadOnlyList<ZapFastInstallation> Unverified,
    IReadOnlyList<ProcessInfo> RunningProcesses)
{
    public int InstalledCount => Official.Count + Compatibility.Count + Portable.Count + Unverified.Count;
    public bool Running => RunningProcesses.Count > 0;
}

public sealed record WidBarState(bool Installed, Version? Version, string? PackageName);

public sealed record WhatBarState(
    bool Installed,
    Version? Version,
    string? PackageFullName,
    string? Publisher);

public sealed record JournalState(
    int Schema,
    string Status,
    string StartedUtc,
    string OperationId,
    string Operation,
    IReadOnlyList<string> CompletedActions,
    bool Unsupported,
    bool Corrupt,
    bool CanResume)
{
    public bool Interrupted => Status is "in_progress" or "failed" or "recovery_required";
}

public enum PlanActionKind
{
    Block,
    OpenWidBarStore,
    InstallWhatBar,
    UpdateWhatBar,
    InstallZapFast,
    UpdateZapFast,
    ReplaceOfficialZapFast,
    InstallUpdater,
    UpdateUpdater,
    RemoveUpdater,
    InstallSetup,
    UpdateSetup,
    RemoveSetup,
    RemoveOfficialStartup,
    WriteStartup,
    RemoveStartup,
    RetainStartup,
    PreserveData,
    UninstallWhatBar,
    UninstallZapFast,
    ResumeJournal,
    ClearJournal,
    Report,
    NoOp,
}

public sealed record PlanAction(
    string Id,
    PlanActionKind Kind,
    string Description,
    bool Mutates,
    string? Target = null,
    string? Identity = null);

public sealed record InstallPlan(
    bool CanApply,
    IReadOnlyList<PlanAction> Actions,
    IReadOnlyList<string> Blockers,
    string StateFingerprint,
    string Operation,
    string? RecoveryJournalFingerprint = null);

public sealed record InstallRequest
{
    public string? WhatBarMsixPath { get; init; }
    public string? ZapFastSourceDirectory { get; init; }
    public string? ExpectedZapFastVersion { get; init; }
    public string? ExpectedMsixPublisher { get; init; } = "CN=WhatBar-Dev";
    public string? RecoveryPlanPath { get; init; }
    public string? UpdaterSourcePath { get; init; }
    public bool RequireUpdater { get; init; }
    public string? SetupSourcePath { get; init; }
    public bool RequireSetup { get; init; }
    public Version? ExpectedInstalledZapFastVersion { get; init; }
    public int? ExpectedInstalledCompatibilityRevision { get; init; }
    public Version? ExpectedWidgetVersion { get; init; }
    public bool VerifyAdmissionSnapshot { get; init; }
    public bool Apply { get; init; }
    public bool ReplaceOfficial { get; init; }
    public bool NoStartup { get; init; }
    public bool ZapFastOnly { get; init; }
    public bool Uninstall { get; init; }
    public bool UninstallWhatBar { get; init; }
    public bool UninstallZapFast { get; init; }
    public bool RecoverResume { get; init; }
    public bool RecoverClear { get; init; }
    public bool ConfirmJournalClear { get; init; }
    public bool Recover { get; init; }
}

public sealed record DetectedState(
    WidBarState WidBar,
    WhatBarState WhatBar,
    ZapFastInventory ZapFast,
    IReadOnlyList<StartupEntry> RunEntries,
    IReadOnlyList<StartupShortcut> StartupShortcuts,
    JournalState? Journal,
    IReadOnlyList<string> ProfileDirectories,
    string Fingerprint,
    string? JournalText = null);
