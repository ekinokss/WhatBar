namespace WhatBar.Widget.Standalone;

/// <summary>
/// Small lifecycle log for the standalone surface. It records only startup
/// phases and exceptions, never account, conversation or bridge data.
/// </summary>
internal static class StandaloneDiagnostics
{
    private static readonly object Gate = new();

    public static void Log(string message)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WhatBar");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "standalone.log");
            lock (Gate)
            {
                File.AppendAllText(
                    path,
                    $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Diagnostics must never affect the user-facing launch path.
        }
    }
}
