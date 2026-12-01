namespace WhatBar.Installer;

/// <summary>
/// Finds and classifies startup entries without modifying them. Only the
/// installer's own Run value may be removed for normalization; official
/// entries are removed only during an explicit replacement.
/// </summary>
public static class StartupInventory
{
    public static bool IsWhatBarOwned(StartupEntry entry) =>
        entry.Name.Equals(InstallerPaths.StartupValueName, StringComparison.OrdinalIgnoreCase)
        || entry.Name.StartsWith("WhatBar ZapFast", StringComparison.OrdinalIgnoreCase)
        || entry.TargetPath?.Contains(@"\WhatBar\ZapFast\", StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsZapFastCommand(StartupEntry entry) =>
        (entry.TargetPath?.EndsWith("zapfast.exe", StringComparison.OrdinalIgnoreCase) == true)
        || (entry.TargetPath?.EndsWith("fastsapp.exe", StringComparison.OrdinalIgnoreCase) == true)
        || entry.Command.Contains("zapfast.exe", StringComparison.OrdinalIgnoreCase)
        || entry.Command.Contains("fastsapp.exe", StringComparison.OrdinalIgnoreCase);

    public static bool IsWhatBarOwned(StartupShortcut shortcut) =>
        shortcut.Name.Contains("WhatBar", StringComparison.OrdinalIgnoreCase)
        && (shortcut.Arguments?.Contains("--whatbar-bridge", StringComparison.OrdinalIgnoreCase) == true
            || shortcut.TargetPath?.Contains("WhatBar", StringComparison.OrdinalIgnoreCase) == true);

    public static bool IsZapFastShortcut(StartupShortcut shortcut) =>
        shortcut.TargetPath?.EndsWith("zapfast.exe", StringComparison.OrdinalIgnoreCase) == true
        || shortcut.TargetPath?.EndsWith("fastsapp.exe", StringComparison.OrdinalIgnoreCase) == true;

    public static string Command(string executable) =>
        $"\"{executable}\" {InstallerPaths.StartupArguments}";
}
