namespace WhatBar.Installer;

/// <summary>
/// Builds the complete action list before anything is changed. The default
/// command path is this dry-run plan; execution requires an explicit flag.
/// </summary>
public sealed class InstallerPlanner(IInstallerEnvironment environment)
{
    public InstallPlan Plan(InstallRequest request)
    {
        var state = new InstallationDetector(environment).Detect();
        var actions = new List<PlanAction>();
        var blockers = new List<string>();

        InstallerPolicy.ValidateRequest(request, blockers);
        if (blockers.Count > 0)
        {
            return new InstallPlan(false, actions, blockers, state.Fingerprint, "invalid");
        }

        if (state.Journal is { } journal)
        {
            // Use the document captured by the detector so the description,
            // identity, status, parsed authorization and fingerprint all come
            // from the same journal snapshot.
            var journalText = state.JournalText;
            var journalRecord = InstallJournal.ReadText(journalText);
            var journalFingerprint = string.IsNullOrWhiteSpace(journalText)
                ? null
                : InstallJournal.ComputeAuthorizationFingerprint(journalText);

            if (request.RecoverClear)
            {
                if (journalRecord is null)
                {
                    blockers.Add("The recovery journal could not be read; review the current state and try again.");
                    return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover");
                }
                if (request.ZapFastOnly)
                {
                    try
                    {
                        InstallerPolicy.ValidateJournal(journalRecord, backendOnly: true);
                    }
                    catch (InvalidOperationException error)
                    {
                        blockers.Add(error.Message);
                        return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover");
                    }
                }
                var clearFingerprint = journalFingerprint;
                actions.Add(new("a1", PlanActionKind.ClearJournal,
                    $"Discard the interrupted installation journal for {journal.Operation} ({journal.OperationId}); this does not restore or roll back any installation",
                    true));
                if (!request.ConfirmJournalClear)
                {
                    blockers.Add("Clearing the journal requires explicit confirmation. Clearing only discards the recovery record; it does not restore, roll back or undo the installation.");
                    return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover", clearFingerprint);
                }
                return new InstallPlan(true, actions, blockers, state.Fingerprint, "recover", clearFingerprint);
            }

            if (request.RecoverResume)
            {
                if (journalRecord is null)
                {
                    blockers.Add("The recovery journal could not be read; review the current state and try again.");
                    return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover");
                }
                if (!journal.CanResume)
                {
                    blockers.Add(journal.Unsupported
                        ? "The interrupted journal uses an unsupported schema and cannot be resumed safely. Only 'recover --clear' is available."
                        : "The interrupted journal is corrupt and cannot be resumed safely. Only 'recover --clear' is available.");
                    return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover");
                }
                try
                {
                    InstallerPolicy.ValidateJournal(journalRecord, request.ZapFastOnly);
                }
                catch (InvalidOperationException error)
                {
                    blockers.Add(error.Message);
                    return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover");
                }
                var resumeFingerprint = journalFingerprint;
                if (!journal.Interrupted)
                {
                    actions.Add(new("a1", PlanActionKind.ResumeJournal,
                        $"Confirm completed operation {journal.Operation} ({journal.OperationId}); no action is required", false));
                    return new InstallPlan(true, actions, blockers, state.Fingerprint, journal.Operation, resumeFingerprint);
                }
                actions.Add(new("a1", PlanActionKind.ResumeJournal,
                    $"Resume operation {journal.Operation} ({journal.OperationId}) using only its authorized actions and payload identities", false));
                return new InstallPlan(true, actions, blockers, state.Fingerprint, journal.Operation, resumeFingerprint);
            }

            // A completed journal is a historical record and must not block a
            // new operation. Only an interrupted journal requires resolution
            // before anything else can be planned.
            if (journal.Interrupted)
            {
                if (request.ZapFastOnly
                    && journalRecord is { CanResume: true }
                    && !InstallerPolicy.IsBackendOnlyOperation(journalRecord.Operation))
                {
                    blockers.Add("An interrupted combined installation was found. Resolve it with the original combined installer CLI before running backend-only setup.");
                }
                else
                {
                    blockers.Add("An interrupted installation was found. Run 'recover --resume' to continue the same authorized operation or 'recover --clear' to discard the journal (with explicit confirmation).");
                }
                return new InstallPlan(false, actions, blockers, state.Fingerprint, "recover");
            }
        }

        if (request.Recover)
        {
            actions.Add(new("a1", PlanActionKind.Report, "No interrupted installation journal was found", false));
            return new InstallPlan(true, actions, blockers, state.Fingerprint, "recover");
        }

        if (request.Uninstall)
        {
            return PlanUninstall(request, state, actions, blockers);
        }

        PlanAmbiguity(state, blockers);

        if (!request.ZapFastOnly)
        {
            if (!state.WidBar.Installed)
            {
                actions.Add(Next(actions, PlanActionKind.OpenWidBarStore,
                    $"WidBar is required; open the official Microsoft Store page ({InstallerPaths.WidBarStoreProductId})", false));
                blockers.Add("WidBar is not installed. Install WidBar from the Microsoft Store, then run the installer again.");
            }
            else if (state.WidBar.Version is { } widbarVersion && widbarVersion < new Version(1, 3, 0))
            {
                blockers.Add($"WidBar {widbarVersion} is too old; 1.3.x or newer is required.");
            }
        }
        else
        {
            actions.Add(Next(actions, PlanActionKind.Report,
                "Backend-only mode: the WhatBar Store package and WidBar are not installed, registered, updated or removed", false));
        }

        if (state.ZapFast.Running)
        {
            blockers.Add("ZapFast is running. Quit it before installing, upgrading or uninstalling; the installer never force-closes a session.");
        }
        foreach (var portable in state.ZapFast.Portable)
        {
            blockers.Add($"A separate portable ZapFast was found at {portable.PortableExecutablePath}. Remove it explicitly; the installer will not start or leave a second copy competing for the same account.");
        }

        var operation = DetermineOperation(request, state);
        ValidateRecoveryGate(request, state, blockers);
        if (!request.ZapFastOnly)
        {
            PlanWhatBar(request, state, actions, blockers);
        }
        PlanZapFast(request, state, actions, blockers);
        var backendManaged = actions.Any(action => action.Kind is PlanActionKind.InstallZapFast
                or PlanActionKind.UpdateZapFast
                or PlanActionKind.ReplaceOfficialZapFast)
            || (!request.ZapFastOnly && state.ZapFast.Compatibility.Count > 0);
        if (backendManaged)
        {
            PlanUpdater(request, actions, blockers, removing: false);
            PlanConsumerSetup(request, actions, blockers, removing: false);
            PlanStartup(request, state, actions, blockers);
        }

        actions.Add(Next(actions, PlanActionKind.PreserveData,
            "Never delete, move or overwrite the WhatsApp account, session, archive or settings directories: "
                + string.Join(", ", InstallerPaths.PreservedDirectories(environment.RoamingAppData, environment.LocalAppData)),
            false));

        return Scoped(new InstallPlan(blockers.Count == 0, actions, blockers, state.Fingerprint, operation), request);
    }

    private static InstallPlan Scoped(InstallPlan plan, InstallRequest request)
    {
        try
        {
            InstallerPolicy.ValidatePlan(plan, request);
            return plan;
        }
        catch (InvalidOperationException error)
        {
            var blockers = plan.Blockers.Concat([error.Message]).ToList();
            return new InstallPlan(false, plan.Actions, blockers, plan.StateFingerprint, plan.Operation);
        }
    }

    private static void PlanAmbiguity(DetectedState state, List<string> blockers)
    {
        if (state.ZapFast.Unverified.Count > 0)
        {
            blockers.Add("An unverified ZapFast Windows Installer entry was found. Its product identity could not be proven; refusing to replace or uninstall it.");
        }
        if (state.ZapFast.Official.Count > 1)
        {
            blockers.Add($"Multiple official ZapFast installations were found ({state.ZapFast.Official.Count}). Refusing an ambiguous replacement.");
        }
        if (state.ZapFast.Compatibility.Count > 1)
        {
            blockers.Add($"Multiple WhatBar-compatible ZapFast directories were found ({state.ZapFast.Compatibility.Count}). Refusing an ambiguous installation.");
        }
        if (state.ZapFast.Official.Count > 0 && state.ZapFast.Compatibility.Count > 0)
        {
            blockers.Add("An official ZapFast installation and a WhatBar-compatible installation are both present. Resolve one before changing either component.");
        }
        if (state.ZapFast.Portable.Count > 1)
        {
            blockers.Add($"Multiple portable ZapFast installations were found ({state.ZapFast.Portable.Count}). Refusing to choose one.");
        }
        if (state.ZapFast.Portable.Count > 0
            && (state.ZapFast.Official.Count > 0 || state.ZapFast.Compatibility.Count > 0))
        {
            blockers.Add("A portable ZapFast installation overlaps a registered backend. The portable copy shares the same account profile and single-instance slot.");
        }
    }

    private static string DetermineOperation(InstallRequest request, DetectedState state)
    {
        if (request.ZapFastOnly)
        {
            return state.ZapFast.Compatibility.Count > 0
                   && !string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory)
                ? "update-backend"
                : "install-backend";
        }
        if (state.ZapFast.Official.Count > 0 && request.ReplaceOfficial)
        {
            return "replace-official";
        }
        if (state.ZapFast.Compatibility.Count > 0 && !string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory))
        {
            return "update-compatibility";
        }
        return "install";
    }

    private void ValidateRecoveryGate(InstallRequest request, DetectedState state, List<string> blockers)
    {
        if (string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory) || state.ProfileDirectories.Count == 0)
        {
            return;
        }
        if (!RecoveryPlanReader.TryLoad(
                environment,
                request.RecoveryPlanPath,
                state.ProfileDirectories,
                out _,
                out var error))
        {
            blockers.Add(error);
        }
    }

    private void PlanWhatBar(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        if (string.IsNullOrWhiteSpace(request.WhatBarMsixPath))
        {
            if (!state.WhatBar.Installed)
            {
                blockers.Add("WhatBar is not installed and no MSIX path was supplied (--whatbar-msix).");
            }
            return;
        }
        if (!environment.FileExists(request.WhatBarMsixPath))
        {
            blockers.Add($"The WhatBar MSIX was not found: {request.WhatBarMsixPath}");
            return;
        }
        var identity = environment.GetMsixIdentity(request.WhatBarMsixPath);
        if (identity is null)
        {
            blockers.Add("The WhatBar MSIX identity could not be read. Refusing an unidentified package.");
            return;
        }
        if (!InstallerPaths.IsWhatBarPackageName(identity.Name))
        {
            blockers.Add($"The MSIX package identity is {identity.Name}, expected {InstallerPaths.WhatBarPackageName} or {InstallerPaths.LegacyWhatBarPackageName}.");
            return;
        }
        if (string.IsNullOrWhiteSpace(request.ExpectedMsixPublisher)
            || !identity.Publisher.Equals(request.ExpectedMsixPublisher, StringComparison.OrdinalIgnoreCase))
        {
            blockers.Add($"The MSIX publisher '{identity.Publisher}' does not match the expected publisher '{request.ExpectedMsixPublisher}'.");
            return;
        }
        if (!Version.TryParse(identity.Version, out var packageVersion))
        {
            blockers.Add($"The MSIX version '{identity.Version}' is not valid.");
            return;
        }
        if (state.WhatBar.Version is { } installed && installed > packageVersion)
        {
            blockers.Add($"The supplied WhatBar {packageVersion} is older than the installed {installed}; refusing a downgrade.");
            return;
        }
        var sha = environment.GetFileSha256(request.WhatBarMsixPath);
        if (string.IsNullOrWhiteSpace(sha))
        {
            blockers.Add("The WhatBar MSIX checksum could not be read.");
            return;
        }
        actions.Add(Next(actions,
            state.WhatBar.Installed ? PlanActionKind.UpdateWhatBar : PlanActionKind.InstallWhatBar,
            state.WhatBar.Installed
                ? $"Update the WhatBar MSIX {identity.Version} ({identity.Architecture}); identity and publisher verified, signature verification pending release signing"
                : $"Install the WhatBar MSIX {identity.Version} ({identity.Architecture}); identity and publisher verified, signature verification pending release signing",
            true,
            request.WhatBarMsixPath,
            $"msix:{identity.Name}|{identity.Publisher}|{identity.Version}|{sha}"));
    }

    private void PlanZapFast(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        var source = request.ZapFastSourceDirectory;
        var compatibility = state.ZapFast.Compatibility.FirstOrDefault();
        var official = state.ZapFast.Official.FirstOrDefault();
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var targetExists = environment.DirectoryExists(target) || environment.FileExists(target);

        if (state.ZapFast.Portable.Count > 0 || state.ZapFast.Unverified.Count > 0)
        {
            return;
        }

        if (compatibility is not null)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                actions.Add(Next(actions, PlanActionKind.Report,
                    "The WhatBar-compatible ZapFast is installed; no backend package was supplied for an update", false));
                return;
            }
            if (compatibility.PayloadTreeHash is null)
            {
                blockers.Add("The installed compatibility payload has no verified manifest; refusing a replacement it cannot identify.");
                return;
            }
            if (!ValidatePayload(request, source, out var identity, out var error))
            {
                blockers.Add(error);
                return;
            }
            if (!environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData)))
            {
                blockers.Add("The compatibility program folder has no WhatBar ownership marker; refusing to replace an unowned directory.");
                return;
            }
            if (PathSafety.Overlaps(source, target))
            {
                blockers.Add("The payload source overlaps the installed program directory.");
                return;
            }
            actions.Add(Next(actions, PlanActionKind.UpdateZapFast,
                $"Replace the WhatBar-compatible ZapFast {compatibility.Version} program files with {identity!.Version} using staged replacement; account data is untouched",
                true,
                source,
                $"payload:{identity.TreeSha256}"));
            return;
        }

        if (official is not null)
        {
            if (!request.ReplaceOfficial)
            {
                blockers.Add("An official ZapFast installation was found. Review the explicit replacement plan and pass --replace-official only after accepting that the official program files will be removed (account data is preserved).");
                return;
            }
            if (!InstallerPaths.IsProductCode(ProductCodeOf(official)))
            {
                blockers.Add("The official ZapFast product code could not be proven; refusing an uninstall it cannot identify.");
                return;
            }
            if (string.IsNullOrWhiteSpace(source))
            {
                blockers.Add("Replacing the official ZapFast requires a compatible ZapFast directory (--zapfast-dir).");
                return;
            }
            if (!ValidatePayload(request, source, out var identity, out var error))
            {
                blockers.Add(error);
                return;
            }
            if (targetExists)
            {
                blockers.Add($"The compatibility destination already exists without a verified compatibility installation: {target}");
                return;
            }
            actions.Add(Next(actions, PlanActionKind.InstallZapFast,
                $"Stage and install the WhatBar-compatible ZapFast {identity!.Version} in a WhatBar-owned folder before removing the official program files",
                true,
                source,
                $"payload:{identity.TreeSha256}"));
            actions.Add(Next(actions, PlanActionKind.ReplaceOfficialZapFast,
                $"Remove the verified official ZapFast program files for product {official.ProductCode}; account, session, archive and settings are preserved",
                true,
                official.ProductCode,
                official.Identity));
            return;
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            blockers.Add("No ZapFast installation was found and no compatible ZapFast directory was supplied (--zapfast-dir).");
            return;
        }
        if (!ValidatePayload(request, source, out var freshIdentity, out var freshError))
        {
            blockers.Add(freshError);
            return;
        }
        if (targetExists)
        {
            blockers.Add($"The compatibility destination already exists without a verified compatibility marker: {target}");
            return;
        }
        actions.Add(Next(actions, PlanActionKind.InstallZapFast,
            $"Stage and install the WhatBar-compatible ZapFast {freshIdentity!.Version} in a WhatBar-owned folder",
            true,
            source,
            $"payload:{freshIdentity.TreeSha256}"));
    }

    private bool ValidatePayload(InstallRequest request, string source, out PayloadIdentity? identity, out string error)
    {
        identity = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(request.ExpectedZapFastVersion)
            || !Version.TryParse(request.ExpectedZapFastVersion, out var expected))
        {
            error = "The expected compatible ZapFast version is required (--zapfast-version).";
            return false;
        }
        try
        {
            PathSafety.Canonical(source);
            PathSafety.EnsureNoReparsePoints(environment, source);
        }
        catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            error = failure.Message;
            return false;
        }
        identity = PayloadIdentityValidator.Validate(environment, source, expected, out error);
        return identity is not null;
    }

    private static string ProductCodeOf(ZapFastInstallation official) =>
        official.ProductCode?.Trim() ?? string.Empty;

    private void PlanUpdater(
        InstallRequest request,
        List<PlanAction> actions,
        List<string> blockers,
        bool removing)
    {
        var target = InstallerPaths.UpdaterPath(environment.LocalAppData);
        var targetExists = environment.FileExists(target);
        if (removing)
        {
            if (targetExists)
            {
                actions.Add(Next(actions, PlanActionKind.RemoveUpdater,
                    "Remove the WhatBar update helper as part of the journaled backend uninstall",
                    true, target, "updater:" + environment.GetFileSha256(target)));
            }
            return;
        }
        if (string.IsNullOrWhiteSpace(request.UpdaterSourcePath))
        {
            if (request.RequireUpdater)
            {
                blockers.Add("The next WhatBar-Installer.exe was not supplied; refusing to complete an installation without its update helper.");
            }
            else
            {
                actions.Add(Next(actions, PlanActionKind.Report,
                    "No update helper source was supplied; the existing helper is left unchanged", false));
            }
            return;
        }
        var source = request.UpdaterSourcePath;
        if (!environment.FileExists(source))
        {
            blockers.Add($"The next update helper was not found: {source}");
            return;
        }
        if (!Path.GetFileName(source).Equals("WhatBar-Installer.exe", StringComparison.OrdinalIgnoreCase))
        {
            blockers.Add("The update helper source must be named WhatBar-Installer.exe.");
            return;
        }
        var sourceHash = environment.GetFileSha256(source);
        if (string.IsNullOrWhiteSpace(sourceHash))
        {
            blockers.Add("The update helper checksum could not be read.");
            return;
        }
        if (targetExists && string.Equals(environment.GetFileSha256(target), sourceHash, StringComparison.OrdinalIgnoreCase))
        {
            actions.Add(Next(actions, PlanActionKind.Report,
                "The installed WhatBar update helper already matches this release", false));
            return;
        }
        actions.Add(Next(actions,
            targetExists ? PlanActionKind.UpdateUpdater : PlanActionKind.InstallUpdater,
            targetExists
                ? "Replace the WhatBar update helper inside the journaled operation"
                : "Install the WhatBar update helper inside the journaled operation",
            true, source, $"updater:{sourceHash.ToUpperInvariant()}"));
    }

    private void PlanConsumerSetup(
        InstallRequest request,
        List<PlanAction> actions,
        List<string> blockers,
        bool removing)
    {
        var target = InstallerPaths.ConsumerSetupPath(environment.LocalAppData);
        var targetExists = environment.FileExists(target);
        if (removing)
        {
            if (targetExists)
            {
                actions.Add(Next(actions, PlanActionKind.RemoveSetup,
                    "Remove the WhatBar consumer setup app as part of the journaled backend uninstall",
                    true, target, "setup:" + environment.GetFileSha256(target)));
            }
            return;
        }
        if (string.IsNullOrWhiteSpace(request.SetupSourcePath))
        {
            if (request.RequireSetup)
            {
                blockers.Add("The next WhatBar-Backend-Setup.exe was not supplied; refusing to complete an installation without its consumer setup app.");
            }
            else
            {
                actions.Add(Next(actions, PlanActionKind.Report,
                    "No consumer setup app source was supplied; the existing setup app is left unchanged", false));
            }
            return;
        }
        var source = request.SetupSourcePath;
        if (!environment.FileExists(source))
        {
            blockers.Add($"The next consumer setup app was not found: {source}");
            return;
        }
        if (!Path.GetFileName(source).Equals("WhatBar-Backend-Setup.exe", StringComparison.OrdinalIgnoreCase))
        {
            blockers.Add("The consumer setup app source must be named WhatBar-Backend-Setup.exe.");
            return;
        }
        var sourceHash = environment.GetFileSha256(source);
        if (string.IsNullOrWhiteSpace(sourceHash))
        {
            blockers.Add("The consumer setup app checksum could not be read.");
            return;
        }
        if (targetExists && string.Equals(environment.GetFileSha256(target), sourceHash, StringComparison.OrdinalIgnoreCase))
        {
            actions.Add(Next(actions, PlanActionKind.Report,
                "The installed WhatBar setup app already matches this release", false));
            return;
        }
        actions.Add(Next(actions,
            targetExists ? PlanActionKind.UpdateSetup : PlanActionKind.InstallSetup,
            targetExists
                ? "Replace the WhatBar setup app inside the journaled operation"
                : "Install the WhatBar setup app inside the journaled operation",
            true, source, $"setup:{sourceHash.ToUpperInvariant()}"));
    }

    private void PlanStartup(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        var canonical = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        var ownedRuns = state.RunEntries.Where(entry => StartupInventory.IsOwned(entry, canonical)).ToList();
        var ownedShortcuts = state.StartupShortcuts.Where(shortcut => StartupInventory.IsOwned(shortcut, canonical)).ToList();
        foreach (var entry in ownedRuns.Where(entry => !entry.Source.Equals("HKCU Run", StringComparison.OrdinalIgnoreCase)))
        {
            blockers.Add($"A WhatBar startup value exists outside the current user's Run key and cannot be removed safely: {entry.Source} '{entry.Name}'");
        }
        var foreignOwnedNames = state.RunEntries
            .Where(entry => StartupInventory.IsOwnedName(entry.Name) && !StartupInventory.IsOwned(entry, canonical))
            .Cast<object>()
            .Concat(state.StartupShortcuts
                .Where(shortcut => StartupInventory.IsOwnedName(shortcut.Name) && !StartupInventory.IsOwned(shortcut, canonical)))
            .ToList();
        if (foreignOwnedNames.Count > 0)
        {
            blockers.Add("A startup entry uses the WhatBar name but points at a different executable. It belongs to another installation and will not be deleted.");
        }
        foreach (var shortcut in ownedShortcuts.Where(shortcut =>
                     !PathSafety.IsUnderOrEqual(PathSafety.Canonical(shortcut.Path), PathSafety.Canonical(environment.StartupFolder))))
        {
            blockers.Add($"A WhatBar startup shortcut exists outside the current user's Startup folder: {shortcut.Path}");
        }

        var otherZapFastRuns = state.RunEntries
            .Where(entry => StartupInventory.TargetsZapFast(entry) && !StartupInventory.IsOwned(entry, canonical))
            .ToList();
        var otherZapFastShortcuts = state.StartupShortcuts
            .Where(shortcut => StartupInventory.TargetsZapFast(shortcut) && !StartupInventory.IsOwned(shortcut, canonical))
            .ToList();
        var official = state.ZapFast.Official.FirstOrDefault();

        if (request.NoStartup)
        {
            RemoveEntries(actions, ownedRuns, ownedShortcuts, "Remove the WhatBar-owned");
            if (request.ReplaceOfficial && official is not null)
            {
                RemoveVerifiedOfficialEntries(actions, otherZapFastRuns, otherZapFastShortcuts, official, blockers, environment.StartupFolder);
            }
            else if (otherZapFastRuns.Count + otherZapFastShortcuts.Count > 0)
            {
                actions.Add(Next(actions, PlanActionKind.RetainStartup,
                    "An existing ZapFast startup entry is left untouched because startup is disabled for this installation", false));
            }
            return;
        }

        if (request.ReplaceOfficial && official is not null)
        {
            RemoveVerifiedOfficialEntries(actions, otherZapFastRuns, otherZapFastShortcuts, official, blockers, environment.StartupFolder);
        }
        else if (otherZapFastRuns.Count + otherZapFastShortcuts.Count > 0)
        {
            blockers.Add("A non-WhatBar ZapFast startup entry exists. Resolve it explicitly before adding a second entry.");
        }

        var correct = ownedRuns.Count == 1
            && ownedShortcuts.Count == 0
            && StartupInventory.HasExactCommand(ownedRuns[0], canonical);
        if (correct)
        {
            return;
        }

        RemoveEntries(actions, ownedRuns, ownedShortcuts, "Normalize the WhatBar-owned");
        actions.Add(Next(actions, PlanActionKind.WriteStartup,
            $"Write one startup entry '{InstallerPaths.StartupValueName}': {StartupInventory.Command(canonical)}",
            true,
            StartupInventory.Command(canonical)));
    }

    private static void RemoveVerifiedOfficialEntries(
        List<PlanAction> actions,
        IReadOnlyList<StartupEntry> runs,
        IReadOnlyList<StartupShortcut> shortcuts,
        ZapFastInstallation official,
        List<string> blockers,
        string startupFolder)
    {
        foreach (var entry in runs)
        {
            if (!entry.Source.Equals("HKCU Run", StringComparison.OrdinalIgnoreCase))
            {
                blockers.Add($"A machine-wide official startup value must be removed manually before replacement: {entry.Name}");
                continue;
            }
            if (!StartupInventory.TargetsOfficial(entry, official.ExecutablePath))
            {
                blockers.Add($"A ZapFast startup entry does not point at the verified official executable and will not be deleted: {entry.Name}");
                continue;
            }
            actions.Add(new($"a{actions.Count + 1}", PlanActionKind.RemoveOfficialStartup,
                $"Remove the verified official ZapFast startup value '{entry.Name}'", true, $"run:{entry.Name}", entry.Command));
        }
        foreach (var shortcut in shortcuts)
        {
            if (!PathSafety.IsUnderOrEqual(PathSafety.Canonical(shortcut.Path), PathSafety.Canonical(startupFolder)))
            {
                blockers.Add($"A machine-wide official startup shortcut must be removed manually before replacement: {shortcut.Path}");
                continue;
            }
            if (!StartupInventory.TargetsOfficial(shortcut, official.ExecutablePath))
            {
                blockers.Add($"A ZapFast startup shortcut does not point at the verified official executable and will not be deleted: {shortcut.Path}");
                continue;
            }
            actions.Add(new($"a{actions.Count + 1}", PlanActionKind.RemoveOfficialStartup,
                $"Remove the verified official ZapFast startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}",
                $"{shortcut.TargetPath}|{shortcut.Arguments}"));
        }
    }

    private static void RemoveEntries(
        List<PlanAction> actions,
        IReadOnlyList<StartupEntry> runs,
        IReadOnlyList<StartupShortcut> shortcuts,
        string prefix)
    {
        foreach (var entry in runs)
        {
            actions.Add(new($"a{actions.Count + 1}", PlanActionKind.RemoveStartup,
                $"{prefix} startup value '{entry.Name}'", true, $"run:{entry.Name}", entry.Command));
        }
        foreach (var shortcut in shortcuts)
        {
            actions.Add(new($"a{actions.Count + 1}", PlanActionKind.RemoveStartup,
                $"{prefix} startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}",
                $"{shortcut.TargetPath}|{shortcut.Arguments}"));
        }
    }

    private InstallPlan PlanUninstall(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        if (state.ZapFast.Running)
        {
            blockers.Add("ZapFast is running. Quit it before uninstalling; the installer never force-closes a session.");
        }

        var removeWhatBar = request.UninstallWhatBar || (!request.UninstallWhatBar && !request.UninstallZapFast);
        var removeZapFast = request.UninstallZapFast || (!request.UninstallWhatBar && !request.UninstallZapFast);
        if (removeZapFast
            && (state.ZapFast.Unverified.Count > 0
                || state.ZapFast.Official.Count > 1
                || state.ZapFast.Compatibility.Count > 1))
        {
            blockers.Add("The ZapFast installation is ambiguous or unverified; refusing an uninstall it cannot identify safely.");
        }

        var compatibility = state.ZapFast.Compatibility.FirstOrDefault();
        var official = state.ZapFast.Official.FirstOrDefault();

        if (removeWhatBar && state.WhatBar.Installed)
        {
            actions.Add(Next(actions, PlanActionKind.UninstallWhatBar,
                "Remove the WhatBar MSIX; package-local widget data may be removed by Windows, WhatsApp account data is not touched",
                true,
                state.WhatBar.PackageFullName ?? InstallerPaths.WhatBarPackageName));
        }
        if (removeZapFast && compatibility is not null)
        {
            actions.Add(Next(actions, PlanActionKind.UninstallZapFast,
                $"Remove the WhatBar-compatible ZapFast {compatibility.Version} program files using a recoverable journal; account, session, archive and settings are preserved",
                true,
                compatibility.InstallFolder,
                compatibility.Identity));
        }
        else if (removeZapFast && official is not null)
        {
            actions.Add(Next(actions, PlanActionKind.Report,
                "The official ZapFast installation is not removed by this installer; use its own uninstaller if desired", false));
        }
        if (removeZapFast)
        {
            PlanUpdater(request, actions, blockers, removing: true);
            PlanConsumerSetup(request, actions, blockers, removing: true);
        }

        var canonical = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        var ownedRuns = state.RunEntries.Where(entry => StartupInventory.IsOwned(entry, canonical)).ToList();
        var ownedShortcuts = state.StartupShortcuts.Where(shortcut => StartupInventory.IsOwned(shortcut, canonical)).ToList();
        foreach (var entry in ownedRuns.Where(entry => !entry.Source.Equals("HKCU Run", StringComparison.OrdinalIgnoreCase)))
        {
            blockers.Add($"A WhatBar startup value exists outside the current user's Run key and cannot be removed safely: {entry.Source} '{entry.Name}'");
        }
        foreach (var shortcut in ownedShortcuts.Where(shortcut =>
                     !PathSafety.IsUnderOrEqual(PathSafety.Canonical(shortcut.Path), PathSafety.Canonical(environment.StartupFolder))))
        {
            blockers.Add($"A WhatBar startup shortcut exists outside the current user's Startup folder: {shortcut.Path}");
        }
        var retainedBackend = !removeZapFast && compatibility is not null;
        if (retainedBackend)
        {
            foreach (var entry in ownedRuns)
            {
                actions.Add(Next(actions, PlanActionKind.RetainStartup,
                    $"Keep the retained backend's startup value '{entry.Name}' while WhatBar alone is removed", false));
            }
            foreach (var shortcut in ownedShortcuts)
            {
                actions.Add(Next(actions, PlanActionKind.RetainStartup,
                    $"Keep the retained backend's startup shortcut '{shortcut.Name}' while WhatBar alone is removed", false));
            }
        }
        else
        {
            RemoveEntries(actions, ownedRuns, ownedShortcuts, "Remove the WhatBar-owned");
        }

        actions.Add(Next(actions, PlanActionKind.PreserveData,
            "Preserve every WhatsApp account, session, archive and settings directory: "
                + string.Join(", ", InstallerPaths.PreservedDirectories(environment.RoamingAppData, environment.LocalAppData)),
            false));

        var operation = removeWhatBar && removeZapFast
            ? "uninstall-all"
            : removeWhatBar ? "uninstall-whatbar" : "uninstall-zapfast";
        return Scoped(new InstallPlan(blockers.Count == 0, actions, blockers, state.Fingerprint, operation), request);
    }

    private static PlanAction Next(List<PlanAction> actions, PlanActionKind kind, string description, bool mutates, string? target = null, string? identity = null) =>
        new($"a{actions.Count + 1}", kind, description, mutates, target, identity);
}
