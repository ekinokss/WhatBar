namespace WhatBar.Installer.Gui;

/// <summary>
/// Resolves the installed update helper. The consumer setup executable is
/// registered, replaced and removed by the installer journal itself; the setup
/// UI never copies its own executable into the user profile.
/// </summary>
internal static class SetupRegistration
{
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
