namespace WhatBar.Installer;

/// <summary>
/// Classifies startup entries by their exact canonical target and parsed
/// arguments. A substring is never enough to claim ownership, and entries that
/// belong to another installation are never deleted.
/// </summary>
public static class StartupInventory
{
    public static bool IsOwnedName(string name) =>
        name.Equals(InstallerPaths.StartupValueName, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(InstallerPaths.StartupValueName + " ", StringComparison.OrdinalIgnoreCase);

    public static bool IsOwned(StartupEntry entry, string canonicalExecutable) =>
        IsOwnedName(entry.Name) && SamePath(entry.TargetPath, canonicalExecutable);

    public static bool IsOwned(StartupShortcut shortcut, string canonicalExecutable) =>
        IsOwnedName(shortcut.Name) && SamePath(shortcut.TargetPath, canonicalExecutable);

    public static bool HasExactCommand(StartupEntry entry, string canonicalExecutable) =>
        SamePath(entry.TargetPath, canonicalExecutable)
        && Tokens(entry.Arguments).SequenceEqual(
            new[] { "--whatbar-bridge", "--start-hidden" },
            StringComparer.Ordinal);

    public static bool HasExactCommand(StartupShortcut shortcut, string canonicalExecutable) =>
        SamePath(shortcut.TargetPath, canonicalExecutable)
        && Tokens(shortcut.Arguments).SequenceEqual(
            new[] { "--whatbar-bridge", "--start-hidden" },
            StringComparer.Ordinal);

    public static bool TargetsZapFast(StartupEntry entry) =>
        IsZapFastExecutable(entry.TargetPath)
        || IsZapFastExecutable(CommandTarget(entry.Command));

    public static bool TargetsZapFast(StartupShortcut shortcut) =>
        IsZapFastExecutable(shortcut.TargetPath);

    public static bool TargetsOfficial(StartupEntry entry, string? officialExecutable) =>
        officialExecutable is not null && SamePath(entry.TargetPath, officialExecutable);

    public static bool TargetsOfficial(StartupShortcut shortcut, string? officialExecutable) =>
        officialExecutable is not null && SamePath(shortcut.TargetPath, officialExecutable);

    public static bool SamePath(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }
        try
        {
            return Path.GetFullPath(left).TrimEnd('\\')
                .Equals(Path.GetFullPath(right).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    public static string Command(string executable) =>
        $"\"{executable}\" {InstallerPaths.StartupArguments}";

    public static IReadOnlyList<string> Tokens(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return [];
        }
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        foreach (var character in arguments)
        {
            if (character == '"')
            {
                quoted = !quoted;
                continue;
            }
            if (!quoted && char.IsWhiteSpace(character))
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
                continue;
            }
            current.Append(character);
        }
        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }
        return tokens;
    }

    private static bool IsZapFastExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        var name = Path.GetFileName(path);
        return name.Equals("zapfast.exe", StringComparison.OrdinalIgnoreCase)
            || name.Equals("fastsapp.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string? CommandTarget(string command)
    {
        var text = command.TrimStart();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end < 0 ? text.Trim('"') : text[1..end];
        }
        var separator = text.IndexOf(' ');
        return separator < 0 ? text : text[..separator];
    }
}
