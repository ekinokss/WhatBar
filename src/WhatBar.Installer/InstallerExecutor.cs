namespace WhatBar.Installer;

/// <summary>
/// Executes a plan only after the user asks for it. Mutations are serialized by
/// a per-user lock, revalidated before destructive actions, and recorded in a
/// versioned journal together with the exact directory transition in progress.
/// </summary>
public sealed class InstallerExecutor(IInstallerEnvironment environment)
{
    private readonly InstallationDetector detector = new(environment);

    public bool Execute(InstallPlan plan, InstallRequest request)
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
            if (plan.Actions.Count == 1 && plan.Actions[0].Kind == PlanActionKind.ClearJournal)
            {
                environment.ClearJournal();
                environment.Log("Discarded the interrupted installation journal. No installation was restored or rolled back.");
                return true;
            }
            if (plan.Actions.Any(action => action.Kind == PlanActionKind.ResumeJournal))
            {
                return Resume(plan, request);
            }
            try
            {
                return Apply(plan, request);
            }
            catch (Exception error)
            {
                environment.Log("Installer failed before the journaled operation could start: " + error.Message);
                return false;
            }
        }
    }

    private bool Apply(InstallPlan plan, InstallRequest request)
    {
        var current = detector.Detect();
        if (!current.Fingerprint.Equals(plan.StateFingerprint, StringComparison.Ordinal))
        {
            environment.Log("Refusing to apply: the machine state changed after the plan was reviewed. Run the plan again.");
            return false;
        }
        try
        {
            ValidateActionIdentities(plan.Actions, request);
            RevalidateRecoveryPrecondition(request);
        }
        catch (Exception error)
        {
            environment.Log("Refusing to apply: " + error.Message);
            return false;
        }

        var journal = CreateJournal(plan, request);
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

    private bool Resume(InstallPlan plan, InstallRequest request)
    {
        var journal = InstallJournal.Read(environment);
        if (journal is null || !journal.CanResume)
        {
            environment.Log("Refusing to resume: the journal is missing, corrupt or uses an unsupported schema.");
            return false;
        }
        if (journal.Status == "completed")
        {
            environment.Log("The recorded operation is already complete; no action is required.");
            return true;
        }
        try
        {
            ValidateJournalOperation(journal);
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
            ValidateRecoveryPrecondition(journal);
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

        journal.Transition = Transition(journal, action, "replace", "staging", source, destination, backup);
        InstallJournal.Write(environment, journal);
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
            }
            environment.MoveDirectory(staging, destination);
            journal.Transition.Phase = "activated";
            InstallJournal.Write(environment, journal);
            WriteMarker();
            journal.Transition.Phase = "committed";
            InstallJournal.Write(environment, journal);
            TryDelete(backup);
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
        }
        catch
        {
            RollBackBackend(staging, destination, backup, update);
            journal.Transition ??= Transition(journal, action, "replace", "failed", source, destination, backup);
            journal.Transition.Phase = "failed";
            throw;
        }
    }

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
        InstallJournal.Write(environment, journal);
        environment.MoveDirectory(directory, backup);
        journal.Transition.Phase = "backup_moved";
        InstallJournal.Write(environment, journal);
        environment.DeleteDirectory(backup);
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
        var action = journal.AuthorizedActions.FirstOrDefault(record => record.Id == transition.ActionId);
        if (action is null)
        {
            throw new InvalidOperationException("The transition does not reference an authorized action.");
        }
        var destination = transition.Destination ?? throw new InvalidOperationException("Transition destination is missing.");
        var staging = transition.Source is null ? null : destination + ".staging-" + journal.OperationId[..Math.Min(8, journal.OperationId.Length)];
        var backup = transition.Backup ?? throw new InvalidOperationException("Transition backup is missing.");
        PathSafety.EnsureProgramDirectory(environment, destination, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        PathSafety.EnsureProgramDirectory(environment, backup, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        if (staging is not null)
        {
            PathSafety.EnsureProgramDirectory(environment, staging, InstallerPaths.ZapFastProgramRoot(environment.LocalAppData));
        }

        if (transition.Kind == "uninstall")
        {
            if (environment.DirectoryExists(backup))
            {
                environment.DeleteDirectory(backup);
                journal.Transition = null;
                journal.CompletedActions.Add(action.Id);
                InstallJournal.Write(environment, journal);
                environment.Log("Completed the authorized interrupted uninstall transition.");
                return;
            }
            journal.Transition = null;
            InstallJournal.Write(environment, journal);
            environment.Log("The uninstall had not moved the program directory yet; it will be retried.");
            return;
        }
        if (transition.Kind != "replace")
        {
            throw new InvalidOperationException($"Unknown transition kind: {transition.Kind}");
        }

        switch (transition.Phase)
        {
            case "failed":
                if (environment.DirectoryExists(backup) && !environment.DirectoryExists(destination))
                {
                    environment.MoveDirectory(backup, destination);
                }
                if (staging is not null)
                {
                    TryDelete(staging);
                }
                journal.Transition = null;
                InstallJournal.Write(environment, journal);
                environment.Log("Cleared a failed replacement transition; the previous program directory is preserved.");
                return;
            case "staging":
            case "staged":
                if (environment.DirectoryExists(backup) && !environment.DirectoryExists(destination))
                {
                    environment.MoveDirectory(backup, destination);
                }
                if (staging is not null)
                {
                    TryDelete(staging);
                }
                journal.Transition = null;
                InstallJournal.Write(environment, journal);
                environment.Log("Discarded an incomplete staging directory; the previous program directory is preserved.");
                return;
            case "backup_moved":
                if (staging is null || !environment.DirectoryExists(staging))
                {
                    if (!environment.DirectoryExists(destination) && environment.DirectoryExists(backup))
                    {
                        environment.MoveDirectory(backup, destination);
                    }
                    journal.Transition = null;
                    InstallJournal.Write(environment, journal);
                    throw new InvalidOperationException("The staged replacement is missing; the previous installation was restored.");
                }
                environment.MoveDirectory(staging, destination);
                WriteMarker();
                transition.Phase = "committed";
                InstallJournal.Write(environment, journal);
                TryDelete(backup);
                journal.Transition = null;
                journal.CompletedActions.Add(action.Id);
                InstallJournal.Write(environment, journal);
                environment.Log("Completed the authorized interrupted replacement transition.");
                return;
            case "activated":
                WriteMarker();
                transition.Phase = "committed";
                InstallJournal.Write(environment, journal);
                TryDelete(backup);
                journal.Transition = null;
                journal.CompletedActions.Add(action.Id);
                InstallJournal.Write(environment, journal);
                environment.Log("Committed the activated replacement and removed the preserved previous directory.");
                return;
            case "committed":
            case "cleanup_pending":
                TryDelete(backup);
                journal.Transition = null;
                journal.CompletedActions.Add(action.Id);
                InstallJournal.Write(environment, journal);
                environment.Log("Removed the preserved previous directory from the committed replacement.");
                return;
            default:
                throw new InvalidOperationException($"Unknown replacement transition phase: {transition.Phase}");
        }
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

    private static void ValidateJournalOperation(InstallJournal.Record journal)
    {
        var knownOperations = new[]
        {
            "install",
            "replace-official",
            "update-compatibility",
            "uninstall-all",
            "uninstall-whatbar",
            "uninstall-zapfast",
        };
        if (!knownOperations.Contains(journal.Operation, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"The journal operation is not recognized: {journal.Operation}");
        }
        var kinds = new List<PlanActionKind>();
        foreach (var record in journal.AuthorizedActions)
        {
            if (!Enum.TryParse<PlanActionKind>(record.Kind, out var kind))
            {
                throw new InvalidOperationException($"The journal contains an unknown action: {record.Kind}");
            }
            kinds.Add(kind);
        }
        var installing = kinds.Any(kind => kind is PlanActionKind.InstallWhatBar or PlanActionKind.UpdateWhatBar
            or PlanActionKind.InstallZapFast or PlanActionKind.UpdateZapFast or PlanActionKind.ReplaceOfficialZapFast);
        var uninstalling = kinds.Any(kind => kind is PlanActionKind.UninstallWhatBar or PlanActionKind.UninstallZapFast);
        if (journal.Operation.StartsWith("uninstall", StringComparison.Ordinal) && installing)
        {
            throw new InvalidOperationException("The journal operation and its authorized install actions disagree.");
        }
        if (!journal.Operation.StartsWith("uninstall", StringComparison.Ordinal) && uninstalling)
        {
            throw new InvalidOperationException("The journal operation and its authorized uninstall actions disagree.");
        }
        if (journal.Operation == "replace-official"
            && !kinds.Contains(PlanActionKind.ReplaceOfficialZapFast))
        {
            throw new InvalidOperationException("The journal operation is missing its official-replacement action.");
        }
        if (journal.Operation == "update-compatibility"
            && !kinds.Contains(PlanActionKind.UpdateZapFast))
        {
            throw new InvalidOperationException("The journal operation is missing its compatibility-update action.");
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
        if (!actual.Name.Equals(InstallerPaths.WhatBarPackageName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The MSIX identity is {actual.Name}, expected {InstallerPaths.WhatBarPackageName}.");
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
        }
        if (!string.IsNullOrWhiteSpace(request.RecoveryPlanPath)
            && RecoveryPlanReader.TryLoad(environment, request.RecoveryPlanPath, detector.Detect().ProfileDirectories, out var recovery, out _))
        {
            journal.Components.RecoveryPlanPath = recovery!.PlanPath;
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
