namespace WhatBar.Installer;

/// <summary>
/// Executes a plan only after the user asks for it. Mutations are serialized by
/// a per-user lock, revalidated before destructive actions, and recorded in a
/// versioned journal together with the exact directory transition in progress.
/// </summary>
public sealed class InstallerExecutor(IInstallerEnvironment environment)
{
    private readonly InstallationDetector detector = new(environment);

    public bool Execute(InstallPlan plan, InstallRequest request) =>
        Execute(plan, request, signal: null);

    public bool Execute(InstallPlan plan, InstallRequest request, SetupOperationSignal? signal)
    {
        if (!request.Apply)
        {
            environment.Log("Dry run: no changes made. The proposed actions are listed above.");
            return true;
        }
        if (!plan.CanApply)
        {
            environment.Log("Refusing to apply: the plan has blockers:");
            foreach (var blocker in plan.Blockers)
            {
                environment.Log("  - " + blocker);
            }
            return false;
        }

        var requestBlockers = new List<string>();
        InstallerPolicy.ValidateRequest(request, requestBlockers);
        if (requestBlockers.Count > 0)
        {
            environment.Log("Refusing to apply: the request mixes incompatible operations:");
            foreach (var blocker in requestBlockers)
            {
                environment.Log("  - " + blocker);
            }
            return false;
        }

        IDisposable? lockHandle;
        try
        {
            lockHandle = environment.AcquireInstallerLock();
        }
        catch (InstallerLockUnavailableException error)
        {
            environment.Log("Refusing to apply: " + error.Message);
            return false;
        }

        using (lockHandle)
        {
            signal?.ThrowIfCancellationRequested();
            var isClear = plan.Actions.Count == 1 && plan.Actions[0].Kind == PlanActionKind.ClearJournal;
            var isResume = plan.Actions.Any(action => action.Kind == PlanActionKind.ResumeJournal);

            // A recovery request planned with no journal is a truthful no-op.
            // If a journal appeared after planning, the no-op is stale and must
            // not write, clear or overwrite it.
            if (request.Recover && !isClear && !isResume)
            {
                if (InstallJournal.Read(environment) is not null)
                {
                    environment.Log("Refusing recovery: a journal appeared after the plan was reviewed. Review the current state and try again.");
                    return false;
                }
                environment.Log("No interrupted installation journal was found; nothing to recover.");
                return true;
            }

            InstallJournal.Record? reviewedJournal = null;
            if ((isClear || isResume) && !TryReadReviewedJournal(plan, out reviewedJournal))
            {
                return false;
            }

            if (isClear)
            {
                if (!request.ConfirmJournalClear)
                {
                    environment.Log("Refusing to clear the journal: explicit confirmation is required. Clearing only discards the recovery record; it does not restore or roll back any installation.");
                    return false;
                }
                signal?.ThrowIfCancellationRequested();
                if (request.ZapFastOnly)
                {
                    try
                    {
                        InstallerPolicy.ValidateJournal(reviewedJournal!, backendOnly: true);
                    }
                    catch (InvalidOperationException error)
                    {
                        environment.Log("Refusing to clear the journal: " + error.Message);
                        return false;
                    }
                }
                environment.ClearJournal();
                environment.Log("Discarded the interrupted installation journal. No installation was restored or rolled back.");
                return true;
            }
            if (isResume)
            {
                return Resume(plan, request, reviewedJournal!, signal);
            }
            try
            {
                return Apply(plan, request, signal);
            }
            catch (Exception error)
            {
                environment.Log("Installer failed before the journaled operation could start: " + error.Message);
                return false;
            }
        }
    }

    private bool TryReadReviewedJournal(InstallPlan plan, out InstallJournal.Record? journal)
    {
        journal = null;
        if (string.IsNullOrWhiteSpace(plan.RecoveryJournalFingerprint))
        {
            environment.Log("Refusing recovery: the reviewed plan is not bound to a journal identity.");
            return false;
        }
        var journalText = environment.ReadJournal();
        if (string.IsNullOrWhiteSpace(journalText))
        {
            environment.Log("Refusing recovery: the journal reviewed by this plan is no longer present.");
            return false;
        }
        var fingerprint = InstallJournal.ComputeAuthorizationFingerprint(journalText);
        if (!string.Equals(fingerprint, plan.RecoveryJournalFingerprint, StringComparison.Ordinal))
        {
            environment.Log("Refusing recovery: the journal changed after the plan was reviewed. Review the current journal again.");
            return false;
        }
        var current = InstallJournal.ReadText(journalText);
        if (current is null)
        {
            environment.Log("Refusing recovery: the reviewed journal could not be read.");
            return false;
        }
        journal = current;
        return true;
    }

    private bool Apply(InstallPlan plan, InstallRequest request, SetupOperationSignal? signal)
    {
        try
        {
            InstallerPolicy.ValidatePlan(plan, request);
        }
        catch (InvalidOperationException error)
        {
            environment.Log("Refusing to apply: " + error.Message);
            return false;
        }

        var current = detector.Detect();
        if (!current.Fingerprint.Equals(plan.StateFingerprint, StringComparison.Ordinal))
        {
            environment.Log("Refusing to apply: the machine state changed after the plan was reviewed. Run the plan again.");
            return false;
        }
        try
        {
            ValidateActionIdentities(plan.Actions, request);
            RevalidateAdmission(current, request);
            RevalidateRecoveryPrecondition(request);
        }
        catch (Exception error)
        {
            environment.Log("Refusing to apply: " + error.Message);
            return false;
        }

        var journal = CreateJournal(plan, request);
        signal?.ThrowIfCancellationRequested();
        signal?.MarkMutationStarted("mutating");
        InstallJournal.Write(environment, journal);
        try
        {
            foreach (var action in plan.Actions)
            {
                if (action.Mutates)
                {
                    Revalidate(action, request);
                }
                ExecuteAction(action, journal, request, isResume: false);
                if (action.Mutates)
                {
                    MarkCompleted(journal, action.Id);
                }
            }
            journal.Status = "completed";
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("Installation plan completed.");
            return true;
        }
        catch (Exception error)
        {
            journal.Status = "failed";
            InstallJournal.Write(environment, journal);
            environment.Log("Installation stopped; the journal records the completed actions and the exact transition: " + error.Message);
            return false;
        }
    }

    private bool Resume(
        InstallPlan plan,
        InstallRequest request,
        InstallJournal.Record journal,
        SetupOperationSignal? signal)
    {
        if (!journal.CanResume)
        {
            environment.Log("Refusing to resume: the journal is corrupt or uses an unsupported schema.");
            return false;
        }
        try
        {
            InstallerPolicy.ValidateJournal(journal, request.ZapFastOnly);
            if (journal.Transition is { } transition)
            {
                ValidateTransitionAgainstAction(journal, transition);
            }
        }
        catch (Exception error)
        {
            environment.Log("Refusing to resume: " + error.Message);
            return false;
        }
        if (journal.Status == "completed")
        {
            environment.Log("The recorded operation is already complete; no action is required.");
            return true;
        }

        if (detector.Detect().ZapFast.Running)
        {
            environment.Log("Refusing to resume: ZapFast is running; refusing to recover an installation.");
            return false;
        }

        signal?.ThrowIfCancellationRequested();
        signal?.MarkMutationStarted("recovering");
        try
        {
            ValidateRecoveryPrecondition(journal);
            RecoverTransition(journal);
        }
        catch (Exception error)
        {
            journal.Status = "failed";
            InstallJournal.Write(environment, journal);
            environment.Log("Refusing to resume: the recorded directory transition could not be recovered: " + error.Message);
            return false;
        }

        journal.Status = "in_progress";
        InstallJournal.Write(environment, journal);
        try
        {
            foreach (var record in journal.AuthorizedActions)
            {
                if (journal.CompletedActions.Contains(record.Id, StringComparer.Ordinal))
                {
                    continue;
                }
                if (!Enum.TryParse<PlanActionKind>(record.Kind, out var kind))
                {
                    throw new InvalidOperationException($"The journal contains an unknown action: {record.Kind}");
                }
                var action = new PlanAction(record.Id, kind, record.Description, true, record.Target, record.Identity);
                if (IsActionAlreadySatisfied(journal, action))
                {
                    MarkCompleted(journal, action.Id);
                    environment.Log($"The recorded action '{action.Kind}' is already complete; not executing it again.");
                    continue;
                }
                ValidateActionIdentities([action], request);
                Revalidate(action, request);
                ExecuteAction(action, journal, request, isResume: true);
                MarkCompleted(journal, action.Id);
            }
            journal.Status = "completed";
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("Resumed operation completed using only its original authorized actions and payload identities.");
            return true;
        }
        catch (Exception error)
        {
            journal.Status = "failed";
            InstallJournal.Write(environment, journal);
            environment.Log("Resume stopped; no payload substitution was accepted: " + error.Message);
            return false;
        }
    }

    private void ExecuteAction(
        PlanAction action,
        InstallJournal.Record journal,
        InstallRequest request,
        bool isResume)
    {
        environment.Log(action.Description);
        switch (action.Kind)
        {
            case PlanActionKind.OpenWidBarStore:
                environment.OpenStore(InstallerPaths.WidBarStoreProductId);
                break;
            case PlanActionKind.InstallWhatBar:
            case PlanActionKind.UpdateWhatBar:
                if (action.Target is null) throw new InvalidOperationException("WhatBar MSIX path is missing");
                ValidateMsixIdentity(action.Target, action.Identity, request.ExpectedMsixPublisher);
                environment.InstallMsix(action.Target);
                break;
            case PlanActionKind.ReplaceOfficialZapFast:
                if (action.Target is null) throw new InvalidOperationException("Official ZapFast product code is missing");
                ValidateOfficial(action.Target, action.Identity);
                environment.UninstallMsi(action.Target);
                break;
            case PlanActionKind.InstallZapFast:
            case PlanActionKind.UpdateZapFast:
                if (action.Target is null) throw new InvalidOperationException("Compatible ZapFast source is missing");
                InstallBackend(action, journal, update: action.Kind == PlanActionKind.UpdateZapFast);
                break;
            case PlanActionKind.InstallUpdater:
            case PlanActionKind.UpdateUpdater:
                if (action.Target is null) throw new InvalidOperationException("The next update helper is missing");
                InstallUpdater(action, journal);
                break;
            case PlanActionKind.InstallSetup:
            case PlanActionKind.UpdateSetup:
                if (action.Target is null) throw new InvalidOperationException("The next consumer setup app is missing");
                InstallSetup(action, journal);
                break;
            case PlanActionKind.RemoveUpdater:
                if (action.Target is null) throw new InvalidOperationException("The update helper path is missing");
                RemoveUpdater(action, journal);
                break;
            case PlanActionKind.RemoveSetup:
                if (action.Target is null) throw new InvalidOperationException("The consumer setup app path is missing");
                RemoveSetup(action, journal);
                break;
            case PlanActionKind.WriteStartup:
                if (action.Target is null) throw new InvalidOperationException("Startup command is missing");
                environment.SetRunValue(InstallerPaths.StartupValueName, action.Target);
                break;
            case PlanActionKind.RemoveStartup:
            case PlanActionKind.RemoveOfficialStartup:
                RemoveStartup(action);
                break;
            case PlanActionKind.UninstallWhatBar:
                if (action.Target is null) throw new InvalidOperationException("WhatBar package name is missing");
                if (detector.Detect().WhatBar.Installed)
                {
                    environment.UninstallMsix(action.Target);
                }
                break;
            case PlanActionKind.UninstallZapFast:
                if (action.Target is null) throw new InvalidOperationException("Compatible ZapFast directory is missing");
                UninstallBackend(action, journal);
                break;
            case PlanActionKind.RetainStartup:
            case PlanActionKind.PreserveData:
            case PlanActionKind.Report:
            case PlanActionKind.Block:
            case PlanActionKind.NoOp:
            case PlanActionKind.ClearJournal:
            case PlanActionKind.ResumeJournal:
                break;
            default:
                throw new InvalidOperationException($"Unknown action: {action.Kind}");
        }
        _ = isResume;
    }

    private void InstallBackend(PlanAction action, InstallJournal.Record journal, bool update)
    {
        var source = PathSafety.Canonical(action.Target!);
        var destination = PathSafety.Canonical(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData));
        var operation = journal.OperationId[..Math.Min(8, journal.OperationId.Length)];
        var staging = destination + ".staging-" + operation;
        var backup = destination + ".previous-" + operation;
        PathSafety.EnsureProgramDirectory(environment, destination, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        PathSafety.EnsureProgramDirectory(environment, staging, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        PathSafety.EnsureProgramDirectory(environment, backup, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        PathSafety.EnsureNoReparsePoints(environment, source);
        if (PathSafety.Overlaps(source, destination)
            || PathSafety.Overlaps(source, staging)
            || PathSafety.Overlaps(source, backup)
            || PathSafety.Overlaps(staging, backup))
        {
            throw new InvalidOperationException("The payload source, destination, staging and backup paths must not overlap.");
        }
        if (update)
        {
            if (!environment.DirectoryExists(destination)
                || !environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData)))
            {
                throw new InvalidOperationException("The existing compatibility directory is missing its ownership marker; refusing an unowned replacement.");
            }
            if (environment.DirectoryExists(staging) || environment.DirectoryExists(backup))
            {
                throw new InvalidOperationException("A previous staging or backup directory is still present; recover the journal before replacing again.");
            }
        }
        else if (environment.DirectoryExists(destination) || environment.FileExists(destination))
        {
            throw new InvalidOperationException($"The compatibility destination already exists and is not a verified installation: {destination}");
        }

        var previousIdentity = update ? PayloadTree(destination) : null;
        if (update && previousIdentity is null)
        {
            throw new InvalidOperationException("The installed compatibility payload has no verified identity; refusing a replacement it cannot validate.");
        }
        journal.Transition = Transition(journal, action, "replace", "staging", source, destination, backup);
        journal.Transition.PreviousIdentity = previousIdentity is null ? null : $"payload:{previousIdentity}";
        InstallJournal.Write(environment, journal);
        var activeVerified = false;
        try
        {
            environment.CreateDirectory(Path.GetDirectoryName(destination)!);
            environment.CopyDirectory(source, staging);
            ValidateBackendIdentity(staging, action.Identity);
            journal.Transition.Phase = "staged";
            InstallJournal.Write(environment, journal);

            if (update)
            {
                environment.MoveDirectory(destination, backup);
                journal.Transition.Phase = "backup_moved";
                InstallJournal.Write(environment, journal);
                QualificationPause("backend-backup_moved");
            }
            environment.MoveDirectory(staging, destination);
            journal.Transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            ValidateBackendIdentity(destination, action.Identity);
            if (update && !MatchesPrevious(backup, journal.Transition))
            {
                throw new InvalidOperationException("The previous-installation backup does not match the verified old payload; refusing to remove it.");
            }
            activeVerified = true;
            WriteMarker();
            journal.Transition.Phase = "committed";
            InstallJournal.Write(environment, journal);
            TryDelete(backup);
            if (!journal.CompletedActions.Contains(action.Id, StringComparer.Ordinal))
            {
                journal.CompletedActions.Add(action.Id);
            }
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
        }
        catch
        {
            if (!activeVerified)
            {
                RollBackBackend(staging, destination, backup, update);
                journal.Transition ??= Transition(journal, action, "replace", "failed", source, destination, backup);
                journal.Transition.Phase = "failed";
            }
            else
            {
                environment.Log("The activated replacement is verified and will be preserved; only cleanup or journal persistence failed.");
            }
            throw;
        }
    }

    private void InstallUpdater(PlanAction action, InstallJournal.Record journal) =>
        InstallCompanion(
            action,
            journal,
            kind: "updater",
            identityPrefix: "updater:",
            label: "update helper",
            expectedFileName: "WhatBar-Installer.exe",
            destinationPath: InstallerPaths.UpdaterPath(environment.LocalAppData));

    private void InstallSetup(PlanAction action, InstallJournal.Record journal) =>
        InstallCompanion(
            action,
            journal,
            kind: "setup",
            identityPrefix: "setup:",
            label: "consumer setup app",
            expectedFileName: "WhatBar-Backend-Setup.exe",
            destinationPath: InstallerPaths.ConsumerSetupPath(environment.LocalAppData));

    private void InstallCompanion(
        PlanAction action,
        InstallJournal.Record journal,
        string kind,
        string identityPrefix,
        string label,
        string expectedFileName,
        string destinationPath)
    {
        var source = Path.GetFullPath(action.Target!);
        var destination = Path.GetFullPath(destinationPath);
        var suffix = Suffix(journal);
        var staging = destination + ".staging-" + suffix;
        var backup = destination + ".previous-" + suffix;
        PathSafety.EnsureProgramDirectory(environment, destination, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        environment.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (!environment.FileExists(source))
        {
            throw new InvalidOperationException($"The next {label} disappeared before installation.");
        }
        if (!Path.GetFileName(source).Equals(expectedFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The {label} source must be named {expectedFileName}.");
        }
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The {label} source and destination are the same file.");
        }
        if (environment.FileExists(staging) || environment.FileExists(backup))
        {
            throw new InvalidOperationException($"A previous {label} staging or backup file is still present; recover the journal before replacing again.");
        }
        ValidateCompanionFile(source, action.Identity, identityPrefix, expectedFileName, label);
        var previousIdentity = environment.FileExists(destination)
            ? identityPrefix + (environment.GetFileSha256(destination) ?? string.Empty)
            : null;
        journal.Transition = Transition(journal, action, kind, "staging", source, destination, backup);
        journal.Transition.PreviousIdentity = previousIdentity;
        InstallJournal.Write(environment, journal);
        try
        {
            File.Copy(source, staging, overwrite: false);
            ValidateCompanionFile(staging, action.Identity, identityPrefix, expectedFileName, label);
            journal.Transition.Phase = "staged";
            InstallJournal.Write(environment, journal);
            if (environment.FileExists(destination))
            {
                File.Move(destination, backup);
                journal.Transition.Phase = "backup_moved";
                InstallJournal.Write(environment, journal);
                QualificationPause(kind + "-backup_moved");
            }
            File.Move(staging, destination);
            journal.Transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            ValidateCompanionFile(destination, action.Identity, identityPrefix, expectedFileName, label);
            if (previousIdentity is not null
                && !string.Equals(
                    identityPrefix + environment.GetFileSha256(backup),
                    previousIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The previous {label} does not match the journal; refusing cleanup.");
            }
            journal.Transition.Phase = "committed";
            InstallJournal.Write(environment, journal);
            TryDeleteFile(backup);
            MarkCompleted(journal, action.Id);
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
        }
        catch
        {
            try
            {
                if (!environment.FileExists(destination) && environment.FileExists(backup))
                {
                    File.Move(backup, destination);
                }
                if (environment.FileExists(staging))
                {
                    File.Delete(staging);
                }
            }
            catch (Exception rollbackError)
            {
                environment.Log($"{label} rollback could not complete automatically: " + rollbackError.Message);
            }
            journal.Transition ??= Transition(journal, action, kind, "failed", source, destination, backup);
            journal.Transition.Phase = "failed";
            throw;
        }
    }

    private void RemoveUpdater(PlanAction action, InstallJournal.Record journal) =>
        RemoveCompanion(action, journal, "updater-uninstall", "updater:", "update helper", "WhatBar-Installer.exe");

    private void RemoveSetup(PlanAction action, InstallJournal.Record journal) =>
        RemoveCompanion(action, journal, "setup-uninstall", "setup:", "consumer setup app", "WhatBar-Backend-Setup.exe");

    private void RemoveCompanion(
        PlanAction action,
        InstallJournal.Record journal,
        string kind,
        string identityPrefix,
        string label,
        string expectedFileName)
    {
        var destination = Path.GetFullPath(action.Target!);
        var suffix = Suffix(journal);
        var backup = destination + ".removed-" + suffix;
        if (!environment.FileExists(destination))
        {
            return;
        }
        if (environment.FileExists(backup))
        {
            throw new InvalidOperationException($"A previous {label} uninstall backup is still present; recover the journal first.");
        }
        ValidateCompanionFile(destination, action.Identity, identityPrefix, expectedFileName, label);
        journal.Transition = Transition(journal, action, kind, "staging", destination, destination, backup);
        journal.Transition.PreviousIdentity = action.Identity;
        InstallJournal.Write(environment, journal);
        File.Move(destination, backup);
        journal.Transition.Phase = "backup_moved";
        InstallJournal.Write(environment, journal);
        ValidateCompanionFile(backup, action.Identity, identityPrefix, expectedFileName, label);
        TryDeleteFile(backup);
        MarkCompleted(journal, action.Id);
        journal.Transition = null;
        InstallJournal.Write(environment, journal);
    }

    private void ValidateUpdaterFile(string path, string? identity) =>
        ValidateCompanionFile(path, identity, "updater:", "WhatBar-Installer.exe", "update helper");

    private void ValidateCompanionFile(
        string path,
        string? identity,
        string identityPrefix,
        string expectedFileName,
        string label)
    {
        if (!environment.FileExists(path))
        {
            throw new InvalidOperationException($"The {label} disappeared: {path}");
        }
        var expected = identity?.StartsWith(identityPrefix, StringComparison.Ordinal) == true
            ? identity[identityPrefix.Length..]
            : null;
        var actual = environment.GetFileSha256(path);
        if (string.IsNullOrWhiteSpace(actual) || !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The {label} changed after the plan was reviewed.");
        }
    }

    private void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (MoveFileExW(path, null, MoveFileDelayUntilReboot))
            {
                environment.Log("Scheduled the previous update helper for deletion after the next restart.");
            }
            else
            {
                environment.Log("Preserved a previous update helper because cleanup failed: " + error.Message);
            }
        }
    }

    private const uint MoveFileDelayUntilReboot = 0x00000004;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileExW(string existingFileName, string? newFileName, uint flags);

    private void UninstallBackend(PlanAction action, InstallJournal.Record journal)
    {
        var directory = PathSafety.Canonical(action.Target!);
        PathSafety.EnsureProgramDirectory(environment, directory, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        if (!environment.DirectoryExists(directory))
        {
            return;
        }
        if (!environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData)))
        {
            throw new InvalidOperationException("The compatibility directory has no ownership marker; refusing an unowned uninstall.");
        }
        if (action.Identity is not null && action.Identity.StartsWith("compat:", StringComparison.Ordinal))
        {
            var payload = PayloadIdentityValidator.TryRead(environment, directory, out _);
            if (payload is not null && !action.Identity.Equals($"compat:{payload.TreeSha256}", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The installed compatibility payload no longer matches the reviewed plan.");
            }
        }
        var backup = directory + ".removed-" + journal.OperationId[..Math.Min(8, journal.OperationId.Length)];
        if (environment.DirectoryExists(backup))
        {
            throw new InvalidOperationException("A previous uninstall backup is still present; recover the journal before uninstalling again.");
        }
        journal.Transition = Transition(journal, action, "uninstall", "staging", directory, directory, backup);
        journal.Transition.PreviousIdentity = action.Identity;
        InstallJournal.Write(environment, journal);
        environment.MoveDirectory(directory, backup);
        journal.Transition.Phase = "backup_moved";
        InstallJournal.Write(environment, journal);
        if (!MatchesIdentity(backup, action.Identity))
        {
            throw new InvalidOperationException("The uninstall backup identity does not match the authorized installation; refusing deletion.");
        }
        environment.DeleteDirectory(backup);
        if (!journal.CompletedActions.Contains(action.Id, StringComparer.Ordinal))
        {
            journal.CompletedActions.Add(action.Id);
        }
        journal.Transition = null;
        InstallJournal.Write(environment, journal);
    }

    private void RecoverTransition(InstallJournal.Record journal)
    {
        var transition = journal.Transition;
        if (transition is null)
        {
            return;
        }
        ValidateTransitionAgainstAction(journal, transition);
        if (detector.Detect().ZapFast.Running)
        {
            throw new InvalidOperationException("ZapFast is running; refusing to recover a directory transition.");
        }
        var action = journal.AuthorizedActions.First(record => record.Id == transition.ActionId);
        var destination = PathSafety.Canonical(transition.Destination!);
        var staging = destination + ".staging-" + Suffix(journal);
        var backup = transition.Backup ?? throw new InvalidOperationException("Transition backup is missing.");
        PathSafety.EnsureProgramDirectory(environment, destination, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        PathSafety.EnsureProgramDirectory(environment, backup, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        PathSafety.EnsureProgramDirectory(environment, staging, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));

        if (transition.Kind == "uninstall")
        {
            RecoverUninstall(journal, transition, action, destination, backup);
            return;
        }
        if (transition.Kind is "updater" or "updater-uninstall")
        {
            RecoverCompanion(
                journal, transition, action, destination, backup,
                "updater", "updater:", "WhatBar-Installer.exe", "update helper");
            return;
        }
        if (transition.Kind is "setup" or "setup-uninstall")
        {
            RecoverCompanion(
                journal, transition, action, destination, backup,
                "setup", "setup:", "WhatBar-Backend-Setup.exe", "consumer setup app");
            return;
        }
        if (transition.Kind != "replace")
        {
            throw new InvalidOperationException($"Unknown transition kind: {transition.Kind}");
        }

        var destinationExists = environment.DirectoryExists(destination);
        var stagingExists = environment.DirectoryExists(staging);
        var backupExists = environment.DirectoryExists(backup);
        var destinationIsNew = destinationExists && MatchesIdentity(destination, action.Identity);
        var destinationIsPrevious = destinationExists && MatchesPrevious(destination, transition);
        var stagingIsNew = stagingExists && MatchesIdentity(staging, action.Identity);
        var backupIsPrevious = backupExists && MatchesPrevious(backup, transition);

        if (stagingExists && !stagingIsNew)
        {
            if (transition.Phase == "staging")
            {
                TryDelete(staging);
                journal.Transition = null;
                InstallJournal.Write(environment, journal);
                environment.Log("Discarded an incomplete staging directory; the previous installation was not changed.");
                return;
            }
            throw new InvalidOperationException("The staged payload identity does not match the authorized action; refusing activation.");
        }
        if (backupExists && !backupIsPrevious)
        {
            throw new InvalidOperationException("The previous-installation backup identity does not match the journal; refusing to delete it.");
        }
        if (destinationExists && !destinationIsNew && !destinationIsPrevious)
        {
            throw new InvalidOperationException("The destination matches neither the previous nor the staged payload; refusing recovery.");
        }

        // Activation completed before the journal phase update: the new
        // directory is present and the verified previous directory is still in
        // backup. Verify the new payload, then remove the old one.
        if (destinationIsNew)
        {
            if (stagingExists)
            {
                throw new InvalidOperationException("Both the activated destination and a staging directory exist; refusing an ambiguous recovery.");
            }
            if (backupExists && !backupIsPrevious)
            {
                throw new InvalidOperationException("The backup does not match the previous installation; refusing deletion.");
            }
            if (!backupExists && transition.PreviousIdentity is not null
                && transition.Phase is not ("activated" or "committed" or "cleanup_pending"))
            {
                throw new InvalidOperationException("The previous installation is missing before the replacement was committed; refusing to claim success.");
            }
            CompleteReplacement(journal, transition, action, destination, backup);
            return;
        }

        // The previous installation is still active. A durable staged payload
        // means the operation can continue; otherwise it is only a retry.
        if (destinationIsPrevious)
        {
            if (backupExists)
            {
                throw new InvalidOperationException("The destination and its backup both contain the previous installation; refusing an ambiguous recovery.");
            }
            if (!stagingExists)
            {
                journal.Transition = null;
                InstallJournal.Write(environment, journal);
                environment.Log("No staged replacement was present; the previous installation is intact and the action will be retried.");
                return;
            }
            environment.MoveDirectory(destination, backup);
            transition.Phase = "backup_moved";
            InstallJournal.Write(environment, journal);
            environment.MoveDirectory(staging, destination);
            transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            CompleteReplacement(journal, transition, action, destination, backup);
            return;
        }

        if (stagingExists)
        {
            if (!backupExists && transition.PreviousIdentity is not null)
            {
                throw new InvalidOperationException("The previous installation is missing and no verified backup exists; refusing activation.");
            }
            environment.MoveDirectory(staging, destination);
            transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            CompleteReplacement(journal, transition, action, destination, backup);
            return;
        }

        if (backupExists)
        {
            environment.MoveDirectory(backup, destination);
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("Restored the verified previous installation from its backup; the replacement did not complete.");
            return;
        }

        if (transition.PreviousIdentity is null)
        {
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("No replacement files were present; the action will be retried.");
            return;
        }
        throw new InvalidOperationException("The previous installation, backup and staged payload are all missing; refusing to claim restoration.");
    }

    private void RecoverCompanion(
        InstallJournal.Record journal,
        InstallJournal.TransitionRecord transition,
        InstallJournal.ActionRecord action,
        string destination,
        string backup,
        string kindPrefix,
        string identityPrefix,
        string expectedFileName,
        string label)
    {
        var staging = destination + ".staging-" + Suffix(journal);
        if (transition.Kind == kindPrefix + "-uninstall")
        {
            if (File.Exists(backup))
            {
                if (!string.Equals(
                        identityPrefix + environment.GetFileSha256(backup),
                        action.Identity,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("The helper uninstall backup does not match the authorized helper.");
                }
                TryDeleteFile(backup);
                CompleteTransition(journal, action.Id, "Completed the authorized helper removal.");
                return;
            }
            if (File.Exists(destination))
            {
                if (!string.Equals(
                        identityPrefix + environment.GetFileSha256(destination),
                        action.Identity,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("The installed helper does not match the authorized removal.");
                }
                TryDeleteFile(destination);
                CompleteTransition(journal, action.Id, "Removed the authorized helper.");
                return;
            }
            CompleteTransition(journal, action.Id, "The authorized helper was already absent.");
            return;
        }

        var destinationMatchesNew = File.Exists(destination)
            && string.Equals(
                identityPrefix + environment.GetFileSha256(destination),
                action.Identity,
                StringComparison.OrdinalIgnoreCase);
        var destinationMatchesPrevious = File.Exists(destination)
            && transition.PreviousIdentity is not null
            && string.Equals(
                identityPrefix + environment.GetFileSha256(destination),
                transition.PreviousIdentity,
                StringComparison.OrdinalIgnoreCase);
        var stagingMatchesNew = File.Exists(staging)
            && string.Equals(
                identityPrefix + environment.GetFileSha256(staging),
                action.Identity,
                StringComparison.OrdinalIgnoreCase);
        var backupMatchesPrevious = File.Exists(backup)
            && transition.PreviousIdentity is not null
            && string.Equals(
                identityPrefix + environment.GetFileSha256(backup),
                transition.PreviousIdentity,
                StringComparison.OrdinalIgnoreCase);

        if (destinationMatchesNew)
        {
            if (File.Exists(backup) && !backupMatchesPrevious)
            {
                throw new InvalidOperationException("The helper backup does not match the previous helper; refusing cleanup.");
            }
            if (File.Exists(staging))
            {
                throw new InvalidOperationException("Both the activated helper and a staging file exist; refusing an ambiguous recovery.");
            }
            TryDeleteFile(backup);
            CompleteTransition(journal, action.Id, "Verified the activated update helper and removed its backup.");
            return;
        }
        if (destinationMatchesPrevious)
        {
            if (File.Exists(backup))
            {
                throw new InvalidOperationException("The helper and its backup both contain the previous file; refusing an ambiguous recovery.");
            }
            if (!stagingMatchesNew)
            {
                journal.Transition = null;
                InstallJournal.Write(environment, journal);
                environment.Log("No staged update helper was present; the previous helper is intact and the action will be retried.");
                return;
            }
            File.Move(destination, backup);
            transition.Phase = "backup_moved";
            InstallJournal.Write(environment, journal);
            File.Move(staging, destination);
            transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            ValidateCompanionFile(destination, action.Identity, identityPrefix, expectedFileName, label);
            CompleteTransition(journal, action.Id, "Completed the update-helper replacement.");
            return;
        }
        if (stagingMatchesNew)
        {
            File.Move(staging, destination);
            transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            ValidateCompanionFile(destination, action.Identity, identityPrefix, expectedFileName, label);
            CompleteTransition(journal, action.Id, "Completed the update-helper installation.");
            return;
        }
        if (backupMatchesPrevious && !File.Exists(destination))
        {
            File.Move(backup, destination);
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("Restored the previous update helper; the replacement did not complete.");
            return;
        }
        if (!File.Exists(destination) && !File.Exists(staging) && !File.Exists(backup)
            && transition.PreviousIdentity is null)
        {
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("No update-helper files were present; the action will be retried.");
            return;
        }
        throw new InvalidOperationException("The update helper, staging file and backup are in an unrecognized state.");
    }

    private void RecoverUninstall(
        InstallJournal.Record journal,
        InstallJournal.TransitionRecord transition,
        InstallJournal.ActionRecord action,
        string destination,
        string backup)
    {
        var destinationExists = environment.DirectoryExists(destination);
        var backupExists = environment.DirectoryExists(backup);
        if (destinationExists && backupExists)
        {
            throw new InvalidOperationException("Both the uninstall destination and its backup exist; refusing an ambiguous recovery.");
        }
        if (backupExists)
        {
            if (!MatchesIdentity(backup, action.Identity))
            {
                throw new InvalidOperationException("The uninstall backup does not match the authorized installation; refusing to delete it.");
            }
            environment.DeleteDirectory(backup);
            CompleteTransition(journal, action.Id, "Completed the authorized interrupted uninstall transition.");
            return;
        }
        if (destinationExists)
        {
            if (!MatchesIdentity(destination, action.Identity))
            {
                throw new InvalidOperationException("The installation does not match the authorized uninstall; refusing to delete it.");
            }
            transition.Phase = "staging";
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("The uninstall had not moved the program directory yet; it will be retried.");
            return;
        }
        CompleteTransition(journal, action.Id, "The authorized installation was already absent; marked the uninstall complete.");
    }

    private void CompleteReplacement(
        InstallJournal.Record journal,
        InstallJournal.TransitionRecord transition,
        InstallJournal.ActionRecord action,
        string destination,
        string backup)
    {
        if (!MatchesIdentity(destination, action.Identity))
        {
            throw new InvalidOperationException("The activated payload identity does not match the authorized action; refusing to remove the previous installation.");
        }
        var backupExists = environment.DirectoryExists(backup);
        if (backupExists && !MatchesPrevious(backup, transition))
        {
            throw new InvalidOperationException("The previous-installation backup does not match the journal; refusing deletion.");
        }
        WriteMarker();
        transition.Phase = "committed";
        InstallJournal.Write(environment, journal);
        if (backupExists)
        {
            environment.DeleteDirectory(backup);
        }
        CompleteTransition(journal, action.Id, "Verified the replacement and removed the preserved previous installation.");
    }

    private void CompleteTransition(InstallJournal.Record journal, string actionId, string message)
    {
        if (!journal.CompletedActions.Contains(actionId, StringComparer.Ordinal))
        {
            journal.CompletedActions.Add(actionId);
        }
        journal.Transition = null;
        InstallJournal.Write(environment, journal);
        environment.Log(message);
    }

    private void ValidateTransitionAgainstAction(
        InstallJournal.Record journal,
        InstallJournal.TransitionRecord transition)
    {
        var action = journal.AuthorizedActions.FirstOrDefault(record => record.Id == transition.ActionId);
        if (action is null)
        {
            throw new InvalidOperationException("The transition does not reference an authorized action.");
        }
        if (journal.CompletedActions.Contains(action.Id, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The transition references an action that is already marked complete.");
        }
        if (!Enum.TryParse<PlanActionKind>(action.Kind, out var kind))
        {
            throw new InvalidOperationException($"The transition action is unknown: {action.Kind}");
        }
        var valid = transition.Kind switch
        {
            "replace" => kind is PlanActionKind.InstallZapFast or PlanActionKind.UpdateZapFast,
            "uninstall" => kind == PlanActionKind.UninstallZapFast,
            "updater" => kind is PlanActionKind.InstallUpdater or PlanActionKind.UpdateUpdater,
            "updater-uninstall" => kind == PlanActionKind.RemoveUpdater,
            "setup" => kind is PlanActionKind.InstallSetup or PlanActionKind.UpdateSetup,
            "setup-uninstall" => kind == PlanActionKind.RemoveSetup,
            _ => false,
        };
        if (!valid)
        {
            throw new InvalidOperationException("The transition kind does not match its authorized action.");
        }
        if (!string.Equals(transition.Identity, action.Identity, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The transition identity does not match its authorized action.");
        }
        var destination = PathSafety.Canonical(transition.Destination ?? string.Empty);
        var expectedDestination = transition.Kind switch
        {
            "updater" or "updater-uninstall" => PathSafety.Canonical(InstallerPaths.UpdaterPath(environment.LocalAppData)),
            "setup" or "setup-uninstall" => PathSafety.Canonical(InstallerPaths.ConsumerSetupPath(environment.LocalAppData)),
            _ => PathSafety.Canonical(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)),
        };
        if (!StartupInventory.SamePath(destination, expectedDestination))
        {
            throw new InvalidOperationException("The transition destination is not the WhatBar program path.");
        }
        var source = PathSafety.Canonical(transition.Source ?? string.Empty);
        var target = PathSafety.Canonical(action.Target ?? string.Empty);
        if (!StartupInventory.SamePath(source, target))
        {
            throw new InvalidOperationException("The transition source does not match its authorized action target.");
        }
        var expectedBackup = destination + (transition.Kind switch
        {
            "replace" => ".previous-",
            "updater" => ".previous-",
            "setup" => ".previous-",
            _ => ".removed-",
        }) + Suffix(journal);
        if (!StartupInventory.SamePath(transition.Backup ?? string.Empty, expectedBackup))
        {
            throw new InvalidOperationException("The transition backup path is not the authorized path.");
        }
        var allowedPhases = new[] { "staging", "staged", "backup_moved", "activated", "committed", "cleanup_pending", "failed" };
        if (!allowedPhases.Contains(transition.Phase, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"The transition phase is not recognized: {transition.Phase}");
        }
    }

    private bool MatchesPrevious(string directory, InstallJournal.TransitionRecord transition)
    {
        if (!string.IsNullOrWhiteSpace(transition.PreviousIdentity))
        {
            return MatchesIdentity(directory, transition.PreviousIdentity);
        }
        return LooksLikeCompatibility(directory);
    }

    private bool MatchesIdentity(string directory, string? identity)
    {
        if (string.IsNullOrWhiteSpace(identity))
        {
            return false;
        }
        var separator = identity.IndexOf(':');
        var expectedTree = separator >= 0 ? identity[(separator + 1)..] : identity;
        if (expectedTree.Equals("unverified", StringComparison.OrdinalIgnoreCase))
        {
            return LooksLikeCompatibility(directory);
        }
        var actual = PayloadTree(directory);
        return actual is not null && actual.Equals(expectedTree, StringComparison.OrdinalIgnoreCase);
    }

    private string? PayloadTree(string directory)
    {
        if (!environment.DirectoryExists(directory))
        {
            return null;
        }
        var payload = PayloadIdentityValidator.TryRead(environment, directory, out _);
        return payload?.TreeSha256;
    }

    private bool LooksLikeCompatibility(string directory) =>
        environment.FileExists(Path.Combine(directory, "zapfast.exe"))
        && environment.FileExists(Path.Combine(directory, InstallerPaths.CompatibilityMarkerName));

    private static string Suffix(InstallJournal.Record journal) =>
        journal.OperationId[..Math.Min(8, journal.OperationId.Length)];

    private bool IsActionAlreadySatisfied(InstallJournal.Record journal, PlanAction action)
    {
        switch (action.Kind)
        {
            case PlanActionKind.InstallZapFast:
            case PlanActionKind.UpdateZapFast:
            {
                var destination = PathSafety.Canonical(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData));
                if (!environment.DirectoryExists(destination)
                    || !environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData))
                    || !MatchesIdentity(destination, action.Identity))
                {
                    return false;
                }
                var suffix = Suffix(journal);
                if (environment.DirectoryExists(destination + ".staging-" + suffix)
                    || environment.DirectoryExists(destination + ".previous-" + suffix))
                {
                    throw new InvalidOperationException("An authorized replacement directory remains without a journal transition; refusing to continue.");
                }
                return true;
            }
            case PlanActionKind.UninstallZapFast:
            {
                var destination = PathSafety.Canonical(action.Target ?? string.Empty);
                var backup = destination + ".removed-" + Suffix(journal);
                if (environment.DirectoryExists(destination))
                {
                    return false;
                }
                if (environment.DirectoryExists(backup))
                {
                    throw new InvalidOperationException("An uninstall backup remains without a journal transition; refusing to continue.");
                }
                return true;
            }
            case PlanActionKind.InstallUpdater:
            case PlanActionKind.UpdateUpdater:
            {
                var destination = PathSafety.Canonical(InstallerPaths.UpdaterPath(environment.LocalAppData));
                if (!File.Exists(destination)
                    || !string.Equals(
                        "updater:" + environment.GetFileSha256(destination),
                        action.Identity,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                var suffix = Suffix(journal);
                if (File.Exists(destination + ".staging-" + suffix)
                    || File.Exists(destination + ".previous-" + suffix))
                {
                    throw new InvalidOperationException("An authorized helper staging or backup file remains without a journal transition.");
                }
                return true;
            }
            case PlanActionKind.RemoveUpdater:
            {
                var destination = PathSafety.Canonical(action.Target ?? string.Empty);
                var backup = destination + ".removed-" + Suffix(journal);
                if (File.Exists(destination))
                {
                    return false;
                }
                if (File.Exists(backup))
                {
                    throw new InvalidOperationException("An authorized helper removal backup remains without a journal transition.");
                }
                return true;
            }
            case PlanActionKind.InstallSetup:
            case PlanActionKind.UpdateSetup:
            {
                var destination = PathSafety.Canonical(InstallerPaths.ConsumerSetupPath(environment.LocalAppData));
                if (!File.Exists(destination)
                    || !string.Equals(
                        "setup:" + environment.GetFileSha256(destination),
                        action.Identity,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                var suffix = Suffix(journal);
                if (File.Exists(destination + ".staging-" + suffix)
                    || File.Exists(destination + ".previous-" + suffix))
                {
                    throw new InvalidOperationException("An authorized setup-app staging or backup file remains without a journal transition.");
                }
                return true;
            }
            case PlanActionKind.RemoveSetup:
            {
                var destination = PathSafety.Canonical(action.Target ?? string.Empty);
                var backup = destination + ".removed-" + Suffix(journal);
                if (File.Exists(destination))
                {
                    return false;
                }
                if (File.Exists(backup))
                {
                    throw new InvalidOperationException("An authorized setup-app removal backup remains without a journal transition.");
                }
                return true;
            }
            case PlanActionKind.UninstallWhatBar:
                return !detector.Detect().WhatBar.Installed;
            case PlanActionKind.ReplaceOfficialZapFast:
                return InstallerPaths.IsProductCode(action.Target)
                    && environment.GetMsiProductInfo(action.Target!) is null;
            case PlanActionKind.RemoveStartup:
            case PlanActionKind.RemoveOfficialStartup:
                return !StartupTargetExists(action);
            default:
                return false;
        }
    }

    private bool StartupTargetExists(PlanAction action)
    {
        if (action.Target is null)
        {
            return false;
        }
        if (action.Target.StartsWith("run:", StringComparison.Ordinal))
        {
            var name = action.Target[4..];
            return detector.Detect().RunEntries.Any(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        if (action.Target.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            var path = action.Target[9..];
            return detector.Detect().StartupShortcuts.Any(shortcut => shortcut.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        }
        throw new InvalidOperationException($"Unknown startup target: {action.Target}");
    }

    private void Revalidate(PlanAction action, InstallRequest request)
    {
        var state = detector.Detect();
        if (state.ZapFast.Running)
        {
            throw new InvalidOperationException("ZapFast started after the plan was reviewed; refusing to continue.");
        }
        switch (action.Kind)
        {
            case PlanActionKind.InstallWhatBar:
            case PlanActionKind.UpdateWhatBar:
                ValidateMsixIdentity(action.Target!, action.Identity, request.ExpectedMsixPublisher);
                break;
            case PlanActionKind.ReplaceOfficialZapFast:
                ValidateOfficial(action.Target!, action.Identity);
                break;
            case PlanActionKind.InstallZapFast:
                if (environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)))
                {
                    throw new InvalidOperationException("The compatibility destination appeared after the plan was reviewed.");
                }
                ValidateBackendIdentity(action.Target!, action.Identity);
                break;
            case PlanActionKind.UpdateZapFast:
                if (!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData))
                    || !environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData)))
                {
                    throw new InvalidOperationException("The compatibility installation disappeared after the plan was reviewed.");
                }
                ValidateBackendIdentity(action.Target!, action.Identity);
                break;
            case PlanActionKind.InstallUpdater:
            case PlanActionKind.UpdateUpdater:
                ValidateUpdaterFile(action.Target!, action.Identity);
                break;
            case PlanActionKind.RemoveUpdater:
                if (action.Target is not null && !File.Exists(action.Target))
                {
                    throw new InvalidOperationException("The update helper disappeared after the plan was reviewed.");
                }
                break;
            case PlanActionKind.InstallSetup:
            case PlanActionKind.UpdateSetup:
                ValidateCompanionFile(
                    action.Target!, action.Identity, "setup:", "WhatBar-Backend-Setup.exe", "consumer setup app");
                break;
            case PlanActionKind.RemoveSetup:
                if (action.Target is not null && !File.Exists(action.Target))
                {
                    throw new InvalidOperationException("The consumer setup app disappeared after the plan was reviewed.");
                }
                break;
            case PlanActionKind.UninstallZapFast:
                if (action.Target is not null && !environment.DirectoryExists(action.Target))
                {
                    throw new InvalidOperationException("The compatibility installation disappeared after the plan was reviewed.");
                }
                break;
            case PlanActionKind.RemoveStartup:
            case PlanActionKind.RemoveOfficialStartup:
                ValidateStartupStillMatches(action);
                break;
            case PlanActionKind.WriteStartup:
                if (action.Target is null)
                {
                    throw new InvalidOperationException("Startup command is missing.");
                }
                var startupState = detector.Detect();
                var canonical = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
                if (startupState.RunEntries.Any(entry => StartupInventory.TargetsZapFast(entry) && !StartupInventory.IsOwned(entry, canonical))
                    || startupState.StartupShortcuts.Any(shortcut => StartupInventory.TargetsZapFast(shortcut) && !StartupInventory.IsOwned(shortcut, canonical)))
                {
                    throw new InvalidOperationException("A competing ZapFast startup entry appeared after the plan was reviewed.");
                }
                break;
        }
    }

    private void ValidateStartupStillMatches(PlanAction action)
    {
        if (action.Target is null) throw new InvalidOperationException("Startup target is missing.");
        if (action.Target.StartsWith("run:", StringComparison.Ordinal))
        {
            var name = action.Target[4..];
            var entry = detector.Detect().RunEntries.FirstOrDefault(candidate =>
                candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (entry is null || !string.Equals(entry.Command, action.Identity, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The startup value changed after the plan was reviewed: {name}");
            }
        }
        else if (action.Target.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            var path = action.Target[9..];
            var shortcut = detector.Detect().StartupShortcuts.FirstOrDefault(candidate =>
                candidate.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            var identity = $"{shortcut?.TargetPath}|{shortcut?.Arguments}";
            if (shortcut is null || !string.Equals(identity, action.Identity, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The startup shortcut changed after the plan was reviewed: {path}");
            }
        }
        else
        {
            throw new InvalidOperationException($"Unknown startup target: {action.Target}");
        }
    }

    private void RemoveStartup(PlanAction action)
    {
        if (action.Target is null)
        {
            throw new InvalidOperationException("Startup entry target is missing");
        }
        if (action.Target.StartsWith("run:", StringComparison.Ordinal))
        {
            environment.DeleteRunValue(action.Target[4..]);
        }
        else if (action.Target.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            environment.DeleteStartupShortcut(action.Target[9..]);
        }
        else
        {
            throw new InvalidOperationException($"Unknown startup target: {action.Target}");
        }
    }

    private void ValidateActionIdentities(IReadOnlyList<PlanAction> actions, InstallRequest request)
    {
        foreach (var action in actions.Where(action => action.Mutates))
        {
            switch (action.Kind)
            {
                case PlanActionKind.InstallWhatBar:
                case PlanActionKind.UpdateWhatBar:
                    ValidateMsixIdentity(action.Target!, action.Identity, request.ExpectedMsixPublisher);
                    break;
                case PlanActionKind.InstallZapFast:
                case PlanActionKind.UpdateZapFast:
                    ValidateBackendIdentity(action.Target!, action.Identity);
                    break;
                case PlanActionKind.InstallUpdater:
                case PlanActionKind.UpdateUpdater:
                    ValidateUpdaterFile(action.Target!, action.Identity);
                    break;
                case PlanActionKind.InstallSetup:
                case PlanActionKind.UpdateSetup:
                    ValidateCompanionFile(
                        action.Target!, action.Identity, "setup:", "WhatBar-Backend-Setup.exe", "consumer setup app");
                    break;
                case PlanActionKind.ReplaceOfficialZapFast:
                    ValidateOfficial(action.Target!, action.Identity);
                    break;
            }
        }
    }

    private void ValidateMsixIdentity(string path, string? identity, string? expectedPublisher)
    {
        if (!environment.FileExists(path))
        {
            throw new InvalidOperationException($"The MSIX disappeared: {path}");
        }
        var actual = environment.GetMsixIdentity(path);
        var sha = environment.GetFileSha256(path);
        if (actual is null || string.IsNullOrWhiteSpace(sha))
        {
            throw new InvalidOperationException("The MSIX identity is no longer readable.");
        }
        if (!InstallerPaths.IsWhatBarPackageName(actual.Name))
        {
            throw new InvalidOperationException(
                $"The MSIX identity is {actual.Name}, expected {InstallerPaths.WhatBarPackageName} or {InstallerPaths.LegacyWhatBarPackageName}.");
        }
        if (string.IsNullOrWhiteSpace(expectedPublisher)
            || !actual.Publisher.Equals(expectedPublisher, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The MSIX publisher '{actual.Publisher}' does not match the expected publisher '{expectedPublisher}'.");
        }
        var expected = $"msix:{actual.Name}|{actual.Publisher}|{actual.Version}|{sha}";
        if (!string.Equals(expected, identity, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The MSIX payload changed after the plan was reviewed.");
        }
    }

    private void ValidateBackendIdentity(string directory, string? identity)
    {
        if (!environment.DirectoryExists(directory))
        {
            throw new InvalidOperationException($"The backend payload directory disappeared: {directory}");
        }
        var text = environment.ReadAllText(Path.Combine(directory, InstallerPaths.PayloadManifestName));
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("The backend payload manifest disappeared.");
        }
        var identityValue = identity?.StartsWith("payload:", StringComparison.Ordinal) == true
            ? identity[8..]
            : null;
        if (identityValue is null)
        {
            throw new InvalidOperationException("The backend action has no payload identity.");
        }
        var payload = PayloadIdentityValidator.TryRead(environment, directory, out var error);
        if (payload is null)
        {
            throw new InvalidOperationException("The backend payload is no longer valid: " + error);
        }
        if (!payload.TreeSha256.Equals(identityValue, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The backend payload changed after the plan was reviewed.");
        }
    }

    private void ValidateOfficial(string productCode, string? identity)
    {
        if (!InstallerPaths.IsProductCode(productCode))
        {
            throw new InvalidOperationException("The official MSI product code is not a valid product identifier.");
        }
        var info = environment.GetMsiProductInfo(productCode);
        if (info is null)
        {
            throw new InvalidOperationException("The official MSI product identity is no longer readable.");
        }
        var version = InstallationDetector.ParseVersion(info.Version)?.ToString() ?? string.Empty;
        var expected = $"msi:{productCode}:{version}";
        if (identity is not null && !identity.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The official MSI identity changed after the plan was reviewed.");
        }
    }

    private void RollBackBackend(string staging, string destination, string backup, bool update)
    {
        try
        {
            if (update)
            {
                if (environment.DirectoryExists(backup))
                {
                    if (environment.DirectoryExists(destination))
                    {
                        environment.DeleteDirectory(destination);
                    }
                    environment.MoveDirectory(backup, destination);
                }
            }
            else if (environment.DirectoryExists(destination))
            {
                environment.DeleteDirectory(destination);
            }
            TryDelete(staging);
        }
        catch (Exception rollbackError)
        {
            environment.Log("Rollback could not complete automatically: " + rollbackError.Message);
        }
    }

    private void WriteMarker() =>
        environment.WriteAllText(
            InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");

    private void RevalidateAdmission(DetectedState current, InstallRequest request)
    {
        if (!request.VerifyAdmissionSnapshot)
        {
            return;
        }
        if (request.ExpectedWidgetVersion != current.WhatBar.Version)
        {
            throw new InvalidOperationException(
                "The installed WhatBar package changed after the update was prepared; refusing a stale admission decision.");
        }
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var buildPath = Path.Combine(target, "whatbar-build.json");
        var installedBuildExists = environment.FileExists(buildPath);
        var installedVersion = installedBuildExists
            ? BackendUpdateService.ReadInstalledVersionFrom(buildPath)
            : null;
        var installedRevision = installedBuildExists
            ? BackendUpdateService.ReadInstalledRevisionFrom(buildPath)
            : 0;
        if (installedBuildExists && installedVersion is null)
        {
            throw new InvalidOperationException(
                "The installed backend build record became unreadable; refusing a stale admission decision.");
        }
        if (installedBuildExists && installedRevision < 1)
        {
            installedRevision = 1;
        }
        if (request.ExpectedInstalledZapFastVersion != installedVersion
            || request.ExpectedInstalledCompatibilityRevision != (installedBuildExists ? installedRevision : null))
        {
            throw new InvalidOperationException(
                "The installed backend changed after the update was prepared; refusing a stale admission decision.");
        }
        if (string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory))
        {
            return;
        }
        var payload = PayloadIdentityValidator.TryRead(environment, request.ZapFastSourceDirectory, out var error);
        if (payload is null || !Version.TryParse(payload.Version, out var targetVersion))
        {
            throw new InvalidOperationException("The candidate payload is no longer readable: " + error);
        }
        var targetRevision = ReadPayloadRevision(request.ZapFastSourceDirectory);
        if (installedBuildExists && installedVersion is not null
            && (targetVersion < installedVersion
                || (targetVersion == installedVersion && targetRevision <= installedRevision)))
        {
            throw new InvalidOperationException(
                "The candidate is already installed or would downgrade the backend; refusing a stale update decision.");
        }
    }

    private int ReadPayloadRevision(string directory)
    {
        var text = environment.ReadAllText(
            Path.Combine(directory, PayloadIdentityValidator.BuildProvenanceName));
        if (string.IsNullOrWhiteSpace(text))
        {
            return 1;
        }
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(text);
            return document.RootElement.TryGetProperty("compatibility_revision", out var revision)
                && revision.TryGetInt32(out var value) && value >= 1
                ? value
                : 1;
        }
        catch (System.Text.Json.JsonException)
        {
            return 1;
        }
    }

    private void RevalidateRecoveryPrecondition(InstallRequest request)
    {
        if (request.Uninstall)
        {
            return;
        }
        var state = detector.Detect();
        if (state.ProfileDirectories.Count == 0 || string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory))
        {
            return;
        }
        if (!RecoveryPlanReader.TryLoad(environment, request.RecoveryPlanPath, state.ProfileDirectories, out _, out var error))
        {
            throw new InvalidOperationException(error);
        }
    }

    private void ValidateRecoveryPrecondition(InstallJournal.Record journal)
    {
        var backendAction = journal.AuthorizedActions.Any(record =>
            record.Kind is nameof(PlanActionKind.InstallZapFast)
                or nameof(PlanActionKind.UpdateZapFast)
                or nameof(PlanActionKind.ReplaceOfficialZapFast));
        if (!backendAction)
        {
            return;
        }
        var state = detector.Detect();
        if (state.ProfileDirectories.Count == 0)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(journal.Components.RecoveryPlanPath))
        {
            throw new InvalidOperationException(
                "An account profile now exists but the recorded operation has no recovery plan.");
        }
        if (!RecoveryPlanReader.TryLoad(
                environment,
                journal.Components.RecoveryPlanPath,
                state.ProfileDirectories,
                out var plan,
                out var error))
        {
            throw new InvalidOperationException(error);
        }
        if (!string.IsNullOrWhiteSpace(journal.Components.RecoveryPlanSha256))
        {
            if (!string.Equals(plan!.PlanSha256, journal.Components.RecoveryPlanSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The recovery plan changed after the journal was written.");
            }
            return;
        }
        if (!string.Equals(plan!.ArchiveBackupSha256, journal.Components.RecoveryPlanArchiveSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The recovery-plan archive backup changed after the journal was written.");
        }
        if (!string.Equals(plan.CredentialKeyBackupSha256, journal.Components.RecoveryPlanKeySha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The recovery-plan credential-key backup changed after the journal was written.");
        }
    }

    private InstallJournal.Record CreateJournal(InstallPlan plan, InstallRequest request)
    {
        var journal = new InstallJournal.Record
        {
            OperationId = Guid.NewGuid().ToString("N"),
            Operation = plan.Operation,
            Status = "in_progress",
            PlanFingerprint = plan.StateFingerprint,
            AuthorizedActions = plan.Actions.Where(action => action.Mutates).Select(action => new InstallJournal.ActionRecord
            {
                Id = action.Id,
                Kind = action.Kind.ToString(),
                Target = action.Target,
                Identity = action.Identity,
                Description = action.Description,
            }).ToList(),
        };
        foreach (var action in plan.Actions)
        {
            if (action.Kind is PlanActionKind.InstallWhatBar or PlanActionKind.UpdateWhatBar)
            {
                var identity = environment.GetMsixIdentity(action.Target!);
                journal.Components.MsixName = identity?.Name;
                journal.Components.MsixPublisher = identity?.Publisher;
                journal.Components.MsixVersion = identity?.Version;
                journal.Components.MsixSha256 = environment.GetFileSha256(action.Target!);
            }
            if (action.Kind is PlanActionKind.InstallZapFast or PlanActionKind.UpdateZapFast)
            {
                var payload = PayloadIdentityValidator.TryRead(environment, action.Target!, out _);
                journal.Components.PayloadVersion = payload?.Version;
                journal.Components.PayloadTreeSha256 = payload?.TreeSha256;
                journal.Components.PayloadManifestSha256 = payload?.ManifestSha256;
            }
            if (action.Kind is PlanActionKind.ReplaceOfficialZapFast)
            {
                journal.Components.OfficialProductCode = action.Target;
            }
            if (action.Kind is PlanActionKind.WriteStartup)
            {
                journal.Components.StartupCommand = action.Target;
            }
            if (action.Kind is PlanActionKind.InstallUpdater or PlanActionKind.UpdateUpdater)
            {
                journal.Components.UpdaterSha256 = environment.GetFileSha256(action.Target!);
                journal.Components.UpdaterVersion = environment.GetFileVersion(action.Target!);
            }
            if (action.Kind is PlanActionKind.InstallSetup or PlanActionKind.UpdateSetup)
            {
                journal.Components.SetupSha256 = environment.GetFileSha256(action.Target!);
                journal.Components.SetupVersion = environment.GetFileVersion(action.Target!);
            }
        }
        if (!string.IsNullOrWhiteSpace(request.RecoveryPlanPath)
            && RecoveryPlanReader.TryLoad(environment, request.RecoveryPlanPath, detector.Detect().ProfileDirectories, out var recovery, out _))
        {
            journal.Components.RecoveryPlanPath = recovery!.PlanPath;
            journal.Components.RecoveryPlanSha256 = recovery.PlanSha256;
            journal.Components.RecoveryPlanArchiveSha256 = recovery.ArchiveBackupSha256;
            journal.Components.RecoveryPlanKeySha256 = recovery.CredentialKeyBackupSha256;
        }
        return journal;
    }

    private static InstallJournal.TransitionRecord Transition(
        InstallJournal.Record journal,
        PlanAction action,
        string kind,
        string phase,
        string source,
        string destination,
        string backup) => new()
    {
        Kind = kind,
        Phase = phase,
        ActionId = action.Id,
        Source = source,
        Destination = destination,
        Backup = backup,
        Identity = action.Identity,
    };

    private void MarkCompleted(InstallJournal.Record journal, string actionId)
    {
        if (!journal.CompletedActions.Contains(actionId, StringComparer.Ordinal))
        {
            journal.CompletedActions.Add(actionId);
        }
        InstallJournal.Write(environment, journal);
    }

    private static void QualificationPause(string phase)
    {
#if WHATBAR_QUALIFICATION
        if (string.Equals(
                Environment.GetEnvironmentVariable("WHATBAR_QUALIFICATION_HOLD"),
                phase,
                StringComparison.Ordinal))
        {
            var ready = Environment.GetEnvironmentVariable("WHATBAR_QUALIFICATION_READY");
            if (!string.IsNullOrWhiteSpace(ready))
            {
                File.WriteAllText(ready, phase);
            }
            Thread.Sleep(TimeSpan.FromMinutes(10));
        }
#endif
    }

    private void TryDelete(string path)
    {
        try
        {
            if (environment.DirectoryExists(path))
            {
                environment.DeleteDirectory(path);
            }
        }
        catch (Exception error)
        {
            environment.Log("Preserved a previous program directory because cleanup failed: " + error.Message);
        }
    }
}
