namespace WhatBar.Installer.Gui;

/// <summary>
/// Keeps a consumer-facing copy of the setup app beside the installed update
/// helper. The Store onboarding surface can then offer the exact same setup
/// flow without downloading an executable itself.
/// </summary>
internal static class SetupRegistration
{
    public const string ExecutableName = "WhatBar-Backend-Setup.exe";

    public static string InstalledPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "WhatBar", ExecutableName);

    public static void EnsureRegistered()
    {
        try
        {
            var source = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(source)
                || !string.Equals(
                    Path.GetFileName(source), ExecutableName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            var target = InstalledPath;
            if (string.Equals(
                    Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            var directory = Path.GetDirectoryName(target);
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }
            Directory.CreateDirectory(directory);
            var temporary = target + ".new";
            File.Copy(source, temporary, overwrite: true);
            File.Move(temporary, target, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A locked or read-only install must not prevent setup.
        }
    }

    public static string? FindUpdateHelper()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "WhatBar-Installer.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "WhatBar", "WhatBar-Installer.exe"),
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }
}
