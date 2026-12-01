using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal static class Program
{
    private const string Msix = @"C:\payload\WhatBar_0.1.0.0_x64.msix";
    private const string ZapFastSource = @"C:\payload\zapfast";
    private static int failures;

    private static int Main()
    {
        Run("clean install plans both components and one startup entry", CleanInstall);
        Run("missing WidBar blocks with the official Store page", MissingWidBar);
        Run("official ZapFast requires explicit replacement", OfficialRequiresExplicitReplacement);
        Run("running ZapFast refuses install and uninstall", RunningRefuses);
        Run("portable ZapFast refuses a second session", PortableRefuses);
        Run("compatibility update normalises duplicate startup entries", CompatibilityStartup);
        Run("a stale official startup entry blocks a second entry", StaleOfficialStartup);
        Run("uninstall removes programs but preserves account data", UninstallPreservesData);
        Run("interrupted installation requires recovery", InterruptedRequiresRecovery);
        Run("recover without a journal does not install", RecoverWithoutJournal);
        Run("apply records a journal and never starts ZapFast", ApplyJournal);
        Run("failed apply is resumable from its journal", FailedApplyIsResumable);
        Run("recover clear removes the journal", RecoverClearRemovesJournal);
        Run("dry run does not mutate", DryRunDoesNotMutate);

        Console.WriteLine(failures == 0 ? "PASS: installer contract probe" : $"FAIL: {failures} case(s)");
        return failures == 0 ? 0 : 1;
    }

    private static FakeEnvironment Base()
    {
        var environment = new FakeEnvironment();
        environment.Packages.Add(new PackageInfo(
            "30113AndreaDelBello.WidBar-WidgetTaskbarsystem",
            "1.3.7.0",
            "CN=D93DC56B-45A4-4446-A06F-C51D5859D18B",
            @"C:\Program Files\WindowsApps\WidBar",
            IsWidBarHost: true));
        environment.Files.Add(Msix);
        environment.Files.Add(Path.Combine(ZapFastSource, "zapfast.exe"));
        environment.Versions[Path.Combine(ZapFastSource, "zapfast.exe")] = "0.21.3";
        return environment;
    }

    private static void CleanInstall()
    {
        var environment = Base();
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(plan.CanApply, "clean plan can apply");
        Check(Has(plan, PlanActionKind.InstallWhatBar), "WhatBar install planned");
        Check(Has(plan, PlanActionKind.InstallZapFast), "ZapFast install planned");
        Check(Has(plan, PlanActionKind.WriteStartup), "startup planned");
        var startup = plan.Actions.First(action => action.Kind == PlanActionKind.WriteStartup);
        Check(startup.Target?.Contains("--whatbar-bridge") == true, "startup keeps the bridge flag");
        Check(startup.Target?.Contains("--start-hidden") == true, "startup keeps hidden start");
        Check(!Has(plan, PlanActionKind.ReplaceOfficialZapFast), "no official replacement on a fresh machine");
    }

    private static void MissingWidBar()
    {
        var environment = Base();
        environment.Packages.Clear();
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "missing WidBar blocks");
        Check(Has(plan, PlanActionKind.OpenWidBarStore), "Store page offered");
        Check(plan.Blockers.Any(blocker => blocker.Contains("WidBar", StringComparison.OrdinalIgnoreCase)), "blocker names WidBar");
    }

    private static void OfficialRequiresExplicitReplacement()
    {
        var environment = Base();
        environment.UninstallEntries.Add(new UninstallEntry(
            "ZapFast",
            "0.21.1",
            @"C:\Users\Test\AppData\Local\Programs\ZapFast",
            "{11111111-1111-1111-1111-111111111111}",
            "msiexec.exe /x {11111111-1111-1111-1111-111111111111}"));

        var blocked = new InstallerPlanner(environment).Plan(Request());
        Check(!blocked.CanApply, "official ZapFast blocks without consent");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("replace", StringComparison.OrdinalIgnoreCase)), "blocker explains replacement");

        var plan = new InstallerPlanner(environment).Plan(Request(replaceOfficial: true));
        Check(plan.CanApply, "explicit replacement can apply");
        Check(Has(plan, PlanActionKind.ReplaceOfficialZapFast), "official removal planned");
        Check(Has(plan, PlanActionKind.InstallZapFast), "compatibility install planned");
        var replace = plan.Actions.First(action => action.Kind == PlanActionKind.ReplaceOfficialZapFast);
        Check(replace.Target == "{11111111-1111-1111-1111-111111111111}", "replacement uses the product code, not an UpgradeCode");
    }

    private static void RunningRefuses()
    {
        var environment = Base();
        environment.Processes.Add(new ProcessInfo("zapfast", Path.Combine(ZapFastSource, "zapfast.exe")));
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "running ZapFast blocks install");
        Check(plan.Blockers.Any(blocker => blocker.Contains("running", StringComparison.OrdinalIgnoreCase)), "blocker explains refusal");
        var uninstall = new InstallerPlanner(environment).Plan(Request(uninstall: true));
        Check(!uninstall.CanApply, "running ZapFast blocks uninstall");
    }

    private static void PortableRefuses()
    {
        var environment = Base();
        var portable = Path.Combine(environment.LocalAppData, "Programs", "ZapFast", "zapfast.exe");
        environment.Files.Add(portable);
        environment.Versions[portable] = "0.21.1";
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "portable copy blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("portable", StringComparison.OrdinalIgnoreCase)), "blocker names portable copy");
    }

    private static void CompatibilityStartup()
    {
        var environment = Base();
        environment.Files.Add(InstallerPaths.CompatibilityMarker(environment.LocalAppData));
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.Files.Add(target);
        environment.Versions[target] = "0.21.3";
        environment.RunEntries.Add(new StartupEntry(
            "Run",
            "WhatBar ZapFast",
            $"\"{target}\" --whatbar-bridge --start-hidden",
            target,
            "--whatbar-bridge --start-hidden"));
        environment.RunEntries.Add(new StartupEntry(
            "Run",
            "WhatBar ZapFast (old)",
            $"\"{target}\" --start-hidden",
            target,
            "--start-hidden"));

        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(plan.CanApply, "compat update can apply");
        var removals = plan.Actions.Count(action => action.Kind == PlanActionKind.RemoveStartup);
        var writes = plan.Actions.Count(action => action.Kind == PlanActionKind.WriteStartup);
        Check(removals == 2, "both owned startup entries are normalised");
        Check(writes == 1, "exactly one startup entry is written");
    }

    private static void StaleOfficialStartup()
    {
        var environment = Base();
        environment.RunEntries.Add(new StartupEntry(
            "Run",
            "ZapFast",
            @"""C:\old\zapfast.exe"" --start-hidden",
            @"C:\old\zapfast.exe",
            "--start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "stale official startup blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("startup", StringComparison.OrdinalIgnoreCase)), "blocker names startup");
    }

    private static void UninstallPreservesData()
    {
        var environment = Base();
        environment.Packages.Add(new PackageInfo("WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        environment.Files.Add(InstallerPaths.CompatibilityMarker(environment.LocalAppData));
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.Files.Add(target);
        environment.Versions[target] = "0.21.3";
        environment.RunEntries.Add(new StartupEntry("Run", InstallerPaths.StartupValueName, $"\"{target}\" --whatbar-bridge --start-hidden", target, "--whatbar-bridge --start-hidden"));
        var data = Path.Combine(environment.RoamingAppData, "zapfast", "data", "archive.db");
        environment.Files.Add(data);

        var plan = new InstallerPlanner(environment).Plan(Request(uninstall: true));
        Check(plan.CanApply, "uninstall plan can apply");
        Check(Has(plan, PlanActionKind.UninstallWhatBar), "WhatBar removal planned");
        Check(Has(plan, PlanActionKind.UninstallZapFast), "compatibility removal planned");
        Check(Has(plan, PlanActionKind.RemoveStartup), "startup removal planned");
        Check(plan.Actions.Where(action => action.Mutates).All(action => action.Target is null || !action.Target.Contains("archive.db", StringComparison.OrdinalIgnoreCase)), "no mutating action targets account data");

        var executor = new InstallerExecutor(environment);
        Check(executor.Execute(plan, Request(uninstall: true, apply: true)), "uninstall applies");
        Check(environment.Files.Contains(data), "account data remains");
        Check(environment.UninstalledMsix.Contains("WhatBar.Widget"), "WhatBar package removed");
        Check(environment.DeletedDirectories.Contains(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "only the program folder is removed");
    }

    private static void InterruptedRequiresRecovery()
    {
        var environment = Base();
        environment.Journal = """
            {"schema":1,"status":"in_progress","started_utc":"2026-12-02T00:00:00Z","completed_actions":[],"remaining_actions":["install WhatBar"]}
            """;
        var blocked = new InstallerPlanner(environment).Plan(Request());
        Check(!blocked.CanApply, "unfinished journal blocks a new install");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("interrupted", StringComparison.OrdinalIgnoreCase)), "blocker explains recovery");

        var resumed = new InstallerPlanner(environment).Plan(Request(recoverResume: true));
        Check(resumed.CanApply, "resume path can continue");
        Check(Has(resumed, PlanActionKind.ResumeJournal), "resume action recorded");

        var cleared = new InstallerPlanner(environment).Plan(Request(recoverClear: true));
        Check(cleared.CanApply && Has(cleared, PlanActionKind.ClearJournal), "clear path discards the journal");
    }

    private static void RecoverWithoutJournal()
    {
        var environment = Base();
        var plan = new InstallerPlanner(environment).Plan(Request(recover: true, recoverClear: true));
        Check(plan.CanApply, "recover without a journal is not blocked");
        Check(Has(plan, PlanActionKind.Report), "recover reports no journal");
        Check(!Has(plan, PlanActionKind.InstallWhatBar) && !Has(plan, PlanActionKind.InstallZapFast), "recover never installs");
    }

    private static void ApplyJournal()
    {
        var environment = Base();
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true));
        var executor = new InstallerExecutor(environment);
        Check(executor.Execute(plan, Request(apply: true)), "apply succeeds");
        Check(environment.InstalledMsix.Contains(Msix), "WhatBar MSIX installed");
        Check(environment.Copied.Any(copy => copy.Contains("WhatBar", StringComparison.OrdinalIgnoreCase)), "compatibility files copied");
        Check(environment.Files.Contains(InstallerPaths.CompatibilityMarker(environment.LocalAppData)), "compatibility marker written");
        var startup = environment.RunEntries.Single(entry => entry.Name == InstallerPaths.StartupValueName);
        Check(startup.Command.Contains("--whatbar-bridge") && startup.Command.Contains("--start-hidden"), "single startup entry has both flags");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "journal completed");
        Check(environment.Processes.Count == 0, "installer did not start a process");
    }

    private static void FailedApplyIsResumable()
    {
        var environment = Base();
        environment.FailInstallMsix = true;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true));
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, Request(apply: true)), "failed apply returns false");
        Check(environment.Journal?.Contains("\"status\": \"failed\"") == true, "journal records failure");
        Check(environment.InstalledMsix.Count == 0, "failed MSIX install was not recorded as complete");

        environment.FailInstallMsix = false;
        var resumed = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(resumed.CanApply && Has(resumed, PlanActionKind.ResumeJournal), "resume plan is available");
        Check(executor.Execute(resumed, Request(apply: true, recoverResume: true)), "resume succeeds");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "resumed journal completes");
        Check(environment.InstalledMsix.Contains(Msix), "resume installed WhatBar");
    }

    private static void RecoverClearRemovesJournal()
    {
        var environment = Base();
        environment.Journal = """
            {"schema":1,"status":"failed","started_utc":"2026-12-02T00:00:00Z","completed_actions":[],"remaining_actions":["install WhatBar"]}
            """;
        var plan = new InstallerPlanner(environment).Plan(Request(recover: true, recoverClear: true, apply: true));
        Check(plan.CanApply && Has(plan, PlanActionKind.ClearJournal), "clear plan is available");
        Check(new InstallerExecutor(environment).Execute(plan, Request(recover: true, recoverClear: true, apply: true)), "clear applies");
        Check(environment.Journal is null, "journal is removed rather than recreated");
    }

    private static void DryRunDoesNotMutate()
    {
        var environment = Base();
        var plan = new InstallerPlanner(environment).Plan(Request());
        var executor = new InstallerExecutor(environment);
        Check(executor.Execute(plan, Request()), "dry run returns success");
        Check(environment.InstalledMsix.Count == 0, "dry run installed nothing");
        Check(environment.Copied.Count == 0, "dry run copied nothing");
        Check(environment.RunEntries.Count == 0, "dry run wrote no startup entry");
        Check(environment.Journal is null, "dry run wrote no journal");
    }

    private static InstallRequest Request(
        bool apply = false,
        bool replaceOfficial = false,
        bool recoverResume = false,
        bool recoverClear = false,
        bool uninstall = false,
        bool recover = false) => new()
    {
        WhatBarMsixPath = Msix,
        ZapFastSourceDirectory = ZapFastSource,
        Apply = apply,
        ReplaceOfficial = replaceOfficial,
        RecoverResume = recoverResume,
        RecoverClear = recoverClear,
        Uninstall = uninstall,
        Recover = recover,
    };

    private static bool Has(InstallPlan plan, PlanActionKind kind) =>
        plan.Actions.Any(action => action.Kind == kind);

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS: " + name);
        }
        catch (Exception error)
        {
            failures++;
            Console.WriteLine($"FAIL: {name}: {error.Message}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
