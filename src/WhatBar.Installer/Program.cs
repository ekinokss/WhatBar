using WhatBar.Installer;

var environment = new WindowsInstallerEnvironment();
var options = CommandOptions.Parse(args);
if (options.ShowHelp)
{
    PrintHelp();
    return 0;
}

if (options.Command is "status")
{
    PrintStatus(environment);
    return 0;
}

var request = new InstallRequest
{
    WhatBarMsixPath = options.WhatBarMsix,
    ZapFastSourceDirectory = options.ZapFastDirectory,
    ExpectedZapFastVersion = options.ZapFastVersion,
    ExpectedMsixPublisher = options.ExpectedMsixPublisher,
    RecoveryPlanPath = options.RecoveryPlan,
    Apply = options.Apply,
    ReplaceOfficial = options.ReplaceOfficial,
    NoStartup = options.NoStartup,
    Uninstall = options.Command is "uninstall",
    UninstallWhatBar = options.UninstallWhatBar,
    UninstallZapFast = options.UninstallZapFast,
    RecoverResume = options.RecoverResume,
    RecoverClear = options.RecoverClear,
    ConfirmJournalClear = options.ConfirmJournalClear,
    Recover = options.Command is "recover",
    ZapFastOnly = options.ZapFastOnly,
};
if (options.Command is "plan")
{
    request = request with { Apply = false };
}

var planner = new InstallerPlanner(environment);
var plan = planner.Plan(request);
Console.WriteLine(request.Uninstall
    ? "Uninstall plan:"
    : request.ZapFastOnly
        ? "Backend install plan:"
        : "Install plan:");
foreach (var action in plan.Actions)
{
    Console.WriteLine($"  [{(action.Mutates ? "change" : "info")}] {action.Description}");
}
if (plan.Blockers.Count > 0)
{
    Console.WriteLine("Blockers:");
    foreach (var blocker in plan.Blockers)
    {
        Console.WriteLine("  - " + blocker);
    }
}
if (!request.Apply)
{
    Console.WriteLine("Dry run: no changes made. Pass --apply to execute this plan.");
    return plan.CanApply ? 0 : 1;
}

var executor = new InstallerExecutor(environment);
return executor.Execute(plan, request) ? 0 : 1;

static void PrintStatus(IInstallerEnvironment environment)
{
    var state = new InstallationDetector(environment).Detect();
    Console.WriteLine($"WidBar: {(state.WidBar.Installed ? state.WidBar.Version?.ToString() ?? "installed" : "not installed")}{(state.WidBar.PackageName is null ? string.Empty : $" ({state.WidBar.PackageName})")}");
    Console.WriteLine($"WhatBar: {(state.WhatBar.Installed ? state.WhatBar.Version?.ToString() ?? "installed" : "not installed")}");
    Console.WriteLine($"ZapFast installations: {state.ZapFast.InstalledCount}");
    foreach (var installation in state.ZapFast.Official
                 .Concat(state.ZapFast.Compatibility)
                 .Concat(state.ZapFast.Portable)
                 .Concat(state.ZapFast.Unverified))
    {
        Console.WriteLine($"  [{installation.Kind}] {installation.Version?.ToString() ?? "unknown"} {installation.ExecutablePath}");
        if (!string.IsNullOrWhiteSpace(installation.ProductCode))
        {
            Console.WriteLine($"    product code: {installation.ProductCode}");
        }
        if (!string.IsNullOrWhiteSpace(installation.PayloadTreeHash))
        {
            Console.WriteLine($"    payload tree: {installation.PayloadTreeHash}");
        }
    }
    Console.WriteLine($"ZapFast running: {state.ZapFast.Running}");
    foreach (var profile in state.ProfileDirectories)
    {
        Console.WriteLine($"Existing profile: {profile}");
    }
    foreach (var entry in state.RunEntries.Where(StartupInventory.TargetsZapFast))
    {
        Console.WriteLine($"Startup [{entry.Source}] {entry.Name} = {entry.Command}");
    }
    foreach (var shortcut in state.StartupShortcuts.Where(StartupInventory.TargetsZapFast))
    {
        Console.WriteLine($"Startup [shortcut] {shortcut.Name} -> {shortcut.TargetPath} {shortcut.Arguments}");
    }
    if (state.Journal is not null)
    {
        Console.WriteLine($"Installer journal: schema {state.Journal.Schema}, {state.Journal.Status}, operation {state.Journal.Operation} ({state.Journal.OperationId}), resumable {state.Journal.CanResume}");
    }
}

static void PrintHelp()
{
    Console.WriteLine("""
        WhatBar installer foundation (dry-run by default)

        Usage:
          WhatBar.Installer status
          WhatBar.Installer plan    [options]
          WhatBar.Installer install [options] [--apply]
          WhatBar.Installer install-zapfast [options] [--apply]
          WhatBar.Installer uninstall [--whatbar] [--zapfast] [--apply]
          WhatBar.Installer recover --resume|--clear [--confirm-clear] [--apply]

        Options:
          --whatbar-msix PATH          WhatBar MSIX to install or update; its
                                       identity and publisher are validated
          --expected-publisher TEXT    Expected MSIX publisher
                                       (default: CN=WhatBar-Dev)
          --zapfast-dir PATH           Compatible ZapFast program directory
          --zapfast-version VERSION    Expected compatible backend version
          --zapfast-only               Manage only the compatible ZapFast
                                       backend; do not require WhatBar or WidBar
          --recovery-plan PATH         Verified archive/key backup plan required
                                       before changing an existing profile
          --replace-official           Explicitly replace an existing official
                                       ZapFast with the compatible backend
          --no-startup                 Do not create a WhatBar startup entry
          --confirm-clear              Confirm discarding an interrupted journal;
                                       clearing does not restore or roll back
          --apply                      Execute the plan; without it only prints
          --help                       This help

        The backend is unsigned and is installed separately from the Microsoft
        Store widget. The installer never starts ZapFast, never force-closes a
        running client, never exports credentials and never deletes, moves or
        restores an account, session, archive or settings database.
        """);
}

internal sealed record CommandOptions
{
    public string Command { get; private init; } = "plan";
    public bool ShowHelp { get; private init; }
    public bool Apply { get; private init; }
    public bool ReplaceOfficial { get; private init; }
    public bool NoStartup { get; private init; }
    public bool ZapFastOnly { get; private init; }
    public bool UninstallWhatBar { get; private init; }
    public bool UninstallZapFast { get; private init; }
    public bool RecoverResume { get; private init; }
    public bool RecoverClear { get; private init; }
    public bool ConfirmJournalClear { get; private init; }
    public string? WhatBarMsix { get; private init; }
    public string? ZapFastDirectory { get; private init; }
    public string? ZapFastVersion { get; private init; }
    public string? ExpectedMsixPublisher { get; private init; } = "CN=WhatBar-Dev";
    public string? RecoveryPlan { get; private init; }

    public static CommandOptions Parse(string[] args)
    {
        var command = args.FirstOrDefault(argument => !argument.StartsWith('-')) ?? "plan";
        var options = new CommandOptions
        {
            Command = command,
            ZapFastOnly = command is "install-zapfast" or "backend",
        };
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument)
            {
                case "--help" or "-h":
                    options = options with { ShowHelp = true };
                    break;
                case "--apply":
                    options = options with { Apply = true };
                    break;
                case "--replace-official":
                    options = options with { ReplaceOfficial = true };
                    break;
                case "--no-startup":
                    options = options with { NoStartup = true };
                    break;
                case "--zapfast-only":
                    options = options with { ZapFastOnly = true };
                    break;
                case "--whatbar":
                    options = options with { UninstallWhatBar = true };
                    break;
                case "--zapfast":
                    options = options with { UninstallZapFast = true };
                    break;
                case "--resume":
                    options = options with { RecoverResume = true };
                    break;
                case "--clear":
                    options = options with { RecoverClear = true };
                    break;
                case "--confirm-clear":
                    options = options with { ConfirmJournalClear = true };
                    break;
                case "--whatbar-msix":
                    options = options with { WhatBarMsix = Next(args, ref index, argument) };
                    break;
                case "--zapfast-dir":
                    options = options with { ZapFastDirectory = Next(args, ref index, argument) };
                    break;
                case "--zapfast-version":
                    options = options with { ZapFastVersion = Next(args, ref index, argument) };
                    break;
                case "--expected-publisher":
                    options = options with { ExpectedMsixPublisher = Next(args, ref index, argument) };
                    break;
                case "--recovery-plan":
                    options = options with { RecoveryPlan = Next(args, ref index, argument) };
                    break;
                default:
                    if (argument.StartsWith('-')) throw new ArgumentException($"Unknown option: {argument}");
                    break;
            }
        }
        return options;
    }

    private static string Next(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length) throw new ArgumentException($"Missing value for {option}");
        return args[++index];
    }
}
