using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal sealed record CrashScenario(
    RealFileEnvironment Environment,
    string Target,
    string Backup,
    string Staging,
    string Source,
    string OldTree,
    string NewTree,
    string OperationId);

internal static class RecoveryFixtures
{
    public const string OperationId = "crash001";

    public static CrashScenario CreateUpdate(string root)
    {
        var environment = new RealFileEnvironment(root);
        TestFixtures.CreateCompatibility(environment, "0.21.3");
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var old = PayloadIdentityValidator.TryRead(environment, target, out var oldError)
            ?? throw new InvalidOperationException("old fixture invalid: " + oldError);
        var source = Path.Combine(environment.Root, "incoming");
        var incoming = TestFixtures.CreatePayload(environment, source, "0.21.4");
        return new CrashScenario(
            environment,
            target,
            target + ".previous-" + OperationId,
            target + ".staging-" + OperationId,
            source,
            old.TreeSha256,
            incoming.TreeSha256,
            OperationId);
    }

    public static CrashScenario CreateUninstall(string root)
    {
        var environment = new RealFileEnvironment(root);
        TestFixtures.CreateCompatibility(environment, "0.21.3");
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var old = PayloadIdentityValidator.TryRead(environment, target, out var error)
            ?? throw new InvalidOperationException("old fixture invalid: " + error);
        return new CrashScenario(
            environment,
            target,
            target + ".removed-" + OperationId,
            target + ".staging-" + OperationId,
            target,
            old.TreeSha256,
            old.TreeSha256,
            OperationId);
    }

    public static void MoveToBackup(CrashScenario scenario) =>
        scenario.Environment.MoveDirectory(scenario.Target, scenario.Backup);

    public static void Stage(CrashScenario scenario) =>
        scenario.Environment.CopyDirectory(scenario.Source, scenario.Staging);

    public static void Activate(CrashScenario scenario) =>
        scenario.Environment.MoveDirectory(scenario.Staging, scenario.Target);

    public static void WriteUpdateJournal(
        CrashScenario scenario,
        string phase,
        bool transition = true,
        bool completed = false,
        string status = "failed",
        string? recoveryPlanPath = null,
        string? archiveHash = null,
        string? keyHash = null)
    {
        var record = new InstallJournal.Record
        {
            OperationId = scenario.OperationId,
            Operation = "update-compatibility",
            Status = status,
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord
                {
                    Id = "a1",
                    Kind = nameof(PlanActionKind.UpdateZapFast),
                    Target = scenario.Source,
                    Identity = $"payload:{scenario.NewTree}",
                    Description = "update compatibility backend",
                },
            ],
            CompletedActions = completed ? ["a1"] : [],
            Transition = transition
                ? new InstallJournal.TransitionRecord
                {
                    Kind = "replace",
                    Phase = phase,
                    ActionId = "a1",
                    Source = scenario.Source,
                    Destination = scenario.Target,
                    Backup = scenario.Backup,
                    Identity = $"payload:{scenario.NewTree}",
                    PreviousIdentity = $"payload:{scenario.OldTree}",
                }
                : null,
            Components = new InstallJournal.ComponentRecord
            {
                PayloadVersion = "0.21.4",
                PayloadTreeSha256 = scenario.NewTree,
                RecoveryPlanPath = recoveryPlanPath,
                RecoveryPlanArchiveSha256 = archiveHash,
                RecoveryPlanKeySha256 = keyHash,
            },
        };
        InstallJournal.Write(scenario.Environment, record);
    }

    public static void WriteUninstallJournal(
        CrashScenario scenario,
        string phase,
        string identity,
        bool transition = true,
        bool completed = false)
    {
        var record = new InstallJournal.Record
        {
            OperationId = scenario.OperationId,
            Operation = "uninstall-zapfast",
            Status = "failed",
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord
                {
                    Id = "a1",
                    Kind = nameof(PlanActionKind.UninstallZapFast),
                    Target = scenario.Target,
                    Identity = identity,
                    Description = "uninstall compatibility backend",
                },
            ],
            CompletedActions = completed ? ["a1"] : [],
            Transition = transition
                ? new InstallJournal.TransitionRecord
                {
                    Kind = "uninstall",
                    Phase = phase,
                    ActionId = "a1",
                    Source = scenario.Target,
                    Destination = scenario.Target,
                    Backup = scenario.Backup,
                    Identity = identity,
                    PreviousIdentity = identity,
                }
                : null,
            Components = new InstallJournal.ComponentRecord(),
        };
        InstallJournal.Write(scenario.Environment, record);
    }

    public static InstallRequest ResumeRequest() => new()
    {
        Apply = true,
        RecoverResume = true,
    };

    public static bool Resume(RealFileEnvironment environment)
    {
        var request = ResumeRequest();
        var plan = new InstallerPlanner(environment).Plan(request);
        return new InstallerExecutor(environment).Execute(plan, request);
    }
}
