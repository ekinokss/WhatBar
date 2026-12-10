using WhatBar.Installer;
using System.Security.Cryptography;
using System.Security.Principal;

var environment = new WindowsInstallerEnvironment();
CommandOptions options;
try
{
    options = CommandOptions.Parse(args);
}
catch (ArgumentException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
if (options.ShowHelp)
{
    PrintHelp();
    return 0;
}

if (options.Command is "repair-state")
{
    return RepairState(environment);
}

if (options.Command is "status")
{
    try
    {
        PrintStatus(environment);
        return 0;
    }
    catch (InstallerStateAccessException error)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
}

if (options.Command is "update")
{
    return await RunUpdateAsync(environment, options);
}

var request = new InstallRequest
{
    WhatBarMsixPath = options.WhatBarMsix,
    ZapFastSourceDirectory = options.ZapFastDirectory,
    ExpectedZapFastVersion = options.ZapFastVersion,
    ExpectedMsixPublisher = options.ExpectedMsixPublisher,
    RecoveryPlanPath = options.RecoveryPlan,
    UpdaterSourcePath = options.UpdaterSource ?? DefaultUpdaterSource(),
    RequireUpdater = options.Command is "install" or "install-zapfast" or "backend",
    SetupSourcePath = options.SetupSource,
    Apply = options.Apply,
    ReplaceOfficial = options.ReplaceOfficial,
    NoStartup = options.NoStartup,
    Uninstall = options.Command is "uninstall",
    UninstallWhatBar = options.UninstallWhatBar,
    UninstallZapFast = options.UninstallZapFast,
    RecoverResume = options.RecoverResume,
    RecoverClear = options.RecoverClear,
    ConfirmJournalClear = options.ConfirmJournalClear,
    Recover = options.Command is "recover",
    ZapFastOnly = options.ZapFastOnly,
};
if (options.Command is "plan")
{
    request = request with { Apply = false };
}

using var signal = options.StateFile is null && options.CancelFile is null
    ? null
    : new SetupOperationSignal(options.StateFile, options.CancelFile, options.Command);
signal?.Write("checking", null);
try
{
    var planner = new InstallerPlanner(environment);
    var plan = planner.Plan(request);
    Console.WriteLine(request.Uninstall
        ? "Uninstall plan:"
        : request.ZapFastOnly
            ? "Backend install plan:"
            : "Install plan:");
    foreach (var action in plan.Actions)
    {
        Console.WriteLine($"  [{(action.Mutates ? "change" : "info")}] {action.Description}");
    }
    if (plan.Blockers.Count > 0)
    {
        Console.WriteLine("Blockers:");
        foreach (var blocker in plan.Blockers)
        {
            Console.WriteLine("  - " + blocker);
        }
    }
    if (!request.Apply)
    {
        Console.WriteLine("Dry run: no changes made. Pass --apply to execute this plan.");
        signal?.Write(plan.CanApply ? "planned" : "blocked", null);
        return plan.CanApply ? 0 : 1;
    }

    var executor = new InstallerExecutor(environment);
    var ok = executor.Execute(plan, request, signal);
    signal?.Write(
        ok ? "completed" : "failed",
        ok ? null : "The operation did not complete. Review the journal and activity log.");
    return ok ? 0 : 1;
}
catch (SetupCancelledException error)
{
    signal?.Write("cancelled", error.Message);
    Console.WriteLine("Cancelled: " + error.Message);
    return 3;
}
catch (OperationCanceledException)
{
    signal?.Write("cancelled", "Cancelled before the backend was changed.");
    Console.WriteLine("Cancelled before the backend was changed.");
    return 3;
}
catch (InstallerStateAccessException error)
{
    signal?.Write("failed", error.Message);
    Console.Error.WriteLine(error.Message);
    return 2;
}
catch (Exception error)
{
    signal?.Write("failed", error.Message);
    Console.Error.WriteLine(error.Message);
    return 1;
}

static int RepairState(WindowsInstallerEnvironment environment)
{
    using var identity = WindowsIdentity.GetCurrent();
    var principal = new WindowsPrincipal(identity);
    if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
    {
        Console.Error.WriteLine(
            "The repair-state command must run once from an elevated prompt. " +
            "It changes only the installer state directory ACL and preserves the journal and recovery data.");
        return 2;
    }
    var path = InstallerPaths.InstallerStateDirectory(environment.LocalAppData);
    var journal = InstallerPaths.JournalPath(environment.LocalAppData);
    string? beforeHash = null;
    if (File.Exists(journal))
    {
        beforeHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(journal)));
    }
    Console.WriteLine("Installer state directory: " + path);
    Console.WriteLine("Before: " + InstallerStateAccess.Describe(environment.LocalAppData));
    InstallerStateAccess.Repair(environment.LocalAppData);
    string? afterHash = null;
    if (File.Exists(journal))
    {
        afterHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(journal)));
    }
    Console.WriteLine("After:  " + InstallerStateAccess.Describe(environment.LocalAppData));
    var preserved = string.Equals(beforeHash, afterHash, StringComparison.Ordinal);
    Console.WriteLine($"Journal preserved: {preserved}");
    Console.WriteLine("Recovery data was not modified.");
    return preserved ? 0 : 1;
}

static void PrintStatus(IInstallerEnvironment environment)
{
    var state = new InstallationDetector(environment).Detect();
    Console.WriteLine($"WidBar: {(state.WidBar.Installed ? state.WidBar.Version?.ToString() ?? "installed" : "not installed")}{(state.WidBar.PackageName is null ? string.Empty : $" ({state.WidBar.PackageName})")}");
    Console.WriteLine($"WhatBar: {(state.WhatBar.Installed ? state.WhatBar.Version?.ToString() ?? "installed" : "not installed")}");
    Console.WriteLine($"ZapFast installations: {state.ZapFast.InstalledCount}");
    foreach (var installation in state.ZapFast.Official
                 .Concat(state.ZapFast.Compatibility)
                 .Concat(state.ZapFast.Portable)
                 .Concat(state.ZapFast.Unverified))
    {
        Console.WriteLine($"  [{installation.Kind}] {installation.Version?.ToString() ?? "unknown"} {installation.ExecutablePath}");
        if (!string.IsNullOrWhiteSpace(installation.ProductCode))
        {
            Console.WriteLine($"    product code: {installation.ProductCode}");
        }
        if (!string.IsNullOrWhiteSpace(installation.PayloadTreeHash))
        {
            Console.WriteLine($"    payload tree: {installation.PayloadTreeHash}");
        }
    }
    Console.WriteLine($"ZapFast running: {state.ZapFast.Running}");
    foreach (var profile in state.ProfileDirectories)
    {
        Console.WriteLine($"Existing profile: {profile}");
    }
    foreach (var entry in state.RunEntries.Where(StartupInventory.TargetsZapFast))
    {
        Console.WriteLine($"Startup [{entry.Source}] {entry.Name} = {entry.Command}");
    }
    foreach (var shortcut in state.StartupShortcuts.Where(StartupInventory.TargetsZapFast))
    {
        Console.WriteLine($"Startup [shortcut] {shortcut.Name} -> {shortcut.TargetPath} {shortcut.Arguments}");
    }
    if (state.Journal is not null)
    {
        Console.WriteLine($"Installer journal: schema {state.Journal.Schema}, {state.Journal.Status}, operation {state.Journal.Operation} ({state.Journal.OperationId}), resumable {state.Journal.CanResume}");
    }
}

static string? DefaultUpdaterSource()
{
    var process = Environment.ProcessPath;
    return process is not null
        && Path.GetFileName(process).Equals("WhatBar-Installer.exe", StringComparison.OrdinalIgnoreCase)
        && File.Exists(process)
        ? process
        : null;
}

static void PrintHelp()
{
    Console.WriteLine("""
        WhatBar installer foundation (dry-run by default)

        Usage:
          WhatBar.Installer status
          WhatBar.Installer plan    [options]
          WhatBar.Installer install [options] [--apply]
          WhatBar.Installer install-zapfast [options] [--apply]
          WhatBar.Installer uninstall [--whatbar] [--zapfast] [--apply]
          WhatBar.Installer recover --resume|--clear [--confirm-clear] [--apply]
          WhatBar.Installer repair-state
          WhatBar.Installer update --tag backend-vX.Y.Z [--verify-only] [--backup-dir PATH] [--yes]

        Options:
          --whatbar-msix PATH          WhatBar MSIX to install or update; its
                                       identity and publisher are validated
          --expected-publisher TEXT    Expected MSIX publisher
                                       (default: CN=WhatBar-Dev)
          --zapfast-dir PATH           Compatible ZapFast program directory
          --zapfast-version VERSION    Expected compatible backend version
          --zapfast-only               Manage only the compatible ZapFast
                                       backend; do not require WhatBar or WidBar
          --recovery-plan PATH         Verified archive/key backup plan required
                                       before changing an existing profile
          --replace-official           Explicitly replace an existing official
                                       ZapFast with the compatible backend
          --no-startup                 Do not create a WhatBar startup entry
          --confirm-clear              Confirm discarding an interrupted journal;
                                       clearing does not restore or roll back
          --tag TAG                    Approved WhatBar backend release tag for update
          --updater-source PATH        Next WhatBar-Installer.exe to install as
                                       part of the journaled operation
          --release-base-url URL       Release host; production is restricted to
                                       the official WhatBar repository
          --api-base-url URL           GitHub API base; production is restricted
                                       to the official WhatBar API
          --yes                        Skip the interactive update confirmation
          --verify-only                Verify the release metadata, asset digest,
                                       embedded Sigstore attestation and payload
                                       without changing the installation
          --apply                      Execute the plan; without it only prints
          --help                       This help

        The backend is unsigned and is installed separately from the Microsoft
        Store widget. The installer never starts ZapFast, never force-closes a
        running client, never exports credentials and never deletes, moves or
        restores an account, session, archive or settings database.

        repair-state is a one-time elevated ACL repair for installer state
        directories created by older elevated setups. It does not touch the
        WhatsApp profile or the recovery backup.
        """);
#if WHATBAR_QUALIFICATION
    Console.WriteLine("          --qualification              Allow a loopback fixture release host (qualification build only)");
#endif
}

static async Task<int> RunUpdateAsync(WindowsInstallerEnvironment environment, CommandOptions options)
{
    if (string.IsNullOrWhiteSpace(options.UpdateTag))
    {
        Console.Error.WriteLine("The update command needs --tag backend-vX.Y.Z.");
        return 2;
    }
    using var signal = options.StateFile is null && options.CancelFile is null
        ? null
        : new SetupOperationSignal(options.StateFile, options.CancelFile, "update");
    signal?.Write("checking", null);
    var qualification = false;
#if WHATBAR_QUALIFICATION
    qualification = options.Qualification
        || string.Equals(Environment.GetEnvironmentVariable("WHATBAR_QUALIFICATION"), "1", StringComparison.Ordinal);
#endif
    if (qualification && !BackendUpdateService.QualificationAllowed)
    {
        Console.Error.WriteLine("Qualification release hosts are not available in this build.");
        return 2;
    }
    var temporary = Path.Combine(Path.GetTempPath(), "whatbar-update-" + Guid.NewGuid().ToString("N"));
    RecoveryBackupService.Result? recovery = null;
    try
    {
        InstallerStateAccess.EnsureAccessible(environment.LocalAppData);
        var repositoryBase = BackendUpdateService.NormalizeRepositoryBase(options.ReleaseBaseUrl, qualification);
        var apiBase = BackendUpdateService.NormalizeApiBase(options.ApiBaseUrl, qualification);
        var context = new BackendUpdateService.InstallContext(repositoryBase, apiBase, qualification);
        var state = new InstallationDetector(environment).Detect();
        var buildPath = Path.Combine(
            InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData), "whatbar-build.json");
        var installedVersion = BackendUpdateService.ReadInstalledVersionFrom(buildPath);
        var installedRevision = BackendUpdateService.ReadInstalledRevisionFrom(buildPath);
        if (File.Exists(buildPath) && installedVersion is null)
        {
            throw new InvalidOperationException(
                "The installed backend build record is unreadable; refusing an update that cannot compare versions.");
        }
        if (File.Exists(buildPath) && installedRevision < 1)
        {
            // Compatibility releases before revision metadata existed are
            // revision 1; the same-version comparison still prevents a repeat.
            installedRevision = 1;
        }
        Console.WriteLine($"Checking approved WhatBar release {options.UpdateTag}...");
        var release = await BackendUpdateService.GetReleaseAsync(
            options.UpdateTag, state.WhatBar.Version, installedVersion, installedRevision,
            repositoryBase, apiBase, qualification, signal?.Token ?? CancellationToken.None);
        Console.WriteLine($"Available: ZapFast {release.UpstreamVersion}, compatibility revision {release.CompatibilityRevision}, {release.Channel}.");
        Console.WriteLine(release.ReleaseUrl);
        if (state.ProfileDirectories.Count > 0)
        {
            Console.WriteLine("The updater will back up the ZapFast archive, session databases and Windows Credential Manager archive key before replacement.");
        }
        if (state.ZapFast.Running)
        {
            Console.WriteLine("ZapFast must be closed before replacement. The installer never force-closes it.");
        }
        if (!options.Yes && !options.VerifyOnly)
        {
            Console.Write("Download, verify and install this compatible backend update? [y/N] ");
            var answer = Console.ReadLine();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Update cancelled.");
                return 1;
            }
        }
        Console.WriteLine("Downloading and verifying the exact release asset...");
        signal?.Write("downloading", null);
        var reported = -5;
        var progress = new Progress<double>(value =>
        {
            var percent = (int)Math.Round(value * 100);
            if (percent >= reported + 5 || (percent == 100 && reported < 100))
            {
                reported = percent;
                Console.WriteLine($"  downloaded {percent}%");
            }
        });
        var zip = await BackendUpdateService.DownloadAsync(
            release, context, temporary, progress, signal?.Token ?? CancellationToken.None);
        signal?.ThrowIfCancellationRequested();
        signal?.Write("verifying", null);
        var extracted = Path.Combine(temporary, "extracted");
        BackendUpdateService.ExtractSafely(zip, extracted);
        var payloads = Directory.GetDirectories(extracted, "ZapFast-*-whatbar-compat", SearchOption.TopDirectoryOnly);
        if (payloads.Length != 1)
        {
            throw new InvalidOperationException("The release ZIP must contain exactly one backend payload directory.");
        }
        var payload = payloads[0];
        var updaterSource = options.UpdaterSource;
        if (string.IsNullOrWhiteSpace(updaterSource))
        {
            updaterSource = Path.Combine(extracted, "WhatBar-Installer.exe");
        }
        if (!File.Exists(updaterSource))
        {
            throw new InvalidOperationException("The release ZIP does not contain the next update helper.");
        }
        var setupCandidate = Path.Combine(extracted, "WhatBar-Backend-Setup.exe");
        var setupSource = options.SetupSource;
        if (!string.IsNullOrWhiteSpace(setupSource) && !File.Exists(setupSource))
        {
            throw new InvalidOperationException("The supplied consumer setup app was not found: " + setupSource);
        }
        setupSource ??= File.Exists(setupCandidate) ? setupCandidate : null;
        if (options.VerifyOnly)
        {
            var payloadIdentity = PayloadIdentityValidator.Validate(
                environment, payload, Version.Parse(release.UpstreamVersion), out var payloadError);
            if (payloadIdentity is null)
            {
                throw new InvalidOperationException("The release payload is not valid: " + payloadError);
            }
            Console.WriteLine($"Release {release.Tag} verified: metadata, attached channel record and asset digest match.");
            Console.WriteLine($"  payload: ZapFast {payloadIdentity.Version}, manifest {payloadIdentity.ManifestSha256}");
            Console.WriteLine($"  helper: {environment.GetFileSha256(updaterSource)}");
            Console.WriteLine("  embedded Sigstore attestation verification passed.");
            Console.WriteLine("Verify-only: no files were changed.");
            signal?.Write("verified", "Release metadata, digest, attestation and payload verified.");
            return 0;
        }
        if (state.ZapFast.Running)
        {
            if (!BackendUpdateService.WaitForZapFastExit(
                    environment, TimeSpan.FromMinutes(10), out var waitError))
            {
                Console.Error.WriteLine(waitError);
                return 1;
            }
            state = new InstallationDetector(environment).Detect();
        }
        signal?.ThrowIfCancellationRequested();
        signal?.Write("recovery", null);
        if (state.ProfileDirectories.Count > 0)
        {
            recovery = BackendUpdateService.PrepareRecovery(
                environment,
                state.ProfileDirectories,
                release.Tag,
                DateTimeOffset.UtcNow,
                options.Yes ? "--yes" : "interactive confirmation");
            Console.WriteLine($"Recovery backup created at {recovery.BackupDirectory}.");
        }
        signal?.ThrowIfCancellationRequested();
        signal?.Write("ready", null);

        // Refresh the installed backend revision and widget identity at the
        // last possible moment, then re-read the active release. The executor
        // repeats the same admission check under the installer lock.
        var finalState = new InstallationDetector(environment).Detect();
        var finalInstalledVersion = BackendUpdateService.ReadInstalledVersionFrom(buildPath);
        var finalInstalledRevision = BackendUpdateService.ReadInstalledRevisionFrom(buildPath);
        if (File.Exists(buildPath) && finalInstalledRevision < 1)
        {
            finalInstalledRevision = 1;
        }
        var revalidated = await BackendUpdateService.GetReleaseAsync(
            options.UpdateTag, finalState.WhatBar.Version, finalInstalledVersion, finalInstalledRevision,
            repositoryBase, apiBase, qualification, signal?.Token ?? CancellationToken.None);
        if (revalidated.Status != "active"
            || revalidated.Tag != release.Tag
            || revalidated.AssetSha256 != release.AssetSha256
            || revalidated.AssetSize != release.AssetSize)
        {
            throw new InvalidOperationException(
                "The release changed or was withdrawn after download; refusing to install it.");
        }

        if (!BackendUpdateService.Apply(
                environment, payload, release.UpstreamVersion,
                recovery?.PlanPath, updaterSource, setupSource,
                finalInstalledVersion,
                File.Exists(buildPath) ? finalInstalledRevision : null,
                finalState.WhatBar.Version,
                options.ReplaceOfficial,
                out var message,
                signal))
        {
            signal?.Write("failed", message);
            Console.Error.WriteLine(message);
            return 1;
        }
        Console.WriteLine(message);
        var restarted = BackendUpdateService.Restart(environment, out var restart);
        Console.WriteLine(restart);
        signal?.Write("completed", restart);
        return restarted ? 0 : 4;
    }
    catch (SetupCancelledException error)
    {
        var detail = recovery is null
            ? error.Message
            : error.Message + " A recovery backup was created at " + recovery.BackupDirectory + ".";
        signal?.Write("cancelled", detail);
        Console.WriteLine("Cancelled: " + detail);
        return 3;
    }
    catch (OperationCanceledException)
    {
        var detail = recovery is null
            ? "Cancelled before the backend installation mutation started."
            : "Cancelled before the backend installation mutation started. A recovery backup was created at "
                + recovery.BackupDirectory + ".";
        signal?.Write("cancelled", detail);
        Console.WriteLine("Cancelled: " + detail);
        return 3;
    }
    catch (Exception error)
    {
        signal?.Write("failed", error.Message);
        Console.Error.WriteLine("Update failed: " + error.Message);
        Console.Error.WriteLine("If a journaled operation was interrupted, run: WhatBar-Installer.exe recover --resume");
        return 1;
    }
    finally
    {
        PreserveOrDeleteTemporary(environment, temporary);
    }
}

static void PreserveOrDeleteTemporary(IInstallerEnvironment environment, string temporary)
{
    if (!Directory.Exists(temporary))
    {
        return;
    }
    InstallJournal.Record? journal;
    try
    {
        journal = InstallJournal.Read(environment);
    }
    catch (InstallerStateAccessException)
    {
        journal = null;
    }
    if (journal is { Status: not "completed" })
    {
        Console.WriteLine("Preserved the update payload and recovery plan because the journal is unfinished:");
        Console.WriteLine("  " + temporary);
        if (journal.Components.RecoveryPlanPath is { } plan)
        {
            Console.WriteLine("  " + plan);
        }
        return;
    }
    try
    {
        Directory.Delete(temporary, recursive: true);
    }
    catch (Exception error)
    {
        Console.WriteLine("Could not remove the completed update workspace: " + error.Message);
        Console.WriteLine("  " + temporary);
    }
}

internal sealed record CommandOptions
{
    public string Command { get; private init; } = "plan";
    public bool ShowHelp { get; private init; }
    public bool Apply { get; private init; }
    public bool ReplaceOfficial { get; private init; }
    public bool NoStartup { get; private init; }
    public bool ZapFastOnly { get; private init; }
    public bool UninstallWhatBar { get; private init; }
    public bool UninstallZapFast { get; private init; }
    public bool RecoverResume { get; private init; }
    public bool RecoverClear { get; private init; }
    public bool ConfirmJournalClear { get; private init; }
    public string? WhatBarMsix { get; private init; }
    public string? ZapFastDirectory { get; private init; }
    public string? ZapFastVersion { get; private init; }
    public string? ExpectedMsixPublisher { get; private init; } = "CN=WhatBar-Dev";
    public string? RecoveryPlan { get; private init; }
    public string? UpdateTag { get; private init; }
    public string? BackupDirectory { get; private init; }
    public string? UpdaterSource { get; private init; }
    public string ReleaseBaseUrl { get; private init; } = BackendUpdateService.OfficialRepositoryBase;
    public string ApiBaseUrl { get; private init; } = BackendUpdateService.OfficialApiBase;
    public bool Qualification { get; private init; }
    public bool Yes { get; private init; }
    public bool VerifyOnly { get; private init; }
    public string? StateFile { get; private init; }
    public string? CancelFile { get; private init; }
    public string? SetupSource { get; private init; }

    public static CommandOptions Parse(string[] args)
    {
        var command = args.FirstOrDefault(argument => !argument.StartsWith('-')) ?? "plan";
        var options = new CommandOptions
        {
            Command = command,
            ZapFastOnly = command is "install-zapfast" or "backend",
        };
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument)
            {
                case "--help" or "-h":
                    options = options with { ShowHelp = true };
                    break;
                case "--apply":
                    options = options with { Apply = true };
                    break;
                case "--replace-official":
                    options = options with { ReplaceOfficial = true };
                    break;
                case "--no-startup":
                    options = options with { NoStartup = true };
                    break;
                case "--zapfast-only":
                    options = options with { ZapFastOnly = true };
                    break;
                case "--whatbar":
                    options = options with { UninstallWhatBar = true };
                    break;
                case "--zapfast":
                    options = options with { UninstallZapFast = true };
                    break;
                case "--resume":
                    options = options with { RecoverResume = true };
                    break;
                case "--clear":
                    options = options with { RecoverClear = true };
                    break;
                case "--confirm-clear":
                    options = options with { ConfirmJournalClear = true };
                    break;
                case "--whatbar-msix":
                    options = options with { WhatBarMsix = Next(args, ref index, argument) };
                    break;
                case "--zapfast-dir":
                    options = options with { ZapFastDirectory = Next(args, ref index, argument) };
                    break;
                case "--zapfast-version":
                    options = options with { ZapFastVersion = Next(args, ref index, argument) };
                    break;
                case "--expected-publisher":
                    options = options with { ExpectedMsixPublisher = Next(args, ref index, argument) };
                    break;
                case "--recovery-plan":
                    options = options with { RecoveryPlan = Next(args, ref index, argument) };
                    break;
                case "--tag":
                    options = options with { UpdateTag = Next(args, ref index, argument) };
                    break;
                case "--backup-dir":
                    options = options with { BackupDirectory = Next(args, ref index, argument) };
                    break;
                case "--release-base-url":
                    options = options with { ReleaseBaseUrl = Next(args, ref index, argument) };
                    break;
                case "--api-base-url":
                    options = options with { ApiBaseUrl = Next(args, ref index, argument) };
                    break;
                case "--updater-source":
                    options = options with { UpdaterSource = Next(args, ref index, argument) };
                    break;
#if WHATBAR_QUALIFICATION
                case "--qualification":
                    options = options with { Qualification = true };
                    break;
#endif
                case "--yes":
                    options = options with { Yes = true };
                    break;
                case "--verify-only":
                    options = options with { VerifyOnly = true };
                    break;
                case "--state-file":
                    options = options with { StateFile = Next(args, ref index, argument) };
                    break;
                case "--cancel-file":
                    options = options with { CancelFile = Next(args, ref index, argument) };
                    break;
                case "--setup-source":
                    options = options with { SetupSource = Next(args, ref index, argument) };
                    break;
                default:
                    if (argument.StartsWith('-')) throw new ArgumentException($"Unknown option: {argument}");
                    break;
            }
        }
        return options;
    }

    private static string Next(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length) throw new ArgumentException($"Missing value for {option}");
        return args[++index];
    }
}
