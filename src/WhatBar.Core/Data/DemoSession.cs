using WhatBar.Core.Models;
using WhatBar.Core.Pins;

namespace WhatBar.Core.Data;

/// <summary>
/// One isolated, account-free demonstration session. It owns a deterministic
/// mock source and a temporary pin store only; it never reads the real bridge
/// discovery file, opens a pipe, starts ZapFast, or persists demo state.
/// </summary>
public sealed class DemoSession : IAsyncDisposable
{
    private bool _disposed;

    public DemoSession(string? temporaryRoot = null)
    {
        DataDirectory = Path.Combine(
            temporaryRoot ?? Path.GetTempPath(),
            "WhatBar-Demo",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);

        Source = new MockWhatsAppSummarySource();
        Pins = new PinController(new PinStore(DataDirectory));
        Pins.Update(Source.Current.Account?.AccountId, Source.Current.Chats);
    }

    public MockWhatsAppSummarySource Source { get; }

    public PinController Pins { get; }

    public string DataDirectory { get; }

    public WhatsAppSnapshot Current => Source.Current;

    public void SetScenario(MockScenario scenario)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Source.SetScenario(scenario);
        Pins.Update(Source.Current.Account?.AccountId, Source.Current.Chats);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await Source.DisposeAsync().ConfigureAwait(false);
        try
        {
            if (Directory.Exists(DataDirectory))
            {
                Directory.Delete(DataDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // A demo must never fail its host just because a temporary file is
            // still being released. The directory is under the user's temp
            // folder and contains only synthetic pin data.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
