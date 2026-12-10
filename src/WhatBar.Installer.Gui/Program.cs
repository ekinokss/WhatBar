namespace WhatBar.Installer.Gui;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new ConsumerSetupForm(
            args.Contains("--migrate", StringComparer.OrdinalIgnoreCase),
            args.Contains("--resume", StringComparer.OrdinalIgnoreCase)));
    }
}
