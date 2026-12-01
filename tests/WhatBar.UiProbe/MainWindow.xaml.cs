using System.Text;
using Microsoft.UI.Xaml;
using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Pins;
using WhatBar.Core.Settings;
using WhatBar.Widget.UI;
using WidBar.SDK;
using Windows.Graphics;

namespace WhatBar.UiProbe;

public sealed partial class MainWindow : Window
{
    internal static readonly string ProbeRoot =
        Environment.GetEnvironmentVariable("WHATBAR_PROBE_ROOT")
        ?? Path.Combine(Path.GetTempPath(), "WhatBarM6BProbe");
    private static readonly string LogPath = Path.Combine(ProbeRoot, "ui-probe.log");

    public MainWindow()
    {
        InitializeComponent();
        Directory.CreateDirectory(ProbeRoot);
        File.AppendAllText(
            LogPath,
            $"started={DateTimeOffset.Now:O}{Environment.NewLine}",
            Encoding.UTF8);
        ProbeLog.Write($"confirm={Csv("WHATBAR_UIPROBE_CONFIRM", "1")} result={Csv("WHATBAR_UIPROBE_RESULT", "partial")}");

        var initialPath = Path.Combine(ProbeRoot, "settings-initial.json");
        var initialJson = File.Exists(initialPath)
            ? File.ReadAllText(initialPath)
            : "{}";
        var source = new ProbeSource();
        var settings = WhatBarSettings.FromJson(initialJson) with
        {
            ConfirmMarkAllRead = Csv("WHATBAR_UIPROBE_CONFIRM", "1") != "0",
        };
        var pins = new PinController(new PinStore(Path.Combine(ProbeRoot, "data")));
        pins.Update("probe-account", SyntheticChats);
        var projected = SummaryPolicy.Project(source.Current, settings);
        var view = new WhatsAppFlyoutView(
            source,
            projected,
            settings,
            Array.Empty<ChatSummary>(),
            pins);
        Host.Children.Add(view);
        SettingsHost.Children.Add(new WhatBarSettingsView(
            settings,
            new ProbeSettingsContext(initialJson),
            pins: pins));
        AppWindow.Move(new PointInt32(0, 0));
        AppWindow.Resize(new SizeInt32(760, 700));
    }

    internal static IReadOnlyList<ChatSummary> SyntheticChats { get; } = new[]
    {
        new ChatSummary(
            "probe:alpha",
            "Synthetic Ada",
            "Synthetic preview only",
            DateTimeOffset.Now,
            3),
        new ChatSummary(
            "probe:bravo",
            "Synthetic Team",
            "Synthetic muted preview",
            DateTimeOffset.Now.AddMinutes(-4),
            1,
            Muted: true),
        new ChatSummary(
            "probe:charlie",
            "Synthetic Ada",
            "Synthetic read duplicate",
            DateTimeOffset.Now.AddMinutes(-8),
            0),
        new ChatSummary(
            "probe:delta",
            "Synthetic Delta",
            "Synthetic group preview",
            DateTimeOffset.Now.AddMinutes(-2),
            2,
            Group: true),
        new ChatSummary(
            "probe:echo",
            "Synthetic Echo",
            "Synthetic archived preview",
            DateTimeOffset.Now.AddMinutes(-12),
            1,
            Archived: true),
        new ChatSummary(
            "probe:locked",
            "Synthetic Locked",
            "Synthetic locked preview",
            DateTimeOffset.Now.AddMinutes(-1),
            4,
            Locked: true),
    };

    internal static string Csv(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : fallback;

    internal static void WriteLog(string line)
    {
        try
        {
            File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8);
        }
        catch (IOException)
        {
        }
    }
}

internal static class ProbeLog
{
    public static void Write(string line) => MainWindow.WriteLog(line);
}

internal sealed class ProbeSource : IWhatsAppSummarySource
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(
        int.TryParse(MainWindow.Csv("WHATBAR_UIPROBE_DELAY_MS", "2500"), out var value)
            ? value
            : 2500);

    private readonly WhatsAppSnapshot _snapshot = new(
        SummarySourceKind.ZapFast,
        WhatsAppAvailability.Connected,
        new AccountSummary("probe-account", "Synthetic account"),
        MainWindow.SyntheticChats,
        DateTimeOffset.Now,
        7);

    public WhatsAppSnapshot Current => _snapshot;

    public bool SupportsMarkAllRead => true;

    public event EventHandler<WhatsAppSnapshot>? SnapshotChanged
    {
        add { }
        remove { }
    }

    public void Start()
    {
    }

    public Task<ChatOpenResult> OpenChatAsync(
        string accountId,
        string chatId,
        long generation,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(ChatOpenResult.Failed("Synthetic UI probe does not open ZapFast."));

    public async Task<MarkAllReadResult> MarkAllReadAsync(
        string accountId,
        long generation,
        CancellationToken cancellationToken = default)
    {
        ProbeLog.Write($"mark_all_read account={accountId} generation={generation}");
        await Task.Delay(Delay, cancellationToken).ConfigureAwait(false);
        return MainWindow.Csv("WHATBAR_UIPROBE_RESULT", "partial") switch
        {
            "completed" => new MarkAllReadResult(MarkAllReadState.Completed, 3, 0, 0, 0, 2),
            "uncertain" => MarkAllReadResult.Uncertain("Synthetic uncertain result."),
            "throw" => throw new InvalidOperationException("Synthetic source exception."),
            _ => new MarkAllReadResult(
                MarkAllReadState.Partial,
                2,
                2,
                1,
                1,
                1,
                "Authorization changed during read"),
        };
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class ProbeSettingsContext : IWidgetSettingsContext
{
    private readonly string _currentPath =
        Path.Combine(MainWindow.ProbeRoot, "settings-current.json");

    public ProbeSettingsContext(string initialJson)
    {
        SettingsJson = initialJson;
    }

    public string InstanceId => "m6b-ui-probe";

    public string SettingsJson { get; private set; }

    public void SaveSettings(string json)
    {
        SettingsJson = json;
        try
        {
            File.WriteAllText(_currentPath, json);
        }
        catch (IOException)
        {
        }
        ProbeLog.Write($"settings={json}");
    }

    public void RequestPreviewRefresh()
    {
    }
}
