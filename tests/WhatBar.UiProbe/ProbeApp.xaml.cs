using Microsoft.UI.Xaml;

namespace WhatBar.UiProbe;

public partial class ProbeApp : Application
{
    private Window? _window;

    public ProbeApp()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
