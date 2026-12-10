namespace WhatBar.Installer;

/// <summary>
/// Shared authorization policy for installer journals and plans. Planning and
/// recovery must agree on which actions an operation may contain, and a
/// backend-only request must never touch the Store widget.
/// </summary>
internal static class InstallerPolicy
{
    private static readonly HashSet<string> BackendOnlyOperations = new(StringComparer.Ordinal)
    {
        "install-backend",
        "update-backend",
        "uninstall-zapfast",
    };

    private sealed record OperationRule(
        IReadOnlySet<PlanActionKind> Allowed,
        IReadOnlyList<PlanActionKind> Required);

    private static readonly Dictionary<string, OperationRule> Rules = new(StringComparer.Ordinal)
    {
        ["install"] = Rule(
            [PlanActionKind.InstallWhatBar, PlanActionKind.UpdateWhatBar,
             PlanActionKind.InstallZapFast, PlanActionKind.UpdateZapFast,
             PlanActionKind.InstallUpdater, PlanActionKind.UpdateUpdater,
             PlanActionKind.InstallSetup, PlanActionKind.UpdateSetup,
             PlanActionKind.WriteStartup, PlanActionKind.RemoveStartup],
            []),
        ["replace-official"] = Rule(
            [PlanActionKind.InstallWhatBar, PlanActionKind.UpdateWhatBar,
             PlanActionKind.InstallZapFast, PlanActionKind.ReplaceOfficialZapFast,
             PlanActionKind.InstallUpdater, PlanActionKind.UpdateUpdater,
             PlanActionKind.InstallSetup, PlanActionKind.UpdateSetup,
             PlanActionKind.RemoveOfficialStartup,
             PlanActionKind.WriteStartup, PlanActionKind.RemoveStartup],
            [PlanActionKind.InstallZapFast, PlanActionKind.ReplaceOfficialZapFast]),
        ["update-compatibility"] = Rule(
            [PlanActionKind.InstallWhatBar, PlanActionKind.UpdateWhatBar,
             PlanActionKind.UpdateZapFast,
             PlanActionKind.InstallUpdater, PlanActionKind.UpdateUpdater,
             PlanActionKind.InstallSetup, PlanActionKind.UpdateSetup,
             PlanActionKind.WriteStartup, PlanActionKind.RemoveStartup],
            [PlanActionKind.UpdateZapFast]),
        ["install-backend"] = Rule(
            [PlanActionKind.InstallZapFast, PlanActionKind.ReplaceOfficialZapFast,
             PlanActionKind.InstallUpdater, PlanActionKind.UpdateUpdater,
             PlanActionKind.InstallSetup, PlanActionKind.UpdateSetup,
             PlanActionKind.RemoveOfficialStartup,
             PlanActionKind.WriteStartup, PlanActionKind.RemoveStartup],
            [PlanActionKind.InstallZapFast]),
        ["update-backend"] = Rule(
            [PlanActionKind.UpdateZapFast,
             PlanActionKind.InstallUpdater, PlanActionKind.UpdateUpdater,
             PlanActionKind.InstallSetup, PlanActionKind.UpdateSetup,
             PlanActionKind.WriteStartup, PlanActionKind.RemoveStartup],
            [PlanActionKind.UpdateZapFast]),
        ["uninstall-all"] = Rule(
            [PlanActionKind.UninstallWhatBar, PlanActionKind.UninstallZapFast,
             PlanActionKind.RemoveUpdater, PlanActionKind.RemoveSetup,
             PlanActionKind.RemoveStartup],
            []),
        ["uninstall-whatbar"] = Rule(
            [PlanActionKind.UninstallWhatBar, PlanActionKind.RemoveStartup],
            []),
        ["uninstall-zapfast"] = Rule(
            [PlanActionKind.UninstallZapFast, PlanActionKind.RemoveUpdater, PlanActionKind.RemoveSetup,
             PlanActionKind.RemoveStartup],
            []),
    };

    public static bool IsBackendOnlyOperation(string operation) =>
        BackendOnlyOperations.Contains(operation);

    public static bool IsWhatBarMutation(PlanActionKind kind) =>
        kind is PlanActionKind.InstallWhatBar
            or PlanActionKind.UpdateWhatBar
            or PlanActionKind.UninstallWhatBar;

    public static bool IsBackendMutation(PlanActionKind kind) =>
        kind is PlanActionKind.InstallZapFast
            or PlanActionKind.UpdateZapFast
            or PlanActionKind.ReplaceOfficialZapFast
            or PlanActionKind.UninstallZapFast;

    /// <summary>
    /// Rejects request flag combinations that would mix components or mix a
    /// recovery command with a new mutation.
    /// </summary>
    public static void ValidateRequest(InstallRequest request, List<string> blockers)
    {
        if (request.RecoverResume && request.RecoverClear)
        {
            blockers.Add("Choose exactly one recovery action: resume or clear.");
        }

        var recovery = request.RecoverResume || request.RecoverClear;

        if (request.Uninstall && recovery)
        {
            blockers.Add("Uninstall cannot be combined with a recovery action.");
        }

        if (request.Uninstall
            && (!string.IsNullOrWhiteSpace(request.WhatBarMsixPath)
                || !string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory)
                || !string.IsNullOrWhiteSpace(request.RecoveryPlanPath)
                || request.ReplaceOfficial))
        {
            blockers.Add("Uninstall cannot be combined with an install, replacement or recovery-plan argument.");
        }

        if (!request.Uninstall && (request.UninstallWhatBar || request.UninstallZapFast))
        {
            blockers.Add("Component uninstall flags require the uninstall command.");
        }

        if (recovery
            && (!string.IsNullOrWhiteSpace(request.WhatBarMsixPath)
                || !string.IsNullOrWhiteSpace(request.ZapFastSourceDirectory)
                || !string.IsNullOrWhiteSpace(request.RecoveryPlanPath)
                || request.ReplaceOfficial))
        {
            blockers.Add("Recovery uses the journal and cannot be combined with a new install, replacement or recovery-plan argument.");
        }

        if (!request.ZapFastOnly)
        {
            return;
        }

        if (request.UninstallWhatBar)
        {
            blockers.Add("Backend-only setup cannot uninstall the WhatBar Store widget.");
        }
        if (!request.Uninstall
            && !string.IsNullOrWhiteSpace(request.WhatBarMsixPath))
        {
            blockers.Add("Backend-only setup cannot install or update the WhatBar Store widget.");
        }
        if (request.Uninstall && !request.UninstallZapFast)
        {
            blockers.Add("Backend-only uninstall must name the compatible ZapFast backend explicitly; it cannot default to all components.");
        }
    }

    /// <summary>
    /// Validates a journal's declared operation against the exact mutation set
    /// it is allowed to authorize. Backend-only callers additionally require a
    /// backend-only operation and a journal with no widget actions or package
    /// metadata. This method is pure and is called before any recovery writes.
    /// </summary>
    public static void ValidateJournal(InstallJournal.Record journal, bool backendOnly)
    {
        if (!Rules.TryGetValue(journal.Operation, out var rule))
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

        var unexpected = kinds
            .Where(kind => !rule.Allowed.Contains(kind))
            .Distinct()
            .ToList();
        if (unexpected.Count > 0)
        {
            throw new InvalidOperationException(
                $"The {journal.Operation} journal authorizes actions outside its scope: {string.Join(", ", unexpected)}.");
        }

        var missing = rule.Required
            .Where(kind => !kinds.Contains(kind))
            .ToList();
        if (kinds.Count > 0 && missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"The {journal.Operation} journal is missing required actions: {string.Join(", ", missing)}.");
        }

        if (kinds.Contains(PlanActionKind.ReplaceOfficialZapFast)
            && !kinds.Contains(PlanActionKind.InstallZapFast))
        {
            throw new InvalidOperationException(
                "The journal authorizes an official replacement without installing the compatible backend first.");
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

        if (!backendOnly)
        {
            return;
        }

        if (!BackendOnlyOperations.Contains(journal.Operation))
        {
            throw new InvalidOperationException(
                $"Backend-only recovery cannot use the combined journal operation {journal.Operation}; use the original installer CLI.");
        }
        if (kinds.Any(IsWhatBarMutation))
        {
            throw new InvalidOperationException(
                "Backend-only recovery refused a journal that authorizes WhatBar Store widget mutations.");
        }
        if (!string.IsNullOrWhiteSpace(journal.Components.MsixName)
            || !string.IsNullOrWhiteSpace(journal.Components.MsixPublisher)
            || !string.IsNullOrWhiteSpace(journal.Components.MsixVersion)
            || !string.IsNullOrWhiteSpace(journal.Components.MsixSha256))
        {
            throw new InvalidOperationException(
                "Backend-only recovery refused a journal containing WhatBar Store package metadata.");
        }
    }

    /// <summary>
    /// Executor-side defense in depth: a backend-only request may only apply a
    /// backend-only plan whose actions stay inside that component.
    /// </summary>
    public static void ValidatePlan(InstallPlan plan, InstallRequest request)
    {
        ValidateJournalShape(plan.Operation, plan.Actions.Select(action => (action.Kind, action.Mutates)));
        if (!request.ZapFastOnly)
        {
            return;
        }
        if (!BackendOnlyOperations.Contains(plan.Operation))
        {
            throw new InvalidOperationException(
                $"Backend-only mode cannot apply the combined operation {plan.Operation}.");
        }
        var widgetActions = plan.Actions
            .Where(action => IsWhatBarMutation(action.Kind))
            .ToList();
        if (widgetActions.Count > 0)
        {
            throw new InvalidOperationException(
                "Backend-only mode refused a plan that contains WhatBar Store widget actions.");
        }
        if (!string.IsNullOrWhiteSpace(request.WhatBarMsixPath))
        {
            throw new InvalidOperationException(
                "Backend-only mode cannot install or update the WhatBar Store widget.");
        }
    }

    private static void ValidateJournalShape(
        string operation,
        IEnumerable<(PlanActionKind Kind, bool Mutates)> actions)
    {
        if (!Rules.TryGetValue(operation, out var rule))
        {
            throw new InvalidOperationException($"The operation is not recognized: {operation}");
        }
        foreach (var (kind, mutates) in actions)
        {
            if (mutates && !rule.Allowed.Contains(kind))
            {
                throw new InvalidOperationException(
                    $"The {operation} operation cannot authorize the action {kind}.");
            }
        }
        var kinds = actions.Where(action => action.Mutates).Select(action => action.Kind).ToList();
        var missing = rule.Required.Where(kind => !kinds.Contains(kind)).ToList();
        if (kinds.Count > 0 && missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"The {operation} plan is missing required actions: {string.Join(", ", missing)}.");
        }
    }

    private static OperationRule Rule(PlanActionKind[] allowed, PlanActionKind[] required) =>
        new(new HashSet<PlanActionKind>(allowed), required);
}
