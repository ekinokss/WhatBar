namespace WhatBar.Installer.Gui;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var expectedSid = ValueAfter(args, "--expected-sid");
        if (!string.IsNullOrWhiteSpace(expectedSid))
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            if (!string.Equals(identity.User?.Value, expectedSid, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    "This elevated setup was started for a different Windows user profile. " +
                    "Close it and restart WhatBar setup from the original account.",
                    "WhatBar setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new ConsumerSetupForm(
            args.Contains("--migrate", StringComparer.OrdinalIgnoreCase),
            args.Contains("--resume", StringComparer.OrdinalIgnoreCase),
            ValueAfter(args, "--release")));
    }

    private static string? ValueAfter(string[] args, string option)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], option, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }
        return null;
    }
}
