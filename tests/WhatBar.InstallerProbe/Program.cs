using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WhatBar.Core.Backend;
using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal static class Program
{
    private static int failures;

    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--release-zip")
        {
            return ValidateReleaseZip(args[1]);
        }
        if (args.Length == 2 && args[0] == "--credential-target")
        {
            Console.WriteLine(WindowsCredentialStore.TargetForStateDirectory(args[1]));
            Console.WriteLine(WindowsCredentialStore.UserForStateDirectory(args[1]));
            return 0;
        }
        if (args.Length == 2 && args[0] == "--repair-state-dir")
        {
            try
            {
                InstallerStateAccess.RepairDirectory(args[1]);
                Console.WriteLine("repaired=" + args[1]);
                Console.WriteLine("can_write=" + InstallerStateAccess.CanWrite(args[1]));
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.GetType().Name + ": " + error.Message);
                return 1;
            }
        }
        if (args.Length == 3 && args[0] == "--download-public-release")
        {
            return DownloadPublicRelease(args[1], args[2]).GetAwaiter().GetResult();
        }
        if (args.Length == 4 && args[0] == "--write-credential")
        {
            WindowsCredentialStore.WriteSecret(
                args[1], args[2], Convert.FromBase64String(args[3]));
            return 0;
        }
        if (args.Length == 2 && args[0] == "--delete-credential")
        {
            return WindowsCredentialStore.Delete(args[1]) ? 0 : 1;
        }
        Run("production builds expose no qualification bypass", ProductionQualificationIsolation);
        Run("production HTTP client identifies WhatBar", ProductionHttpClient);
        Run("rate limit failures are actionable", RateLimitFailure);
        Run("shared release contract selects the same eligible release", ReleaseContractSelection);
        Run("release discovery skips malformed records without losing valid candidates",
            () => ReleaseDiscoverySkipsMalformed().GetAwaiter().GetResult());
        Run("attestation policy pins the publication workflow", AttestationPolicy);
        Run("installer state ACL uses the persistent user SID", InstallerStateAcl);
        Run("update release host confines qualification override", UpdateReleaseHost);
        Run("update release decision rejects inconsistent records",
            () => UpdateReleaseDecision().GetAwaiter().GetResult());
        Run("update recovery plan is generated and valid", UpdateRecoveryPlan);
        Run("automatic update recovery copies profile files", UpdateAutomaticRecovery);
        Run("update extraction rejects traversal", UpdateExtractionRejectsTraversal);
        Run("update extraction rejects ambiguous entries", UpdateExtractionRejectsAmbiguous);
        Run("update helper installs and replaces inside the journal", UpdaterLifecycle);
        Run("updater replaces a running helper", UpdaterRunningReplacement);
        Run("updater removal is journaled", UpdaterRemoval);
        Run("stale and competing update admissions are refused", StaleAdmission);
        Run("legacy backend bootstrap installs the helper once", LegacyBootstrap);
        Run("store and legacy WhatBar identities are recognised", StoreIdentityCompatibility);
        Run("store 1.1.0.0 identity and compatibility are prepared", Store110Compatibility);
        Run("clean install plans both components and one startup entry", CleanInstall);
        Run("consumer setup installs with the backend payload", SetupInstallsWithPayload);
        Run("consumer setup is replaced on update and removed on uninstall", SetupLifecycle);
        Run("two consecutive release updates advance setup and helper", TwoConsecutiveSetupUpdates);
        Run("failed backend installation leaves no setup executable", SetupFailureLeavesNothing);
        Run("missing WidBar blocks with the official Store page", MissingWidBar);
        Run("official ZapFast requires explicit replacement", OfficialRequiresExplicitReplacement);
        Run("official ZapFast with an empty ARP location is recognised", OfficialWithEmptyInstallLocation);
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
        Run("completed combined journal does not block new operations", CompletedCombinedJournalDoesNotBlockNewOperations);
        Run("interrupted combined journal blocks backend-only new operation", InterruptedCombinedJournalBlocksBackendOnly);
        Run("unsupported journal schema is conservative", UnsupportedJournal);
        Run("corrupt journal is conservative and clear is explicit", CorruptJournal);
        Run("recover without a journal does not install", RecoverWithoutJournal);
        Run("apply records a journal and never starts ZapFast", ApplyJournal);
        Run("failed apply is resumable from its journal", FailedApplyIsResumable);
        Run("setup cancellation stops a fresh install before mutation", CancellationBeforeFreshInstall);
        Run("setup cancellation stops an update before mutation", CancellationBeforeUpdate);
        Run("setup cancellation stops a resume before mutation", CancellationBeforeResume);
        Run("cancellation after the journal boundary does not stop the mutation", CancellationAfterMutationBoundary);
        Run("setup signal state is robust and machine readable", SetupSignalContract);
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
        Run("backend-only fresh install writes a completed journal", BackendOnlyFreshInstallApply);
        Run("backend-only fresh install staging interruption resumes", BackendOnlyFreshInstallStaging);
        Run("backend-only fresh install activation before journal completes", BackendOnlyFreshInstallActivated);
        Run("backend-only replacement staging interruption resumes", BackendOnlyUpdateStaging);
        Run("backend-only replacement backup movement resumes", BackendOnlyUpdateBackupMoved);
        Run("backend-only replacement activation before journal completes", BackendOnlyUpdateActivated);
        Run("backend-only replacement repeated recovery is idempotent", BackendOnlyRepeatedRecovery);
        Run("backend-only replacement enforces the recovery plan when a profile exists", BackendOnlyRecoveryPlan);
        Run("backend-only recovery refuses a widget journal before changes", BackendOnlyRefusesWidgetJournal);
        Run("backend-only executor refuses a widget-mutation plan before journal", BackendOnlyRefusesWidgetPlan);
        Run("backend-only clear refuses a combined journal", BackendOnlyClearRefusesCombined);
        Run("backend-only recovery refuses a completed combined journal", BackendOnlyRecoveryRefusesCompletedCombined);
        Run("backend-only clear requires explicit confirmation", BackendOnlyClearRequiresConfirmation);
        Run("recovery refuses a substituted journal", SubstitutedRecoveryJournalRefused);
        Run("recovery planning uses one journal snapshot", RecoveryPlanningUsesOneJournalSnapshot);
        Run("backend-only conflicting uninstall arguments are rejected", BackendOnlyUninstallConflicts);
        Run("backend-only journal action sets are enforced", BackendOnlyJournalActionPolicy);
        Run("combined installer can still resume a combined journal", CombinedJournalStillResumes);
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

    private static void StoreIdentityCompatibility()
    {
        var real = Base();
        real.Packages.Add(new PackageInfo(
            "ekinoks.WhatBar", "1.0.1.0",
            InstallerPaths.WhatBarStorePublisher, @"C:\Program Files\WindowsApps\WhatBar", false));
        var detected = new InstallationDetector(real).Detect();
        Check(detected.WhatBar.Installed && detected.WhatBar.Version == new Version(1, 0, 1, 0),
            "real Store identity was not recognised");

        var legacy = Base();
        legacy.Packages.Add(new PackageInfo(
            "WhatBar.Widget", "0.1.0.0", "CN=WhatBar-Dev", @"C:\layout", false));
        var legacyDetected = new InstallationDetector(legacy).Detect();
        Check(legacyDetected.WhatBar.Installed && legacyDetected.WhatBar.Version == new Version(0, 1, 0, 0),
            "legacy development identity was not recognised");
    }

    private static void Store110Compatibility()
    {
        var environment = Base();
        environment.Packages.Add(new PackageInfo(
            "ekinoks.WhatBar", "1.1.0.0",
            InstallerPaths.WhatBarStorePublisher, @"C:\Program Files\WindowsApps\WhatBar", false));
        var detected = new InstallationDetector(environment).Detect();
        Check(detected.WhatBar.Installed && detected.WhatBar.Version == new Version(1, 1, 0, 0),
            "the future Store 1.1.0.0 identity/version was not recognised");

        var sha = new string('C', 64);
        var body = ContractBody("backend-v0.21.4-r1", "0.21.4", 1, "stable", "active",
            ["1.0.1.0", "1.1.0.0"], sha);
        Check(BackendReleaseContract.TryParseChannelBlock(body, "backend-v0.21.4-r1", out var record, out var error),
            "future Store compatibility record was rejected: " + error);
        Check(BackendReleaseContract.SelectBest(
            [record!], new Version(1, 1, 0, 0), null, 0)?.Tag == "backend-v0.21.4-r1",
            "the 1.1.0.0 Store widget is not supported");
        Check(BackendReleaseContract.SelectBest(
            [record!], new Version(1, 0, 1, 0), null, 0)?.Tag == "backend-v0.21.4-r1",
            "the published 1.0.1.0 Store widget is no longer supported");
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

    private static void SetupInstallsWithPayload()
    {
        var root = TempRoot("setup-install");
        using var environment = new RealFileEnvironment(root);
        var msix = Path.Combine(root, "payload", "WhatBar.msix");
        var source = Path.Combine(root, "payload", "zapfast");
        var setup = Path.Combine(root, "payload", "WhatBar-Backend-Setup.exe");
        TestFixtures.CreateMsix(environment, msix);
        TestFixtures.CreatePayload(environment, source, "0.21.3");
        TestFixtures.CreateSetup(environment, "setup v1", setup);
        var request = Request(apply: true, source: source, setupSource: setup, msixPath: msix);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply && Has(plan, PlanActionKind.InstallSetup), "consumer setup install planned");
        Check(new InstallerExecutor(environment).Execute(plan, request), "consumer setup install applies");
        var destination = InstallerPaths.ConsumerSetupPath(environment.LocalAppData);
        Check(environment.FileExists(destination), "consumer setup installed");
        Check(environment.GetFileSha256(destination) == environment.GetFileSha256(setup),
            "consumer setup content matches the payload");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true, "setup installation journal completes");
        Check(environment.Journal?.Contains("\"setup_sha256\"") == true, "setup identity is recorded in the journal");
    }

    private static void SetupLifecycle()
    {
        var root = TempRoot("setup-lifecycle");
        using var environment = new RealFileEnvironment(root);
        var msix = Path.Combine(root, "payload", "WhatBar.msix");
        var source = Path.Combine(root, "payload", "zapfast");
        var setup = Path.Combine(root, "payload", "WhatBar-Backend-Setup.exe");
        TestFixtures.CreateMsix(environment, msix);
        TestFixtures.CreatePayload(environment, source, "0.21.3");
        TestFixtures.CreateSetup(environment, "setup v1", setup);
        var install = Request(apply: true, source: source, setupSource: setup, msixPath: msix);
        Check(new InstallerExecutor(environment).Execute(
            new InstallerPlanner(environment).Plan(install), install), "initial setup install applies");
        var destination = InstallerPaths.ConsumerSetupPath(environment.LocalAppData);

        TestFixtures.CreateSetup(environment, "setup v2", setup);
        var update = Request(apply: true, source: source, setupSource: setup, msixPath: msix);
        var updatePlan = new InstallerPlanner(environment).Plan(update);
        Check(updatePlan.CanApply && Has(updatePlan, PlanActionKind.UpdateSetup), "setup update planned");
        Check(new InstallerExecutor(environment).Execute(updatePlan, update), "setup update applies");
        Check(environment.ReadAllText(destination) == "setup v2", "setup update replaced the executable");

        TestFixtures.CreateSetup(environment, "tampered setup", setup);
        Check(!new InstallerExecutor(environment).Execute(updatePlan, update),
            "tampered setup source was refused");
        Check(environment.ReadAllText(destination) == "setup v2",
            "failed setup update preserved the previous executable");

        var uninstall = Request(uninstall: true, uninstallZapFast: true, apply: true);
        var uninstallPlan = new InstallerPlanner(environment).Plan(uninstall);
        Check(uninstallPlan.CanApply && Has(uninstallPlan, PlanActionKind.RemoveSetup), "setup removal planned");
        Check(new InstallerExecutor(environment).Execute(uninstallPlan, uninstall), "setup removal applies");
        Check(!environment.FileExists(destination), "setup executable removed on uninstall");
    }

    private static void TwoConsecutiveSetupUpdates()
    {
        var root = TempRoot("setup-two-updates");
        using var environment = new RealFileEnvironment(root);
        var msix = Path.Combine(root, "payload", "WhatBar.msix");
        var sourceA = Path.Combine(root, "source-a");
        var sourceB = Path.Combine(root, "source-b");
        var setupA = Path.Combine(root, "release-a", "WhatBar-Backend-Setup.exe");
        var setupB = Path.Combine(root, "release-b", "WhatBar-Backend-Setup.exe");
        var helperA = Path.Combine(root, "release-a", "WhatBar-Installer.exe");
        var helperB = Path.Combine(root, "release-b", "WhatBar-Installer.exe");
        TestFixtures.CreateMsix(environment, msix);
        TestFixtures.CreatePayload(environment, sourceA, "0.21.3");
        TestFixtures.CreatePayload(environment, sourceB, "0.21.4");
        TestFixtures.CreateSetup(environment, "setup A", setupA);
        TestFixtures.CreateSetup(environment, "setup B", setupB);
        environment.WriteAllText(helperA, "helper A");
        environment.WriteAllText(helperB, "helper B");
        var setupTarget = InstallerPaths.ConsumerSetupPath(environment.LocalAppData);
        var helperTarget = InstallerPaths.UpdaterPath(environment.LocalAppData);

        var install = Request(apply: true, source: sourceA, setupSource: setupA,
            updaterSource: helperA, msixPath: msix);
        Check(new InstallerExecutor(environment).Execute(
            new InstallerPlanner(environment).Plan(install), install), "release A applies");
        Check(environment.ReadAllText(setupTarget) == "setup A", "release A setup installed");
        Check(environment.ReadAllText(helperTarget) == "helper A", "release A helper installed");

        var update = Request(apply: true, source: sourceB, setupSource: setupB,
            updaterSource: helperB, msixPath: msix, version: "0.21.4");
        var updatePlan = new InstallerPlanner(environment).Plan(update);
        Check(updatePlan.CanApply, "release B plan applies");
        Check(Has(updatePlan, PlanActionKind.UpdateZapFast), "release B updates the backend");
        Check(Has(updatePlan, PlanActionKind.UpdateSetup), "release B updates the setup app");
        Check(Has(updatePlan, PlanActionKind.UpdateUpdater), "release B updates the helper");
        Check(new InstallerExecutor(environment).Execute(updatePlan, update), "release B applies");
        Check(environment.ReadAllText(setupTarget) == "setup B", "setup advanced to release B");
        Check(environment.ReadAllText(helperTarget) == "helper B", "helper advanced to release B");
        Check(environment.GetFileVersion(InstallerPaths.ZapFastExecutable(environment.LocalAppData)) == "0.21.4",
            "backend advanced to release B");
    }

    private static void SetupFailureLeavesNothing()
    {
        var environment = Base();
        TestFixtures.CreateSetup(environment);
        environment.FailInstallMsix = true;
        var request = Request(apply: true, setupSource: TestFixtures.SetupSource);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(!new InstallerExecutor(environment).Execute(plan, request), "failed install stops");
        Check(!environment.FileExists(InstallerPaths.ConsumerSetupPath(environment.LocalAppData)),
            "failed install left no stale setup executable");
        Check(environment.Journal?.Contains("\"status\": \"failed\"") == true, "failed install journal is preserved");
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

    private static void OfficialWithEmptyInstallLocation()
    {
        var environment = Base();
        TestFixtures.AddOfficialMsi(environment);
        var entry = environment.UninstallEntries.Single();
        environment.UninstallEntries[0] = entry with { InstallLocation = string.Empty };
        environment.MsiProducts[entry.ProductCode!] =
            new MsiProductInfo("ZapFast", "ZapFast", "0.21.1", string.Empty);
        var original = Path.Combine(environment.LocalAppData, "Programs", "ZapFast", "zapfast.exe");
        environment.Files.Remove(original);
        environment.Text.Remove(original);
        environment.Bytes.Remove(original);
        environment.FileHashes.Remove(original);
        environment.FileSizes.Remove(original);
        environment.Versions.Remove(original);
        var official = @"C:\Program Files (x86)\ZapFast\zapfast.exe";
        environment.WriteAllText(official, "synthetic official backend");
        environment.Versions[official] = "0.21.1";
        var plan = new InstallerPlanner(environment).Plan(Request(replaceOfficial: true));
        Check(plan.CanApply, "official MSI with an empty ARP location can be replaced");
        var replace = plan.Actions.FirstOrDefault(action => action.Kind == PlanActionKind.ReplaceOfficialZapFast);
        Check(replace?.Target == entry.ProductCode, "empty-location replacement uses the verified product code");
        Check(!plan.Blockers.Any(blocker => blocker.Contains("unverified", StringComparison.OrdinalIgnoreCase)),
            "an empty ARP location is not treated as unverified");
    }

    private static void UnverifiedOfficialBlocks()
    {        var environment = Base();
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
        Check(environment.UninstalledMsix.Contains("WhatBar.Widget"), "WhatBar removed");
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
        var cleared = new InstallerPlanner(environment).Plan(Request(recoverClear: true, confirmClear: true));
        Check(cleared.CanApply && Has(cleared, PlanActionKind.ClearJournal), "clear path discards the journal");
    }

    private static void CompletedCombinedJournalDoesNotBlockNewOperations()
    {
        var install = new FakeEnvironment();
        TestFixtures.CreatePayload(install, TestFixtures.Source, "0.21.3");
        WriteCompletedCombinedJournal(install);
        var installPlan = new InstallerPlanner(install).Plan(Request(zapFastOnly: true));
        Check(installPlan.CanApply, "completed combined journal does not block backend-only install");
        Check(Has(installPlan, PlanActionKind.InstallZapFast), "backend install is still planned");
        Check(installPlan.RecoveryJournalFingerprint is null, "new operation is not bound to the completed journal");
        Check(new InstallerExecutor(install).Execute(installPlan, Request(zapFastOnly: true, apply: true)),
            "backend-only install applies over the completed journal");
        Check(install.Journal?.Contains("\"operation\": \"install-backend\"") == true,
            "new backend journal replaces the completed record");

        var update = new FakeEnvironment();
        TestFixtures.CreateCompatibility(update, "0.21.3");
        TestFixtures.CreatePayload(update, TestFixtures.Source, "0.21.4");
        WriteCompletedCombinedJournal(update);
        var updatePlan = new InstallerPlanner(update).Plan(Request(zapFastOnly: true, version: "0.21.4"));
        Check(updatePlan.CanApply, "completed combined journal does not block backend-only update");
        Check(Has(updatePlan, PlanActionKind.UpdateZapFast), "backend update is still planned");

        var uninstall = new FakeEnvironment();
        TestFixtures.CreateCompatibility(uninstall);
        var target = InstallerPaths.ZapFastExecutable(uninstall.LocalAppData);
        uninstall.RunEntries.Add(new StartupEntry("HKCU Run", InstallerPaths.StartupValueName,
            $"\"{target}\" --whatbar-bridge --start-hidden", target, "--whatbar-bridge --start-hidden"));
        WriteCompletedCombinedJournal(uninstall);
        var uninstallPlan = new InstallerPlanner(uninstall).Plan(
            Request(uninstall: true, uninstallZapFast: true, zapFastOnly: true));
        Check(uninstallPlan.CanApply, "completed combined journal does not block backend-only uninstall");
        Check(Has(uninstallPlan, PlanActionKind.UninstallZapFast), "backend uninstall is still planned");
    }

    private static void InterruptedCombinedJournalBlocksBackendOnly()
    {
        var environment = new FakeEnvironment();
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.3");
        WriteBackendJournal(environment, "combined-block", "install", PlanActionKind.InstallZapFast,
            "interrupted combined install", status: "failed");
        var plan = new InstallerPlanner(environment).Plan(Request(zapFastOnly: true));
        Check(!plan.CanApply, "interrupted combined journal blocks a backend-only new operation");
        Check(plan.Blockers.Any(blocker => blocker.Contains("original combined installer", StringComparison.OrdinalIgnoreCase)),
            "blocker directs the interrupted combined journal to the original installer");
        Check(environment.Journal?.Contains("\"status\": \"failed\"") == true,
            "planning a new operation does not rewrite the interrupted journal");
    }

    private static void UnsupportedJournal()
    {
        var environment = Base();
        environment.Journal = """{"schema":1,"status":"in_progress","completed_actions":[]}""";
        var blocked = new InstallerPlanner(environment).Plan(Request(recoverResume: true));
        Check(!blocked.CanApply, "unsupported schema cannot resume");
        Check(blocked.Blockers.Any(blocker => blocker.Contains("unsupported", StringComparison.OrdinalIgnoreCase)), "blocker names schema");
        var clearRequest = Request(recoverClear: true, confirmClear: true, apply: true);
        var clear = new InstallerPlanner(environment).Plan(clearRequest);
        Check(clear.CanApply && Has(clear, PlanActionKind.ClearJournal), "clear remains available");
        Check(new InstallerExecutor(environment).Execute(clear, clearRequest), "unsupported journal clear applies");
        Check(environment.Journal is null, "unsupported journal is removed after clear");
    }

    private static void CorruptJournal()
    {
        var environment = Base();
        environment.Journal = "{not-json";
        var blocked = new InstallerPlanner(environment).Plan(Request(recoverResume: true));
        Check(!blocked.CanApply, "corrupt journal cannot resume");
        var clearRequest = Request(recoverClear: true, confirmClear: true, apply: true);
        var clear = new InstallerPlanner(environment).Plan(clearRequest);
        Check(clear.CanApply, "clear remains available");
        Check(clear.Actions.Any(action => action.Description.Contains("does not restore", StringComparison.OrdinalIgnoreCase)), "clear does not claim restoration");
        Check(new InstallerExecutor(environment).Execute(clear, clearRequest), "corrupt journal clear applies");
        Check(environment.Journal is null, "corrupt journal is removed after clear");
    }

    private static void RecoverWithoutJournal()
    {
        var environment = Base();
        var request = Request(recover: true, recoverClear: true, apply: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply, "recover without a journal is not blocked");
        Check(Has(plan, PlanActionKind.Report), "recover reports no journal");
        Check(!Has(plan, PlanActionKind.InstallWhatBar) && !Has(plan, PlanActionKind.InstallZapFast), "recover never installs");
        Check(new InstallerExecutor(environment).Execute(plan, request), "recover without a journal succeeds");
        Check(environment.Journal is null, "recover without a journal writes no journal");
        Check(environment.Logged.Any(line => line.Contains("nothing to recover", StringComparison.OrdinalIgnoreCase)),
            "recover reports the truthful no-op");

        var appeared = Base();
        var staleRequest = Request(recover: true);
        var stalePlan = new InstallerPlanner(appeared).Plan(staleRequest);
        Check(stalePlan.CanApply, "no-journal recovery plan is available");
        WriteBackendJournal(appeared, "appeared01", "update-backend", PlanActionKind.UpdateZapFast, "a journal appeared");
        var appearedJournal = appeared.Journal;
        Check(!new InstallerExecutor(appeared).Execute(stalePlan, staleRequest with { Apply = true }),
            "a journal appearing after no-journal review is refused");
        Check(appeared.Journal == appearedJournal, "appearing journal is neither cleared nor overwritten");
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

    private static void CancellationBeforeFreshInstall()
    {
        var environment = Base();
        var request = Request(apply: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply, "fresh install plan can apply");
        var root = Path.Combine(Path.GetTempPath(), "whatbar-cancel-" + Guid.NewGuid().ToString("N"));
        var state = Path.Combine(root, "state.json");
        var cancel = Path.Combine(root, "cancel.request");
        Directory.CreateDirectory(root);
        try
        {
            SetupOperationSignal.RequestCancellation(cancel);
            using var signal = new SetupOperationSignal(state, cancel, "install");
            signal.Write("checking", null);
            try
            {
                new InstallerExecutor(environment).Execute(plan, request, signal);
                Check(false, "cancelled fresh install should not execute");
            }
            catch (SetupCancelledException)
            {
            }
            Check(environment.ReadJournal() is null, "cancelled fresh install wrote no journal");
            Check(!environment.FileExists(InstallerPaths.ZapFastExecutable(environment.LocalAppData)),
                "cancelled fresh install left no backend");
            Check(SetupOperationSignal.Read(state)?.MutationStarted == false,
                "cancelled fresh install never crossed the mutation boundary");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CancellationBeforeUpdate()
    {
        var environment = Base();
        TestFixtures.CreateCompatibility(environment, "0.21.2");
        var target = InstallerPaths.ZapFastExecutable(environment.LocalAppData);
        var before = environment.GetFileSha256(target);
        var request = Request(apply: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply && plan.Actions.Any(action => action.Kind == PlanActionKind.UpdateZapFast),
            "update plan can apply");
        var root = Path.Combine(Path.GetTempPath(), "whatbar-cancel-" + Guid.NewGuid().ToString("N"));
        var state = Path.Combine(root, "state.json");
        var cancel = Path.Combine(root, "cancel.request");
        Directory.CreateDirectory(root);
        try
        {
            SetupOperationSignal.RequestCancellation(cancel);
            using var signal = new SetupOperationSignal(state, cancel, "update");
            signal.Write("downloading", null);
            try
            {
                new InstallerExecutor(environment).Execute(plan, request, signal);
                Check(false, "cancelled update should not execute");
            }
            catch (SetupCancelledException)
            {
            }
            Check(environment.GetFileSha256(target) == before, "cancelled update left the backend unchanged");
            Check(environment.ReadJournal() is null, "cancelled update wrote no journal");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CancellationBeforeResume()
    {
        var environment = Base();
        environment.FailInstallMsix = true;
        var failedRequest = Request(apply: true);
        var failedPlan = new InstallerPlanner(environment).Plan(failedRequest);
        Check(!new InstallerExecutor(environment).Execute(failedPlan, failedRequest), "setup failure recorded");
        var journalBefore = environment.ReadJournal();
        Check(journalBefore?.Contains("\"status\": \"failed\"") == true, "failed journal exists");
        environment.FailInstallMsix = false;
        var resumeRequest = Request(apply: true, recoverResume: true);
        var resumePlan = new InstallerPlanner(environment).Plan(resumeRequest);
        Check(resumePlan.CanApply && Has(resumePlan, PlanActionKind.ResumeJournal), "resume plan can apply");
        var root = Path.Combine(Path.GetTempPath(), "whatbar-cancel-" + Guid.NewGuid().ToString("N"));
        var state = Path.Combine(root, "state.json");
        var cancel = Path.Combine(root, "cancel.request");
        Directory.CreateDirectory(root);
        try
        {
            SetupOperationSignal.RequestCancellation(cancel);
            using var signal = new SetupOperationSignal(state, cancel, "resume");
            signal.Write("checking", null);
            try
            {
                new InstallerExecutor(environment).Execute(resumePlan, resumeRequest, signal);
                Check(false, "cancelled resume should not execute");
            }
            catch (SetupCancelledException)
            {
            }
            Check(environment.ReadJournal() == journalBefore, "cancelled resume left the journal unchanged");
            Check(environment.InstalledMsix.Count == 0, "cancelled resume performed no mutation");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CancellationAfterMutationBoundary()
    {
        var environment = Base();
        var request = Request(apply: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        var root = Path.Combine(Path.GetTempPath(), "whatbar-cancel-" + Guid.NewGuid().ToString("N"));
        var state = Path.Combine(root, "state.json");
        var cancel = Path.Combine(root, "cancel.request");
        Directory.CreateDirectory(root);
        try
        {
            using var signal = new SetupOperationSignal(state, cancel, "install");
            signal.Write("ready", null);
            signal.MutationStarting += () => SetupOperationSignal.RequestCancellation(cancel);
            Check(new InstallerExecutor(environment).Execute(plan, request, signal),
                "cancellation arriving after the journal boundary does not stop the mutation");
            Check(environment.Journal?.Contains("\"status\": \"completed\"") == true,
                "post-boundary cancellation leaves a completed journal");
            Check(environment.InstalledMsix.Contains(TestFixtures.Msix),
                "post-boundary cancellation completed the authorized action");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void SetupSignalContract()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-signal-" + Guid.NewGuid().ToString("N"));
        var state = Path.Combine(root, "state.json");
        var cancel = Path.Combine(root, "cancel.request");
        Directory.CreateDirectory(root);
        try
        {
            using var signal = new SetupOperationSignal(state, cancel, "update");
            Check(SetupOperationSignal.Read(state) is null, "missing state is not an error");
            signal.Write("downloading", "asset 1 of 1");
            var snapshot = SetupOperationSignal.Read(state);
            Check(snapshot?.Phase == "downloading" && snapshot.Message == "asset 1 of 1"
                && !snapshot.MutationStarted, "state phase and message round-trip");
            File.WriteAllText(state, "not json");
            Check(SetupOperationSignal.Read(state) is null, "malformed state is ignored");
            SetupOperationSignal.RequestCancellation(cancel);
            Check(signal.IsCancellationRequested, "cancel request is visible");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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
        var plan = new InstallerPlanner(environment).Plan(Request(recover: true, recoverClear: true, confirmClear: true, apply: true));
        Check(plan.CanApply && Has(plan, PlanActionKind.ClearJournal), "clear plan is available");
        Check(new InstallerExecutor(environment).Execute(plan, Request(recover: true, recoverClear: true, confirmClear: true, apply: true)), "clear applies");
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
        var recovery = RecoveryFixtures.ResumeRequest();
        var resumed = new InstallerPlanner(environment).Plan(recovery);
        Check(executor.Execute(resumed, recovery), "uninstall move retry resumes");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)), "program folder removed after retry");
    }

    private static void BackendOnlyFreshInstallApply()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyInstall(TempRoot("backend-fresh-apply"));
        using var environment = scenario.Environment;
        var request = new InstallRequest
        {
            ZapFastOnly = true,
            ZapFastSourceDirectory = scenario.Source,
            ExpectedZapFastVersion = "0.21.3",
            Apply = true,
        };
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply, "fresh backend-only plan can apply");
        Check(plan.Operation == "install-backend", "fresh backend-only operation");
        Check(new InstallerExecutor(environment).Execute(plan, request), "fresh backend-only apply succeeds");
        CheckBackendActive(scenario);
        Check(environment.RunEntries.Any(entry => entry.Name == InstallerPaths.StartupValueName),
            "fresh backend-only startup written");
    }

    private static void BackendOnlyFreshInstallStaging()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyInstall(TempRoot("backend-fresh-staging"));
        using var environment = scenario.Environment;
        environment.CreateDirectory(scenario.Staging);
        environment.WriteAllText(Path.Combine(scenario.Staging, "partial.txt"), "partial");
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "install-backend",
            PlanActionKind.InstallZapFast,
            "staging");
        Check(RecoveryFixtures.ResumeBackend(environment), "fresh staging interruption resumes");
        CheckBackendActive(scenario);
    }

    private static void BackendOnlyFreshInstallActivated()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyInstall(TempRoot("backend-fresh-activated"));
        using var environment = scenario.Environment;
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.Activate(scenario);
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "install-backend",
            PlanActionKind.InstallZapFast,
            "staged");
        Check(RecoveryFixtures.ResumeBackend(environment), "fresh activation before journal resumes");
        CheckBackendActive(scenario);
    }

    private static void BackendOnlyUpdateStaging()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyUpdate(TempRoot("backend-update-staging"));
        using var environment = scenario.Environment;
        environment.CreateDirectory(scenario.Staging);
        environment.WriteAllText(Path.Combine(scenario.Staging, "partial.txt"), "partial");
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "update-backend",
            PlanActionKind.UpdateZapFast,
            "staging");
        Check(RecoveryFixtures.ResumeBackend(environment), "replacement staging interruption resumes");
        CheckBackendActive(scenario);
    }

    private static void BackendOnlyUpdateBackupMoved()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyUpdate(TempRoot("backend-update-backup"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "update-backend",
            PlanActionKind.UpdateZapFast,
            "backup_moved");
        Check(RecoveryFixtures.ResumeBackend(environment), "replacement backup movement resumes");
        CheckBackendActive(scenario);
    }

    private static void BackendOnlyUpdateActivated()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyUpdate(TempRoot("backend-update-activated"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.Activate(scenario);
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "update-backend",
            PlanActionKind.UpdateZapFast,
            "backup_moved");
        Check(RecoveryFixtures.ResumeBackend(environment), "replacement activation before journal resumes");
        CheckBackendActive(scenario);
    }

    private static void BackendOnlyRepeatedRecovery()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyUpdate(TempRoot("backend-update-repeat"));
        using var environment = scenario.Environment;
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "update-backend",
            PlanActionKind.UpdateZapFast,
            "backup_moved");
        Check(RecoveryFixtures.ResumeBackend(environment), "first backend-only recovery succeeds");
        var journal = environment.Journal;
        var moves = environment.MoveCount;
        Check(RecoveryFixtures.ResumeBackend(environment), "repeated backend-only recovery is a no-op");
        Check(environment.Journal == journal, "repeated recovery leaves the completed journal unchanged");
        Check(environment.MoveCount == moves, "repeated recovery performs no directory moves");
    }

    private static void BackendOnlyRecoveryPlan()
    {
        var scenario = RecoveryFixtures.CreateBackendOnlyUpdate(TempRoot("backend-update-plan"));
        using var environment = scenario.Environment;
        var profile = Path.Combine(environment.RoamingAppData, "zapfast", "data", "archive.db");
        environment.WriteAllText(profile, "synthetic archive");
        RecoveryFixtures.MoveToBackup(scenario);
        RecoveryFixtures.Stage(scenario);
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "update-backend",
            PlanActionKind.UpdateZapFast,
            "backup_moved");
        Check(!RecoveryFixtures.ResumeBackend(environment), "backend-only upgrade without recovery plan is refused");
        Check(environment.DirectoryExists(scenario.Backup), "refused upgrade leaves the backup untouched");
        Check(environment.DirectoryExists(scenario.Staging), "refused upgrade leaves staging untouched");

        var planPath = TestFixtures.CreateRecoveryPlan(environment);
        Check(RecoveryPlanReader.TryLoad(
                environment,
                planPath,
                [Path.Combine(environment.RoamingAppData, "zapfast")],
                out var recovery,
                out var error),
            "real recovery plan loads: " + error);
        RecoveryFixtures.WriteBackendJournal(
            scenario,
            "update-backend",
            PlanActionKind.UpdateZapFast,
            "backup_moved",
            recoveryPlanPath: planPath,
            archiveHash: recovery!.ArchiveBackupSha256,
            keyHash: recovery.CredentialKeyBackupSha256);
        Check(RecoveryFixtures.ResumeBackend(environment), "backend-only upgrade with recovery plan resumes");
        CheckBackendActive(scenario);
    }

    private static void BackendOnlyRefusesWidgetJournal()
    {
        var environment = new RealFileEnvironment(TempRoot("backend-widget-journal"));
        using var _ = environment;
        environment.Journal = """
            {"schema":2,"operation_id":"widget01","operation":"install","status":"failed","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[{"id":"a1","kind":"InstallWhatBar","target":"C:\\layout\\whatbar.msix","identity":"msix:x","description":"widget"},{"id":"a2","kind":"InstallZapFast","target":"C:\\payload","identity":"payload:x","description":"backend"}]}
            """;
        var before = environment.Journal;
        var plan = new InstallerPlanner(environment).Plan(RecoveryFixtures.BackendResumeRequest());
        Check(!plan.CanApply, "backend-only recovery plan is blocked for a widget journal");
        Check(plan.Blockers.Any(blocker => blocker.Contains("combined", StringComparison.OrdinalIgnoreCase)
                || blocker.Contains("widget", StringComparison.OrdinalIgnoreCase)),
            "blocker explains the backend-only component refusal");
        Check(environment.Journal == before, "planner refusal leaves the journal unchanged");

        var forced = new InstallPlan(
            true,
            [new PlanAction("a1", PlanActionKind.ResumeJournal, "forced resume", false)],
            [],
            string.Empty,
            "install");
        Check(!new InstallerExecutor(environment).Execute(forced, RecoveryFixtures.BackendResumeRequest()),
            "executor refuses the widget journal");
        Check(environment.Journal == before, "executor refusal leaves the journal unchanged");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)),
            "executor refusal made no backend changes");
    }

    private static void BackendOnlyRefusesWidgetPlan()
    {
        var environment = new FakeEnvironment();
        TestFixtures.CreateMsix(environment);
        TestFixtures.CreatePayload(environment, TestFixtures.Source, "0.21.3");
        var actions = new[]
        {
            new PlanAction("a1", PlanActionKind.InstallWhatBar, "widget", true, TestFixtures.Msix, "msix:x"),
            new PlanAction("a2", PlanActionKind.InstallZapFast, "backend", true, TestFixtures.Source, "payload:x"),
        };
        var plan = new InstallPlan(true, actions, [], string.Empty, "install");
        var request = new InstallRequest
        {
            ZapFastOnly = true,
            ZapFastSourceDirectory = TestFixtures.Source,
            ExpectedZapFastVersion = "0.21.3",
            Apply = true,
        };
        Check(!new InstallerExecutor(environment).Execute(plan, request),
            "backend-only executor refuses a widget mutation plan");
        Check(environment.Journal is null, "refused plan wrote no journal");
        Check(environment.InstalledMsix.Count == 0, "refused plan installed no widget");
        Check(!environment.DirectoryExists(InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData)),
            "refused plan made no backend changes");
    }

    private static void BackendOnlyClearRefusesCombined()
    {
        var environment = new RealFileEnvironment(TempRoot("backend-clear-combined"));
        using var _ = environment;
        environment.Journal = """
            {"schema":2,"operation_id":"widget02","operation":"install","status":"failed","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[{"id":"a1","kind":"InstallWhatBar","target":"C:\\layout\\whatbar.msix","identity":"msix:x","description":"widget"}]}
            """;
        var before = environment.Journal;
        var request = new InstallRequest
        {
            ZapFastOnly = true,
            Recover = true,
            RecoverClear = true,
            ConfirmJournalClear = true,
            Apply = true,
        };
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(!plan.CanApply, "backend-only clear refuses a combined journal");
        Check(!new InstallerExecutor(environment).Execute(plan, request), "clear execution is refused");
        Check(environment.Journal == before, "combined journal is unchanged after refusal");
    }

    private static void BackendOnlyRecoveryRefusesCompletedCombined()
    {
        var environment = new FakeEnvironment();
        WriteCompletedCombinedJournal(environment);
        var before = environment.Journal;
        var resume = new InstallerPlanner(environment).Plan(Request(recoverResume: true, zapFastOnly: true));
        Check(!resume.CanApply, "backend-only resume refuses a completed combined journal");
        Check(resume.Blockers.Any(blocker => blocker.Contains("combined", StringComparison.OrdinalIgnoreCase)),
            "resume blocker explains the combined journal refusal");
        var clear = new InstallerPlanner(environment).Plan(
            Request(recoverClear: true, confirmClear: true, zapFastOnly: true));
        Check(!clear.CanApply, "backend-only clear refuses a completed combined journal");
        Check(clear.Blockers.Any(blocker => blocker.Contains("combined", StringComparison.OrdinalIgnoreCase)),
            "clear blocker explains the combined journal refusal");
        Check(environment.Journal == before, "completed combined journal is unchanged after refusals");
    }

    private static void SubstitutedRecoveryJournalRefused()
    {
        var resumeEnvironment = new FakeEnvironment();
        var resumeRequest = Request(recoverResume: true, zapFastOnly: true);
        WriteBackendJournal(resumeEnvironment, "resume-a", "update-backend",
            PlanActionKind.UpdateZapFast, "reviewed resume journal");
        var resumePlan = new InstallerPlanner(resumeEnvironment).Plan(resumeRequest);
        Check(resumePlan.CanApply && resumePlan.RecoveryJournalFingerprint is not null,
            "resume plan is bound to the reviewed journal");
        WriteBackendJournal(resumeEnvironment, "resume-b", "update-backend",
            PlanActionKind.UpdateZapFast, "substituted resume journal");
        var resumeReplacement = resumeEnvironment.Journal;
        var resumeExecutor = new InstallerExecutor(resumeEnvironment);
        Check(!resumeExecutor.Execute(resumePlan, resumeRequest with { Apply = true }),
            "substituted resume journal is refused");
        Check(resumeEnvironment.Journal == resumeReplacement,
            "substituted resume journal is not rewritten");
        Check(new InstallerPlanner(resumeEnvironment).Plan(resumeRequest).CanApply,
            "substituted journal is independently reviewable");

        var clearEnvironment = new FakeEnvironment();
        var clearRequest = Request(recoverClear: true, confirmClear: true, zapFastOnly: true);
        WriteBackendJournal(clearEnvironment, "clear-a", "install-backend",
            PlanActionKind.InstallZapFast, "reviewed clear journal");
        var clearPlan = new InstallerPlanner(clearEnvironment).Plan(clearRequest);
        Check(clearPlan.CanApply && clearPlan.RecoveryJournalFingerprint is not null,
            "clear plan is bound to the reviewed journal");
        WriteBackendJournal(clearEnvironment, "clear-b", "install-backend",
            PlanActionKind.InstallZapFast, "substituted clear journal");
        var clearReplacement = clearEnvironment.Journal;
        var clearExecutor = new InstallerExecutor(clearEnvironment);
        Check(!clearExecutor.Execute(clearPlan, clearRequest with { Apply = true }),
            "substituted clear journal is refused");
        Check(clearEnvironment.Journal == clearReplacement,
            "substituted clear journal is not cleared or rewritten");
        var freshClear = new InstallerPlanner(clearEnvironment).Plan(clearRequest);
        Check(freshClear.CanApply, "replacement clear journal is independently reviewable");
        Check(clearExecutor.Execute(freshClear, clearRequest with { Apply = true }),
            "fresh review clears the replacement journal");
        Check(clearEnvironment.Journal is null, "replacement journal is cleared only after fresh review");
    }

    private static void RecoveryPlanningUsesOneJournalSnapshot()
    {
        var environment = new FakeEnvironment();
        WriteBackendJournal(environment, "snapshot-a", "update-backend",
            PlanActionKind.UpdateZapFast, "snapshot A");
        var first = environment.Journal!;
        WriteBackendJournal(environment, "snapshot-b", "update-backend",
            PlanActionKind.UpdateZapFast, "snapshot B");
        var second = environment.Journal!;
        environment.Journal = first;
        var reads = 0;
        environment.JournalReader = () => reads++ == 0 ? first : second;

        var request = Request(recoverResume: true, zapFastOnly: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply, "snapshot recovery plan is available");
        Check(reads == 1, "planning reads the journal once");
        Check(plan.Actions.Any(action => action.Description.Contains("snapshot-a", StringComparison.Ordinal)),
            "recovery description uses the inventory snapshot");
        Check(plan.RecoveryJournalFingerprint == InstallJournal.ComputeAuthorizationFingerprint(first),
            "authorization fingerprint uses the inventory snapshot");
        Check(plan.RecoveryJournalFingerprint != InstallJournal.ComputeAuthorizationFingerprint(second),
            "authorization fingerprint does not mix the later journal");

        environment.JournalReader = null;
        environment.Journal = second;
        Check(!new InstallerExecutor(environment).Execute(plan, request with { Apply = true }),
            "changed journal is refused at execution");
        Check(environment.Journal == second, "changed journal is not rewritten");
    }

    private static void BackendOnlyClearRequiresConfirmation()
    {
        var environment = new RealFileEnvironment(TempRoot("clear-confirmation"));
        using var _ = environment;
        environment.Journal = """
            {"schema":2,"operation_id":"clear01","operation":"install","status":"failed","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[]}
            """;
        var before = environment.Journal;
        var unconfirmed = new InstallRequest
        {
            Recover = true,
            RecoverClear = true,
            Apply = true,
        };
        var plan = new InstallerPlanner(environment).Plan(unconfirmed);
        Check(!plan.CanApply, "clear without confirmation is blocked");
        Check(plan.Blockers.Any(blocker => blocker.Contains("confirmation", StringComparison.OrdinalIgnoreCase)),
            "blocker requires confirmation");
        Check(!new InstallerExecutor(environment).Execute(plan, unconfirmed), "executor refuses unconfirmed clear");
        Check(environment.Journal == before, "unconfirmed clear leaves the journal untouched");

        var confirmed = unconfirmed with { ConfirmJournalClear = true };
        var confirmedPlan = new InstallerPlanner(environment).Plan(confirmed);
        Check(confirmedPlan.CanApply, "confirmed clear can apply");
        Check(new InstallerExecutor(environment).Execute(confirmedPlan, confirmed), "confirmed clear applies");
        Check(environment.Journal is null, "confirmed clear removes the journal");
    }

    private static void BackendOnlyUninstallConflicts()
    {
        var environment = new FakeEnvironment();
        var widget = new InstallRequest
        {
            ZapFastOnly = true,
            Uninstall = true,
            UninstallWhatBar = true,
            UninstallZapFast = true,
            Apply = true,
        };
        var widgetPlan = new InstallerPlanner(environment).Plan(widget);
        Check(!widgetPlan.CanApply, "backend-only uninstall cannot select the widget");
        Check(widgetPlan.Blockers.Any(blocker => blocker.Contains("widget", StringComparison.OrdinalIgnoreCase)),
            "blocker explains the widget conflict");

        var defaulted = new InstallRequest
        {
            ZapFastOnly = true,
            Uninstall = true,
            Apply = true,
        };
        var defaultedPlan = new InstallerPlanner(environment).Plan(defaulted);
        Check(!defaultedPlan.CanApply, "backend-only uninstall cannot default to both components");
        Check(defaultedPlan.Blockers.Any(blocker => blocker.Contains("explicitly", StringComparison.OrdinalIgnoreCase)),
            "blocker requires an explicit backend choice");

        var mixed = new InstallRequest
        {
            Uninstall = true,
            UninstallZapFast = true,
            WhatBarMsixPath = TestFixtures.Msix,
            Apply = true,
        };
        var mixedPlan = new InstallerPlanner(environment).Plan(mixed);
        Check(!mixedPlan.CanApply, "uninstall and install arguments cannot be combined");
        Check(mixedPlan.Blockers.Any(blocker => blocker.Contains("Uninstall cannot be combined", StringComparison.OrdinalIgnoreCase)),
            "blocker explains the mixed command");
        Check(environment.UninstalledMsix.Count == 0 && environment.UninstalledMsi.Count == 0,
            "conflicting uninstall plans make no package changes");
    }

    private static void BackendOnlyJournalActionPolicy()
    {
        var officialReplacement = new InstallJournal.Record
        {
            Operation = "install-backend",
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord { Id = "a1", Kind = nameof(PlanActionKind.InstallZapFast) },
                new InstallJournal.ActionRecord { Id = "a2", Kind = nameof(PlanActionKind.ReplaceOfficialZapFast) },
                new InstallJournal.ActionRecord { Id = "a3", Kind = nameof(PlanActionKind.RemoveOfficialStartup) },
            ],
        };
        InstallerPolicy.ValidateJournal(officialReplacement, backendOnly: true);

        var widgetInBackend = new InstallJournal.Record
        {
            Operation = "install-backend",
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord { Id = "a1", Kind = nameof(PlanActionKind.InstallZapFast) },
                new InstallJournal.ActionRecord { Id = "a2", Kind = nameof(PlanActionKind.UpdateWhatBar) },
            ],
        };
        CheckThrows(
            () => InstallerPolicy.ValidateJournal(widgetInBackend, backendOnly: true),
            "outside its scope",
            "backend-only journal rejects widget actions");

        var wrongUpdate = new InstallJournal.Record
        {
            Operation = "update-backend",
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord { Id = "a1", Kind = nameof(PlanActionKind.InstallZapFast) },
            ],
        };
        CheckThrows(
            () => InstallerPolicy.ValidateJournal(wrongUpdate, backendOnly: true),
            "outside its scope",
            "backend-only update rejects a fresh-install action");

        var combined = new InstallJournal.Record
        {
            Operation = "install",
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord { Id = "a1", Kind = nameof(PlanActionKind.InstallWhatBar) },
            ],
        };
        CheckThrows(
            () => InstallerPolicy.ValidateJournal(combined, backendOnly: true),
            "combined journal operation",
            "backend-only policy rejects a combined operation");
    }

    private static void CombinedJournalStillResumes()
    {
        var environment = new RealFileEnvironment(TempRoot("combined-resume"));
        using var _ = environment;
        environment.Journal = """
            {"schema":2,"operation_id":"combined01","operation":"install","status":"failed","started_utc":"2026-12-02T00:00:00Z","authorized_actions":[{"id":"a1","kind":"InstallWhatBar","target":"C:\\layout\\whatbar.msix","identity":"msix:x","description":"widget"},{"id":"a2","kind":"InstallZapFast","target":"C:\\payload","identity":"payload:x","description":"backend"}],"completed_actions":["a1","a2"]}
            """;
        var request = new InstallRequest
        {
            Recover = true,
            RecoverResume = true,
            Apply = true,
        };
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply, "original installer CLI can resume a combined journal");
        Check(new InstallerExecutor(environment).Execute(plan, request), "combined journal resume completes");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true,
            "combined journal is marked completed");
        Check(environment.InstalledMsix.Count == 0, "completed combined actions are not repeated");
    }

    private static void WriteCompletedCombinedJournal(IInstallerEnvironment environment)
    {
        InstallJournal.Write(environment, new InstallJournal.Record
        {
            OperationId = "combined-completed",
            Operation = "install",
            Status = "completed",
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord
                {
                    Id = "a1",
                    Kind = nameof(PlanActionKind.InstallWhatBar),
                    Target = TestFixtures.Msix,
                    Identity = "msix:combined",
                    Description = "combined widget install",
                },
                new InstallJournal.ActionRecord
                {
                    Id = "a2",
                    Kind = nameof(PlanActionKind.InstallZapFast),
                    Target = TestFixtures.Source,
                    Identity = "payload:combined",
                    Description = "combined backend install",
                },
            ],
            CompletedActions = ["a1", "a2"],
            Components = new InstallJournal.ComponentRecord
            {
                MsixName = InstallerPaths.WhatBarPackageName,
                MsixVersion = "0.1.0.0",
                PayloadVersion = "0.21.3",
            },
        });
    }

    private static void WriteBackendJournal(
        IInstallerEnvironment environment,
        string operationId,
        string operation,
        PlanActionKind actionKind,
        string description,
        string status = "failed",
        string actionId = "a1")
    {
        InstallJournal.Write(environment, new InstallJournal.Record
        {
            OperationId = operationId,
            Operation = operation,
            Status = status,
            AuthorizedActions =
            [
                new InstallJournal.ActionRecord
                {
                    Id = actionId,
                    Kind = actionKind.ToString(),
                    Target = TestFixtures.Source,
                    Identity = "payload:reviewed",
                    Description = description,
                },
            ],
            CompletedActions = [],
            Components = new InstallJournal.ComponentRecord
            {
                PayloadVersion = "0.21.3",
            },
        });
    }

    private static void CheckBackendActive(CrashScenario scenario)
    {
        var environment = scenario.Environment;
        Check(environment.DirectoryExists(scenario.Target), "backend destination is active");
        var payload = PayloadIdentityValidator.TryRead(environment, scenario.Target, out var error);
        Check(payload?.TreeSha256 == scenario.NewTree, "active payload has the authorized identity: " + error);
        Check(!environment.DirectoryExists(scenario.Staging), "staging directory is consumed");
        Check(!environment.DirectoryExists(scenario.Backup), "previous-installation backup is removed");
        Check(environment.Journal?.Contains("\"status\": \"completed\"") == true,
            "journal is completed");
    }

    private static void CheckThrows(Action action, string contains, string message)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException error)
        {
            Check(error.Message.Contains(contains, StringComparison.OrdinalIgnoreCase),
                $"{message}: unexpected message: {error.Message}");
            return;
        }
        throw new InvalidOperationException(message + ": no exception was thrown");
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
        var recovery = RecoveryFixtures.ResumeRequest();
        var resumed = new InstallerPlanner(environment).Plan(recovery);
        Check(executor.Execute(resumed, recovery), "real replacement resumes");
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
        var before = environment.Journal;
        var plan = new InstallerPlanner(environment).Plan(Request(apply: true, recoverResume: true));
        Check(!new InstallerExecutor(environment).Execute(plan, Request(apply: true, recoverResume: true)), "changed operation refused");
        Check(environment.Journal == before, "journal remains failed and unchanged");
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
        var recovery = RecoveryFixtures.ResumeRequest();
        var resumed = new InstallerPlanner(environment).Plan(recovery);
        Check(executor.Execute(resumed, recovery), "real interrupted uninstall resumes");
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
        bool confirmClear = false,
        bool uninstall = false,
        bool recover = false,
        bool uninstallWhatBar = false,
        bool uninstallZapFast = false,
        bool zapFastOnly = false,
        string version = "0.21.3",
        string? recoveryPlan = null,
        string? source = TestFixtures.Source,
        string? updaterSource = null,
        string? setupSource = null,
        string? msixPath = null) => new()
    {
        WhatBarMsixPath = uninstall || recover || recoverResume || recoverClear || zapFastOnly
            ? null
            : (msixPath ?? TestFixtures.Msix),
        ZapFastSourceDirectory = uninstall || recoverResume || recoverClear ? null : source,
        ExpectedZapFastVersion = version,
        RecoveryPlanPath = uninstall || recoverResume || recoverClear ? null : recoveryPlan,
        UpdaterSourcePath = uninstall || recoverResume || recoverClear ? null : updaterSource,
        SetupSourcePath = uninstall || recoverResume || recoverClear ? null : setupSource,
        Apply = apply,
        ReplaceOfficial = replaceOfficial,
        RecoverResume = recoverResume,
        RecoverClear = recoverClear,
        ConfirmJournalClear = confirmClear,
        Uninstall = uninstall,
        UninstallWhatBar = uninstallWhatBar,
        UninstallZapFast = uninstallZapFast,
        ZapFastOnly = zapFastOnly,
        Recover = recover || recoverResume || recoverClear,
    };

    private static bool Has(InstallPlan plan, PlanActionKind kind) =>
        plan.Actions.Any(action => action.Kind == kind);

    private static void ProductionHttpClient()
    {
        using var client = BackendUpdateService.CreateClientForTests(TimeSpan.FromSeconds(5));
        Check(client.DefaultRequestHeaders.UserAgent.Count > 0, "the production HTTP client sends no User-Agent");
        var agent = client.DefaultRequestHeaders.UserAgent.ToString();
        Check(agent.Contains("WhatBar-Installer", StringComparison.Ordinal),
            "the production User-Agent does not identify WhatBar: " + agent);
        Check(client.DefaultRequestHeaders.Accept.Any(value =>
                string.Equals(value.MediaType, "application/vnd.github+json", StringComparison.OrdinalIgnoreCase)),
            "the production HTTP client does not accept the GitHub JSON media type");
    }

    private static void RateLimitFailure()
    {
        using var response = new HttpResponseMessage((HttpStatusCode)403);
        response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
        response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", "1800000000");
        var message = string.Empty;
        try
        {
            BackendUpdateService.EnsureSuccessForTests(response, "The GitHub release metadata");
        }
        catch (InvalidOperationException error)
        {
            message = error.Message;
        }
        Check(message.Contains("rate limit", StringComparison.OrdinalIgnoreCase),
            "a rate-limited request did not produce a rate-limit message: " + message);
        Check(message.Contains("The GitHub release metadata", StringComparison.Ordinal),
            "a failed request did not name the operation: " + message);
    }

    private static void AttestationPolicy()
    {
        var accepted = new[]
        {
            "repo:ekinokss@63476529/WhatBar@1479096452:ref:refs/heads/main",
            "repo:ekinokss@1/WhatBar@2:ref:refs/heads/main",
        };
        foreach (var subject in accepted)
        {
            Check(Regex.IsMatch(subject, BackendUpdateService.AttestationSubjectPattern),
                "the attestation policy rejected a trusted GitHub subject: " + subject);
        }
        var rejected = new[]
        {
            "repo:attacker@63476529/WhatBar@1479096452:ref:refs/heads/main",
            "repo:ekinokss@63476529/Other@1479096452:ref:refs/heads/main",
            "repo:ekinokss@63476529/WhatBar@1479096452:ref:refs/heads/dev",
            "repo:ekinokss@63476529/WhatBar@1479096452:ref:refs/tags/v1",
        };
        foreach (var subject in rejected)
        {
            Check(!Regex.IsMatch(subject, BackendUpdateService.AttestationSubjectPattern),
                "the attestation policy accepted an untrusted GitHub subject: " + subject);
        }
        Check(BackendUpdateService.AttestationWorkflowIdentity
                == "https://github.com/ekinokss/WhatBar/.github/workflows/backend-release-publish.yml@refs/heads/main",
            "the attestation workflow identity is not the publication workflow on main");
    }

    private static void InstallerStateAcl()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-state-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        try
        {
            InstallerStateAccess.EnsureCreated(environment.LocalAppData);
            var state = InstallerPaths.InstallerStateDirectory(environment.LocalAppData);
            Check(Directory.Exists(state), "the installer state directory was not created");
            Check(InstallerStateAccess.CanWrite(state), "the current user cannot write the installer state directory");

            var journal = Path.Combine(state, "journal.json");
            File.WriteAllText(journal, "{\"status\":\"completed\"}");
            var stale = new SecurityIdentifier("S-1-5-5-0-123456");
            var directory = new DirectoryInfo(state);
            var security = directory.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(
                stale, FileSystemRights.Read, AccessControlType.Allow));
            directory.SetAccessControl(security);

            InstallerStateAccess.Repair(environment.LocalAppData);

            var repaired = new DirectoryInfo(state).GetAccessControl();
            var rules = repaired.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>()
                .ToList();
            var user = WindowsIdentity.GetCurrent().User
                ?? throw new InvalidOperationException("the current user has no SID");
            Check(rules.Any(rule => rule.IdentityReference.Value == user.Value
                    && (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl
                    && rule.AccessControlType == AccessControlType.Allow),
                "the repaired state ACL does not grant the persistent user SID full control");
            Check(!rules.Any(rule => InstallerStateAccess.IsTransientLogonSession(rule.IdentityReference.Value)),
                "the repaired state ACL still contains a transient logon-session SID");
            Check(!rules.Any(rule => rule.IdentityReference.Value
                    == new SecurityIdentifier(WellKnownSidType.WorldSid, null).Value),
                "the repaired state ACL grants Everyone");
            Check(File.ReadAllText(journal) == "{\"status\":\"completed\"}",
                "the state repair changed the journal contents");
            Check(InstallerStateAccess.CanWrite(state), "the repaired state directory is still not writable");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static void ProductionQualificationIsolation()
    {
        Check(!BackendUpdateService.QualificationBuild, "the probe unexpectedly uses a qualification compile");
        var refused = false;
        try
        {
            BackendUpdateService.NormalizeRepositoryBase("http://127.0.0.1:8080", qualification: true);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Check(refused, "a production build accepted a qualification release host");
        refused = false;
        try
        {
            BackendUpdateService.NormalizeApiBase("http://127.0.0.1:8080/api", qualification: true);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Check(refused, "a production build accepted a qualification API host");
    }

    private static void UpdateReleaseHost()
    {
        BackendUpdateService.EnableQualificationForTests();
        Check(BackendUpdateService.NormalizeRepositoryBase(
            BackendUpdateService.OfficialRepositoryBase, qualification: false)
            == BackendUpdateService.OfficialRepositoryBase,
            "the official release host was rejected");
        Check(BackendUpdateService.NormalizeRepositoryBase("http://127.0.0.1:8080/", qualification: true)
            == "http://127.0.0.1:8080", "a loopback qualification host was rejected");
        Check(BackendUpdateService.NormalizeRepositoryBase("http://localhost:8080", qualification: true)
            == "http://localhost:8080", "localhost qualification host was rejected");
        Check(BackendUpdateService.NormalizeApiBase(
            BackendUpdateService.OfficialApiBase, qualification: false)
            == BackendUpdateService.OfficialApiBase, "the official API host was rejected");
        Check(BackendUpdateService.NormalizeApiBase("http://127.0.0.1:8080/api", qualification: true)
            == "http://127.0.0.1:8080/api", "a loopback API host was rejected");
        foreach (var rejected in new[]
                 {
                     "http://example.invalid", "ftp://127.0.0.1", "not a url",
                 })
        {
            var refused = false;
            try
            {
                BackendUpdateService.NormalizeRepositoryBase(rejected, qualification: false);
            }
            catch (ArgumentException)
            {
                refused = true;
            }
            Check(refused, "unsafe release host was accepted: " + rejected);
        }
        var loopbackRefused = false;
        try
        {
            BackendUpdateService.NormalizeRepositoryBase("http://127.0.0.1:8080", qualification: false);
        }
        catch (ArgumentException)
        {
            loopbackRefused = true;
        }
        Check(loopbackRefused, "loopback was accepted without qualification");
    }

    private static async Task UpdateReleaseDecision()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var http = new HttpListener();
        http.Prefixes.Add($"http://127.0.0.1:{port}/");
        http.Start();
        var tag = "backend-v0.21.3-r3";
        var sha = new string('A', 64);
        var assetName = "WhatBar-Backend-0.21.3-m8a.zip";
        var record = ReleaseRecord(tag, "0.21.3", 3, "prerelease", "active", assetName, sha);
        var scenario = new ReleaseScenario(record, record, sha, draft: false);
        var server = Task.Run(async () =>
        {
            try
            {
                while (http.IsListening)
                {
                    var context = await http.GetContextAsync();
                    string? payload = null;
                    if (context.Request.Url!.AbsolutePath.EndsWith("/backend-channel.json", StringComparison.Ordinal))
                    {
                        payload = scenario.Attached;
                    }
                    else if (context.Request.Url.AbsolutePath.Contains("/api/releases/tags/", StringComparison.Ordinal))
                    {
                        payload = JsonSerializer.Serialize(new
                        {
                            tag_name = tag,
                            draft = scenario.Draft,
                            prerelease = true,
                            body = "Release notes\n<!-- whatbar-channel\n" + scenario.Body + "\n-->\n",
                            assets = new object[]
                            {
                                new { name = "backend-channel.json", size = 1, digest = "sha256:" + sha },
                                new { name = assetName, size = 1234, digest = "sha256:" + scenario.Digest },
                            },
                        });
                    }
                    if (payload is null)
                    {
                        context.Response.StatusCode = 404;
                    }
                    else
                    {
                        var bytes = Encoding.UTF8.GetBytes(payload);
                        context.Response.StatusCode = 200;
                        context.Response.ContentLength64 = bytes.Length;
                        context.Response.OutputStream.Write(bytes);
                    }
                    context.Response.Close();
                }
            }
            catch (HttpListenerException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        });
        try
        {
            var baseUrl = $"http://127.0.0.1:{port}";
            var release = await BackendUpdateService.GetReleaseAsync(
                tag, new Version(1, 1, 0, 0), new Version(0, 21, 2), 2,
                baseUrl, baseUrl + "/api", qualification: true, CancellationToken.None);
            Check(release.Tag == tag && release.CompatibilityRevision == 3, "valid release was rejected");
            var legacy = await BackendUpdateService.GetReleaseAsync(
                tag, new Version(1, 0, 1, 0), new Version(0, 21, 2), 2,
                baseUrl, baseUrl + "/api", qualification: true, CancellationToken.None);
            Check(legacy.Tag == tag, "published 1.0.1.0 widget compatibility was lost");

            scenario.Attached = record.Replace("\"channel\": \"prerelease\"", "\"channel\": \"stable\"", StringComparison.Ordinal);
            await ExpectReleaseFailure(
                tag, new Version(1, 0, 1, 0), new Version(0, 21, 2), 2, baseUrl,
                "release body/attached mismatch was accepted");
            scenario.Attached = record;

            scenario.Body = record.Replace("\"status\": \"active\"", "\"status\": \"withdrawn\"", StringComparison.Ordinal);
            await ExpectReleaseFailure(
                tag, new Version(1, 0, 1, 0), new Version(0, 21, 2), 2, baseUrl,
                "withdrawn release was accepted");
            scenario.Body = record;

            scenario.Digest = new string('B', 64);
            await ExpectReleaseFailure(
                tag, new Version(1, 0, 1, 0), new Version(0, 21, 2), 2, baseUrl,
                "mismatched GitHub digest was accepted");
            scenario.Digest = sha;

            await ExpectReleaseFailure(
                tag, new Version(1, 0, 1, 0), new Version(0, 21, 3), 3, baseUrl,
                "already-installed revision was offered");
        }
        finally
        {
            http.Stop();
            await server;
        }
    }

    private sealed class ReleaseScenario(string body, string attached, string digest, bool draft)
    {
        public string Body { get; set; } = body;
        public string Attached { get; set; } = attached;
        public string Digest { get; set; } = digest;
        public bool Draft { get; set; } = draft;
    }

    private static string ReleaseRecord(
        string tag, string version, int revision, string channel, string status,
        string assetName, string sha) =>
        JsonSerializer.Serialize(new
        {
            schema = 1,
            product = "WhatBar.Backend",
            channel,
            status,
            tag,
            upstream_version = version,
            compatibility_revision = revision,
            asset = new { name = assetName, size = 1234, sha256 = sha },
            release_url = "https://github.com/ekinokss/WhatBar/releases/tag/" + tag,
            supported_widget_versions = new[] { "1.0.1.0", "1.1.0.0" },
            attestation = new { status = "none" },
            runtime = new
            {
                name = "Microsoft.WindowsDesktop.App",
                version = "10.0.15",
                architecture = "x64",
                redistributed = false,
            },
        });

    private static void ReleaseContractSelection()
    {
        var sha = new string('A', 64);
        var prerelease = ContractBody("backend-v0.21.3-r3", "0.21.3", 3, "prerelease", "active",
            ["1.0.1.0", "1.1.0.0"], sha);
        var stable = ContractBody("backend-v0.21.3-r4", "0.21.3", 4, "stable", "active",
            ["1.0.1.0", "1.1.0.0"], sha);
        var newer = ContractBody("backend-v0.21.4", "0.21.4", 1, "prerelease", "active",
            ["1.1.0.0"], sha);
        var oldWidget = ContractBody("backend-v0.21.5", "0.21.5", 1, "stable", "active",
            ["1.0.1.0"], sha);
        var withdrawn = ContractBody("backend-v0.21.6", "0.21.6", 1, "stable", "withdrawn",
            ["1.1.0.0"], sha);
        Check(BackendReleaseContract.TryParseChannelBlock(prerelease, "backend-v0.21.3-r3", out var first, out var error),
            "prerelease record rejected: " + error);
        Check(BackendReleaseContract.TryParseChannelBlock(stable, "backend-v0.21.3-r4", out var second, out error),
            "stable record rejected: " + error);
        Check(BackendReleaseContract.TryParseChannelBlock(newer, "backend-v0.21.4", out var third, out error),
            "newer record rejected: " + error);
        Check(BackendReleaseContract.TryParseChannelBlock(oldWidget, "backend-v0.21.5", out var fourth, out error),
            "old-widget record rejected: " + error);
        Check(BackendReleaseContract.TryParseChannelBlock(withdrawn, "backend-v0.21.6", out var fifth, out error),
            "withdrawn record rejected: " + error);
        var best = BackendReleaseContract.SelectBest(
            [first!, second!, third!, fourth!, fifth!], new Version(1, 1, 0, 0), null, 0);
        Check(best?.Tag == "backend-v0.21.4", "highest compatible version was not selected");
        best = BackendReleaseContract.SelectBest(
            [first!, second!], new Version(1, 1, 0, 0), new Version(0, 21, 3), 3);
        Check(best?.Tag == "backend-v0.21.3-r4", "stable release did not win the same-version tie");
        best = BackendReleaseContract.SelectBest(
            [first!], new Version(1, 0, 1, 0), null, 0);
        Check(best?.Tag == "backend-v0.21.3-r3", "published 1.0.1.0 compatibility was lost");

        var wrongUrl = ContractBody("backend-v0.21.3-r5", "0.21.3", 5, "stable", "active",
            ["1.1.0.0"], sha, url: "https://example.invalid/WhatBar/releases/tag/backend-v0.21.3-r5");
        Check(!BackendReleaseContract.TryParseChannelBlock(wrongUrl, "backend-v0.21.3-r5", out _, out _),
            "a non-official release URL was accepted");
        var wrongAsset = ContractBody("backend-v0.21.3-r6", "0.21.3", 6, "stable", "active",
            ["1.1.0.0"], sha, asset: "payload.exe");
        Check(!BackendReleaseContract.TryParseChannelBlock(wrongAsset, "backend-v0.21.3-r6", out _, out _),
            "a non-backend asset was accepted");
        var badJson = "<!-- whatbar-channel\n{not json}\n-->";
        Check(!BackendReleaseContract.TryParseChannelBlock(badJson, "backend-v0.21.3-r7", out _, out _),
            "malformed channel JSON was accepted");
        var noAttestation = ContractBody("backend-v0.21.3-r8", "0.21.3", 8, "stable", "active",
            ["1.1.0.0"], sha, attestation: "none");
        Check(BackendReleaseContract.TryParseChannelBlock(noAttestation, "backend-v0.21.3-r8", out var unattested, out error),
            "unattested record rejected: " + error);
        Check(BackendReleaseContract.SelectBest([unattested!], new Version(1, 1, 0, 0), null, 0) is null,
            "an unattested release was offered as installable");
    }

    private static async Task ReleaseDiscoverySkipsMalformed()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var http = new HttpListener();
        http.Prefixes.Add($"http://127.0.0.1:{port}/");
        http.Start();
        var sha = new string('B', 64);
        var valid = ContractBody("backend-v0.21.3-r3", "0.21.3", 3, "prerelease", "active",
            ["1.0.1.0", "1.1.0.0"], sha);
        var stable = ContractBody("backend-v0.21.3-r4", "0.21.3", 4, "stable", "active",
            ["1.0.1.0", "1.1.0.0"], sha);
        var payload = JsonSerializer.Serialize(new object[]
        {
            new { tag_name = "backend-v0.21.3-r3", draft = false, prerelease = true, body = valid },
            new { tag_name = "backend-v0.21.3-r4", draft = false, prerelease = false, body = "not json" },
            new
            {
                tag_name = "backend-v0.21.3-r5",
                draft = false,
                prerelease = false,
                body = ContractBody("backend-v0.21.3-r5", "0.21.3", 5, "stable", "active",
                    ["1.1.0.0"], sha, url: "https://example.invalid/WhatBar/releases/tag/backend-v0.21.3-r5"),
            },
            new { tag_name = "backend-v0.21.3-r6", draft = false, prerelease = false, body = stable },
        });
        var server = Task.Run(async () =>
        {
            try
            {
                while (http.IsListening)
                {
                    var context = await http.GetContextAsync();
                    var bytes = Encoding.UTF8.GetBytes(payload);
                    context.Response.StatusCode = 200;
                    context.Response.ContentLength64 = bytes.Length;
                    context.Response.OutputStream.Write(bytes);
                    context.Response.Close();
                }
            }
            catch (HttpListenerException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        });
        try
        {
            var best = await BackendReleaseDiscovery.FindLatestAsync(
                new Version(1, 1, 0, 0), null, 0,
                BackendUpdateService.OfficialRepositoryBase,
                $"http://127.0.0.1:{port}");
            Check(best?.Tag == "backend-v0.21.3-r3",
                "malformed records obscured the valid prerelease or changed the selection: " + best?.Tag);
        }
        finally
        {
            http.Stop();
            await server;
        }
    }

    private static string ContractBody(
        string tag,
        string version,
        int revision,
        string channel,
        string status,
        string[] widgets,
        string sha,
        string? url = null,
        string? asset = null,
        string attestation = "github")
    {
        var record = JsonSerializer.Serialize(new
        {
            schema = 1,
            product = "WhatBar.Backend",
            channel,
            status,
            tag,
            upstream_version = version,
            compatibility_revision = revision,
            asset = new
            {
                name = asset ?? $"WhatBar-Backend-{version}-m8a.zip",
                size = 1234,
                sha256 = sha,
            },
            release_url = url ?? "https://github.com/ekinokss/WhatBar/releases/tag/" + tag,
            supported_widget_versions = widgets,
            attestation = attestation == "github"
                ? (object)new { status = "github", subject_sha256 = sha }
                : (object)new { status = "none" },
        });
        return "Release notes\n<!-- whatbar-channel\n" + record + "\n-->\n";
    }

    private static async Task ExpectReleaseFailure(
        string tag, Version? widget, Version? installed, int revision, string baseUrl, string message)
    {
        try
        {
            await BackendUpdateService.GetReleaseAsync(
                tag, widget, installed, revision, baseUrl, baseUrl + "/api",
                qualification: true, CancellationToken.None);
            Check(false, message);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static void UpdateRecoveryPlan()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-update-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var environment = new RealFileEnvironment(Path.Combine(root, "installer"));
            var stateRoot = Path.Combine(environment.LocalAppData, "paolino", "zapfast", "data");
            var state = Path.Combine(stateRoot, "accounts", "1");
            var config = Path.Combine(environment.RoamingAppData, "paolino", "zapfast", "config");
            Directory.CreateDirectory(state);
            Directory.CreateDirectory(config);
            File.WriteAllBytes(Path.Combine(state, "archive.db"),
                "SQLite format 3\0"u8.ToArray().Concat(Enumerable.Repeat((byte)0, 128)).ToArray());
            File.WriteAllText(Path.Combine(state, "session.db"), "synthetic session");
            File.WriteAllBytes(Path.Combine(state, "archive.db-wal"), []);
            File.WriteAllText(Path.Combine(config, "accounts.json"), "{\"accounts\":[\"1\"]}");
            var result = RecoveryBackupService.Prepare(
                environment, [config, stateRoot], "backend-v0.21.3-r2",
                DateTimeOffset.UtcNow, "probe");
            Check(File.Exists(result.PlanPath), "recovery plan path was not returned");
            Check(!result.BackupDirectory.StartsWith(state + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase),
                "recovery backup was placed inside the account");
            Check(RecoveryPlanReader.TryLoad(
                environment, result.PlanPath, [config, stateRoot], out var plan, out var error), error);
            Check(plan is not null && plan.Schema == 2, "recovery plan is not schema 2");
            Check(plan!.Accounts.Count == 1 && plan.Accounts[0].ArchivePlaintext,
                "plaintext archive backup was not recorded");
            Check(plan.ConfigFiles.Count == 1, "configuration backup was not recorded");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void UpdateAutomaticRecovery()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-update-auto-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string? credentialTarget = null;
        try
        {
            var environment = new RealFileEnvironment(Path.Combine(root, "installer"));
            var stateRoot = Path.Combine(environment.LocalAppData, "paolino", "zapfast", "data");
            var state = Path.Combine(stateRoot, "accounts", "1");
            var config = Path.Combine(environment.RoamingAppData, "paolino", "zapfast", "config");
            Directory.CreateDirectory(state);
            Directory.CreateDirectory(config);
            File.WriteAllBytes(Path.Combine(state, "archive.db"), "synthetic encrypted archive"u8.ToArray());
            File.WriteAllText(Path.Combine(state, "session.db"), "synthetic session");
            File.WriteAllText(Path.Combine(config, "accounts.json"), "{\"accounts\":[\"1\"]}");
            credentialTarget = WindowsCredentialStore.TargetForStateDirectory(state);
            var secret = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
            WindowsCredentialStore.WriteSecret(credentialTarget, WindowsCredentialStore.UserForStateDirectory(state), secret);
            var result = RecoveryBackupService.Prepare(
                environment, [config, stateRoot], "backend-v0.21.3-r2",
                DateTimeOffset.UtcNow, "probe");
            Check(File.Exists(result.PlanPath), "recovery plan path was not returned");
            Check(RecoveryPlanReader.TryLoad(
                environment, result.PlanPath, [config, stateRoot], out var plan, out var error), error);
            Check(plan is not null && plan.Accounts.Count == 1, "account backup was not recorded");
            Check(!plan!.Accounts[0].ArchivePlaintext, "encrypted archive was treated as plaintext");
            var credential = plan.Accounts[0].Credential;
            Check(credential is not null, "Credential Manager backup was not recorded");
            Check(File.Exists(credential!.BackupPath), "credential backup is missing");
            var protectedBytes = File.ReadAllBytes(credential.BackupPath);
            var recovered = WindowsCredentialStore.Unprotect(protectedBytes);
            Check(recovered.SequenceEqual(secret), "protected credential did not round-trip");
            CryptographicOperations.ZeroMemory(recovered);
        }
        finally
        {
            if (credentialTarget is not null)
            {
                WindowsCredentialStore.Delete(credentialTarget);
            }
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void UpdateExtractionRejectsTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-update-zip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var zip = Path.Combine(root, "unsafe.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("../outside.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("unsafe");
            }
            var rejected = false;
            try
            {
                BackendUpdateService.ExtractSafely(zip, Path.Combine(root, "out"));
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected, "safe extractor accepted a traversal entry");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void UpdateExtractionRejectsAmbiguous()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-update-zip2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var zip = Path.Combine(root, "ambiguous.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (var name in new[] { "one.txt", "ONE.TXT" })
                {
                    var entry = archive.CreateEntry(name);
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write("duplicate");
                }
            }
            var rejected = false;
            try
            {
                BackendUpdateService.ExtractSafely(zip, Path.Combine(root, "out"));
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected, "safe extractor accepted ambiguous case-insensitive entries");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void UpdaterLifecycle()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-updater-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        var source = Path.Combine(root, "payload-0.21.4");
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        TestFixtures.CreatePayloadV2(environment, source, "0.21.4");
        TestFixtures.CreatePayloadV2(environment, target, "0.21.3");
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        var updaterTarget = InstallerPaths.UpdaterPath(environment.LocalAppData);
        var first = Path.Combine(root, "helper-v1", "WhatBar-Installer.exe");
        var second = Path.Combine(root, "helper-v2", "WhatBar-Installer.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(first)!);
        Directory.CreateDirectory(Path.GetDirectoryName(second)!);
        File.WriteAllText(first, "helper-version-1");
        File.WriteAllText(second, "helper-version-2");

        var request = Request(zapFastOnly: true, source: source, version: "0.21.4", updaterSource: first);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply && Has(plan, PlanActionKind.InstallUpdater), "updater install planned");
        Check(new InstallerExecutor(environment).Execute(plan, request with { Apply = true }), "updater install applies");
        Check(File.ReadAllText(updaterTarget) == "helper-version-1", "updater installed");

        var source2 = Path.Combine(root, "payload-0.21.5");
        TestFixtures.CreatePayloadV2(environment, source2, "0.21.5");
        var request2 = Request(zapFastOnly: true, source: source2, version: "0.21.5", updaterSource: second);
        var plan2 = new InstallerPlanner(environment).Plan(request2);
        Check(plan2.CanApply && Has(plan2, PlanActionKind.UpdateUpdater), "updater replacement planned");
        Check(new InstallerExecutor(environment).Execute(plan2, request2 with { Apply = true }), "updater replacement applies");
        Check(File.ReadAllText(updaterTarget) == "helper-version-2", "updater replaced while the operation ran");
        Check(!File.Exists(updaterTarget + ".previous-" + InstallJournal.Read(environment)!.OperationId[..8]),
            "previous helper was cleaned up");
    }

    private static void UpdaterRunningReplacement()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-updater-running-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        var source = Path.Combine(root, "payload-0.21.4");
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        TestFixtures.CreatePayloadV2(environment, source, "0.21.4");
        TestFixtures.CreatePayloadV2(environment, target, "0.21.3");
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        var updaterTarget = InstallerPaths.UpdaterPath(environment.LocalAppData);
        Directory.CreateDirectory(Path.GetDirectoryName(updaterTarget)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), updaterTarget, overwrite: true);
        var helperSource = Path.Combine(root, "next-helper", "WhatBar-Installer.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(helperSource)!);
        File.WriteAllText(helperSource, "next-helper");
        using var running = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = updaterTarget,
            Arguments = "/k",
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        try
        {
            Thread.Sleep(500);
            var request = Request(zapFastOnly: true, source: source, version: "0.21.4", updaterSource: helperSource);
            var plan = new InstallerPlanner(environment).Plan(request);
            Check(plan.CanApply && Has(plan, PlanActionKind.UpdateUpdater), "running-helper replacement planned");
            Check(new InstallerExecutor(environment).Execute(plan, request with { Apply = true }),
                "running-helper replacement applies");
            Check(File.ReadAllText(updaterTarget) == "next-helper", "running helper was replaced");
        }
        finally
        {
            if (running is { HasExited: false })
            {
                running.Kill(entireProcessTree: true);
                running.WaitForExit(5000);
            }
        }
    }

    private static void UpdaterRemoval()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-updater-remove-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        TestFixtures.CreatePayloadV2(environment, target, "0.21.3");
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        var helper = InstallerPaths.UpdaterPath(environment.LocalAppData);
        Directory.CreateDirectory(Path.GetDirectoryName(helper)!);
        File.WriteAllText(helper, "helper-to-remove");
        var request = Request(uninstall: true, uninstallZapFast: true);
        var plan = new InstallerPlanner(environment).Plan(request);
        Check(plan.CanApply && Has(plan, PlanActionKind.RemoveUpdater), "helper removal planned");
        Check(new InstallerExecutor(environment).Execute(plan, request with { Apply = true }), "helper removal applies");
        Check(!File.Exists(helper), "helper removed");
        Check(!environment.DirectoryExists(target), "backend removed with the helper");
    }

    private static void StaleAdmission()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-admission-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var source4 = Path.Combine(root, "payload-4");
        var source5 = Path.Combine(root, "payload-5");
        var source6 = Path.Combine(root, "payload-6");
        TestFixtures.CreatePayloadV2(environment, target, "0.21.3", compatibilityRevision: 1);
        TestFixtures.CreatePayloadV2(environment, source4, "0.21.3", compatibilityRevision: 4);
        TestFixtures.CreatePayloadV2(environment, source5, "0.21.3", compatibilityRevision: 5);
        TestFixtures.CreatePayloadV2(environment, source6, "0.21.3", compatibilityRevision: 6);
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");

        InstallRequest RequestFor(string source, int observedRevision) =>
            Request(zapFastOnly: true, source: source, version: "0.21.3") with
            {
                VerifyAdmissionSnapshot = true,
                ExpectedInstalledZapFastVersion = new Version(0, 21, 3),
                ExpectedInstalledCompatibilityRevision = observedRevision,
                ExpectedWidgetVersion = null,
            };

        var first = RequestFor(source5, 1);
        var firstPlan = new InstallerPlanner(environment).Plan(first);
        Check(firstPlan.CanApply, "initial update planned");
        Check(new InstallerExecutor(environment).Execute(firstPlan, first with { Apply = true }),
            "initial update applies");

        var stale = RequestFor(source4, 1);
        var stalePlan = new InstallerPlanner(environment).Plan(stale);
        Check(!new InstallerExecutor(environment).Execute(stalePlan, stale with { Apply = true }),
            "stale downgrade admission was accepted");
        Check(BackendUpdateService.ReadInstalledRevisionFrom(
            Path.Combine(target, "whatbar-build.json")) == 5,
            "stale downgrade changed the backend");

        var widgetMismatch = RequestFor(source6, 5) with
        {
            ExpectedWidgetVersion = new Version(1, 0, 0, 0),
        };
        var widgetPlan = new InstallerPlanner(environment).Plan(widgetMismatch);
        Check(widgetPlan.CanApply, "widget mismatch update planned");
        Check(!new InstallerExecutor(environment).Execute(widgetPlan, widgetMismatch with { Apply = true }),
            "a changed widget identity admission was accepted");
        Check(BackendUpdateService.ReadInstalledRevisionFrom(
            Path.Combine(target, "whatbar-build.json")) == 5,
            "a changed widget identity changed the backend");

        var competingA = RequestFor(source6, 5);
        var competingB = RequestFor(source6, 5);
        var planA = new InstallerPlanner(environment).Plan(competingA);
        var planB = new InstallerPlanner(environment).Plan(competingB);
        Check(new InstallerExecutor(environment).Execute(planA, competingA with { Apply = true }),
            "first competing update applies");
        Check(!new InstallerExecutor(environment).Execute(planB, competingB with { Apply = true }),
            "second competing update was accepted");
        Check(BackendUpdateService.ReadInstalledRevisionFrom(
            Path.Combine(target, "whatbar-build.json")) == 6,
            "competing update changed the installed revision");
    }

    private static void LegacyBootstrap()
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-bootstrap-" + Guid.NewGuid().ToString("N"));
        using var environment = new RealFileEnvironment(root);
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        var bootstrap = Path.Combine(root, "payload-bootstrap");
        var routine = Path.Combine(root, "payload-routine");
        TestFixtures.CreatePayloadV2(environment, target, "0.21.3", compatibilityRevision: 1);
        TestFixtures.CreatePayloadV2(environment, bootstrap, "0.21.3", compatibilityRevision: 2);
        TestFixtures.CreatePayloadV2(environment, routine, "0.21.3", compatibilityRevision: 3);
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        var helper = InstallerPaths.UpdaterPath(environment.LocalAppData);
        Directory.CreateDirectory(Path.GetDirectoryName(helper)!);
        File.WriteAllText(helper, "legacy-helper-without-update");
        var helperA = Path.Combine(root, "helper-a", "WhatBar-Installer.exe");
        var helperB = Path.Combine(root, "helper-b", "WhatBar-Installer.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(helperA)!);
        Directory.CreateDirectory(Path.GetDirectoryName(helperB)!);
        File.WriteAllText(helperA, "helper-a");
        File.WriteAllText(helperB, "helper-b");

        var bootstrapRequest = Request(
            zapFastOnly: true, source: bootstrap, version: "0.21.3", updaterSource: helperA) with
        {
            RequireUpdater = true,
            VerifyAdmissionSnapshot = true,
            ExpectedInstalledZapFastVersion = new Version(0, 21, 3),
            ExpectedInstalledCompatibilityRevision = 1,
            ExpectedWidgetVersion = null,
        };
        var bootstrapPlan = new InstallerPlanner(environment).Plan(bootstrapRequest);
        Check(bootstrapPlan.CanApply && Has(bootstrapPlan, PlanActionKind.UpdateUpdater),
            "legacy bootstrap does not install the helper");
        Check(new InstallerExecutor(environment).Execute(bootstrapPlan, bootstrapRequest with { Apply = true }),
            "legacy bootstrap applies");
        Check(File.ReadAllText(helper) == "helper-a", "bootstrap did not replace the legacy helper");

        var routineRequest = Request(
            zapFastOnly: true, source: routine, version: "0.21.3", updaterSource: helperB) with
        {
            RequireUpdater = true,
            VerifyAdmissionSnapshot = true,
            ExpectedInstalledZapFastVersion = new Version(0, 21, 3),
            ExpectedInstalledCompatibilityRevision = 2,
            ExpectedWidgetVersion = null,
        };
        var routinePlan = new InstallerPlanner(environment).Plan(routineRequest);
        Check(routinePlan.CanApply && Has(routinePlan, PlanActionKind.UpdateUpdater),
            "routine update after bootstrap is blocked");
        Check(new InstallerExecutor(environment).Execute(routinePlan, routineRequest with { Apply = true }),
            "routine update after bootstrap applies");
        Check(File.ReadAllText(helper) == "helper-b", "routine update did not replace the helper");
        Check(BackendUpdateService.ReadInstalledRevisionFrom(
            Path.Combine(target, "whatbar-build.json")) == 3,
            "routine update did not reach revision 3");
    }

    private static async Task<int> DownloadPublicRelease(string channelPath, string destinationDirectory)
    {
        try
        {
            var text = File.ReadAllText(channelPath);
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var asset = root.GetProperty("asset");
            var version = root.GetProperty("upstream_version").GetString()
                ?? throw new InvalidOperationException("upstream_version missing");
            var sha = asset.GetProperty("sha256").GetString()
                ?? throw new InvalidOperationException("asset.sha256 missing");
            var widgets = root.GetProperty("supported_widget_versions")
                .EnumerateArray()
                .Select(item => item.GetString() ?? string.Empty)
                .ToArray();
            var release = new BackendUpdateService.Release(
                root.GetProperty("tag").GetString()!,
                version,
                root.GetProperty("compatibility_revision").GetInt32(),
                root.GetProperty("channel").GetString()!,
                root.GetProperty("status").GetString()!,
                asset.GetProperty("name").GetString()!,
                asset.GetProperty("size").GetInt64(),
                sha,
                "sha256:" + sha.ToLowerInvariant(),
                root.GetProperty("release_url").GetString()!,
                widgets,
                root.GetProperty("attestation").GetProperty("status").GetString()!,
                text,
                text);
            var context = new BackendUpdateService.InstallContext(
                BackendUpdateService.OfficialRepositoryBase,
                BackendUpdateService.OfficialApiBase,
                false);
            Directory.CreateDirectory(destinationDirectory);
            var downloaded = await BackendUpdateService.DownloadAsync(
                release, context, destinationDirectory, progress: null, CancellationToken.None);
            Console.WriteLine("downloaded=" + downloaded);
            Console.WriteLine("sha256=" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(downloaded))));
            Console.WriteLine("attestation=github");
            Console.WriteLine("embedded_sigstore_verification=passed");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.GetType().Name + ": " + error.Message);
            return 1;
        }
    }

    private static int ValidateReleaseZip(string zipPath)
    {
        var root = Path.Combine(Path.GetTempPath(), "whatbar-release-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            ZipFile.ExtractToDirectory(zipPath, root);
            var payload = Directory.GetDirectories(root, "ZapFast-*-whatbar-compat", SearchOption.TopDirectoryOnly)
                .Single();
            var manifestPath = Path.Combine(payload, InstallerPaths.PayloadManifestName);
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var versionText = manifest.RootElement.GetProperty("version").GetString()
                ?? throw new InvalidOperationException("payload version is missing");
            var environment = new RealFileEnvironment(Path.Combine(root, "installer"));
            var executable = Path.Combine(payload, "zapfast.exe");
            environment.Versions[executable] = versionText;
            var identity = PayloadIdentityValidator.Validate(
                environment, payload, Version.Parse(versionText), out var error);
            if (identity is null)
            {
                Console.WriteLine("FAIL: payload validator: " + error);
                return 1;
            }
            var plan = new InstallerPlanner(environment).Plan(new InstallRequest
            {
                ZapFastOnly = true,
                ZapFastSourceDirectory = payload,
                ExpectedZapFastVersion = versionText,
                NoStartup = true,
                Apply = false,
            });
            Console.WriteLine($"PASS: payload schema {identity.Version} files={identity.Files.Count} tree={identity.TreeSha256}");
            foreach (var action in plan.Actions)
            {
                Console.WriteLine($"  [{(action.Mutates ? "change" : "info")}] {action.Kind}: {action.Description}");
            }
            if (plan.Blockers.Count > 0)
            {
                Console.WriteLine("FAIL: planner blockers: " + string.Join("; ", plan.Blockers));
                return 1;
            }
            if (!plan.CanApply)
            {
                Console.WriteLine("FAIL: read-only planner did not produce an applicable plan");
                return 1;
            }
            Console.WriteLine("PASS: read-only installation planner");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL: release probe: " + error);
            return 1;
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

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
