using WhatBar.Core.Data;
using WhatBar.Core.Models;

namespace WhatBar.BridgeProbe;

/// <summary>
/// Proves the demo session is isolated from the real bridge before the UI is
/// exercised in the disposable VM.
/// </summary>
internal static class DemoProbe
{
    public static async Task<string?> RunAsync(string root)
    {
        var tempRoot = Path.Combine(root, "demo-session");
        var discoveryPath = ZapFastSummarySource.DefaultDiscoveryPath;
        var discoveryExisted = File.Exists(discoveryPath);
        var discoveryBefore = discoveryExisted
            ? await File.ReadAllBytesAsync(discoveryPath).ConfigureAwait(false)
            : null;

        var session = new DemoSession(tempRoot);
        string? error = null;
        try
        {
            if (session.Source is not MockWhatsAppSummarySource)
            {
                error ??= "demo session did not use the mock source";
            }
            if (!session.Current.IsDemo
                || session.Current.Availability != WhatsAppAvailability.Connected)
            {
                error ??= "demo session did not start in a labelled connected demo state";
            }
            if (!Path.GetFullPath(session.DataDirectory).StartsWith(
                    Path.GetFullPath(tempRoot),
                    StringComparison.OrdinalIgnoreCase))
            {
                error ??= "demo data directory escaped the supplied temporary root";
            }
            if (!session.Pins.Pin("demo-account", "demo:maya")
                || !File.Exists(Path.Combine(session.DataDirectory, "pins.json")))
            {
                error ??= "demo pin store did not write only inside the temporary directory";
            }

            session.SetScenario(MockScenario.Reconnecting);
            if (session.Current.Availability != WhatsAppAvailability.Reconnecting
                || !session.Current.IsDemo)
            {
                error ??= "demo scenario transition was not applied to the mock source";
            }

            session.SetScenario(MockScenario.Disconnected);
            if (session.Current.Availability != WhatsAppAvailability.Disconnected
                || session.Current.Chats.Count != 0)
            {
                error ??= "demo disconnected state leaked rows";
            }
        }
        finally
        {
            var dataDirectory = session.DataDirectory;
            await session.DisposeAsync().ConfigureAwait(false);
            if (Directory.Exists(dataDirectory))
            {
                error ??= "demo temporary directory was not removed";
            }
        }

        if (error is not null)
        {
            return error;
        }

        var discoveryAfterExisted = File.Exists(discoveryPath);
        if (discoveryExisted != discoveryAfterExisted)
        {
            return "demo changed the real discovery file presence";
        }
        if (discoveryBefore is not null)
        {
            var discoveryAfter = await File.ReadAllBytesAsync(discoveryPath).ConfigureAwait(false);
            if (!discoveryBefore.AsSpan().SequenceEqual(discoveryAfter))
            {
                return "demo changed the real discovery file contents";
            }
        }

        return null;
    }
}
