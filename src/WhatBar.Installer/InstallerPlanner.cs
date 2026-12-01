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

        if (state.Journal?.Interrupted == true)
        {
            if (request.RecoverClear)
            {
                actions.Add(new(PlanActionKind.ClearJournal, "Clear the interrupted installation journal", true));
                return new InstallPlan(true, actions, blockers);
            }
            if (!request.RecoverResume)
            {
                blockers.Add("An interrupted installation was found. Run 'recover --resume' to continue or 'recover --clear' to discard the journal.");
                return new InstallPlan(false, actions, blockers);
            }
            actions.Add(new(PlanActionKind.ResumeJournal, "Resume the interrupted installation journal", false));
        }
        else if (request.Recover)
        {
            actions.Add(new(PlanActionKind.Report, "No interrupted installation journal was found", false));
            return new InstallPlan(true, actions, blockers);
        }

        if (request.Uninstall)
        {
            return PlanUninstall(request, state, actions, blockers);
        }

        if (!state.WidBar.Installed)
        {
            actions.Add(new(PlanActionKind.OpenWidBarStore, $"WidBar is required; open the official Microsoft Store page ({InstallerPaths.WidBarStoreProductId})", false));
            blockers.Add("WidBar is not installed. Install WidBar from the Microsoft Store, then run the installer again.");
        }
        else if (state.WidBar.Version is { } widbarVersion && widbarVersion < new Version(1, 3, 0))
        {
            blockers.Add($"WidBar {widbarVersion} is too old; 1.3.x or newer is required.");
        }

        if (state.ZapFast.Running)
        {
            blockers.Add("ZapFast is running. Quit it before installing, upgrading or uninstalling; the installer never force-closes a session.");
        }
        if (state.ZapFast.Kind is ZapFastKind.OfficialMsi or ZapFastKind.Compatibility
            && state.ZapFast.PortableExecutablePath is not null)
        {
            blockers.Add($"A separate portable ZapFast was found at {state.ZapFast.PortableExecutablePath}. Remove it explicitly; the installer will not start or leave a second copy competing for the same account.");
        }

        PlanWhatBar(request, state, actions, blockers);
        PlanZapFast(request, state, actions, blockers);
        PlanStartup(request, state, actions, blockers);

        actions.Add(new(
            PlanActionKind.PreserveData,
            "Never delete, move or overwrite the WhatsApp account, session, archive or settings directories: "
                + string.Join(", ", InstallerPaths.PreservedDirectories(environment.RoamingAppData, environment.LocalAppData)),
            false));

        return new InstallPlan(blockers.Count == 0, actions, blockers);
    }

    private void PlanWhatBar(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        if (string.IsNullOrWhiteSpace(request.WhatBarMsixPath))
        {
            if (!state.WhatBar.Installed)
            {
                blockers.Add("WhatBar is not installed and no signed MSIX path was supplied (--whatbar-msix).");
            }
            return;
        }
        if (!environment.FileExists(request.WhatBarMsixPath))
        {
            blockers.Add($"The WhatBar MSIX was not found: {request.WhatBarMsixPath}");
            return;
        }
        actions.Add(new(
            state.WhatBar.Installed ? PlanActionKind.UpdateWhatBar : PlanActionKind.InstallWhatBar,
            state.WhatBar.Installed
                ? "Update the WhatBar MSIX, preserving package data and settings"
                : "Install the WhatBar MSIX",
            true,
            request.WhatBarMsixPath));
    }

    private void PlanZapFast(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        var source = request.ZapFastSourceDirectory;
        switch (state.ZapFast.Kind)
        {
            case ZapFastKind.Compatibility:
                if (string.IsNullOrWhiteSpace(source))
                {
                    actions.Add(new(PlanActionKind.Report, "The WhatBar-compatible ZapFast is installed; no backend package was supplied for an update", false));
                    return;
                }
                if (!environment.FileExists(Path.Combine(source, "zapfast.exe")))
                {
                    blockers.Add($"The compatible ZapFast directory has no zapfast.exe: {source}");
                    return;
                }
                actions.Add(new(PlanActionKind.InstallZapFast, "Update the WhatBar-compatible ZapFast program files, preserving account data", true, source));
                return;

            case ZapFastKind.OfficialMsi:
                if (!request.ReplaceOfficial)
                {
                    blockers.Add("An official ZapFast installation was found. Review the explicit replacement plan and pass --replace-official only after accepting that the official program files will be removed (account data is preserved).");
                    return;
                }
                if (string.IsNullOrWhiteSpace(source))
                {
                    blockers.Add("Replacing the official ZapFast requires a compatible ZapFast directory (--zapfast-dir).");
                    return;
                }
                if (!environment.FileExists(Path.Combine(source, "zapfast.exe")))
                {
                    blockers.Add($"The compatible ZapFast directory has no zapfast.exe: {source}");
                    return;
                }
                if (string.IsNullOrWhiteSpace(state.ZapFast.ProductCode))
                {
                    blockers.Add("The official ZapFast product code could not be resolved; refusing an uninstall it cannot identify.");
                    return;
                }
                actions.Add(new(
                    PlanActionKind.ReplaceOfficialZapFast,
                    $"Remove the official ZapFast program files for product {state.ZapFast.ProductCode}; account, session, archive and settings are preserved",
                    true,
                    state.ZapFast.ProductCode));
                actions.Add(new(PlanActionKind.InstallZapFast, "Install the WhatBar-compatible ZapFast in a WhatBar-owned folder", true, source));
                return;

            case ZapFastKind.Portable:
                blockers.Add("A portable ZapFast was found. It shares the same account profile and single-instance slot; remove it explicitly before installing the compatible backend. Two copies must never be started.");
                return;

            case ZapFastKind.None:
                if (string.IsNullOrWhiteSpace(source))
                {
                    blockers.Add("No ZapFast installation was found and no compatible ZapFast directory was supplied (--zapfast-dir).");
                    return;
                }
                if (!environment.FileExists(Path.Combine(source, "zapfast.exe")))
                {
                    blockers.Add($"The compatible ZapFast directory has no zapfast.exe: {source}");
                    return;
                }
                actions.Add(new(PlanActionKind.InstallZapFast, "Install the WhatBar-compatible ZapFast in a WhatBar-owned folder", true, source));
                return;

            default:
                blockers.Add($"Unsupported ZapFast state: {state.ZapFast.Kind}");
                return;
        }
    }

    private void PlanStartup(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        var ownedRuns = state.RunEntries.Where(StartupInventory.IsWhatBarOwned).ToList();
        var ownedShortcuts = state.StartupShortcuts.Where(StartupInventory.IsWhatBarOwned).ToList();
        var officialRuns = state.RunEntries.Where(entry => StartupInventory.IsZapFastCommand(entry) && !StartupInventory.IsWhatBarOwned(entry)).ToList();
        var officialShortcuts = state.StartupShortcuts.Where(shortcut => StartupInventory.IsZapFastShortcut(shortcut) && !StartupInventory.IsWhatBarOwned(shortcut)).ToList();

        if (request.NoStartup)
        {
            foreach (var entry in ownedRuns)
            {
                actions.Add(new(PlanActionKind.RemoveStartup, $"Remove the WhatBar-owned startup value '{entry.Name}'", true, $"run:{entry.Name}"));
            }
            foreach (var shortcut in ownedShortcuts)
            {
                actions.Add(new(PlanActionKind.RemoveStartup, $"Remove the WhatBar-owned startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}"));
            }
            if (request.ReplaceOfficial)
            {
                foreach (var entry in officialRuns)
                {
                    actions.Add(new(PlanActionKind.RemoveOfficialStartup, $"Remove the official ZapFast startup value '{entry.Name}'", true, $"run:{entry.Name}"));
                }
                foreach (var shortcut in officialShortcuts)
                {
                    actions.Add(new(PlanActionKind.RemoveOfficialStartup, $"Remove the official ZapFast startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}"));
                }
            }
            else if (officialRuns.Count + officialShortcuts.Count > 0)
            {
                blockers.Add("A ZapFast startup entry exists but startup is disabled for this installation. The existing entry was not removed because it may belong to an official installation.");
            }
            return;
        }

        if (state.ZapFast.Kind == ZapFastKind.OfficialMsi && !request.ReplaceOfficial)
        {
            if (officialRuns.Count + officialShortcuts.Count > 0)
            {
                blockers.Add("An official ZapFast startup entry exists. It is left alone unless the official program is explicitly replaced.");
            }
            return;
        }

        if (state.ZapFast.Kind == ZapFastKind.Portable)
        {
            return;
        }

        // An official startup entry is removed only when its program is being
        // explicitly replaced in this plan, never silently.
        if (request.ReplaceOfficial)
        {
            foreach (var entry in officialRuns)
            {
                actions.Add(new(PlanActionKind.RemoveOfficialStartup, $"Remove the official ZapFast startup value '{entry.Name}'", true, $"run:{entry.Name}"));
            }
            foreach (var shortcut in officialShortcuts)
            {
                actions.Add(new(PlanActionKind.RemoveOfficialStartup, $"Remove the official ZapFast startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}"));
            }
        }
        else if (officialRuns.Count + officialShortcuts.Count > 0 && state.ZapFast.Kind != ZapFastKind.None)
        {
            blockers.Add("A non-WhatBar ZapFast startup entry exists. Resolve it explicitly before adding a second entry.");
        }

        var executable = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        var desired = StartupInventory.Command(executable);
        var correct = ownedRuns.Count == 1
            && ownedShortcuts.Count == 0
            && ownedRuns[0].Command.Contains("--whatbar-bridge", StringComparison.OrdinalIgnoreCase)
            && ownedRuns[0].Command.Contains("--start-hidden", StringComparison.OrdinalIgnoreCase);
        if (correct)
        {
            return;
        }

        foreach (var entry in ownedRuns)
        {
            actions.Add(new(PlanActionKind.RemoveStartup, $"Normalize the WhatBar startup value '{entry.Name}'", true, $"run:{entry.Name}"));
        }
        foreach (var shortcut in ownedShortcuts)
        {
            actions.Add(new(PlanActionKind.RemoveStartup, $"Normalize the WhatBar startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}"));
        }
        actions.Add(new(
            PlanActionKind.WriteStartup,
            $"Write one startup entry '{InstallerPaths.StartupValueName}': {desired}",
            true,
            desired));
    }

    private InstallPlan PlanUninstall(InstallRequest request, DetectedState state, List<PlanAction> actions, List<string> blockers)
    {
        if (state.ZapFast.Running)
        {
            blockers.Add("ZapFast is running. Quit it before uninstalling; the installer never force-closes a session.");
        }

        var removeWhatBar = request.UninstallWhatBar || (!request.UninstallWhatBar && !request.UninstallZapFast);
        var removeZapFast = request.UninstallZapFast || (!request.UninstallWhatBar && !request.UninstallZapFast);

        if (removeWhatBar && state.WhatBar.Installed)
        {
            actions.Add(new(PlanActionKind.UninstallWhatBar, "Remove the WhatBar MSIX; package-local widget data may be removed by Windows, WhatsApp account data is not touched", true, InstallerPaths.WhatBarPackageName));
        }
        if (removeZapFast && state.ZapFast.Kind == ZapFastKind.Compatibility)
        {
            actions.Add(new(PlanActionKind.UninstallZapFast, "Remove the WhatBar-compatible ZapFast program files; account, session, archive and settings are preserved", true, InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)));
        }
        else if (removeZapFast && state.ZapFast.Kind == ZapFastKind.OfficialMsi)
        {
            actions.Add(new(PlanActionKind.Report, "The official ZapFast installation is not removed by this installer; use its own uninstaller if desired", false));
        }

        foreach (var entry in state.RunEntries.Where(StartupInventory.IsWhatBarOwned))
        {
            actions.Add(new(PlanActionKind.RemoveStartup, $"Remove the WhatBar-owned startup value '{entry.Name}'", true, $"run:{entry.Name}"));
        }
        foreach (var shortcut in state.StartupShortcuts.Where(StartupInventory.IsWhatBarOwned))
        {
            actions.Add(new(PlanActionKind.RemoveStartup, $"Remove the WhatBar-owned startup shortcut '{shortcut.Name}'", true, $"shortcut:{shortcut.Path}"));
        }

        actions.Add(new(
            PlanActionKind.PreserveData,
            "Preserve every WhatsApp account, session, archive and settings directory: "
                + string.Join(", ", InstallerPaths.PreservedDirectories(environment.RoamingAppData, environment.LocalAppData)),
            false));

        return new InstallPlan(blockers.Count == 0, actions, blockers);
    }
}
