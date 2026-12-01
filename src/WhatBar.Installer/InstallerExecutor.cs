namespace WhatBar.Installer;

/// <summary>
/// Executes a plan only after the user asks for it. Every mutation is preceded
/// by a journal entry; account and session data are never touched.
/// </summary>
public sealed class InstallerExecutor(IInstallerEnvironment environment)
{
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
        if (plan.Actions.Count == 1 && plan.Actions[0].Kind == PlanActionKind.ClearJournal)
        {
            environment.ClearJournal();
            environment.Log("Cleared the interrupted installation journal.");
            return true;
        }

        var journal = new InstallJournal.Record
        {
            Status = "in_progress",
            RemainingActions = plan.Actions.Where(action => action.Mutates).Select(action => action.Description).ToList(),
        };
        InstallJournal.Write(environment, journal);

        try
        {
            foreach (var action in plan.Actions)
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
                        environment.InstallMsix(action.Target);
                        break;
                    case PlanActionKind.ReplaceOfficialZapFast:
                        if (action.Target is null) throw new InvalidOperationException("Official ZapFast product code is missing");
                        environment.UninstallMsi(action.Target);
                        break;
                    case PlanActionKind.InstallZapFast:
                        if (action.Target is null) throw new InvalidOperationException("Compatible ZapFast source is missing");
                        environment.CopyDirectory(action.Target, InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData));
                        environment.WriteAllText(
                            InstallerPaths.CompatibilityMarker(environment.LocalAppData),
                            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
                        if (!environment.FileExists(InstallerPaths.ZapFastExecutable(environment.LocalAppData)))
                        {
                            throw new InvalidOperationException("The compatible ZapFast copy has no zapfast.exe");
                        }
                        break;
                    case PlanActionKind.WriteStartup:
                        if (action.Target is null) throw new InvalidOperationException("Startup command is missing");
                        environment.SetRunValue(InstallerPaths.StartupValueName, action.Target);
                        break;
                    case PlanActionKind.RemoveStartup:
                    case PlanActionKind.RemoveOfficialStartup:
                        RemoveStartup(action.Target);
                        break;
                    case PlanActionKind.UninstallWhatBar:
                        if (action.Target is null) throw new InvalidOperationException("WhatBar package name is missing");
                        environment.UninstallMsix(action.Target);
                        break;
                    case PlanActionKind.UninstallZapFast:
                        if (action.Target is null) throw new InvalidOperationException("Compatible ZapFast directory is missing");
                        environment.DeleteDirectory(action.Target);
                        break;
                    case PlanActionKind.ClearJournal:
                        environment.ClearJournal();
                        break;
                    case PlanActionKind.ResumeJournal:
                    case PlanActionKind.PreserveData:
                    case PlanActionKind.Report:
                    case PlanActionKind.Block:
                    case PlanActionKind.NoOp:
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown action: {action.Kind}");
                }

                if (action.Mutates)
                {
                    journal.CompletedActions.Add(action.Description);
                    journal.RemainingActions.Remove(action.Description);
                    InstallJournal.Write(environment, journal);
                }
            }

            journal.Status = "completed";
            InstallJournal.Write(environment, journal);
            environment.Log("Installation plan completed.");
            return true;
        }
        catch (Exception error)
        {
            journal.Status = "failed";
            InstallJournal.Write(environment, journal);
            environment.Log("Installation stopped; the journal records the completed actions: " + error.Message);
            return false;
        }
    }

    private void RemoveStartup(string? target)
    {
        if (target is null)
        {
            throw new InvalidOperationException("Startup entry target is missing");
        }
        if (target.StartsWith("run:", StringComparison.Ordinal))
        {
            environment.DeleteRunValue(target[4..]);
        }
        else if (target.StartsWith("shortcut:", StringComparison.Ordinal))
        {
            environment.DeleteStartupShortcut(target[9..]);
        }
        else
        {
            throw new InvalidOperationException($"Unknown startup target: {target}");
        }
    }
}
