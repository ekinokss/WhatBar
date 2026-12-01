using WhatBar.Core.Models;

namespace WhatBar.Core.Data;

public enum MockScenario
{
    Unread,
    ZeroUnread,
    Reconnecting,
    Disconnected,
    Locked,
}

/// <summary>
/// Isolated, deterministic demo data. It owns no timer, socket, process or
/// WhatsApp session: switching a scenario only replaces an in-memory snapshot.
/// All names, previews and identifiers are fictional and visibly labelled as
/// simulated in the flyout.
/// </summary>
public sealed class MockWhatsAppSummarySource : IWhatsAppSummarySource
{
    public static readonly IReadOnlyList<string> ScenarioLabels = new[]
    {
        "Unread (demo)",
        "Zero unread",
        "Reconnecting",
        "Disconnected",
        "Locked",
    };

    private WhatsAppSnapshot _current;

    public MockWhatsAppSummarySource()
    {
        _current = Build(MockScenario.Unread);
        Scenario = MockScenario.Unread;
    }

    public WhatsAppSnapshot Current => _current;

    public bool SupportsMarkAllRead => false;

    public MockScenario Scenario { get; private set; }

    public event EventHandler<WhatsAppSnapshot>? SnapshotChanged;

    public void Start()
    {
        // Nothing to connect to. The first snapshot is ready in the constructor.
    }

    public void SetScenario(MockScenario scenario)
    {
        Scenario = scenario;
        _current = Build(scenario);
        SnapshotChanged?.Invoke(this, _current);
    }

    public Task<ChatOpenResult> OpenChatAsync(
        string accountId,
        string chatId,
        long generation,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(ChatOpenResult.Failed("Demo conversations cannot open ZapFast."));

    public Task<MarkAllReadResult> MarkAllReadAsync(
        string accountId,
        long generation,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(MarkAllReadResult.Rejected("Demo data cannot mark chats read."));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static WhatsAppSnapshot Build(MockScenario scenario)
    {
        var now = DateTimeOffset.Now;
        var account = new AccountSummary("demo-account", "Demo account");

        return scenario switch
        {
            MockScenario.Unread => new WhatsAppSnapshot(
                SummarySourceKind.Mock,
                WhatsAppAvailability.Connected,
                account,
                new[]
                {
                    new ChatSummary(
                        "demo:maya",
                        "Maya Chen",
                        "Sent the final revision this morning",
                        now.AddMinutes(-4),
                        2),
                    new ChatSummary(
                        "demo:design-crew",
                        "Design Crew",
                        "Leo: The new icon set is ready for review",
                        now.AddMinutes(-18),
                        5),
                    new ChatSummary(
                        "demo:alex",
                        "Alex Rivera",
                        "Can we move the call to 4?",
                        now.AddMinutes(-42),
                        1),
                    new ChatSummary(
                        "demo:weekend-hike",
                        "Weekend Hike",
                        "Priya: Trailhead at 8, bring water",
                        now.AddHours(-22),
                        3),
                    new ChatSummary(
                        "demo:mum",
                        "Mum",
                        "Call me when you're free",
                        now.AddDays(-1).AddHours(-2),
                        1),
                },
                now),

            MockScenario.ZeroUnread => new WhatsAppSnapshot(
                SummarySourceKind.Mock,
                WhatsAppAvailability.Connected,
                account,
                Array.Empty<ChatSummary>(),
                now),

            MockScenario.Reconnecting => new WhatsAppSnapshot(
                SummarySourceKind.Mock,
                WhatsAppAvailability.Reconnecting,
                null,
                Array.Empty<ChatSummary>(),
                now),

            MockScenario.Disconnected => new WhatsAppSnapshot(
                SummarySourceKind.Mock,
                WhatsAppAvailability.Disconnected,
                null,
                Array.Empty<ChatSummary>(),
                now),

            MockScenario.Locked => new WhatsAppSnapshot(
                SummarySourceKind.Mock,
                WhatsAppAvailability.Locked,
                null,
                Array.Empty<ChatSummary>(),
                now),

            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
    }
}
