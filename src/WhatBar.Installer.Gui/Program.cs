namespace WhatBar.Installer.Gui;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new BackendSetupForm());
    }
}
