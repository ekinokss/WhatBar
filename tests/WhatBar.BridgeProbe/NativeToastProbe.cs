using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.BridgeProbe;

/// <summary>
/// M3E2 deterministic checks for the toast scheduling boundary. The fake sink
/// records exactly what the native presenter would submit; it does not claim
/// that Windows displayed anything.
/// </summary>
internal static class NativeToastProbe
{
    public static async Task<string?> RunAsync()
    {
        var filter = new NotificationFilter(
            ExcludeMuted: true,
            ExcludeArchived: true,
            CustomPinsOverrideFilters: false,
            IsLocalPin: false);
        var settings = MessageNotificationSettings.Default;
        var tracker = new NotificationCandidateTracker();
        var sink = new RecordingSink();
        var presenter = new MessageToastPresenter(sink, "probe-instance", synthetic: true);
        var shownFailures = new List<string>();
        presenter.Failed += (_, reason) => shownFailures.Add(reason);
        var snapshot = Snapshot(1, alphaUnread: 1);

        var first = Event(1, "alpha", "m1");
        var firstEligibility = tracker.Offer(first, snapshot, settings, true, filter);
        if (!firstEligibility.IsCandidate || tracker.Pending.Count != 1)
        {
            return "one eligible event did not become one candidate";
        }

        if (!await presenter.ShowAsync(tracker.Pending[0]).ConfigureAwait(false)
            || sink.Shown.Count != 1)
        {
            return "one candidate did not produce exactly one native toast request";
        }

        var toast = sink.Shown[0];
        if (toast.Tag != MessageToastTags.ChatTag("fixture-account", "alpha")
            || toast.Group != presenter.Group
            || toast.InstanceId != "probe-instance"
            || toast.AccountId != "fixture-account"
            || toast.ChatId != "alpha"
            || !toast.Title.Contains("SYNTHETIC", StringComparison.Ordinal)
            || toast.Body.Contains("preview", StringComparison.OrdinalIgnoreCase)
            || toast.Title.Contains("Alpha", StringComparison.Ordinal))
        {
            return "the native toast identity, grouping or privacy content was wrong";
        }

        if (toast.Silent)
        {
            return "sound-enabled toast was submitted silent";
        }

        var silentSink = new RecordingSink();
        var silentPresenter = new MessageToastPresenter(
            silentSink,
            "probe-silent",
            synthetic: true,
            playSound: false);
        var silentTracker = new NotificationCandidateTracker();
        var silentEvent = Event(1, "alpha", "silent");
        if (!silentTracker.Offer(silentEvent, snapshot, settings, true, filter).IsCandidate
            || !await silentPresenter
                .ShowAsync(silentTracker.Pending[0])
                .ConfigureAwait(false)
            || silentSink.Shown.Count != 1
            || !silentSink.Shown[0].Silent)
        {
            return "sound-disabled toast was not submitted silent";
        }

        await silentPresenter.DisposeAsync().ConfigureAwait(false);

        // Duplicate delivery and a reconnect snapshot must not stack a toast.
        var duplicate = tracker.Offer(first, snapshot, settings, true, filter);
        if (duplicate.Reason != NotificationSuppressionReason.Duplicate
            || tracker.Pending.Count != 1)
        {
            return "a duplicate event was not deduplicated";
        }

        // A newer message updates the same grouped conversation tag.
        var second = Event(2, "alpha", "m2");
        if (!tracker.Offer(second, Snapshot(2, 1), settings, true, filter).IsCandidate
            || !await presenter.ShowAsync(tracker.Pending[0]).ConfigureAwait(false)
            || sink.Shown.Count != 2)
        {
            return "a newer grouped message was not presented";
        }

        if (sink.Shown[1].Tag != sink.Shown[0].Tag)
        {
            return "grouped messages did not reuse the conversation tag";
        }

        // Read state retracts the tracked toast.
        var readSnapshot = Snapshot(3, alphaUnread: 0);
        var retractions = tracker.ObserveSnapshot(readSnapshot, settings, _ => filter);
        if (retractions.Count != 1
            || retractions[0].Reason != NotificationSuppressionReason.ChatRead)
        {
            return "read state did not produce one retraction";
        }

        await presenter.RetractAsync(retractions[0]).ConfigureAwait(false);
        if (!sink.Removed.Contains(
                (MessageToastTags.ChatTag("fixture-account", "alpha"),
                    presenter.Group)))
        {
            return "the read retraction did not remove the grouped toast";
        }

        // An older withdrawal must not remove a newer shown notification.
        var newer = Event(5, "alpha", "m5");
        var newerTracker = new NotificationCandidateTracker();
        if (!newerTracker.Offer(newer, Snapshot(5, 1), settings, true, filter).IsCandidate
            || !await presenter.ShowAsync(newerTracker.Pending[0]).ConfigureAwait(false))
        {
            return "the stale-retraction fixture toast was not shown";
        }

        var removedBefore = sink.Removed.Count;
        await presenter
            .RetractAsync(new NotificationRetraction(
                "fixture-account",
                "alpha",
                "m4",
                4,
                NotificationSuppressionReason.ChatRead))
            .ConfigureAwait(false);
        if (sink.Removed.Count != removedBefore)
        {
            return "an older retraction removed a newer notification";
        }

        // Active-chat, mute and filter gates.
        var notFiltered = NotificationFilter.IncludeAll;
        var active = tracker.Evaluate(
            Event(6, "alpha", "m6", foreground: true, foregroundChat: "alpha"),
            Snapshot(6, 1),
            settings,
            true,
            notFiltered);
        if (active.IsCandidate || active.Reason != NotificationSuppressionReason.ActiveChat)
        {
            return "the actively viewed chat was not suppressed";
        }

        var muted = tracker.Evaluate(
            Event(6, "bravo", "m7"),
            Snapshot(6, 1),
            settings,
            true,
            notFiltered);
        if (muted.IsCandidate || muted.Reason != NotificationSuppressionReason.MutedChat)
        {
            return "a muted chat notified without S-013";
        }

        var mutedByFilter = tracker.Evaluate(
            Event(6, "bravo", "m8"),
            Snapshot(6, 1),
            settings with { NotifyMutedChats = true },
            true,
            filter);
        if (mutedByFilter.IsCandidate
            || mutedByFilter.Reason != NotificationSuppressionReason.ExcludedByFilter)
        {
            return "the mute/archive filter did not exclude a muted chat";
        }

        var archivedByFilter = tracker.Evaluate(
            Event(6, "sierra", "s8"),
            Snapshot(6, 1),
            settings,
            true,
            filter);
        if (archivedByFilter.IsCandidate
            || archivedByFilter.Reason != NotificationSuppressionReason.ExcludedByFilter)
        {
            return "the archive filter did not exclude an archived chat";
        }

        var overrideFilter = filter with
        {
            CustomPinsOverrideFilters = true,
            IsLocalPin = true,
        };
        var archivedPin = tracker.Evaluate(
            Event(6, "sierra", "s9"),
            Snapshot(6, 1),
            settings,
            true,
            overrideFilter);
        if (!archivedPin.IsCandidate)
        {
            return "a custom-pin override did not admit an archived chat";
        }

        var mutedPin = tracker.Evaluate(
            Event(6, "bravo", "m9"),
            Snapshot(6, 1),
            settings with { NotifyMutedChats = true },
            true,
            overrideFilter);
        if (!mutedPin.IsCandidate)
        {
            return "a custom-pin override did not admit a muted chat when S-013 was on";
        }

        var mutedPinStillSilent = tracker.Evaluate(
            Event(6, "bravo", "m10"),
            Snapshot(6, 1),
            settings,
            true,
            overrideFilter);
        if (mutedPinStillSilent.IsCandidate
            || mutedPinStillSilent.Reason != NotificationSuppressionReason.MutedChat)
        {
            return "a custom-pin override bypassed S-013";
        }

        // S-017 is fixed: every event for a chat reuses one pending grouped
        // candidate and one conversation tag.
        var groupedTracker = new NotificationCandidateTracker();
        for (var index = 0; index < 4; index++)
        {
            if (!groupedTracker
                    .Offer(Event(8, "alpha", $"n{index}"), Snapshot(8, 1), settings, true, filter)
                    .IsCandidate)
            {
                return "a grouped test event was not eligible";
            }
        }

        if (groupedTracker.Pending.Count != 1
            || groupedTracker.Pending[0].GroupedByChat is false
            || groupedTracker.Pending[0].Message.MessageId != "n3")
        {
            return "message notifications did not stay grouped by conversation";
        }

        // Toast clicks resolve with the current generation, never a historical one.
        var target = ToastNavigationPolicy.Resolve(
            Snapshot(7, 1),
            "fixture-account",
            "alpha");
        if (target is null
            || target.Generation != 7
            || target.ChatId != "alpha"
            || ToastNavigationPolicy.Resolve(
                Snapshot(7, 1),
                "other-account",
                "alpha") is not null
            || ToastNavigationPolicy.Resolve(
                Snapshot(7, 1),
                "fixture-account",
                "delta") is not null
            || ToastNavigationPolicy.Resolve(
                Snapshot(7, 1) with { Availability = WhatsAppAvailability.Locked },
                "fixture-account",
                "alpha") is not null)
        {
            return "toast activation did not resolve only the current authorized target";
        }

        // A failed sink makes the presenter unavailable and asks the pipeline
        // to relinquish ownership.
        var failingSink = new RecordingSink { ShowAccepted = false };
        var failingPresenter = new MessageToastPresenter(failingSink, "probe-failure");
        var failures = 0;
        failingPresenter.Failed += (_, _) => failures++;
        if (await failingPresenter.ShowAsync(newerTracker.Pending[0]).ConfigureAwait(false)
            || failures != 1
            || failingPresenter.IsReady)
        {
            return "a failed native presenter did not fail closed";
        }

        await presenter.RetractAllAsync().ConfigureAwait(false);
        if (sink.RemovedGroups.Count != 1
            || sink.RemovedGroups[0] != presenter.Group)
        {
            return "retract-all did not clear this instance's native notifications";
        }

        await presenter.DisposeAsync().ConfigureAwait(false);
        await failingPresenter.DisposeAsync().ConfigureAwait(false);
        return await RunLifecycleRegressionsAsync().ConfigureAwait(false);
    }

    private static async Task<string?> RunLifecycleRegressionsAsync()
    {
        // Instance-qualified cleanup: same account/chat/tag, different groups.
        var sharedSink = new RecordingSink();
        await using var instanceA = new MessageToastPresenter(sharedSink, "instance-a");
        await using var instanceB = new MessageToastPresenter(sharedSink, "instance-b");
        var sharedCandidate = Candidate(1, "alpha", "m1");
        if (!await instanceA.ShowAsync(sharedCandidate).ConfigureAwait(false)
            || !await instanceB.ShowAsync(sharedCandidate).ConfigureAwait(false)
            || sharedSink.Shown.Count != 2)
        {
            return "instance notification setup failed";
        }

        if (instanceA.Group == instanceB.Group
            || sharedSink.Shown[0].Group != instanceA.Group
            || sharedSink.Shown[1].Group != instanceB.Group
            || instanceA.Group.Length > 64
            || sharedSink.Shown[0].Tag.Length > 16
            || !sharedSink.Shown[0].Tag.All(char.IsAsciiLetterOrDigit))
        {
            return "instance groups or Windows tag constraints were wrong";
        }

        await instanceA.RetractAllAsync().ConfigureAwait(false);
        if (!sharedSink.RemovedGroups.SequenceEqual(new[] { instanceA.Group })
            || sharedSink.RemovedGroups.Contains(instanceB.Group))
        {
            return "instance A cleanup removed another instance's notifications";
        }

        await instanceB.RetractAllAsync().ConfigureAwait(false);
        if (!sharedSink.RemovedGroups.SequenceEqual(
                new[] { instanceA.Group, instanceB.Group }))
        {
            return "instance B cleanup did not remove its own group";
        }

        // A queued presentation must be invalidated by lock/account retirement.
        var lockSink = new BlockingSink();
        await using var lockPresenter = new MessageToastPresenter(lockSink, "lock-instance");
        var first = Task.Run(() => lockPresenter.ShowAsync(Candidate(2, "alpha", "a1")));
        if (!lockSink.Entered.Wait(TimeSpan.FromSeconds(5)))
        {
            return "the first presentation did not reach the blocking sink";
        }

        var queued = lockPresenter.ShowAsync(Candidate(2, "alpha", "a2"));
        var retire = lockPresenter.RetractAllAsync();
        lockSink.Release.Set();
        var firstOk = await first.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        var queuedOk = await queued.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        await retire.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        if (!firstOk
            || queuedOk
            || !lockSink.RemovedGroups.Contains(lockPresenter.Group)
            || lockSink.Shown.Count != 1)
        {
            return "a queued presentation survived lock/account retirement";
        }

        var staleTicket = lockPresenter.CaptureTicket("fixture-account", "alpha", 2);
        await lockPresenter.RetractAllAsync().ConfigureAwait(false);
        if (await lockPresenter
                .ShowAsync(Candidate(2, "alpha", "a3"), staleTicket)
                .ConfigureAwait(false)
            || !await lockPresenter
                .ShowAsync(Candidate(2, "alpha", "a4"))
                .ConfigureAwait(false))
        {
            return "a ticket captured before retirement was not invalidated";
        }

        // A chat withdrawal invalidates only that chat's queued work.
        var chatSink = new BlockingSink();
        await using var chatPresenter = new MessageToastPresenter(chatSink, "chat-instance");
        var alphaFirst = Task.Run(() => chatPresenter.ShowAsync(Candidate(3, "alpha", "a3")));
        if (!chatSink.Entered.Wait(TimeSpan.FromSeconds(5)))
        {
            return "the per-chat blocker did not start";
        }

        var bravoQueued = chatPresenter.ShowAsync(Candidate(3, "bravo", "b3"));
        var alphaRetract = chatPresenter.RetractAsync(new NotificationRetraction(
            "fixture-account",
            "alpha",
            "a3",
            3,
            NotificationSuppressionReason.ChatRead,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000)));
        chatSink.Release.Set();
        var alphaOk = await alphaFirst.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        var bravoOk = await bravoQueued.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        await alphaRetract.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        if (!alphaOk
            || !bravoOk
            || chatSink.Shown.Count != 2
            || !chatSink.RemovedTags.Contains(
                (MessageToastTags.ChatTag("fixture-account", "alpha"),
                    chatPresenter.Group)))
        {
            return "a per-chat withdrawal invalidated the wrong queued presentation";
        }

        var staleChatTicket = chatPresenter.CaptureTicket("fixture-account", "alpha", 3);
        await chatPresenter.RetractAsync(new NotificationRetraction(
            "fixture-account",
            "alpha",
            "a4",
            3,
            NotificationSuppressionReason.ChatRead,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000))).ConfigureAwait(false);
        if (await chatPresenter
                .ShowAsync(Candidate(3, "alpha", "a4"), staleChatTicket)
                .ConfigureAwait(false))
        {
            return "a ticket captured before a chat withdrawal was not invalidated";
        }

        // Barrier: a stale per-chat withdrawal must not cancel a newer
        // candidate that was already queued behind the in-flight toast.
        var barrierSink = new BlockingSink();
        await using var barrierPresenter = new MessageToastPresenter(
            barrierSink,
            "barrier-instance");
        var barrierOlder = Task.Run(() =>
            barrierPresenter.ShowAsync(Candidate(5, "alpha", "a5")));
        if (!barrierSink.Entered.Wait(TimeSpan.FromSeconds(5)))
        {
            return "the stale-withdrawal barrier did not start";
        }

        var newerQueued = barrierPresenter.ShowAsync(Candidate(6, "alpha", "a6"));
        var staleWithdrawal = barrierPresenter.RetractAsync(new NotificationRetraction(
            "fixture-account",
            "alpha",
            "a5",
            5,
            NotificationSuppressionReason.ChatRead,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000)));
        barrierSink.Release.Set();
        var olderOk = await barrierOlder.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        var newerOk = await newerQueued.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        await staleWithdrawal.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        if (!olderOk
            || !newerOk
            || barrierSink.Shown.Count != 2)
        {
            return "a stale per-chat withdrawal canceled a newer queued candidate";
        }

        // The same barrier must still cancel a candidate that is genuinely
        // older than the withdrawal watermark.
        var staleSink = new BlockingSink();
        await using var stalePresenter = new MessageToastPresenter(
            staleSink,
            "stale-instance");
        var staleAnchor = Task.Run(() =>
            stalePresenter.ShowAsync(Candidate(7, "alpha", "a7")));
        if (!staleSink.Entered.Wait(TimeSpan.FromSeconds(5)))
        {
            return "the stale-candidate barrier did not start";
        }

        var genuinelyStale = stalePresenter.ShowAsync(Candidate(6, "alpha", "a6"));
        var freshWithdrawal = stalePresenter.RetractAsync(new NotificationRetraction(
            "fixture-account",
            "alpha",
            "a7",
            7,
            NotificationSuppressionReason.ChatRead,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000)));
        staleSink.Release.Set();
        var anchorOk = await staleAnchor.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        var staleOk = await genuinelyStale.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        await freshWithdrawal.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        if (!anchorOk
            || staleOk
            || staleSink.Shown.Count != 1)
        {
            return "a genuinely stale queued candidate survived the withdrawal";
        }

        // Same-generation older withdrawal must not remove a newer message.
        var tieSink = new RecordingSink();
        await using var tiePresenter = new MessageToastPresenter(tieSink, "tie-instance");
        if (!await tiePresenter.ShowAsync(Candidate(9, "alpha", "newer")).ConfigureAwait(false))
        {
            return "the newer same-generation toast was not shown";
        }

        await tiePresenter.RetractAsync(new NotificationRetraction(
            "fixture-account",
            "alpha",
            "older",
            9,
            NotificationSuppressionReason.ChatRead,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000))).ConfigureAwait(false);
        if (tieSink.Removed.Count != 0)
        {
            return "an older same-generation withdrawal removed a newer notification";
        }

        return null;
    }

    private static MessageNotificationCandidate Candidate(
        long generation,
        string chat,
        string message,
        bool grouped = true) =>
        new(Event(generation, chat, message), generation, grouped);

    private static IncomingMessageEvent Event(
        long generation,
        string chat,
        string message,
        bool foreground = false,
        string? foregroundChat = null) =>
        new(
            1,
            1,
            generation,
            "fixture-account",
            chat,
            message,
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
            foreground,
            foregroundChat,
            chat == "bravo",
            false,
            chat == "sierra");

    private static WhatsAppSnapshot Snapshot(long generation, int alphaUnread) =>
        new(
            SummarySourceKind.ZapFast,
            WhatsAppAvailability.Connected,
            new AccountSummary("fixture-account", "Synthetic probe"),
            new[]
            {
                new ChatSummary(
                    "alpha",
                    "Alpha",
                    "fixture preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    alphaUnread),
                new ChatSummary(
                    "bravo",
                    "Bravo muted",
                    "fixture preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    2,
                    Muted: true),
                new ChatSummary(
                    "delta",
                    "Delta locked",
                    "fixture preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    3,
                    Locked: true),
                new ChatSummary(
                    "echo",
                    "Echo marked",
                    string.Empty,
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    0,
                    MarkedUnread: true),
                new ChatSummary(
                    "sierra",
                    "Sierra archived",
                    "fixture preview",
                    DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
                    2,
                    Archived: true),
            },
            DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
            generation);

    private sealed class RecordingSink : IMessageToastSink
    {
        public bool IsReady { get; set; } = true;

        public string? UnavailableReason { get; set; }

        public bool ShowAccepted { get; set; } = true;

        public List<MessageToast> Shown { get; } = [];

        public List<(string Tag, string Group)> Removed { get; } = [];

        public List<string> RemovedGroups { get; } = [];

        public bool Show(MessageToast toast)
        {
            if (!ShowAccepted)
            {
                return false;
            }

            Shown.Add(toast);
            return true;
        }

        public Task RemoveAsync(
            string tag,
            string group,
            CancellationToken cancellationToken = default)
        {
            Removed.Add((tag, group));
            return Task.CompletedTask;
        }

        public Task RemoveGroupAsync(
            string group,
            CancellationToken cancellationToken = default)
        {
            RemovedGroups.Add(group);
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingSink : IMessageToastSink
    {
        private bool _blockNext = true;

        public ManualResetEventSlim Entered { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public bool IsReady => true;

        public string? UnavailableReason => null;

        public List<MessageToast> Shown { get; } = [];

        public List<(string Tag, string Group)> RemovedTags { get; } = [];

        public List<string> RemovedGroups { get; } = [];

        public bool Show(MessageToast toast)
        {
            if (_blockNext)
            {
                _blockNext = false;
                Entered.Set();
                Release.Wait();
            }

            Shown.Add(toast);
            return true;
        }

        public Task RemoveAsync(
            string tag,
            string group,
            CancellationToken cancellationToken = default)
        {
            RemovedTags.Add((tag, group));
            return Task.CompletedTask;
        }

        public Task RemoveGroupAsync(
            string group,
            CancellationToken cancellationToken = default)
        {
            RemovedGroups.Add(group);
            return Task.CompletedTask;
        }
    }
}
