using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal static class Program
{
    private static int failures;

    private static int Main()
    {
        Run("clean install plans both components and one startup entry", CleanInstall);
        Run("missing WidBar blocks with the official Store page", MissingWidBar);
        Run("official ZapFast requires explicit replacement", OfficialRequiresExplicitReplacement);
        Run("unverified official identity blocks", UnverifiedOfficialBlocks);
        Run("running ZapFast refuses install and uninstall", RunningRefuses);
        Run("portable ZapFast refuses a second session", PortableRefuses);
        Run("compatibility update normalises duplicate startup entries", CompatibilityStartup);
        Run("a foreign WhatBar-named startup entry blocks deletion", ForeignNamedStartup);
        Run("wrong startup executable with correct flags blocks", WrongStartupExecutable);
        Run("a stale official startup entry blocks a second entry", StaleOfficialStartup);
        Run("official and compatible installations together are ambiguous", OfficialAndCompatible);
        Run("multiple official installations are ambiguous", MultipleOfficial);
        Run("uninstall removes programs but preserves account data", UninstallPreservesData);
        Run("WhatBar-only uninstall retains backend startup", WhatBarOnlyUninstallRetainsBackend);
        Run("backend-only uninstall keeps WhatBar and removes backend startup", BackendOnlyUninstall);
        Run("backend-only install does not require WidBar or WhatBar", BackendOnlyInstallWithoutStoreWidget);
        Run("backend-only existing profile requires the verified recovery plan", BackendOnlyRecoveryGate);
        Run("backend-only apply never installs the WhatBar MSIX", BackendOnlyApply);
        Run("interrupted installation requires recovery", InterruptedRequiresRecovery);
        Run("unsupported journal schema is conservative", UnsupportedJournal);
        Run("corrupt journal is conservative and clear is explicit", CorruptJournal);
        Run("recover without a journal does not install", RecoverWithoutJournal);
        Run("apply records a journal and never starts ZapFast", ApplyJournal);
        Run("failed apply is resumable from its journal", FailedApplyIsResumable);
        Run("changed payload is refused on resume", ChangedPayloadRefusedOnResume);
        Run("recover clear removes the journal", RecoverClearRemovesJournal);
        Run("dry run does not mutate", DryRunDoesNotMutate);
        Run("running client appearing after planning refuses execution", RunningAppearsAfterPlanning);
        Run("concurrent installer invocation is refused", ConcurrentInvocation);
        Run("failed directory replacement preserves the previous installation", FailedDirectoryReplacement);
        Run("failed copy replacement preserves the previous installation", FailedCopyReplacement);
        Run("interrupted uninstall completes on resume", InterruptedUninstall);
        Run("failed uninstall move retries on resume", FailedUninstallMove);
        Run("invalid payload version is rejected", InvalidPayloadVersion);
        Run("mismatched executable and manifest are refused before mutation", MismatchedExecutableAndManifest);
        Run("valid schema-2 build provenance is accepted", ValidBuildProvenance);
        Run("mismatched build provenance is refused", MismatchedBuildProvenance);
        Run("wrong MSIX publisher is rejected", WrongMsixPublisher);
        Run("missing recovery precondition is rejected", MissingRecoveryPrecondition);
        Run("verified recovery plan permits an upgrade", VerifiedRecoveryPlan);
        Run("real filesystem replacement rolls back and resumes", RealFilesystemReplacement);
        Run("tampered payload checksum is rejected", TamperedPayloadChecksum);
        Run("changed recovery operation is refused", ChangedRecoveryOperation);
        Run("real filesystem interrupted uninstall resumes", RealFilesystemInterruptedUninstall);
        Run("recovery refuses while ZapFast is running", RecoveryRefusesRunning);
        Run("recovery missing backup refuses activation", RecoveryMissingBackup);
        Run("recovery changed backup refuses activation", RecoveryChangedBackup);
        Run("recovery tampered staging refuses activation", RecoveryTamperedStaging);
        Run("completed staging is reconciled before journal update", RecoveryStagingComplete);
        Run("completed backup move is reconciled before journal update", RecoveryBackupMove);
        Run("activation completed before journal update is reconciled", RecoveryActivationBeforeJournal);
        Run("completed replacement is not executed again", RecoveryCompletedNotRepeated);
        Run("interrupted uninstall refuses an unexpected backup", RecoveryUninstallUnexpected);
        Run("repeated recovery is idempotent", RecoveryIdempotent);
        Run("cleanup failure after activation preserves the active replacement", CleanupFailureKeepsActive);
        Run("journal persistence failure after commit preserves the active replacement", JournalFailureKeepsActive);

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
        TestFixtures.CreateMsix(environment);
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.3");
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
        Check(startup.Target == $"\"{InstallerPaths.ZapFastExecutable(environment.LocalAppData)}\" --whatbar-bridge --start-hidden", "startup is exact");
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
        TestFixtures.AddOfficialMsi(environment);
        var blocked = new InstallerPlanner(environment).Plan(Request());
        Check(!blocked.CanApply, "official ZapFast blocks without consent");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("replace", StringComparison.OrdinalIgnoreCase)), "blocker explains replacement");
        var plan = new InstallerPlanner(environment).Plan(Request(replaceOfficial: true));
        Check(plan.CanApply, "explicit replacement can apply");
        var replace = plan.Actions.First(action => action.Kind == PlanActionKind.ReplaceOfficialZapFast);
        Check(replace.Target == "{11111111-1111-1111-1111-111111111111}", "replacement uses the verified product code");
    }

    private static void UnverifiedOfficialBlocks()
    {
        var environment = Base();
        environment.UninstallEntries.Add(new UninstallEntry(
            "ZapFast",
            "0.21.1",
            @"C:\Users\Test\AppData\Local\Programs\ZapFast",
            "{22222222-2222-2222-2222-222222222222}",
            "msiexec.exe /x {22222222-2222-2222-2222-222222222222}",
            "ZapFast",
            WindowsInstaller: true,
            Source: "HKLM\\Uninstall\\{22222222-2222-2222-2222-222222222222}"));
        var plan = new InstallerPlanner(environment).Plan(Request(replaceOfficial: true));
        Check(!plan.CanApply, "missing MSI product info blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("unverified", StringComparison.OrdinalIgnoreCase)), "blocker names unverified identity");
    }

    private static void RunningRefuses()
    {
        var environment = Base();
        environment.Processes.Add(new ProcessInfo("zapfast", Path.Combine(TestFixtures.Source, "zapfast.exe")));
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
        environment.WriteAllText(portable, "synthetic portable");
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "portable copy blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("portable", StringComparison.OrdinalIgnoreCase)), "blocker names portable copy");
    }

    private static void CompatibilityStartup()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment);
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.RunEntries.Add(new StartupEntry("HKCU Run", "WhatBar ZapFast",
            $"\"{target}\" --whatbar-bridge --start-hidden", target, "--whatbar-bridge --start-hidden"));
        environment.RunEntries.Add(new StartupEntry("HKCU Run", "WhatBar ZapFast (old)",
            $"\"{target}\" --start-hidden", target, "--start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(plan.CanApply, "compat update can apply");
        Check(plan.Actions.Count(action => action.Kind == PlanActionKind.RemoveStartup) == 2, "both owned startup entries normalised");
        Check(plan.Actions.Count(action => action.Kind == PlanActionKind.WriteStartup) == 1, "one startup entry written");
    }

    private static void ForeignNamedStartup()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment);
        environment.WriteAllText(@"C:\other\zapfast.exe", "other backend");
        environment.RunEntries.Add(new StartupEntry("HKCU Run", "WhatBar ZapFast",
            @"""C:\other\zapfast.exe"" --whatbar-bridge --start-hidden", @"C:\other\zapfast.exe", "--whatbar-bridge --start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "foreign named startup blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("another installation", StringComparison.OrdinalIgnoreCase)), "blocker explains ownership");
    }

    private static void WrongStartupExecutable()
    {
        var environment = Base();
        environment.WriteAllText(@"C:\other\zapfast.exe", "other backend");
        environment.RunEntries.Add(new StartupEntry("HKCU Run", "ZapFast",
            @"""C:\other\zapfast.exe"" --whatbar-bridge --start-hidden", @"C:\other\zapfast.exe", "--whatbar-bridge --start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "wrong target blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("startup", StringComparison.OrdinalIgnoreCase)
            || blocker.Contains("portable", StringComparison.OrdinalIgnoreCase)), "blocker names startup/portable");
    }

    private static void StaleOfficialStartup()
    {
        var environment = Base();
        environment.RunEntries.Add(new StartupEntry("HKCU Run", "ZapFast",
            @"""C:\old\zapfast.exe"" --start-hidden", @"C:\old\zapfast.exe", "--start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "stale official startup blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("startup", StringComparison.OrdinalIgnoreCase)), "blocker names startup");
    }

    private static void OfficialAndCompatible()
    {
        var environment = Base();
        TestFixtures.AddOfficialMsi(environment);
        TestFixtures.CreateCompatibility(environment);
        var plan = new InstallerPlanner(environment).Plan(Request(replaceOfficial: true));
        Check(!plan.CanApply, "simultaneous installations block");
        Check(plan.Blockers.Any(blocker => blocker.Contains("both", StringComparison.OrdinalIgnoreCase)), "blocker explains ambiguity");
    }

    private static void MultipleOfficial()
    {
        var environment = Base();
        TestFixtures.AddOfficialMsi(environment);
        const string productCode = "{33333333-3333-3333-3333-333333333333}";
        const string folder = @"C:\Users\Test\AppData\Local\Programs\ZapFastSecond";
        var exe = Path.Combine(folder, "zapfast.exe");
        environment.WriteAllText(exe, "synthetic second official");
        environment.Versions[exe] = "0.21.2";
        environment.UninstallEntries.Add(new UninstallEntry(
            "ZapFast",
            "0.21.2",
            folder,
            productCode,
            $"msiexec.exe /x {productCode}",
            "ZapFast",
            WindowsInstaller: true,
            Source: "HKLM\\Uninstall\\" + productCode));
        environment.MsiProducts[productCode] = new MsiProductInfo("ZapFast", "ZapFast", "0.21.2", folder);
        var plan = new InstallerPlanner(environment).Plan(Request(replaceOfficial: true));
        Check(!plan.CanApply, "multiple official installations block");
        Check(plan.Blockers.Any(blocker => blocker.Contains("Multiple official", StringComparison.OrdinalIgnoreCase)), "blocker names multiple official");
    }

    private static void UninstallPreservesData()
    {
        var environment = Base();
        environment.Packages.Add(new PackageInfo("WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        TestFixtures.CreateCompatibility(environment);
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.RunEntries.Add(new StartupEntry("HKCU Run", InstallerPaths.StartupValueName,
            $"\"{target}\" --whatbar-bridge --start-hidden", target, "--whatbar-bridge --start-hidden"));
        var data = Path.Combine(environment.RoamingAppData, "zapfast", "data", "archive.db");
        environment.WriteAllText(data, "synthetic archive");
        var plan = new InstallerPlanner(environment).Plan(Request(uninstall: true));
        Check(plan.CanApply, "uninstall plan can apply");
        Check(Has(plan, PlanActionKind.UninstallWhatBar), "WhatBar removal planned");
        Check(Has(plan, PlanActionKind.UninstallZapFast), "compatibility removal planned");
        Check(Has(plan, PlanActionKind.RemoveStartup), "startup removal planned");
        Check(new InstallerExecutor(environment).Execute(plan, Request(uninstall: true, apply: true)), "uninstall applies: " + string.Join(" | ", environment.Logged));
        Check(environment.Text.ContainsKey(data), "account data remains");
        Check(environment.UninstalledMsix.Contains("WhatBar.Widget"), "WhatBar package removed");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "program folder removed");
    }

    private static void WhatBarOnlyUninstallRetainsBackend()
    {
        var environment = Base();
        environment.Packages.Add(new PackageInfo("WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        TestFixtures.CreateCompatibility(environment);
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.RunEntries.Add(new StartupEntry("HKCU Run", InstallerPaths.StartupValueName,
            $"\"{target}\" --whatbar-bridge --start-hidden", target, "--whatbar-bridge --start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request(uninstall: true, uninstallWhatBar: true));
        Check(plan.CanApply, "WhatBar-only uninstall can apply");
        Check(Has(plan, PlanActionKind.UninstallWhatBar), "WhatBar removed");
        Check(!Has(plan, PlanActionKind.UninstallZapFast), "backend retained");
        Check(!Has(plan, PlanActionKind.RemoveStartup), "backend startup retained");
        Check(Has(plan, PlanActionKind.RetainStartup), "retention is explicit");
        var executor = new InstallerExecutor(environment);
        Check(executor.Execute(plan, Request(uninstall: true, uninstallWhatBar: true, apply: true)), "WhatBar-only uninstall applies");
        Check(environment.UninstalledMsix.Contains(InstallerPaths.WhatBarPackageName), "WhatBar removed");
        Check(environment.RunEntries.Any(entry => entry.Name == InstallerPaths.StartupValueName), "backend startup remains");
    }

    private static void BackendOnlyUninstall()
    {
        var environment = Base();
        environment.Packages.Add(new PackageInfo("WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        TestFixtures.CreateCompatibility(environment);
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.RunEntries.Add(new StartupEntry("HKCU Run", InstallerPaths.StartupValueName,
            $"\"{target}\" --whatbar-bridge --start-hidden", target, "--whatbar-bridge --start-hidden"));
        var plan = new InstallerPlanner(environment).Plan(Request(uninstall: true, uninstallZapFast: true));
        Check(plan.CanApply, "backend-only uninstall can apply");
        Check(!Has(plan, PlanActionKind.UninstallWhatBar), "WhatBar retained");
        Check(Has(plan, PlanActionKind.UninstallZapFast), "backend removed");
        Check(Has(plan, PlanActionKind.RemoveStartup), "backend startup removed");
        var executor = new InstallerExecutor(environment);
        Check(executor.Execute(plan, Request(uninstall: true, uninstallZapFast: true, apply: true)), "backend-only uninstall applies");
        Check(environment.UninstalledMsix.Count == 0, "WhatBar MSIX retained");
        Check(!environment.RunEntries.Any(entry => entry.Name == InstallerPaths.StartupValueName), "backend startup removed");
    }

    private static void BackendOnlyInstallWithoutStoreWidget()
    {
        var environment = new FakeEnvironment();
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.3");
        var plan = new InstallerPlanner(environment).Plan(Request(zapFastOnly: true));
        Check(plan.CanApply, "backend-only plan can apply without WidBar or WhatBar");
        Check(Has(plan, PlanActionKind.InstallZapFast), "backend install planned");
        Check(!Has(plan, PlanActionKind.InstallWhatBar), "WhatBar not installed");
        Check(!Has(plan, PlanActionKind.OpenWidBarStore), "WidBar not required");
    }

    private static void BackendOnlyRecoveryGate()
    {
        var environment = new FakeEnvironment();
        TestFixtures.CreateCompatibility(environment);
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.3");
        TestFixtures.AddProfile(environment);
        var blocked = new InstallerPlanner(environment).Plan(Request(zapFastOnly: true));
        Check(!blocked.CanApply, "backend-only update still requires the recovery plan");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("recovery plan", StringComparison.OrdinalIgnoreCase)),
            "backend-only blocker names the recovery plan");

        var planPath = TestFixtures.CreateRecoveryPlan(environment);
        var permitted = new InstallerPlanner(environment).Plan(Request(zapFastOnly: true, recoveryPlan: planPath));
        Check(permitted.CanApply, "verified recovery plan permits a backend-only update");
        Check(Has(permitted, PlanActionKind.UpdateZapFast), "backend update planned");
        Check(!Has(permitted, PlanActionKind.InstallWhatBar), "backend-only update did not plan WhatBar");
    }

    private static void BackendOnlyApply()
    {
        var environment = new FakeEnvironment();
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.3");
        var request = Request(zapFastOnly: true, apply: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(new InstallerExecutor(environment).Execute(plan, request), "backend-only apply succeeds");
        Check(environment.InstalledMsix.Count == 0, "backend-only apply did not install the Store package");
        Check(environment.FileExists(InstallerPaths.ZapFastExecutable(environment.LocalAppData)), "backend executable installed");
        Check(environment.RunEntries.Any(entry => entry.Name == InstallerPaths.StartupValueName), "backend startup written");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "backend-only journal completed");
    }

    private static void InterruptedRequiresRecovery()
    {
        var environment = Base();
        environment.Journal = """
            {"schema":2,"operation_id":"op1","operation":"install","status":"in_progress","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[]}
            """;
        var blocked = new InstallerPlanner(environment).Plan(Request());
        Check(!blocked.CanApply, "unfinished journal blocks a new install");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("interrupted", StringComparison.OrdinalIgnoreCase)), "blocker explains recovery");
        var resumed = new InstallerPlanner(environment).Plan(Request(recoverResume: true));
        Check(resumed.CanApply && Has(resumed, PlanActionKind.ResumeJournal), "resume path can continue");
        var cleared = new InstallerPlanner(environment).Plan(Request(recoverClear: true));
        Check(cleared.CanApply && Has(cleared, PlanActionKind.ClearJournal), "clear path discards the journal");
    }

    private static void UnsupportedJournal()
    {
        var environment = Base();
        environment.Journal = """{"schema":1,"status":"in_progress","completed_actions":[]}""";
        var blocked = new InstallerPlanner(environment).Plan(Request(recoverResume: true));
        Check(!blocked.CanApply, "unsupported schema cannot resume");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("unsupported", StringComparison.OrdinalIgnoreCase)), "blocker names schema");
        var clear = new InstallerPlanner(environment).Plan(Request(recoverClear: true));
        Check(clear.CanApply && Has(clear, PlanActionKind.ClearJournal), "clear remains available");
    }

    private static void CorruptJournal()
    {
        var environment = Base();
        environment.Journal = "{not-json";
        var blocked = new InstallerPlanner(environment).Plan(Request(recoverResume: true));
        Check(!blocked.CanApply, "corrupt journal cannot resume");
        var clear = new InstallerPlanner(environment).Plan(Request(recoverClear: true));
        Check(clear.CanApply, "clear remains available");
        Check(clear.Actions.Any(action => action.Description.Contains("does not restore", StringComparison.OrdinalIgnoreCase)), "clear does not claim restoration");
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
        Check(new InstallerExecutor(environment).Execute(plan, Request(apply: true)), "apply succeeds");
        Check(environment.InstalledMsix.Contains(TestFixtures.Msix), "WhatBar MSIX installed");
        Check(environment.Copied.Any(copy => copy.Contains("WhatBar", StringComparison.OrdinalIgnoreCase)), "compatibility files copied");
        Check(environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData)), "compatibility marker written");
        var startup = environment.RunEntries.Single(entry => entry.Name == InstallerPaths.StartupValueName);
        Check(StartupInventory.HasExactCommand(startup, InstallerPaths.ZapFastExecutable(environment.LocalAppData)), "single exact startup entry");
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
        Check(environment.InstalledMsix.Contains(TestFixtures.Msix), "resume installed WhatBar");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "resumed journal completes");
    }

    private static void ChangedPayloadRefusedOnResume()
    {
        var environment = Base();
        environment.FailCopyDirectory = true;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true));
        Check(!new InstallerExecutor(environment).Execute(plan, Request(apply: true)), "copy failure stops apply");
        environment.FailCopyDirectory = false;
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.4");
        var resumed = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(!new InstallerExecutor(environment).Execute(resumed, Request(apply: true, recoverResume: true)), "changed payload refused");
        Check(environment.Journal?.Contains("\"status\": \"failed\"") == true, "journal stays failed");
    }

    private static void RecoverClearRemovesJournal()
    {
        var environment = Base();
        environment.Journal = """
            {"schema":2,"operation_id":"op1","operation":"install","status":"failed","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[]}
            """;
        var plan = new InstallerPlanner(environment).Plan(Request(recover: true, recoverClear: true, apply: true));
        Check(plan.CanApply && Has(plan, PlanActionKind.ClearJournal), "clear plan is available");
        Check(new InstallerExecutor(environment).Execute(plan, Request(recover: true, recoverClear: true, apply: true)), "clear applies");
        Check(environment.Journal is null, "journal removed rather than recreated");
    }

    private static void DryRunDoesNotMutate()
    {
        var environment = Base();
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(new InstallerExecutor(environment).Execute(plan, Request()), "dry run returns success");
        Check(environment.InstalledMsix.Count == 0, "dry run installed nothing");
        Check(environment.Copied.Count == 0, "dry run copied nothing");
        Check(environment.RunEntries.Count == 0, "dry run wrote no startup entry");
        Check(environment.Journal is null, "dry run wrote no journal");
    }

    private static void RunningAppearsAfterPlanning()
    {
        var environment = Base();
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true));
        environment.Processes.Add(new ProcessInfo("zapfast", Path.Combine(TestFixtures.Source, "zapfast.exe")));
        Check(!new InstallerExecutor(environment).Execute(plan, Request(apply: true)), "stale plan refused");
        Check(environment.InstalledMsix.Count == 0, "nothing installed");
    }

    private static void ConcurrentInvocation()
    {
        var environment = Base();
        using var held = environment.AcquireInstallerLock();
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true));
        Check(!new InstallerExecutor(environment).Execute(plan, Request(apply: true)), "concurrent installer refused");
        Check(environment.InstalledMsix.Count == 0, "no concurrent mutation");
    }

    private static void FailedDirectoryReplacement()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment, "0.21.3");
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.4");
        var destination = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.FailOnMoveNumber = 2;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true, version: "0.21.4"));
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, Request(apply: true, version: "0.21.4")), "move failure stops replacement");
        Check(environment.ReadAllText(destination) == "synthetic backend 0.21.3", "previous installation preserved");
        Check(environment.Journal?.Contains("\"phase\": \"failed\"") == true, "journal records failed transition");
        environment.FailOnMoveNumber = -1;
        var resumed = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(executor.Execute(resumed, Request(apply: true, recoverResume: true)), "resume replacement succeeds");
        Check(environment.ReadAllText(destination) == "synthetic backend 0.21.4", "new installation active");
    }

    private static void FailedCopyReplacement()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment, "0.21.3");
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.4");
        var destination = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.FailCopyDirectory = true;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true, version: "0.21.4"));
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, Request(apply: true, version: "0.21.4")), "copy failure stops replacement");
        Check(environment.ReadAllText(destination) == "synthetic backend 0.21.3", "copy failure preserves old installation");
        environment.FailCopyDirectory = false;
        var resumed = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(executor.Execute(resumed, Request(apply: true, recoverResume: true)), "copy failure resumes");
        Check(environment.ReadAllText(destination) == "synthetic backend 0.21.4", "copy failure resume activates new");
    }

    private static void InterruptedUninstall()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment);
        environment.FailDeleteDirectory = true;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true, uninstall: true, uninstallZapFast: true));
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, Request(apply: true, uninstall: true, uninstallZapFast: true)), "delete failure stops uninstall");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "directory moved to recovery");
        environment.FailDeleteDirectory = false;
        var resumed = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(executor.Execute(resumed, Request(apply: true, recoverResume: true)), "interrupted uninstall resumes");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "program folder removed");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "uninstall journal completes");
    }

    private static void FailedUninstallMove()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment);
        environment.FailOnMoveNumber = 1;
        var request = Request(apply: true, uninstall: true, uninstallZapFast: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, request), "move failure stops uninstall");
        Check(environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "unmoved install remains");
        environment.FailOnMoveNumber = -1;
        var resumed = new InstallerPlanner(environment).Plan(request with { RecoverResume = true });
        Check(executor.Execute(resumed, request with { RecoverResume = true }), "uninstall move retry resumes");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "program folder removed after retry");
    }

    private static void RecoveryRefusesRunning()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("running"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "backup_moved");
        environment.Processes.Add(new ProcessInfo("zapfast", Path.Combine(environment.Root, "running.exe")));
        Check(!RecoveryFixtures.Resume(environment), "running client refuses recovery");
        Check(environment.DirectoryExists(scenario.Backup), "previous backup preserved");
        Check(!environment.DirectoryExists(scenario.Target), "activation did not happen");
    }

    private static void RecoveryMissingBackup()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("missing-backup"));
        using var environment = scenario.Environment;
        TestFixtures.AddProfile(environment);
        var plan = TestFixtures.CreateRecoveryPlan(environment);
        File.Delete(Path.Combine(environment.LocalAppData, "Backups", "recovery", "archive.db"));
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "backup_moved", recoveryPlanPath: plan);
        Check(!RecoveryFixtures.Resume(environment), "missing archive backup refuses recovery");
        Check(environment.DirectoryExists(scenario.Backup), "previous backup remains");
        Check(!environment.DirectoryExists(scenario.Target), "staged payload not activated");
    }

    private static void RecoveryChangedBackup()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("changed-backup"));
        using var environment = scenario.Environment;
        TestFixtures.AddProfile(environment);
        var plan = TestFixtures.CreateRecoveryPlan(environment);
        File.WriteAllText(Path.Combine(environment.LocalAppData, "Backups", "recovery", "archive.db"), "changed archive");
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "backup_moved", recoveryPlanPath: plan);
        Check(!RecoveryFixtures.Resume(environment), "changed archive backup refuses recovery");
        Check(environment.DirectoryExists(scenario.Backup), "previous backup remains");
        Check(!environment.DirectoryExists(scenario.Target), "staged payload not activated");
    }

    private static void RecoveryTamperedStaging()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("tampered-staging"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        environment.WriteAllText(Path.Combine(scenario.Staging, "zapfast.exe"), "tampered");
        RecoveryFixtures.WriteUpdateJournal(scenario, "backup_moved");
        Check(!RecoveryFixtures.Resume(environment), "tampered staging refuses activation");
        Check(environment.DirectoryExists(scenario.Backup), "previous backup preserved");
        Check(!environment.DirectoryExists(scenario.Target), "tampered payload not activated");
    }

    private static void RecoveryStagingComplete()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("staging-complete"));
        using var environment = scenario.Environment;
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "staging");
        Check(RecoveryFixtures.Resume(environment), "durable staging is reconciled");
        Check(environment.DirectoryExists(scenario.Target), "replacement activated");
        Check(!environment.DirectoryExists(scenario.Backup), "previous removed after verification");
        Check(environment.ReadAllText(Path.Combine(scenario.Target, "zapfast.exe")) == "synthetic backend 0.21.4", "new payload active");
    }

    private static void RecoveryBackupMove()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("backup-move"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "staged");
        Check(RecoveryFixtures.Resume(environment), "completed backup move is reconciled");
        Check(environment.DirectoryExists(scenario.Target), "replacement activated");
        Check(environment.ReadAllText(Path.Combine(scenario.Target, "zapfast.exe")) == "synthetic backend 0.21.4", "new payload active");
    }

    private static void RecoveryActivationBeforeJournal()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("activation-before-journal"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.Activate(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "backup_moved");
        Check(RecoveryFixtures.Resume(environment), "activation before journal update is reconciled");
        Check(!environment.DirectoryExists(scenario.Backup), "previous removed after verification");
        Check(environment.FileExists(InstallerPaths.CompatibilityMarker(environment.LocalAppData)), "marker written");
        Check(environment.ReadAllText(Path.Combine(scenario.Target, "zapfast.exe")) == "synthetic backend 0.21.4", "new payload active");
    }

    private static void RecoveryCompletedNotRepeated()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("completed-not-repeated"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.Activate(scenario);
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData), "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        environment.DeleteDirectory(scenario.Backup);
        RecoveryFixtures.WriteUpdateJournal(scenario, "committed", transition: false);
        var moves = environment.MoveCount;
        Check(RecoveryFixtures.Resume(environment), "completed replacement reconciled");
        Check(environment.MoveCount == moves, "completed replacement not executed again");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "journal completed");
    }

    private static void RecoveryUninstallUnexpected()
    {
        var scenario = RecoveryFixtures.CreateUninstall(TempRoot("uninstall-unexpected"));
        using var environment = scenario.Environment;
        TestFixtures.CreatePayload(environment, scenario.Backup, "9.9.9");
        environment.DeleteDirectory(scenario.Target);
        RecoveryFixtures.WriteUninstallJournal(scenario, "backup_moved", $"compat:{scenario.OldTree}");
        Check(!RecoveryFixtures.Resume(environment), "unexpected uninstall backup refused");
        Check(environment.DirectoryExists(scenario.Backup), "unexpected backup preserved");
    }

    private static void RecoveryIdempotent()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("idempotent"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.Activate(scenario);
        RecoveryFixtures.WriteUpdateJournal(scenario, "backup_moved");
        Check(RecoveryFixtures.Resume(environment), "first recovery succeeds");
        var moves = environment.MoveCount;
        Check(RecoveryFixtures.Resume(environment), "second recovery is a no-op");
        Check(environment.MoveCount == moves, "second recovery did not move files");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "journal remains completed");
    }

    private static string TempRoot(string name) =>
        Path.Combine(Path.GetTempPath(), $"whatbar-recovery-{name}-{Guid.NewGuid():N}");

    private static void CleanupFailureKeepsActive()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("cleanup-failure"));
        using var environment = scenario.Environment;
        environment.Packages.Add(new PackageInfo("WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        var request = new InstallRequest
        {
            ZapFastSourceDirectory = scenario.Source,
            ExpectedZapFastVersion = "0.21.4",
            Apply = true,
        };
        var plan = new InstallerPlanner(environment).Plan(request);
        environment.PartialDeleteDirectory = true;
        Check(new InstallerExecutor(environment).Execute(plan, request), "cleanup failure does not fail the verified replacement");
        Check(environment.ReadAllText(Path.Combine(scenario.Target, "zapfast.exe")) == "synthetic backend 0.21.4", "active replacement preserved");
        var actualBackup = ActualBackup(environment, scenario.Target);
        Check(environment.DirectoryExists(actualBackup), "partially deleted previous directory retained");
        environment.PartialDeleteDirectory = false;
        var moves = environment.MoveCount;
        var resumed = new InstallerPlanner(environment).Plan(new InstallRequest { Apply = true, RecoverResume = true });
        Check(new InstallerExecutor(environment).Execute(resumed, new InstallRequest { Apply = true, RecoverResume = true }), "completed journal is a no-op");
        Check(environment.MoveCount == moves, "cleanup failure did not trigger a second replacement");
    }

    private static void JournalFailureKeepsActive()
    {
        var scenario = RecoveryFixtures.CreateUpdate(TempRoot("journal-failure"));
        using var environment = scenario.Environment;
        environment.Packages.Add(new PackageInfo("WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        var request = new InstallRequest
        {
            ZapFastSourceDirectory = scenario.Source,
            ExpectedZapFastVersion = "0.21.4",
            Apply = true,
        };
        var plan = new InstallerPlanner(environment).Plan(request);
        environment.FailJournalOnceContaining = "\"phase\": \"committed\"";
        Check(!new InstallerExecutor(environment).Execute(plan, request), "journal persistence failure stops the operation");
        Check(environment.ReadAllText(Path.Combine(scenario.Target, "zapfast.exe")) == "synthetic backend 0.21.4", "active replacement preserved after journal failure");
        var actualBackup = ActualBackup(environment, scenario.Target);
        Check(environment.DirectoryExists(actualBackup), "verified previous backup retained");
        Check(RecoveryFixtures.Resume(environment), "recovery completes the committed replacement");
        Check(!environment.DirectoryExists(actualBackup), "previous removed only after verified recovery");
        Check(environment.ReadAllText(Path.Combine(scenario.Target, "zapfast.exe")) == "synthetic backend 0.21.4", "active payload remains");
    }

    private static string ActualBackup(RealFileEnvironment environment, string target) =>
        environment.Moved
            .Select(move => move.Split(" -> ", 2))
            .Where(parts => parts.Length == 2 && parts[0].Equals(target, StringComparison.OrdinalIgnoreCase))
            .Select(parts => parts[1])
            .LastOrDefault()
        ?? throw new InvalidOperationException("No target-to-backup move was recorded.");

    private static void InvalidPayloadVersion()
    {
        var environment = Base();
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.2");
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "wrong payload version blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("does not match", StringComparison.OrdinalIgnoreCase)), "blocker names version");
    }

    private static void MismatchedExecutableAndManifest()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment, "0.21.1");
        TestFixtures.AddProfile(environment);
        var recoveryPlan = TestFixtures.CreateRecoveryPlan(environment);
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.2");
        var sourceExecutable = Path.Combine(TestFixtures.Source, "zapfast.exe");
        environment.Versions[sourceExecutable] = "0.21.1";
        var request = Request(apply: true, version: "0.21.2", recoveryPlan: recoveryPlan);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(!plan.CanApply, "mismatched executable blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("executable version", StringComparison.OrdinalIgnoreCase)), "blocker names executable version");
        Check(!Has(plan, PlanActionKind.UpdateZapFast) && !Has(plan, PlanActionKind.InstallZapFast), "no backend mutation is planned");
        Check(!new InstallerExecutor(environment).Execute(plan, request), "mismatch is not executed");
        var targetExecutable = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        Check(environment.Versions[targetExecutable] == "0.21.1", "existing executable version is unchanged");
        Check(environment.Moved.Count == 0, "existing installation is not moved");
        Check(environment.Copied.Count == 0, "no staging copy occurs");
        Check(environment.Journal is null, "no new journal is written");
    }

    private static void ValidBuildProvenance()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment, "0.21.1");
        TestFixtures.AddProfile(environment);
        var recoveryPlan = TestFixtures.CreateRecoveryPlan(environment);
        TestFixtures.CreatePayloadV2(environment, TestFixtures.Source, "0.21.3");
        var plan = new InstallerPlanner(environment).Plan(Request(version: "0.21.3", recoveryPlan: recoveryPlan));
        Check(plan.CanApply, "valid schema-2 provenance plans an update");
        Check(Has(plan, PlanActionKind.UpdateZapFast), "compatibility update planned");
    }

    private static void MismatchedBuildProvenance()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment, "0.21.1");
        TestFixtures.AddProfile(environment);
        var recoveryPlan = TestFixtures.CreateRecoveryPlan(environment);
        TestFixtures.CreatePayloadV2(environment, TestFixtures.Source, "0.21.3", binaryHashOverride: new string('A', 64));
        var request = Request(apply: true, version: "0.21.3", recoveryPlan: recoveryPlan);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(!plan.CanApply, "mismatched build provenance blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("provenance", StringComparison.OrdinalIgnoreCase)
            || blocker.Contains("binary", StringComparison.OrdinalIgnoreCase)), "blocker names build provenance");
        Check(!Has(plan, PlanActionKind.UpdateZapFast) && !Has(plan, PlanActionKind.InstallZapFast), "no backend mutation is planned");
        Check(!new InstallerExecutor(environment).Execute(plan, request), "mismatched provenance is not executed");
        Check(environment.Versions[InstallerPaths.ZapFastExecutable(environment.LocalAppData)] == "0.21.1", "existing installation is unchanged");
    }

    private static void WrongMsixPublisher()
    {
        var environment = Base();
        TestFixtures.CreateMsix(environment, publisher: "CN=Other Publisher");
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "wrong publisher blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("publisher", StringComparison.OrdinalIgnoreCase)), "blocker names publisher");
    }

    private static void MissingRecoveryPrecondition()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment);
        TestFixtures.AddProfile(environment);
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "profile without recovery plan blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("recovery plan", StringComparison.OrdinalIgnoreCase)), "blocker names recovery plan");
    }

    private static void VerifiedRecoveryPlan()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment);
        TestFixtures.AddProfile(environment);
        var planPath = TestFixtures.CreateRecoveryPlan(environment);
        var plan = new InstallerPlanner(environment).Plan(Request(recoveryPlan: planPath));
        Check(plan.CanApply, "verified recovery plan permits update");
        Check(Has(plan, PlanActionKind.UpdateZapFast), "update planned");
    }

    private static void RealFilesystemReplacement()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-installer-probe-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        var source = Path.Combine(environment.Root, "source");
        var msix = Path.Combine(environment.Root, "WhatBar.msix");
        TestFixtures.CreateMsix(environment, msix);
        TestFixtures.CreateCompatibility(environment, "0.21.3");
        TestFixtures.CreatePayload(environment, source, "0.21.4");
        var destination = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        environment.FailOnMoveNumber = 2;
        var request = RealRequest(environment, msix, source, "0.21.4");
        var plan = new InstallerPlanner(environment).Plan(request);
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, request), "real move failure stops replacement");
        Check(File.ReadAllText(destination) == "synthetic backend 0.21.3", "real previous installation preserved");
        environment.FailOnMoveNumber = -1;
        var resumed = new InstallerPlanner(environment).Plan(request with { Apply = true, RecoverResume = true });
        Check(executor.Execute(resumed, request with { Apply = true, RecoverResume = true }), "real replacement resumes");
        Check(File.ReadAllText(destination) == "synthetic backend 0.21.4", "real new installation active");
    }

    private static void TamperedPayloadChecksum()
    {
        var environment = Base();
        environment.WriteAllText(Path.Combine(TestFixtures.Source, "zapfast.exe"), "tampered backend");
        var plan = new InstallerPlanner(environment).Plan(Request());
        Check(!plan.CanApply, "tampered payload blocks");
        Check(plan.Blockers.Any(blocker => blocker.Contains("checksum", StringComparison.OrdinalIgnoreCase)), "blocker names checksum");
    }

    private static void ChangedRecoveryOperation()
    {
        var environment = Base();
        environment.Journal = """
            {"schema":2,"operation_id":"op1","operation":"uninstall-all","status":"failed","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[{"id":"a1","kind":"InstallZapFast","target":"C:\\payload\\zapfast","identity":"payload:FAKE","description":"install"}]}
            """;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(!new InstallerExecutor(environment).Execute(plan, Request(apply: true, recoverResume: true)), "changed operation refused");
        Check(environment.Journal?.Contains("\"status\": \"failed\"") == true, "journal remains failed");
    }

    private static void RealFilesystemInterruptedUninstall()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-installer-uninstall-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        TestFixtures.CreateCompatibility(environment);
        environment.FailDeleteDirectory = true;
        var request = new InstallRequest { Apply = true, Uninstall = true, UninstallZapFast = true };
        var plan = new InstallerPlanner(environment).Plan(request);
        var executor = new InstallerExecutor(environment);
        Check(!executor.Execute(plan, request), "real uninstall delete failure stops");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "real directory moved to recovery");
        environment.FailDeleteDirectory = false;
        var resumed = new InstallerPlanner(environment).Plan(request with { RecoverResume = true });
        Check(executor.Execute(resumed, request with { RecoverResume = true }), "real interrupted uninstall resumes");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "real program folder removed");
    }

    private static InstallRequest RealRequest(
        RealFileEnvironment environment,
        string msix,
        string source,
        string version) => new()
    {
        WhatBarMsixPath = msix,
        ZapFastSourceDirectory = source,
        ExpectedZapFastVersion = version,
        Apply = true,
    };

    private static InstallRequest Request(
        bool apply = false,
        bool replaceOfficial = false,
        bool recoverResume = false,
        bool recoverClear = false,
        bool uninstall = false,
        bool recover = false,
        bool uninstallWhatBar = false,
        bool uninstallZapFast = false,
        bool zapFastOnly = false,
        string version = "0.21.3",
        string? recoveryPlan = null,
        string? source = TestFixtures.Source) => new()
    {
        WhatBarMsixPath = TestFixtures.Msix,
        ZapFastSourceDirectory = source,
        ExpectedZapFastVersion = version,
        RecoveryPlanPath = recoveryPlan,
        Apply = apply,
        ReplaceOfficial = replaceOfficial,
        RecoverResume = recoverResume,
        RecoverClear = recoverClear,
        Uninstall = uninstall,
        UninstallWhatBar = uninstallWhatBar,
        UninstallZapFast = uninstallZapFast,
        ZapFastOnly = zapFastOnly,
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
