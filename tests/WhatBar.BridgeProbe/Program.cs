using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Pins;
using WhatBar.Core.Settings;

namespace WhatBar.BridgeProbe;

/// <summary>
/// Deterministic local bridge harness. `selftest` exercises the real
/// ZapFastSummarySource against a fixture named pipe (delivery, policy,
/// privacy, navigation and reconnection). `serve` advertises a fixture on the
/// real WhatBar discovery path so the widget UI can be checked without ZapFast.
/// `observe` and `navigate` check a separately running Rust fixture.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var mode = args.FirstOrDefault()?.ToLowerInvariant() ?? "selftest";
        return mode switch
        {
            "selftest" => await SelfTest.RunAsync().ConfigureAwait(false),
            "serve" => await ServeAsync(args).ConfigureAwait(false),
            "observe" => await ObserveAsync(args).ConfigureAwait(false),
            "navigate" => await NavigateAsync(args).ConfigureAwait(false),
            "hostprobe" => await HostProbe.RunAsync(args).ConfigureAwait(false),
            "callserve" => await CallServe.RunAsync(args).ConfigureAwait(false),
            "diagnostics" => await DiagnosticsProbe.RunAsync().ConfigureAwait(false),
            _ => Fail($"unknown mode: {mode}"),
        };
    }

    private static async Task<int> ObserveAsync(string[] args)
    {
        var path = ZapFastSummarySource.DefaultDiscoveryPath;
        var seconds = 15;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--path" && index + 1 < args.Length)
            {
                path = args[index + 1];
            }
            else if (args[index] == "--seconds"
                     && index + 1 < args.Length
                     && int.TryParse(args[index + 1], out var parsed))
            {
                seconds = parsed;
            }
        }

        await using var source = new ZapFastSummarySource(path, TimeSpan.FromMilliseconds(200));
        source.Start();
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        WhatsAppSnapshot? first = null;
        WhatsAppSnapshot? updated = null;
        while (DateTime.UtcNow < deadline)
        {
            var current = source.Current;
            if (first is null
                && current is { Availability: WhatsAppAvailability.Connected, Chats.Count: > 0 })
            {
                first = current;
                Console.WriteLine($"first: account={current.Account?.DisplayName} chats={current.Chats.Count} unread={current.UnreadConversationCount}");
                foreach (var chat in current.Chats)
                {
                    Console.WriteLine($"  {chat.DisplayName}: {chat.UnreadCount} | {chat.Preview}");
                }
            }

            if (first is not null
                && current is { Availability: WhatsAppAvailability.Connected }
                && (current.Generation > first.Generation || current.Generation >= 2))
            {
                updated = current;
                break;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        if (first is null)
        {
            return Fail("no connected snapshot from the Rust bridge fixture");
        }

        if (updated is null)
        {
            return Fail("no update from the Rust bridge fixture");
        }

        Console.WriteLine($"updated: generation={updated.Generation} alpha-unread={updated.Chats[0].UnreadCount}");
        Console.WriteLine("PASS: Rust bridge -> WhatBar summary source");
        return 0;
    }

    private static async Task<int> NavigateAsync(string[] args)
    {
        var path = ZapFastSummarySource.DefaultDiscoveryPath;
        var seconds = 10;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--path" && index + 1 < args.Length)
            {
                path = args[index + 1];
            }
            else if (args[index] == "--seconds"
                     && index + 1 < args.Length
                     && int.TryParse(args[index + 1], out var parsed))
            {
                seconds = parsed;
            }
        }

        await using var source = new ZapFastSummarySource(path, TimeSpan.FromMilliseconds(200));
        source.Start();
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        WhatsAppSnapshot? snapshot = null;
        while (DateTime.UtcNow < deadline)
        {
            if (source.Current is
                {
                    Availability: WhatsAppAvailability.Connected,
                    Account: not null,
                    Chats: var chats,
                } current
                && chats.Any(chat => chat.ChatId == "fixture:alpha"))
            {
                snapshot = current;
                break;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        if (snapshot?.Account is null)
        {
            return Fail("no connected Rust fixture snapshot");
        }

        var opened = await source
            .OpenChatAsync(snapshot.Account.AccountId, "fixture:alpha", snapshot.Generation)
            .ConfigureAwait(false);
        if (!opened.Success)
        {
            return Fail($"Rust fixture navigation failed: {opened.Error}");
        }

        var rejected = await source
            .OpenChatAsync(snapshot.Account.AccountId, "fixture:bravo", snapshot.Generation)
            .ConfigureAwait(false);
        if (rejected.Success || string.IsNullOrWhiteSpace(rejected.Error))
        {
            return Fail("Rust fixture did not reject a non-allowlisted conversation explicitly");
        }

        Console.WriteLine("PASS: WhatBar navigation request -> Rust fixture exact-chat result");
        Console.WriteLine("PASS: Rust fixture rejection reached WhatBar with an explicit error");
        return 0;
    }

    private static async Task<int> ServeAsync(string[] args)
    {
        var seconds = 0;
        var accountB = false;
        var sortDemo = false;
        var rotate = false;
        var allRead = false;
        var groupSender = false;
        var firstUpdate = 40;
        var nextUpdate = 20;
        var burstCount = 0;
        var burstIntervalMs = 100;
        string? logPath = null;
        string? clientLogPath = null;
        string? navigationError = null;
        var path = ZapFastSummarySource.DefaultDiscoveryPath;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--seconds"
                && index + 1 < args.Length
                && int.TryParse(args[index + 1], out var parsed))
            {
                seconds = parsed;
            }
            else if (args[index] == "--path" && index + 1 < args.Length)
            {
                path = args[index + 1];
            }
            else if (args[index] == "--account-b")
            {
                accountB = true;
            }
            else if (args[index] == "--sort-demo")
            {
                sortDemo = true;
            }
            else if (args[index] == "--rotate")
            {
                rotate = true;
            }
            else if (args[index] == "--all-read")
            {
                allRead = true;
            }
            else if (args[index] == "--group-sender")
            {
                groupSender = true;
            }
            else if (args[index] == "--log" && index + 1 < args.Length)
            {
                logPath = args[++index];
            }
            else if (args[index] == "--client-log" && index + 1 < args.Length)
            {
                clientLogPath = args[++index];
            }
            else if (args[index] == "--navigation-error" && index + 1 < args.Length)
            {
                navigationError = args[++index];
            }
            else if (args[index] == "--burst-count"
                && index + 1 < args.Length
                && int.TryParse(args[index + 1], out var burst))
            {
                burstCount = Math.Max(0, burst);
                index++;
            }
            else if (args[index] == "--burst-interval-ms"
                && index + 1 < args.Length
                && int.TryParse(args[index + 1], out var interval))
            {
                burstIntervalMs = Math.Max(1, interval);
                index++;
            }
            else if (args[index] == "--first-update"
                && index + 1 < args.Length
                && int.TryParse(args[index + 1], out var first))
            {
                firstUpdate = first;
            }
            else if (args[index] == "--next-update"
                && index + 1 < args.Length
                && int.TryParse(args[index + 1], out var next))
            {
                nextUpdate = next;
            }
        }

        await using var server = new FixtureServer(path);
        server.NavigationError = navigationError;
        server.ClientLogPath = clientLogPath;
        server.Publish(groupSender
            ? Fixtures.GroupSender(1)
            : allRead
                ? Fixtures.AllRead(1)
                : sortDemo
                    ? Fixtures.SortDemo(1)
                    : accountB ? Fixtures.SecondAccount(1) : Fixtures.Unread(1));
        Console.WriteLine($"serving on {path}");
        Console.WriteLine($"pipe={server.PipeName}");

        using var logStop = new CancellationTokenSource();
        var logTask = logPath is null
            ? null
            : LogNavigationsAsync(server, logPath, logStop.Token);
        try
        {
            if (rotate && sortDemo)
            {
                await Task.Delay(TimeSpan.FromSeconds(firstUpdate)).ConfigureAwait(false);
                server.Publish(Fixtures.SortDemoUpdated(2));
                await Task.Delay(TimeSpan.FromSeconds(nextUpdate)).ConfigureAwait(false);
                server.Publish(Fixtures.SortDemoTrimmed(3));
            }

            if (burstCount > 0)
            {
                Console.WriteLine($"burst={burstCount} interval={burstIntervalMs}ms");
                for (var index = 1; index <= burstCount; index++)
                {
                    await Task.Delay(burstIntervalMs).ConfigureAwait(false);
                    server.Publish(sortDemo
                        ? Fixtures.SortDemo(1 + index)
                        : Fixtures.Unread(1 + index));
                }

                Console.WriteLine("burst complete");
            }

            if (seconds > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds)).ConfigureAwait(false);
                return 0;
            }

            Console.WriteLine("press Enter to stop");
            Console.ReadLine();
            return 0;
        }
        finally
        {
            logStop.Cancel();
            if (logTask is not null)
            {
                await logTask.ConfigureAwait(false);
            }
        }
    }

    private static async Task LogNavigationsAsync(
        FixtureServer server,
        string path,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var seen = 0;
        var seenReads = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var records = server.NavigationRequests;
            for (; seen < records.Count; seen++)
            {
                await File.AppendAllTextAsync(
                    path,
                    JsonSerializer.Serialize(records.ElementAt(seen)) + "\n",
                    cancellationToken).ConfigureAwait(false);
            }

            var reads = server.ReadAllRequests;
            for (; seenReads < reads.Count; seenReads++)
            {
                await File.AppendAllTextAsync(
                    path,
                    "read_all " + JsonSerializer.Serialize(reads.ElementAt(seenReads)) + "\n",
                    cancellationToken).ConfigureAwait(false);
            }

            try
            {
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    internal static int Fail(string message)
    {
        Console.Error.WriteLine($"FAIL: {message}");
        return 1;
    }
}

internal static class SelfTest
{
    public static async Task<int> RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), $"whatbar-bridge-probe-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var discovery = Path.Combine(root, "bridge.json");
        var source = new ZapFastSummarySource(discovery, TimeSpan.FromMilliseconds(250));
        var states = new ConcurrentQueue<WhatsAppSnapshot>();
        source.SnapshotChanged += (_, snapshot) => states.Enqueue(snapshot);
        source.Start();

        try
        {
            await using var server = new FixtureServer(discovery);
            server.Publish(Fixtures.Unread(1));
            var connectedOk = await WaitForAsync(
                () => source.Current is { Availability: WhatsAppAvailability.Connected, Chats.Count: > 0 },
                "the first connected snapshot").ConfigureAwait(false);
            if (!connectedOk)
            {
                return Program.Fail("initial snapshot did not arrive");
            }

            var connected = source.Current;
            var projected = SummaryPolicy.Project(connected, WhatBarSettings.Default);
            var rows = projected.Chats;
            if (rows.Count != 3
                || rows[0].ChatId != "alpha"
                || rows[1].ChatId != "foxtrot"
                || rows[2].ChatId != "echo")
            {
                return Program.Fail($"unexpected eligible order: {string.Join(",", rows.Select(row => row.ChatId))}");
            }

            if (SummaryPolicy.CountUnread(rows, BadgeUnit.Conversations) != 3
                || projected.HiddenUnreadConversationCount != 2)
            {
                return Program.Fail("default filters or hidden-unread count were wrong");
            }

            // Relaxing both filters includes muted and archived rows but still
            // never a locked one. Message mode sums the included unread counts.
            var relaxedSettings = WhatBarSettings.Default with
            {
                ExcludeMuted = false,
                ExcludeArchived = false,
                BadgeUnit = BadgeUnit.Messages,
            };
            var relaxed = SummaryPolicy.Project(connected, relaxedSettings);
            var relaxedIds = string.Join(",", relaxed.Chats.Select(chat => chat.ChatId));
            if (relaxedIds != "alpha,bravo,charlie,foxtrot,echo"
                || relaxed.Chats.Any(chat => chat.Locked)
                || SummaryPolicy.CountUnread(relaxed.Chats, BadgeUnit.Conversations) != 5
                || SummaryPolicy.CountUnread(relaxed.Chats, BadgeUnit.Messages) != 12
                || relaxed.HiddenUnreadConversationCount != 0)
            {
                return Program.Fail($"settings-aware filters or badge totals were wrong: {relaxedIds}");
            }

            var savedSettings = new WhatBarSettings
            {
                ExcludeMuted = false,
                ExcludeArchived = false,
                CustomPinsOverrideFilters = true,
                BadgeUnit = BadgeUnit.Messages,
                RowDensity = RowDensity.Comfortable,
                ShowMessagePreviews = false,
                ShowGroupMessageSender = false,
                PreviewLines = 2,
                ShowAvatars = false,
                ShowTimestamps = false,
                TimestampFormat = TimestampFormat.Absolute,
                ShowPerChatUnreadCounts = false,
                EnableWindowsMessageNotifications = false,
                NotifyForMutedChats = true,
                PlayNotificationSounds = false,
                EnableDiagnosticLogging = true,
                ShowIncomingCallAlerts = false,
                ShowCallerDetails = false,
                ConfirmMarkAllRead = false,
            };
            if (WhatBarSettings.FromJson(savedSettings.ToJson()) != savedSettings
                || WhatBarSettings.FromJson("{}") != WhatBarSettings.Default
                || WhatBarSettings.FromJson("not json") != WhatBarSettings.Default
                || WhatBarSettings.FromJson("{\"previewLines\":9}").PreviewLines != 1
                || WhatBarSettings.FromJson(
                    "{\"groupNotificationsByConversation\":false}") != WhatBarSettings.Default
                || !WhatBarSettings.Default.EnableWindowsMessageNotifications
                || WhatBarSettings.Default.NotifyForMutedChats
                || !WhatBarSettings.Default.ShowGroupMessageSender
                || !WhatBarSettings.Default.PlayNotificationSounds
                || !WhatBarSettings.Default.ConfirmMarkAllRead
                || WhatBarSettings.Default.EnableDiagnosticLogging
                || WhatBarSettings.Default.TimestampFormat != TimestampFormat.Adaptive
                || !WhatBarSettings.Default.ShowIncomingCallAlerts
                || !WhatBarSettings.Default.ShowCallerDetails)
            {
                return Program.Fail("settings JSON did not round-trip or default safely");
            }

            if (WhitelistProbe.Run() is { } whitelistError)
            {
                return Program.Fail(whitelistError);
            }

            Console.WriteLine(
                "PASS: chat whitelist filtering, account scoping, persistence and privacy exclusions");

            var stampNow = DateTimeOffset.Now;
            var groupChat = new ChatSummary(
                "group-fixture",
                "Group fixture",
                "Hello",
                stampNow,
                1,
                Group: true,
                SenderName: "Alice");
            if (ChatPreviewPolicy.Format(groupChat, WhatBarSettings.Default) != "Alice: Hello"
                || ChatPreviewPolicy.Format(
                    groupChat,
                    WhatBarSettings.Default with { ShowGroupMessageSender = false }) != "Hello"
                || ChatPreviewPolicy.Format(
                    groupChat,
                    WhatBarSettings.Default with { ShowMessagePreviews = false }) != string.Empty
                || ChatPreviewPolicy.Format(
                    groupChat with { SenderName = null },
                    WhatBarSettings.Default) != "Hello"
                || ChatPreviewPolicy.Format(
                    groupChat with { Group = false },
                    WhatBarSettings.Default) != "Hello")
            {
                return Program.Fail("group sender preview policy did not follow S-035");
            }

            var fiveMinutes = stampNow.AddMinutes(-5);
            var absoluteExpected = fiveMinutes.ToLocalTime().Date == stampNow.ToLocalTime().Date
                ? fiveMinutes.ToLocalTime().ToString("t")
                : fiveMinutes.ToLocalTime().ToString("g");
            if (TimestampPolicy.Format(fiveMinutes, TimestampFormat.Adaptive, stampNow) != "5m"
                || TimestampPolicy.Format(stampNow.AddSeconds(-10), TimestampFormat.Adaptive, stampNow) != "Now"
                || TimestampPolicy.Format(fiveMinutes, TimestampFormat.Absolute, stampNow)
                    != absoluteExpected
                || WhatBarSettings.FromJson("{\"timestampFormat\":9}").TimestampFormat
                    != TimestampFormat.Adaptive)
            {
                return Program.Fail("timestamp format did not follow S-036 or normalize safely");
            }

            // Pin storage is separate from the host's Save/Cancel settings
            // draft. Verify ordered, account-scoped persistence and isolation.
            var pinDirectory = Path.Combine(root, "pins");
            var pins = new PinStore(pinDirectory);
            pins.Pin("fixture-account", "alpha");
            pins.Pin("fixture-account", "bravo");
            pins.Pin("fixture-account-b", "b:one");

            var reloaded = new PinStore(pinDirectory);
            if (!reloaded.ForAccount("fixture-account")
                    .SequenceEqual(new[] { "alpha", "bravo" })
                || !reloaded.ForAccount("fixture-account-b")
                    .SequenceEqual(new[] { "b:one" }))
            {
                return Program.Fail("pin storage was not ordered or account-isolated");
            }

            reloaded.Move("fixture-account", "bravo", -1);
            var moved = new PinStore(pinDirectory);
            if (!moved.ForAccount("fixture-account")
                    .SequenceEqual(new[] { "bravo", "alpha" })
                || moved.ForAccount("fixture-account-b").Count != 1)
            {
                return Program.Fail("pin order did not survive reload or leaked across accounts");
            }

            moved.Unpin("fixture-account", "alpha");
            var afterUnpin = new PinStore(pinDirectory);
            if (afterUnpin.IsPinned("fixture-account", "alpha")
                || !afterUnpin.ForAccount("fixture-account")
                    .SequenceEqual(new[] { "bravo" }))
            {
                return Program.Fail("pin removal did not survive reload");
            }

            var readPinned = new PinStore(pinDirectory);
            readPinned.Pin("fixture-account", "golf");
            if (!new PinStore(pinDirectory).IsPinned("fixture-account", "golf"))
            {
                return Program.Fail("a read conversation's pin membership was not retained");
            }

            var controller = new PinController(readPinned);
            controller.Update("fixture-account", connected.Chats);
            if (controller.AuthorizedChats.All(chat => chat.ChatId != "golf")
                || controller.AuthorizedChats.Any(chat => chat.Locked || chat.ChatId == "delta")
                || !controller.IsPinned("golf"))
            {
                return Program.Fail("pin picker metadata was not authorized and read-safe");
            }

            var orderedByPins = SummaryPolicy.Project(
                connected,
                WhatBarSettings.Default,
                new[] { "foxtrot", "alpha" });
            if (!orderedByPins.Chats.Select(chat => chat.ChatId)
                .SequenceEqual(new[] { "foxtrot", "alpha", "echo" }))
            {
                return Program.Fail("WhatBar pins did not take precedence in manual order");
            }

            var overrideSettings = WhatBarSettings.Default with
            {
                CustomPinsOverrideFilters = true,
            };
            var overridden = SummaryPolicy.Project(
                connected,
                overrideSettings,
                new[] { "bravo", "charlie", "delta", "golf" });
            if (!overridden.Chats.Select(chat => chat.ChatId)
                    .SequenceEqual(new[] { "bravo", "charlie", "alpha", "foxtrot", "echo" })
                || overridden.Chats.Any(chat => chat.ChatId is "delta" or "golf")
                || SummaryPolicy.CountUnread(overridden.Chats, BadgeUnit.Conversations) != 5
                || SummaryPolicy.CountUnread(overridden.Chats, BadgeUnit.Messages) != 12
                || overridden.HiddenUnreadConversationCount != 0)
            {
                return Program.Fail("custom-pin override did not remain filter- and lock-safe");
            }

            var notOverridden = SummaryPolicy.Project(
                connected,
                WhatBarSettings.Default,
                new[] { "bravo", "charlie" });
            if (notOverridden.Chats.Any(chat => chat.ChatId is "bravo" or "charlie")
                || notOverridden.HiddenUnreadConversationCount != 2)
            {
                return Program.Fail("pins bypassed mute/archive filtering while override was off");
            }

            // --- M3C: read shortcuts, section state, write failures and
            // account transitions --------------------------------------------
            var shortcutSettings = WhatBarSettings.Default with
            {
                KeepPinnedChatsVisibleWhenRead = true,
            };
            var shortcutPins = new[] { "golf", "alpha", "delta", "golf", "missing" };
            var shortcuts = SummaryPolicy.ReadShortcuts(connected, shortcutSettings, shortcutPins);
            if (!shortcuts.Select(chat => chat.ChatId).SequenceEqual(new[] { "golf" })
                || shortcuts.Any(chat => chat.Locked
                    || chat.UnreadCount > 0
                    || chat.MarkedUnread
                    || chat.Preview.Length > 0
                    || chat.SenderName is not null))
            {
                return Program.Fail("read shortcuts were not limited to eligible, authorized, fully read pins");
            }

            if (SummaryPolicy.ReadShortcuts(connected, WhatBarSettings.Default, shortcutPins).Count != 0
                || SummaryPolicy.ReadShortcuts(connected, shortcutSettings, null).Count != 0
                || SummaryPolicy.ReadShortcuts(
                    connected,
                    shortcutSettings,
                    Array.Empty<string>()).Count != 0)
            {
                return Program.Fail("read shortcuts appeared while their setting was off or no pins existed");
            }

            var projectedShortcuts = SummaryPolicy.Project(connected, shortcutSettings, shortcutPins);
            var projectedWithoutPins = SummaryPolicy.Project(connected, shortcutSettings);
            if (!projectedShortcuts.Chats.Select(chat => chat.ChatId)
                    .SequenceEqual(projectedWithoutPins.Chats.Select(chat => chat.ChatId))
                || projectedShortcuts.Chats.Any(chat => chat.ChatId == "golf")
                || SummaryPolicy.CountUnread(projectedShortcuts.Chats, BadgeUnit.Conversations) != 3
                || SummaryPolicy.CountUnread(projectedShortcuts.Chats, BadgeUnit.Messages) != 3
                || projectedShortcuts.UnreadConversationCount != 3
                || projectedShortcuts.HiddenUnreadConversationCount != 2)
            {
                return Program.Fail("read shortcuts changed unread rows, badge totals or hidden counts");
            }

            var m3cNow = DateTimeOffset.Now;
            // M6A-R2: community groups stay individual rows, and the aggregate
            // is the sum of each group's own unread count.
            var communitySnapshot = new WhatsAppSnapshot(
                SummarySourceKind.ZapFast,
                WhatsAppAvailability.Connected,
                new AccountSummary("fixture-account", "Test Account"),
                new[]
                {
                    new ChatSummary(
                        "120363200000000001@g.us",
                        "Community announcements",
                        "announcement",
                        m3cNow,
                        2,
                        Group: true),
                    new ChatSummary(
                        "120363200000000001-0000000001@g.us",
                        "Community general",
                        "general",
                        m3cNow,
                        3,
                        Muted: true,
                        Group: true),
                    new ChatSummary(
                        "120363200000000001-0000000002@g.us",
                        "Community archive",
                        "archive",
                        m3cNow,
                        1,
                        Archived: true,
                        Group: true),
                    new ChatSummary(
                        "120363200000000001-0000000003@g.us",
                        "Community read",
                        "read",
                        m3cNow,
                        0,
                        Group: true),
                },
                m3cNow,
                8);
            var communitySettings = WhatBarSettings.Default with
            {
                ExcludeMuted = false,
                ExcludeArchived = false,
            };
            var projectedCommunity = SummaryPolicy.Project(communitySnapshot, communitySettings);
            if (projectedCommunity.Chats.Count != 3
                || projectedCommunity.Chats.Any(chat => !chat.Group)
                || !new[]
                {
                    "120363200000000001@g.us",
                    "120363200000000001-0000000001@g.us",
                    "120363200000000001-0000000002@g.us",
                }.All(id => projectedCommunity.Chats.Any(chat => chat.ChatId == id))
                || SummaryPolicy.CountUnread(
                    projectedCommunity.Chats,
                    BadgeUnit.Conversations) != 3
                || SummaryPolicy.CountUnread(
                    projectedCommunity.Chats,
                    BadgeUnit.Messages) != 6
                || projectedCommunity.UnreadConversationCount != 3
                || projectedCommunity.HiddenUnreadConversationCount != 0)
            {
                return Program.Fail(
                    "community group unread rows or their aggregate were not counted individually");
            }

            var readSnapshot = new WhatsAppSnapshot(
                SummarySourceKind.ZapFast,
                WhatsAppAvailability.Connected,
                new AccountSummary("fixture-account", "Test Account"),
                new[]
                {
                    new ChatSummary("read-normal", "Read normal", "read preview", m3cNow, 0),
                    new ChatSummary("read-muted", "Read muted", "read preview", m3cNow, 0, Muted: true),
                    new ChatSummary("read-archived", "Read archived", "read preview", m3cNow, 0, Archived: true),
                    new ChatSummary(
                        "read-muted-archived",
                        "Read muted archived",
                        "read preview",
                        m3cNow,
                        0,
                        Muted: true,
                        Archived: true),
                    new ChatSummary("read-locked", "Read locked", "read preview", m3cNow, 0, Locked: true),
                    new ChatSummary("unread-normal", "Unread normal", "unread preview", m3cNow, 4),
                    new ChatSummary(
                        "marked-normal",
                        "Marked normal",
                        string.Empty,
                        m3cNow,
                        0,
                        MarkedUnread: true),
                },
                m3cNow,
                7);
            var readPins = new[]
            {
                "read-normal", "read-muted", "read-archived", "read-muted-archived",
                "read-locked", "unread-normal", "marked-normal", "read-absent",
            };

            if (!SummaryPolicy.ReadShortcuts(readSnapshot, shortcutSettings, readPins)
                    .Select(chat => chat.ChatId)
                    .SequenceEqual(new[] { "read-normal" }))
            {
                return Program.Fail("read shortcuts ignored the mute/archive filters or exposed a locked chat");
            }

            var overrideReadShortcuts = SummaryPolicy.ReadShortcuts(
                readSnapshot,
                shortcutSettings with { CustomPinsOverrideFilters = true },
                readPins);
            if (!overrideReadShortcuts.Select(chat => chat.ChatId).SequenceEqual(
                    new[] { "read-normal", "read-muted", "read-archived", "read-muted-archived" })
                || overrideReadShortcuts.Any(chat => chat.Locked))
            {
                return Program.Fail("the pin override did not admit read muted/archived pins safely");
            }

            // Manual local order is the shortcut order, never sort order.
            var reorderedShortcuts = SummaryPolicy.ReadShortcuts(
                readSnapshot,
                shortcutSettings with { CustomPinsOverrideFilters = true },
                new[] { "read-archived", "read-normal", "read-muted" });
            if (!reorderedShortcuts.Select(chat => chat.ChatId)
                .SequenceEqual(new[] { "read-archived", "read-normal", "read-muted" }))
            {
                return Program.Fail("read shortcuts did not preserve manual pin order");
            }

            // A non-connected, missing-account or demo snapshot exposes none.
            if (SummaryPolicy.ReadShortcuts(
                    readSnapshot with
                    {
                        Availability = WhatsAppAvailability.Locked,
                        Account = null,
                        Chats = Array.Empty<ChatSummary>(),
                    },
                    shortcutSettings,
                    readPins).Count != 0
                || SummaryPolicy.ReadShortcuts(
                    readSnapshot with
                    {
                        Availability = WhatsAppAvailability.Disconnected,
                        Account = null,
                        Chats = Array.Empty<ChatSummary>(),
                    },
                    shortcutSettings,
                    readPins).Count != 0
                || SummaryPolicy.ReadShortcuts(
                    readSnapshot with { Source = SummarySourceKind.Mock },
                    shortcutSettings,
                    readPins).Count != 0)
            {
                return Program.Fail("read shortcuts survived a locked, disconnected or demo state");
            }

            // The section starts expanded and keeps its last state in the same
            // minimal pin file. A pre-M3C file still opens expanded.
            var shortcutsDirectory = Path.Combine(root, "shortcut-section");
            var shortcutStore = new PinStore(shortcutsDirectory);
            if (!shortcutStore.ShortcutsExpanded)
            {
                return Program.Fail("the Pinned shortcuts section was not initially expanded");
            }

            if (!shortcutStore.SetShortcutsExpanded(false)
                || new PinStore(shortcutsDirectory).ShortcutsExpanded)
            {
                return Program.Fail("the collapsed Pinned shortcuts state did not persist");
            }

            if (!shortcutStore.SetShortcutsExpanded(true)
                || !new PinStore(shortcutsDirectory).ShortcutsExpanded)
            {
                return Program.Fail("the expanded Pinned shortcuts state did not persist");
            }

            var legacyPinsDirectory = Path.Combine(root, "legacy-pins");
            Directory.CreateDirectory(legacyPinsDirectory);
            File.WriteAllText(
                Path.Combine(legacyPinsDirectory, "pins.json"),
                "{\"schema\":1,\"accounts\":{\"fixture-account\":[\"alpha\"]}}");
            var legacyStore = new PinStore(legacyPinsDirectory);
            if (!legacyStore.ShortcutsExpanded
                || !legacyStore.IsPinned("fixture-account", "alpha"))
            {
                return Program.Fail("a pre-M3C pin file did not open expanded with its pins");
            }

            // The controller reports one change per real transition and none
            // for an unchanged value, so the flyout re-renders once.
            var expansionEvents = 0;
            var expansionController = new PinController(
                new PinStore(Path.Combine(root, "expansion-controller")));
            expansionController.Changed += (_, _) => expansionEvents++;
            if (!expansionController.SetShortcutsExpanded(false)
                || expansionController.ShortcutsExpanded
                || expansionEvents != 1
                || !expansionController.SetShortcutsExpanded(false)
                || expansionEvents != 1
                || !expansionController.SetShortcutsExpanded(true)
                || !expansionController.ShortcutsExpanded
                || expansionEvents != 2)
            {
                return Program.Fail("the controller did not report one section-state change per transition");
            }

            // A failed atomic write must report failure and roll the in-memory
            // mutation back; the last successful state stays on disk.
            var failingDirectory = Path.Combine(root, "failing-pins");
            var failingStore = new PinStore(failingDirectory);
            if (!failingStore.Pin("fixture-account", "alpha")
                || !failingStore.Pin("fixture-account", "bravo"))
            {
                return Program.Fail("the baseline pins could not be written");
            }

            var blockedTemporary = Path.Combine(failingDirectory, "pins.json.tmp");
            Directory.CreateDirectory(blockedTemporary);
            if (failingStore.Pin("fixture-account", "charlie")
                || failingStore.IsPinned("fixture-account", "charlie")
                || !failingStore.ForAccount("fixture-account")
                    .SequenceEqual(new[] { "alpha", "bravo" }))
            {
                return Program.Fail("a failed pin write reported success or retained the new pin");
            }

            if (failingStore.Unpin("fixture-account", "alpha")
                || !failingStore.IsPinned("fixture-account", "alpha"))
            {
                return Program.Fail("a failed unpin write reported success or lost the pin");
            }

            if (failingStore.Move("fixture-account", "bravo", -1)
                || !failingStore.ForAccount("fixture-account")
                    .SequenceEqual(new[] { "alpha", "bravo" }))
            {
                return Program.Fail("a failed pin move reported success or changed the order");
            }

            if (failingStore.SetShortcutsExpanded(false)
                || !failingStore.ShortcutsExpanded)
            {
                return Program.Fail("a failed section-state write was reported as saved");
            }

            var failingController = new PinController(failingStore);
            failingController.Update("fixture-account", readSnapshot.Chats);
            var failedEvents = 0;
            failingController.Changed += (_, _) => failedEvents++;
            if (failingController.Pin("fixture-account", "delta")
                || failedEvents != 0)
            {
                return Program.Fail("a failed pin-store write was reported as a successful change");
            }

            var afterFailure = new PinStore(failingDirectory);
            if (!afterFailure.ForAccount("fixture-account")
                    .SequenceEqual(new[] { "alpha", "bravo" })
                || !afterFailure.ShortcutsExpanded)
            {
                return Program.Fail("a failed write changed the persisted pin file");
            }

            Directory.Delete(blockedTemporary);
            if (!failingStore.Pin("fixture-account", "charlie")
                || !new PinStore(failingDirectory).IsPinned("fixture-account", "charlie"))
            {
                return Program.Fail("pin writes did not recover after the write failure");
            }

            // A data directory that cannot be created is a reported failure,
            // never an in-memory pin that claims to be saved.
            var unusablePath = Path.Combine(root, "unusable-pins");
            File.WriteAllText(unusablePath, "not a directory");
            var unusableStore = new PinStore(unusablePath);
            if (unusableStore.Pin("fixture-account", "alpha")
                || unusableStore.IsPinned("fixture-account", "alpha"))
            {
                return Program.Fail("a pin store with no usable directory reported a saved pin");
            }

            // A failing atomic move is also a reported failure with no temp
            // file left behind.
            var moveFailureDirectory = Path.Combine(root, "move-failure-pins");
            Directory.CreateDirectory(moveFailureDirectory);
            Directory.CreateDirectory(Path.Combine(moveFailureDirectory, "pins.json"));
            var moveFailureStore = new PinStore(moveFailureDirectory);
            if (moveFailureStore.Pin("fixture-account", "alpha")
                || moveFailureStore.IsPinned("fixture-account", "alpha")
                || File.Exists(Path.Combine(moveFailureDirectory, "pins.json.tmp")))
            {
                return Program.Fail("a failed atomic move reported success, retained the pin or left a temp file");
            }

            // A control rendered for one account cannot mutate another, and a
            // lock retires every control while keeping account-scoped storage.
            var transitionDirectory = Path.Combine(root, "transition-pins");
            var transitionStore = new PinStore(transitionDirectory);
            var transitionController = new PinController(transitionStore);
            const string accountA = "fixture-account";
            const string accountB = "fixture-account-b";
            var chatsA = connected.Chats;
            var chatsB = new[]
            {
                new ChatSummary("b:one", "B one", string.Empty, DateTimeOffset.Now, 1),
                new ChatSummary("b:two", "B two", string.Empty, DateTimeOffset.Now, 0),
            };
            var snapshotA = connected;
            var snapshotB = connected with
            {
                Account = new AccountSummary(accountB, "Second Test Account", Multiple: true),
                Chats = chatsB,
                Generation = connected.Generation + 1,
            };

            transitionController.Update(accountA, chatsA);
            if (!transitionController.Pin(accountA, "golf")
                || !transitionController.IsPinned("golf")
                || !transitionController.OrderedChatIdsFor(snapshotA).SequenceEqual(new[] { "golf" }))
            {
                return Program.Fail("the active account could not pin a read conversation");
            }

            transitionController.Update(accountB, chatsB);
            if (transitionController.Pin(accountA, "alpha")
                || transitionController.Unpin(accountA, "golf")
                || transitionController.IsPinned("golf")
                || transitionController.IsPinned(accountA, "golf")
                || transitionController.OrderedChatIdsFor(snapshotA).Count != 0
                || !transitionStore.ForAccount(accountA).SequenceEqual(new[] { "golf" }))
            {
                return Program.Fail("a stale account control mutated pins or borrowed another account's order");
            }

            if (!transitionController.Pin(accountB, "b:two")
                || !transitionController.OrderedChatIds.SequenceEqual(new[] { "b:two" })
                || !transitionController.OrderedChatIdsFor(snapshotB).SequenceEqual(new[] { "b:two" }))
            {
                return Program.Fail("the new account could not keep its own pin order");
            }

            transitionController.Update(null, Array.Empty<ChatSummary>());
            if (transitionController.CanPin
                || transitionController.AuthorizedChats.Count != 0
                || transitionController.OrderedChatIds.Count != 0
                || transitionController.OrderedChatIdsFor(snapshotB).Count != 0
                || transitionController.Pin(accountB, "b:one")
                || transitionController.IsPinned("b:two"))
            {
                return Program.Fail("a lock transition kept pin controls or mutated an account");
            }

            if (!transitionStore.ForAccount(accountA).SequenceEqual(new[] { "golf" })
                || !transitionStore.ForAccount(accountB).SequenceEqual(new[] { "b:two" }))
            {
                return Program.Fail("a lock transition discarded account-scoped pins");
            }

            transitionController.Update(accountA, chatsA);
            if (!transitionController.IsPinned("golf")
                || !transitionController.OrderedChatIds.SequenceEqual(new[] { "golf" })
                || transitionController.IsPinned("b:two")
                || transitionController.Pin(accountB, "b:one"))
            {
                return Program.Fail("returning to the first account revived a stale account control");
            }

            // The UI applies the newest frame, not the older frame it captured
            // when the callback was queued.
            var latestState = new LatestSnapshotState();
            latestState.Update(snapshotA);
            latestState.Update(snapshotB);
            latestState.Update(snapshotB with
            {
                Availability = WhatsAppAvailability.Locked,
                Account = null,
                Chats = Array.Empty<ChatSummary>(),
                Generation = snapshotB.Generation + 1,
            });
            var captured = snapshotA;
            var applied = latestState.Latest ?? captured;
            var pinsForA = transitionStore.ForAccount(accountA);
            if (applied.Availability != WhatsAppAvailability.Locked
                || applied.Account is not null
                || applied.Chats.Count != 0
                || SummaryPolicy.Project(applied, shortcutSettings, pinsForA).Chats.Count != 0
                || SummaryPolicy.ReadShortcuts(applied, shortcutSettings, pinsForA).Count != 0)
            {
                return Program.Fail("a queued callback applied a stale authorized frame or read shortcut");
            }

            // The two new choices use the same host Save/Cancel JSON contract.
            var shortcutSettingsJson = shortcutSettings with { ShowPinnedShortcutCount = false };
            var shortcutSettingsText = shortcutSettingsJson.ToJson();
            if (WhatBarSettings.FromJson(shortcutSettingsText) != shortcutSettingsJson
                || WhatBarSettings.FromJson("{}").KeepPinnedChatsVisibleWhenRead
                || !WhatBarSettings.FromJson("{}").ShowPinnedShortcutCount
                || !shortcutSettingsText.Contains(
                    "\"keepPinnedChatsVisibleWhenRead\":true",
                    StringComparison.Ordinal)
                || !shortcutSettingsText.Contains(
                    "\"showPinnedShortcutCount\":false",
                    StringComparison.Ordinal))
            {
                return Program.Fail("the new settings did not serialize with safe defaults");
            }

            var legacySettings = WhatBarSettings.FromJson(
                "{\"excludeMuted\":false,\"excludeArchived\":true,"
                + "\"customPinsOverrideFilters\":true,\"badgeUnit\":\"messages\"}");
            if (legacySettings.KeepPinnedChatsVisibleWhenRead
                || !legacySettings.ShowPinnedShortcutCount
                || legacySettings.BadgeUnit != BadgeUnit.Messages)
            {
                return Program.Fail("a pre-M3C settings JSON did not keep the new defaults");
            }

            var committedSettings = WhatBarSettings.FromJson("{}");
            var draftSettings = committedSettings with
            {
                KeepPinnedChatsVisibleWhenRead = true,
                ShowPinnedShortcutCount = false,
            };
            var savedShortcutSettings = WhatBarSettings.FromJson(draftSettings.ToJson());
            var cancelledShortcutSettings = WhatBarSettings.FromJson(committedSettings.ToJson());
            if (savedShortcutSettings != draftSettings
                || cancelledShortcutSettings != committedSettings
                || !savedShortcutSettings.KeepPinnedChatsVisibleWhenRead
                || savedShortcutSettings.ShowPinnedShortcutCount
                || cancelledShortcutSettings.KeepPinnedChatsVisibleWhenRead
                || !cancelledShortcutSettings.ShowPinnedShortcutCount)
            {
                return Program.Fail("the new settings did not survive native Save/Cancel JSON");
            }

            // --- M3D: conversation sorting, pin precedence and stable order --
            var sortNow = DateTimeOffset.UnixEpoch.AddDays(1);
            var sortSnapshot = new WhatsAppSnapshot(
                SummarySourceKind.ZapFast,
                WhatsAppAvailability.Connected,
                new AccountSummary("sort-account", "Sort Account"),
                new[]
                {
                    new ChatSummary("s-a", "A", string.Empty, sortNow.AddMinutes(50), 2, Pinned: true, PinnedAt: 900),
                    new ChatSummary("s-b", "B", string.Empty, sortNow.AddMinutes(40), 5),
                    new ChatSummary("s-c", "C", string.Empty, sortNow.AddMinutes(60), 1),
                    new ChatSummary("s-d", "D", string.Empty, sortNow.AddMinutes(70), 3),
                    new ChatSummary("s-e", "E", string.Empty, sortNow.AddMinutes(30), 0, MarkedUnread: true),
                    new ChatSummary(
                        "s-f",
                        "F",
                        string.Empty,
                        sortNow.AddMinutes(20),
                        4,
                        Pinned: true,
                        PinnedAt: 800),
                    new ChatSummary("s-g", "G", string.Empty, sortNow.AddMinutes(10), 6, Pinned: true, PinnedAt: 700),
                },
                sortNow,
                21);
            var sortPins = new[] { "s-b", "s-c", "s-b", "s-f" };
            var defaultSort = WhatBarSettings.Default;
            var whatsAppFirst = defaultSort with { PinPrecedence = PinPrecedence.WhatsAppFirst };
            var newestPinned = defaultSort with
            {
                SortMode = ConversationSortMode.Newest,
                AlwaysPrioritizeCustomPins = true,
            };
            var newestFree = newestPinned with { AlwaysPrioritizeCustomPins = false };
            var mostUnreadPinned = defaultSort with
            {
                SortMode = ConversationSortMode.MostUnread,
                AlwaysPrioritizeCustomPins = true,
            };
            var mostUnreadFree = mostUnreadPinned with { AlwaysPrioritizeCustomPins = false };
            var oldestUnread = defaultSort with { SortMode = ConversationSortMode.OldestUnread };

            static string Ids(WhatsAppSnapshot snapshot) =>
                string.Join(",", snapshot.Chats.Select(chat => chat.ChatId));

            if (Ids(SummaryPolicy.Project(sortSnapshot, defaultSort, sortPins))
                    != "s-b,s-c,s-f,s-a,s-g,s-d,s-e"
                || Ids(SummaryPolicy.Project(sortSnapshot, whatsAppFirst, sortPins))
                    != "s-a,s-f,s-g,s-b,s-c,s-d,s-e"
                || Ids(SummaryPolicy.Project(
                    sortSnapshot,
                    defaultSort with
                    {
                        AlwaysPrioritizeCustomPins = false,
                        PinPrecedence = PinPrecedence.WhatsAppFirst,
                    },
                    sortPins)) != "s-a,s-f,s-g,s-b,s-c,s-d,s-e")
            {
                return Program.Fail("pinned-first sort or pin precedence produced the wrong order");
            }

            if (Ids(SummaryPolicy.Project(sortSnapshot, newestPinned, sortPins))
                    != "s-b,s-c,s-f,s-d,s-a,s-e,s-g"
                || Ids(SummaryPolicy.Project(sortSnapshot, newestFree, sortPins))
                    != "s-d,s-c,s-a,s-b,s-e,s-f,s-g"
                || Ids(SummaryPolicy.Project(sortSnapshot, mostUnreadPinned, sortPins))
                    != "s-b,s-c,s-f,s-g,s-d,s-a,s-e"
                || Ids(SummaryPolicy.Project(sortSnapshot, mostUnreadFree, sortPins))
                    != "s-g,s-b,s-f,s-d,s-a,s-c,s-e")
            {
                return Program.Fail("newest or most-unread sort did not honor S-023 and its keys");
            }

            // Oldest unread is unsupported; it keeps the saved choice and uses
            // the deterministic pinned-first fallback, never latest activity.
            if (SummaryPolicy.IsSortModeSupported(ConversationSortMode.OldestUnread)
                || !SummaryPolicy.IsSortModeSupported(ConversationSortMode.Newest)
                || !SummaryPolicy.IsSortModeSupported(ConversationSortMode.MostUnread)
                || Ids(SummaryPolicy.Project(sortSnapshot, oldestUnread, sortPins))
                    != "s-b,s-c,s-f,s-a,s-g,s-d,s-e"
                || Ids(SummaryPolicy.Project(sortSnapshot, oldestUnread, sortPins))
                    == Ids(SummaryPolicy.Project(sortSnapshot, newestFree, sortPins)))
            {
                return Program.Fail("oldest-unread was mislabeled or did not use the pinned-first fallback");
            }

            foreach (var sortVariant in new[]
                     {
                         defaultSort, whatsAppFirst, newestPinned, newestFree,
                         mostUnreadPinned, mostUnreadFree, oldestUnread,
                     })
            {
                var projectedSort = SummaryPolicy.Project(sortSnapshot, sortVariant, sortPins);
                if (projectedSort.Chats.Count != 7
                    || projectedSort.Chats.Select(chat => chat.ChatId).Distinct().Count() != 7
                    || projectedSort.Chats.Count(chat => chat.ChatId == "s-b") != 1
                    || SummaryPolicy.CountUnread(projectedSort.Chats, BadgeUnit.Conversations) != 7
                    || SummaryPolicy.CountUnread(projectedSort.Chats, BadgeUnit.Messages) != 21)
                {
                    return Program.Fail(
                        $"sorting mode {sortVariant.SortMode} duplicated a row or changed badge totals");
                }
            }

            // Equal keys use the stable account-scoped chat id on a full sort.
            var tieSnapshot = sortSnapshot with
            {
                Chats = new[]
                {
                    new ChatSummary("tie-b", "Tie B", string.Empty, sortNow.AddMinutes(5), 1),
                    new ChatSummary("tie-a", "Tie A", string.Empty, sortNow.AddMinutes(5), 1),
                },
            };
            if (Ids(SummaryPolicy.Project(tieSnapshot, newestFree)) != "tie-a,tie-b")
            {
                return Program.Fail("equal sort keys did not use the stable chat-id tie-breaker");
            }

            // While the flyout stays open, automatic updates keep established
            // rows in place, insert newly eligible rows and drop read rows.
            var orderState = new ConversationOrderState();
            IReadOnlyList<string> ApplyStable(WhatsAppSnapshot snapshot)
            {
                var previous = orderState.PreviousOrder(snapshot, newestFree, Array.Empty<string>());
                var projected = SummaryPolicy.Project(
                    snapshot,
                    newestFree,
                    Array.Empty<string>(),
                    previous);
                orderState.Remember(snapshot, newestFree, Array.Empty<string>(), projected.Chats);
                return projected.Chats.Select(chat => chat.ChatId).ToArray();
            }

            var stableOne = sortSnapshot with
            {
                Chats = new[]
                {
                    new ChatSummary("o-c", "C", string.Empty, sortNow.AddMinutes(60), 1),
                    new ChatSummary("o-a", "A", string.Empty, sortNow.AddMinutes(50), 1),
                    new ChatSummary("o-b", "B", string.Empty, sortNow.AddMinutes(40), 1),
                },
            };
            if (!ApplyStable(stableOne).SequenceEqual(new[] { "o-c", "o-a", "o-b" }))
            {
                return Program.Fail("the first stable-order snapshot did not use the full sort");
            }

            var stableTwo = stableOne with
            {
                Chats = new[]
                {
                    new ChatSummary("o-a", "A", string.Empty, sortNow.AddMinutes(100), 1),
                    new ChatSummary("o-b", "B", string.Empty, sortNow.AddMinutes(40), 1),
                    new ChatSummary("o-d", "D", string.Empty, sortNow.AddMinutes(70), 1),
                },
            };
            if (!ApplyStable(stableTwo).SequenceEqual(new[] { "o-a", "o-d", "o-b" }))
            {
                return Program.Fail("an automatic update reshuffled rows or misplaced a new row");
            }

            var stableThree = stableTwo with
            {
                Chats = new[]
                {
                    new ChatSummary("o-a", "A", string.Empty, sortNow.AddMinutes(100), 1),
                    new ChatSummary("o-d", "D", string.Empty, sortNow.AddMinutes(70), 1),
                },
            };
            if (!ApplyStable(stableThree).SequenceEqual(new[] { "o-a", "o-d" })
                || orderState.PreviousOrder(stableTwo, newestPinned, Array.Empty<string>()) is not null
                || orderState.PreviousOrder(stableTwo, newestFree, new[] { "o-a" }) is not null
                || orderState.PreviousOrder(
                    stableTwo with { Account = new AccountSummary("sort-account-b", "Other") },
                    newestFree,
                    Array.Empty<string>()) is not null)
            {
                return Program.Fail("a sort, pin or account change reused the open-flyout order");
            }

            var lockedSort = stableTwo with
            {
                Availability = WhatsAppAvailability.Locked,
                Account = null,
                Chats = Array.Empty<ChatSummary>(),
            };
            var lockedProjection = SummaryPolicy.Project(
                lockedSort,
                newestFree,
                Array.Empty<string>(),
                orderState.PreviousOrder(lockedSort, newestFree, Array.Empty<string>()));
            orderState.Remember(lockedSort, newestFree, Array.Empty<string>(), lockedProjection.Chats);
            if (lockedProjection.Chats.Count != 0
                || orderState.PreviousOrder(stableTwo, newestFree, Array.Empty<string>()) is not null)
            {
                return Program.Fail("a lock transition kept rows or reused the pre-lock order");
            }

            orderState.Reset();
            if (orderState.PreviousOrder(stableTwo, newestFree, Array.Empty<string>()) is not null)
            {
                return Program.Fail("reopening the flyout did not forget the previous order");
            }

            // Read shortcuts stay a separate, manual-order list under every
            // sorting choice.
            var shortcutIds = SummaryPolicy.ReadShortcuts(
                    readSnapshot,
                    shortcutSettings with { CustomPinsOverrideFilters = true },
                    readPins)
                .Select(chat => chat.ChatId)
                .ToArray();
            foreach (var sortVariant in new[]
                     {
                         defaultSort, whatsAppFirst, newestFree, mostUnreadFree, oldestUnread,
                     })
            {
                var variantShortcuts = SummaryPolicy.ReadShortcuts(
                    readSnapshot,
                    shortcutSettings with
                    {
                        CustomPinsOverrideFilters = true,
                        SortMode = sortVariant.SortMode,
                        AlwaysPrioritizeCustomPins = sortVariant.AlwaysPrioritizeCustomPins,
                        PinPrecedence = sortVariant.PinPrecedence,
                    },
                    readPins);
                if (!variantShortcuts.Select(chat => chat.ChatId).SequenceEqual(shortcutIds))
                {
                    return Program.Fail("a sorting choice changed the read shortcuts");
                }
            }

            // The sorting choices use the same host Save/Cancel JSON contract.
            var sortingDraft = WhatBarSettings.Default with
            {
                SortMode = ConversationSortMode.MostUnread,
                AlwaysPrioritizeCustomPins = false,
                PinPrecedence = PinPrecedence.WhatsAppFirst,
            };
            var sortingText = sortingDraft.ToJson();
            var defaultSortSettings = WhatBarSettings.FromJson("{}");
            if (WhatBarSettings.FromJson(sortingText) != sortingDraft
                || defaultSortSettings.SortMode != ConversationSortMode.PinnedFirst
                || !defaultSortSettings.AlwaysPrioritizeCustomPins
                || defaultSortSettings.PinPrecedence != PinPrecedence.WhatBarFirst
                || !sortingText.Contains("\"sortMode\":\"mostUnread\"", StringComparison.Ordinal)
                || !sortingText.Contains(
                    "\"alwaysPrioritizeCustomPins\":false",
                    StringComparison.Ordinal)
                || !sortingText.Contains(
                    "\"pinPrecedence\":\"whatsAppFirst\"",
                    StringComparison.Ordinal))
            {
                return Program.Fail("the sorting settings did not serialize with safe defaults");
            }

            var oldSortingSettings = WhatBarSettings.FromJson(
                "{\"badgeUnit\":\"messages\",\"excludeMuted\":false}");
            if (oldSortingSettings.SortMode != ConversationSortMode.PinnedFirst
                || !oldSortingSettings.AlwaysPrioritizeCustomPins
                || oldSortingSettings.PinPrecedence != PinPrecedence.WhatBarFirst
                || oldSortingSettings.BadgeUnit != BadgeUnit.Messages
                || WhatBarSettings.FromJson("{\"sortMode\":\"nonsense\"}") != WhatBarSettings.Default)
            {
                return Program.Fail("a pre-M3D or invalid sorting JSON did not default safely");
            }

            var sortingCommitted = WhatBarSettings.FromJson("{}");
            var sortingSavedDraft = sortingCommitted with
            {
                SortMode = ConversationSortMode.OldestUnread,
                AlwaysPrioritizeCustomPins = false,
                PinPrecedence = PinPrecedence.WhatsAppFirst,
            };
            var sortingSaved = WhatBarSettings.FromJson(sortingSavedDraft.ToJson());
            var sortingCancelled = WhatBarSettings.FromJson(sortingCommitted.ToJson());
            if (sortingSaved != sortingSavedDraft
                || sortingCancelled != sortingCommitted
                || sortingSaved.SortMode != ConversationSortMode.OldestUnread
                || sortingCancelled.SortMode != ConversationSortMode.PinnedFirst
                || !sortingCancelled.AlwaysPrioritizeCustomPins)
            {
                return Program.Fail("the sorting settings did not survive native Save/Cancel JSON");
            }

            controller.Update(
                "fixture-account-b",
                new[]
                {
                    new ChatSummary("b:one", "B one", string.Empty, DateTimeOffset.Now, 1),
                    new ChatSummary("b:two", "B two", string.Empty, DateTimeOffset.Now, 0),
                });
            if (!controller.OrderedChatIds.SequenceEqual(new[] { "b:one" })
                || controller.IsPinned("alpha")
                || controller.AuthorizedChats.Count != 2)
            {
                return Program.Fail("pin state leaked between synthetic accounts");
            }

            if (connected.Account is null || connected.Account.Multiple)
            {
                return Program.Fail("single-account identity was not mapped");
            }

            server.Publish(Fixtures.Locked(2));
            var lockedOk = await WaitForAsync(
                () => source.Current.Availability == WhatsAppAvailability.Locked,
                "the locked snapshot").ConfigureAwait(false);
            if (!lockedOk
                || source.Current.Account is not null
                || source.Current.Chats.Count != 0)
            {
                return Program.Fail("locked snapshot leaked account or chats");
            }

            // An older authorized frame queued behind the lock must not
            // resurrect the pre-lock rows.
            server.Publish(Fixtures.Unread(1));
            await Task.Delay(300).ConfigureAwait(false);
            if (source.Current.Availability != WhatsAppAvailability.Locked
                || source.Current.Chats.Count != 0)
            {
                return Program.Fail("stale authorized snapshot overwrote the lock");
            }

            server.Publish(Fixtures.Unread(3));
            var againOk = await WaitForAsync(
                () => source.Current is { Availability: WhatsAppAvailability.Connected, Generation: 3 },
                "the next connected snapshot").ConfigureAwait(false);
            if (!againOk)
            {
                return Program.Fail("connected state did not return");
            }

            server.Publish(Fixtures.Navigation(4));
            var navigationOk = await WaitForAsync(
                () => source.Current is { Availability: WhatsAppAvailability.Connected, Generation: 4, Chats.Count: 3 },
                "the navigation snapshot").ConfigureAwait(false);
            if (!navigationOk)
            {
                return Program.Fail("navigation snapshot did not arrive");
            }

            // Capture the generation that the rendered rows belong to. A click
            // must submit this value, not whatever the source holds later.
            var rowGeneration = source.Current.Generation;

            // Displaying snapshots is passive: only an explicit call may
            // reach the command pipe.
            if (server.NavigationRequests.Count != 0)
            {
                return Program.Fail("passive snapshot display triggered navigation");
            }

            var targets = new[]
            {
                "fixture:normal",
                "120363000000000001@g.us",
                "120363000000000002@lid",
            };
            foreach (var target in targets)
            {
                var opened = await source
                    .OpenChatAsync("fixture-account", target, rowGeneration)
                    .ConfigureAwait(false);
                if (!opened.Success)
                {
                    return Program.Fail($"navigation failed for {target}: {opened.Error}");
                }
            }

            var requests = server.NavigationRequests;
            if (requests.Count != targets.Length
                || targets.Any(target => requests.All(request => request.ChatId != target))
                || requests.Any(request => request.AccountId != "fixture-account")
                || requests.Any(request => request.Generation != rowGeneration))
            {
                return Program.Fail("navigation requests did not carry exact account-qualified chat ids and the row generation");
            }

            if ((await source.OpenChatAsync("fixture-account", "fixture:missing", rowGeneration).ConfigureAwait(false)).Success)
            {
                return Program.Fail("a nonexistent conversation was accepted");
            }

            if ((await source.OpenChatAsync("another-account", "fixture:normal", rowGeneration).ConfigureAwait(false)).Success
                || server.NavigationRequests.Count != targets.Length)
            {
                return Program.Fail("a cross-account navigation was accepted or forwarded");
            }

            server.NavigationError = "Conversation is locked";
            var zapfastRejected = await source
                .OpenChatAsync("fixture-account", "fixture:normal", rowGeneration)
                .ConfigureAwait(false);
            server.NavigationError = null;
            if (zapfastRejected.Success || zapfastRejected.Error != "Conversation is locked")
            {
                return Program.Fail("a ZapFast-side navigation rejection was not surfaced");
            }

            // The row above is now older than the source. Clicking it must not
            // silently submit using the newer generation.
            server.Publish(Fixtures.Navigation(5));
            var newerOk = await WaitForAsync(
                () => source.Current is
                {
                    Availability: WhatsAppAvailability.Connected,
                    Generation: 5,
                    Chats.Count: 3,
                },
                "the newer navigation snapshot").ConfigureAwait(false);
            var beforeStaleNavigation = server.NavigationRequests.Count;
            if (!newerOk
                || (await source.OpenChatAsync("fixture-account", "fixture:normal", rowGeneration).ConfigureAwait(false)).Success
                || server.NavigationRequests.Count != beforeStaleNavigation)
            {
                return Program.Fail("a stale row generation was accepted or forwarded");
            }

            server.Publish(Fixtures.Locked(12));
            var relockedOk = await WaitForAsync(
                () => source.Current.Availability == WhatsAppAvailability.Locked,
                "the locked snapshot after navigation").ConfigureAwait(false);
            var beforeLockedNavigation = server.NavigationRequests.Count;
            if (!relockedOk
                || (await source.OpenChatAsync("fixture-account", "fixture:normal", 5).ConfigureAwait(false)).Success
                || server.NavigationRequests.Count != beforeLockedNavigation)
            {
                return Program.Fail("navigation was not rejected while ZapFast was locked");
            }

            // Global read uses one authenticated command and never mutates the
            // snapshot itself. Completed, partial, rejection and uncertainty
            // are distinct outcomes; stale/cross-account calls do not forward.
            if (!source.SupportsMarkAllRead)
            {
                return Program.Fail("the fixture capability was not advertised");
            }

            server.Publish(Fixtures.Navigation(13));
            if (!await WaitForAsync(
                    () => source.Current is { Availability: WhatsAppAvailability.Connected, Generation: 13 },
                    "the read-all snapshot").ConfigureAwait(false))
            {
                return Program.Fail("read-all snapshot did not arrive");
            }

            var beforeRead = source.Current;

            // The flyout's enablement, confirmation choice and result text are
            // deterministic presentation rules. Cancellation is the absence of
            // an intent, so no command can be sent from the prompt itself.
            var lockedSnapshot = beforeRead with { Availability = WhatsAppAvailability.Locked };
            var disconnectedSnapshot = beforeRead with
            {
                Availability = WhatsAppAvailability.Disconnected,
            };
            if (!MarkAllReadFlow.IsAvailable(beforeRead, true, false, false)
                || MarkAllReadFlow.IsAvailable(beforeRead, false, false, false)
                || MarkAllReadFlow.IsAvailable(beforeRead, true, true, false)
                || MarkAllReadFlow.IsAvailable(beforeRead, true, false, true)
                || MarkAllReadFlow.IsAvailable(lockedSnapshot, true, false, false)
                || MarkAllReadFlow.IsAvailable(disconnectedSnapshot, true, false, false))
            {
                return Program.Fail("global read availability was wrong");
            }

            if (MarkAllReadFlow.OnActivate(true, true, false) != MarkAllReadIntent.Confirm
                || MarkAllReadFlow.OnActivate(true, false, false) != MarkAllReadIntent.Execute
                || MarkAllReadFlow.OnActivate(true, true, true) != MarkAllReadIntent.None
                || MarkAllReadFlow.OnActivate(false, true, false) != MarkAllReadIntent.None)
            {
                return Program.Fail("global read confirmation intent was wrong");
            }

            if (MarkAllReadFlow.Describe(new MarkAllReadResult(MarkAllReadState.Completed))
                    != "No unread chats to mark."
                || MarkAllReadFlow.Describe(new MarkAllReadResult(MarkAllReadState.Completed, 2))
                    != "Marked 2 chats read."
                || MarkAllReadFlow.Describe(new MarkAllReadResult(MarkAllReadState.Partial, 2, 1, 3))
                    != "Marked 2 chats read; 1 locked, 3 unavailable."
                || MarkAllReadFlow.Describe(new MarkAllReadResult(MarkAllReadState.Partial, 2, 0, 0, 1))
                    != "Marked 2 chats read; 1 could not be queued for sync."
                || MarkAllReadFlow.Describe(
                        new MarkAllReadResult(
                            MarkAllReadState.Partial,
                            1,
                            Error: "Authorization changed during read"))
                    != "Marked 1 chats read. Authorization changed during read."
                || MarkAllReadFlow.Describe(new MarkAllReadResult(MarkAllReadState.Uncertain))
                    != "The outcome is uncertain. The count will update if ZapFast completes it."
                || MarkAllReadFlow.Describe(new MarkAllReadResult(MarkAllReadState.Rejected))
                    != "ZapFast rejected the request."
                || MarkAllReadFlow.Describe(
                        new MarkAllReadResult(MarkAllReadState.Rejected, Error: "Nope"))
                    != "Nope")
            {
                return Program.Fail("global read result text was wrong");
            }

            var readCompleted = await source
                .MarkAllReadAsync("fixture-account", 13)
                .ConfigureAwait(false);
            if (!readCompleted.Succeeded
                || readCompleted.State != MarkAllReadState.Completed
                || readCompleted.Marked != 3
                || readCompleted.LockedSkipped != 0
                || readCompleted.SyncFailed != 0
                || readCompleted.PendingSync != 3)
            {
                return Program.Fail("a completed global read result was not mapped");
            }

            var readRequests = server.ReadAllRequests;
            if (readRequests.Count != 1
                || readRequests.First().AccountId != "fixture-account"
                || readRequests.First().Generation != 13
                || readRequests.First().RequestId.Length < 8)
            {
                return Program.Fail("the global read request did not carry account, generation and a request id");
            }

            if (source.Current.Generation != beforeRead.Generation
                || source.Current.Chats.Count != beforeRead.Chats.Count)
            {
                return Program.Fail("the source optimistically changed the authoritative snapshot");
            }
            Console.WriteLine("PASS: global mark-all-read uses an authenticated request and distinct outcomes");
            Console.WriteLine("PASS: global read availability, confirmation and result text are deterministic");
            Console.WriteLine("PASS: stale, cross-account and locked global reads do not forward or mutate the snapshot");

            server.ReadAllState = "partial";
            server.ReadAllMarked = 2;
            server.ReadAllLockedSkipped = 2;
            server.ReadAllSkipped = 1;
            server.ReadAllSyncFailed = 1;
            server.ReadAllPendingSync = 2;
            var readPartial = await source.MarkAllReadAsync("fixture-account", 13).ConfigureAwait(false);
            if (readPartial.State != MarkAllReadState.Partial
                || readPartial.Marked != 2
                || readPartial.LockedSkipped != 2
                || readPartial.Skipped != 1
                || readPartial.SyncFailed != 1)
            {
                return Program.Fail("a partial global read result was not mapped");
            }

            server.ReadAllState = "rejected";
            server.ReadAllError = "ZapFast refused the read request";
            var readRejected = await source.MarkAllReadAsync("fixture-account", 13).ConfigureAwait(false);
            if (readRejected.State != MarkAllReadState.Rejected
                || readRejected.Error != "ZapFast refused the read request")
            {
                return Program.Fail("a rejected global read result was not mapped");
            }

            server.ReadAllState = "uncertain";
            server.ReadAllError = "ZapFast did not confirm";
            var readUncertain = await source.MarkAllReadAsync("fixture-account", 13).ConfigureAwait(false);
            if (readUncertain.State != MarkAllReadState.Uncertain)
            {
                return Program.Fail("an uncertain global read result was not mapped");
            }

            var beforeBadRead = server.ReadAllRequests.Count;
            if ((await source.MarkAllReadAsync("another-account", 13).ConfigureAwait(false)).Succeeded
                || (await source.MarkAllReadAsync("fixture-account", 5).ConfigureAwait(false)).Succeeded
                || server.ReadAllRequests.Count != beforeBadRead)
            {
                return Program.Fail("a stale or cross-account global read was forwarded");
            }

            if ((await source.MarkAllReadAsync("fixture-account", 13).ConfigureAwait(false)).State
                != MarkAllReadState.Uncertain)
            {
                return Program.Fail("the fixture uncertainty state was not retained");
            }

            // A bridge that predates the global read capability must not be
            // offered the action, and a direct call must fail locally without
            // touching its command pipe.
            server.AdvertiseReadAll = false;
            await server.RestartAsync().ConfigureAwait(false);
            server.Publish(Fixtures.Navigation(14));
            if (!await WaitForAsync(
                    () => source.Current is
                          {
                              Availability: WhatsAppAvailability.Connected,
                              Generation: 14,
                          }
                          && !source.SupportsMarkAllRead,
                    "an older bridge without the read-all capability").ConfigureAwait(false))
            {
                return Program.Fail("an older bridge did not withdraw the global read capability");
            }

            var olderBridgeReads = server.ReadAllRequests.Count;
            var olderBridgeRead = await source
                .MarkAllReadAsync("fixture-account", 14)
                .ConfigureAwait(false);
            if (olderBridgeRead.Succeeded
                || olderBridgeRead.State != MarkAllReadState.Rejected
                || olderBridgeRead.Error != "This ZapFast build does not support marking all chats read."
                || server.ReadAllRequests.Count != olderBridgeReads)
            {
                return Program.Fail("an older bridge was asked to mark all chats read");
            }

            await server.RestartAsync().ConfigureAwait(false);
            server.Publish(Fixtures.Unread(10));
            var reconnectedOk = await WaitForAsync(
                () => source.Current is { Availability: WhatsAppAvailability.Connected, Chats.Count: > 0 }
                      && source.Current.Generation >= 10,
                "reconnection to a restarted bridge").ConfigureAwait(false);
            if (!reconnectedOk)
            {
                return Program.Fail("source did not reconnect after the pipe closed");
            }

            // A newer account frame retires the first account's rows, and an
            // older authorized frame for the first account must not restore them.
            server.Publish(Fixtures.SecondAccount(20));
            var switchedOk = await WaitForAsync(
                () => source.Current is
                {
                    Availability: WhatsAppAvailability.Connected,
                    Generation: 20,
                    Account: { AccountId: "fixture-account-b" },
                },
                "the second account snapshot").ConfigureAwait(false);
            server.Publish(Fixtures.Unread(19));
            await Task.Delay(300).ConfigureAwait(false);
            if (!switchedOk
                || source.Current.Account?.AccountId != "fixture-account-b"
                || source.Current.Chats.Any(chat => chat.ChatId is "alpha" or "golf"))
            {
                return Program.Fail("a stale account frame overwrote the newer account state");
            }

            // --- M3E1: message-toast ownership and live event eligibility ----
            var notificationError = await NotificationProbe.RunAsync(root).ConfigureAwait(false);
            if (notificationError is not null)
            {
                return Program.Fail(notificationError);
            }

            var nativeToastError = await NativeToastProbe.RunAsync().ConfigureAwait(false);
            if (nativeToastError is not null)
            {
                return Program.Fail(nativeToastError);
            }

            var callError = await CallProbe.RunAsync().ConfigureAwait(false);
            if (callError is not null)
            {
                return Program.Fail(callError);
            }

            var diagnosticsResult = await DiagnosticsProbe.RunAsync().ConfigureAwait(false);
            if (diagnosticsResult != 0)
            {
                return Program.Fail("diagnostics probe failed");
            }

            var demoError = await DemoProbe.RunAsync(root).ConfigureAwait(false);
            if (demoError is not null)
            {
                return Program.Fail(demoError);
            }
            Console.WriteLine("PASS: demo session is mock-only, temporary and does not touch the real discovery file");

            Console.WriteLine("PASS: a stale chat withdrawal preserves a newer queued candidate while older candidates stay canceled");
            Console.WriteLine("PASS: call snapshots preserve ordering, opaque identity, locks and the exact-call client wire");
            Console.WriteLine("PASS: snapshot delivery");
            Console.WriteLine("PASS: default policy excludes muted, archived and locked rows with pinned-first order");
            Console.WriteLine("PASS: relaxed filters include muted/archived, keep locked hidden, and switch badge units");
            Console.WriteLine("PASS: settings JSON round-trip and safe defaults");
            Console.WriteLine("PASS: pin storage is ordered, persistent and account-isolated");
            Console.WriteLine("PASS: read pins are retained while custom-pin filtering stays lock-safe");
            Console.WriteLine("PASS: read shortcuts are authorized, fully read, manual-order and setting-gated");
            Console.WriteLine("PASS: read shortcuts never change unread rows, badge totals or hidden counts");
            Console.WriteLine("PASS: read shortcut mute/archive override never exposes locked chats");
            Console.WriteLine("PASS: Pinned shortcuts expansion state persists and defaults expanded");
            Console.WriteLine("PASS: failed pin-store writes roll back, report failure and recover");
            Console.WriteLine("PASS: rapid account/lock transitions reject stale pin controls and stale frames");
            Console.WriteLine("PASS: M3C settings round-trip through Save/Cancel JSON");
            Console.WriteLine("PASS: four sort modes and S-023 pin priority produce the approved orders");
            Console.WriteLine("PASS: pin precedence orders both classes once and keeps manual local order");
            Console.WriteLine("PASS: oldest-unread is preserved but visibly falls back to pinned-first order");
            Console.WriteLine("PASS: open-flyout order is stable, inserts new rows and drops read rows");
            Console.WriteLine("PASS: sorting settings round-trip through Save/Cancel JSON");
            Console.WriteLine("PASS: read shortcuts are invariant under sorting choices");
            Console.WriteLine("PASS: app-lock snapshots expose no account or conversations");
            Console.WriteLine("PASS: stale authorized snapshot cannot overwrite a lock");
            Console.WriteLine("PASS: exact account-qualified navigation for normal, group and @lid targets");
            Console.WriteLine("PASS: passive snapshots triggered no navigation");
            Console.WriteLine("PASS: nonexistent and cross-account navigation rejected");
            Console.WriteLine("PASS: ZapFast-side navigation failure surfaced");
            Console.WriteLine("PASS: row from an older snapshot rejected with no newer-generation request");
            Console.WriteLine("PASS: navigation rejected while ZapFast is locked");
            Console.WriteLine("PASS: named-pipe reconnection");
            Console.WriteLine("PASS: a stale account frame cannot restore the previous account's rows");
            Console.WriteLine("PASS: verified message ownership carries the current account, generation and readiness");
            Console.WriteLine("PASS: one live event delivered exact account/chat/message identities");
            Console.WriteLine("PASS: duplicate and grouped-chat events never stack candidates");
            Console.WriteLine("PASS: S-020 active-chat suppression uses positive event and snapshot evidence");
            Console.WriteLine("PASS: S-013 muted chats are silent by default and eligible on opt-in");
            Console.WriteLine("PASS: S-010 off, an unready host and a locked chat all fail closed");
            Console.WriteLine("PASS: S-019 read state retracts; stale snapshots cannot retract newer candidates");
            Console.WriteLine("PASS: a second WhatBar instance is refused and lock/account changes revoke ownership");
            Console.WriteLine("PASS: ownership is re-verified after an event-pipe drop and a denial");
            Console.WriteLine("PASS: release names the exact active lease");
            Console.WriteLine("PASS: one eligible event becomes one native toast request with generic private content");
            Console.WriteLine("PASS: duplicate and reconnect events never stack; a newer message reuses the grouped tag");
            Console.WriteLine("PASS: read withdrawal is generation-safe and active/muted/filter suppression is enforced");
            Console.WriteLine("PASS: a toast click resolves only the current authorized generation");
            Console.WriteLine("PASS: a failed native presenter fails closed and withdraws notifications");
            Console.WriteLine("PASS: message notifications stay grouped by conversation");
            Console.WriteLine("PASS: instance cleanup removes only that instance's group");
            Console.WriteLine("PASS: retirement invalidates queued and pre-ticketed presentations");
            Console.WriteLine("PASS: a chat withdrawal invalidates only that chat's queued work");
            Console.WriteLine("PASS: an older same-generation withdrawal keeps a newer notification");
            Console.WriteLine($"PASS: observed {states.Count} source transitions");
            return 0;
        }
        finally
        {
            await source.DisposeAsync().ConfigureAwait(false);
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<bool> WaitForAsync(
        Func<bool> condition,
        string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        Console.Error.WriteLine($"timed out waiting for {what}");
        return false;
    }
}

internal sealed class FixtureServer : IAsyncDisposable
{
    private readonly string _discoveryPath;
    private readonly object _gate = new();
    private readonly List<StreamWriter> _clients = new();
    private readonly ConcurrentQueue<NavigationRecord> _navigation = new();
    private readonly ConcurrentQueue<ReadAllRecord> _readAll = new();
    private CancellationTokenSource _stop = new();
    private NamedPipeServerStream? _listener;
    private NamedPipeServerStream? _navigationListener;
    private Task? _accept;
    private Task? _navigationAccept;
    private string _latest = "{}";
    private string _pipe = string.Empty;
    private string _navigationPipe = string.Empty;

    public FixtureServer(string discoveryPath)
    {
        _discoveryPath = discoveryPath;
        Start();
    }

    public string PipeName => _pipe;

    public IReadOnlyCollection<NavigationRecord> NavigationRequests => _navigation.ToArray();

    public IReadOnlyCollection<ReadAllRecord> ReadAllRequests => _readAll.ToArray();

    /// <summary>When set, the fixture rejects navigation with this ZapFast-side error.</summary>
    public string? NavigationError { get; set; }

    public string ReadAllState { get; set; } = "completed";
    public int ReadAllMarked { get; set; } = 3;
    public int ReadAllLockedSkipped { get; set; }
    public int ReadAllSkipped { get; set; }
    public int ReadAllSyncFailed { get; set; }
    public int ReadAllPendingSync { get; set; } = 3;
    public string? ReadAllError { get; set; }

    /// <summary>Simulates a bridge that predates the global read capability.</summary>
    public bool AdvertiseReadAll { get; set; } = true;

    /// <summary>Optional test-only log of admitted snapshot consumers.</summary>
    public string? ClientLogPath { get; set; }

    private void RecordClientAccepted()
    {
        if (string.IsNullOrWhiteSpace(ClientLogPath))
        {
            return;
        }
        try
        {
            lock (_gate)
            {
                File.AppendAllText(
                    ClientLogPath,
                    $"{DateTimeOffset.UtcNow:O} accepted{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Publish(object snapshot)
    {
        var json = JsonSerializer.Serialize(snapshot);
        lock (_gate)
        {
            _latest = json;
            foreach (var client in _clients.ToArray())
            {
                try
                {
                    client.WriteLine(json);
                    client.Flush();
                }
                catch (IOException)
                {
                    _clients.Remove(client);
                }
            }
        }
    }

    public async Task RestartAsync()
    {
        await StopListeningAsync().ConfigureAwait(false);
        Start();
    }

    public async ValueTask DisposeAsync()
    {
        await StopListeningAsync().ConfigureAwait(false);
        _stop.Dispose();
        try
        {
            File.Delete(_discoveryPath);
        }
        catch (IOException)
        {
        }
    }

    private void Start()
    {
        if (_stop.IsCancellationRequested)
        {
            _stop = new CancellationTokenSource();
        }

        _pipe = $"whatbar-fixture-{Guid.NewGuid():N}";
        _navigationPipe = $"{_pipe}-nav";
        _listener = NewPipe(_pipe);
        _navigationListener = NewPipe(_navigationPipe);
        WriteDiscovery();
        _accept = Task.Run(() => AcceptLoopAsync(_stop.Token));
        _navigationAccept = Task.Run(() => NavigationLoopAsync(_stop.Token));
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = _listener;
            if (pipe is null)
            {
                return;
            }

            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                var handshake = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (!string.Equals(handshake, $"WHATBAR/1 {ReadToken()}", StringComparison.Ordinal))
                {
                    pipe.Dispose();
                    _listener = NewListener();
                    continue;
                }

                var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: false)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };
                RecordClientAccepted();
                lock (_gate)
                {
                    writer.WriteLine(_latest);
                    _clients.Add(writer);
                }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is not null)
                        {
                        }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (IOException)
                    {
                    }
                    finally
                    {
                        lock (_gate)
                        {
                            _clients.Remove(writer);
                        }
                    }
                }, cancellationToken);

                _listener = NewListener();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                _listener = NewListener();
            }
        }
    }

    private static NamedPipeServerStream NewPipe(string name)
    {
        // The packaged widget runs with a different token than this ad-hoc
        // harness. Give the loopback test pipe an explicit local ACL so the
        // host test can connect; this is test infrastructure only.
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            name,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            0,
            0,
            security);
    }

    private NamedPipeServerStream NewListener() => NewPipe(_pipe);

    private NamedPipeServerStream NewNavigationListener() => NewPipe(_navigationPipe);

    private async Task NavigationLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = _navigationListener;
            if (pipe is null)
            {
                return;
            }

            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                var handshake = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (!string.Equals(handshake, $"WHATBAR/1 {ReadToken()}", StringComparison.Ordinal))
                {
                    pipe.Dispose();
                    _navigationListener = NewNavigationListener();
                    continue;
                }

                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    pipe.Dispose();
                    _navigationListener = NewNavigationListener();
                    continue;
                }

                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: false)
                {
                    AutoFlush = true,
                    NewLine = "\n",
                };
                if (root.TryGetProperty("type", out var type)
                    && string.Equals(type.GetString(), "read_all", StringComparison.Ordinal))
                {
                    var requestId = root.GetProperty("request_id").GetString() ?? string.Empty;
                    _readAll.Enqueue(new ReadAllRecord(
                        root.GetProperty("account_id").GetString() ?? string.Empty,
                        root.GetProperty("generation").GetInt64(),
                        requestId));
                    writer.WriteLine(JsonSerializer.Serialize(new
                    {
                        schema = 1,
                        type = "read_all",
                        request_id = requestId,
                        ok = ReadAllState is "completed" or "partial",
                        state = ReadAllState,
                        marked = ReadAllMarked,
                        locked_skipped = ReadAllLockedSkipped,
                        skipped = ReadAllSkipped,
                        sync_failed = ReadAllSyncFailed,
                        pending_sync = ReadAllPendingSync,
                        error = ReadAllError,
                    }));
                    _navigationListener = NewNavigationListener();
                    continue;
                }

                _navigation.Enqueue(new NavigationRecord(
                    root.GetProperty("account_id").GetString() ?? string.Empty,
                    root.GetProperty("chat_id").GetString() ?? string.Empty,
                    root.GetProperty("generation").GetInt64()));
                var error = NavigationError;
                writer.WriteLine(error is null
                    ? "{\"ok\":true,\"error\":null}"
                    : JsonSerializer.Serialize(new { ok = false, error }));
                _navigationListener = NewNavigationListener();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                // StopListeningAsync may close the client while the writer's
                // using-scope is flushing. This is a teardown race in the
                // synthetic fixture, not a widget failure.
                return;
            }
            catch (IOException)
            {
                _navigationListener = NewNavigationListener();
            }
            catch (JsonException)
            {
                _navigationListener = NewNavigationListener();
            }
        }
    }

    private async Task StopListeningAsync()
    {
        _stop.Cancel();
        _listener?.Dispose();
        _navigationListener?.Dispose();
        lock (_gate)
        {
            foreach (var client in _clients)
            {
                try
                {
                    client.Dispose();
                }
                catch (IOException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            }

            _clients.Clear();
        }

        foreach (var accept in new[] { _accept, _navigationAccept })
        {
            if (accept is not null)
            {
                try
                {
                    await accept.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }
    }

    private string ReadToken()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(_discoveryPath));
        return document.RootElement.GetProperty("token").GetString() ?? string.Empty;
    }

    private void WriteDiscovery()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_discoveryPath)!);
        var token = Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Guid.NewGuid().ToString("N");
        var discovery = new Dictionary<string, object?>
        {
            ["schema"] = 1,
            ["pipe"] = _pipe,
            ["command_pipe"] = _navigationPipe,
            ["token"] = token,
        };
        if (AdvertiseReadAll)
        {
            discovery["read_all_schema"] = 1;
        }

        File.WriteAllText(_discoveryPath, JsonSerializer.Serialize(discovery));
    }
}

internal sealed record NavigationRecord(string AccountId, string ChatId, long Generation);

internal sealed record ReadAllRecord(string AccountId, long Generation, string RequestId);

internal static class Fixtures
{
    public static object Unread(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000,
        state = "connected",
        locked = false,
        account = new { id = "fixture-account", label = "Test Account", multiple = false },
        chats = new object[]
        {
            Chat("alpha", "Alpha", "Newest pinned message", 5, unread: 2, pinned: true, pinnedAt: 900),
            Chat("bravo", "Bravo muted", "Muted preview", 10, unread: 7, muted: true),
            Chat("charlie", "Charlie archived", "Archived preview", 9, unread: 2, archived: true),
            Chat("delta", "Delta locked", "Locked preview", 8, unread: 6, locked: true),
            Chat("echo", "Echo marked", string.Empty, 2, unread: 0, marked: true),
            Chat("foxtrot", "Foxtrot", "Ordinary preview", 4, unread: 1),
            Chat("golf", "Golf read", "Read fixture", 1, unread: 0),
        },
    };

    /// <summary>An authoritative connected account with no unread conversation.</summary>
    public static object AllRead(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000,
        state = "connected",
        locked = false,
        account = new { id = "fixture-account", label = "Test Account", multiple = false },
        chats = new object[]
        {
            Chat("alpha", "Alpha", "Read fixture", 5, unread: 0),
            Chat("golf", "Golf read", "Read fixture", 1, unread: 0),
        },
    };

    /// <summary>Group and direct rows for the S-035 disposable GUI check.</summary>
    public static object GroupSender(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000,
        state = "connected",
        locked = false,
        account = new { id = "fixture-account", label = "Test Account", multiple = false },
        chats = new object[]
        {
            Chat(
                "family",
                "Family",
                "Hello everyone",
                5,
                unread: 2,
                group: true,
                sender: "Alice"),
            Chat(
                "nameless",
                "Nameless group",
                "No push name",
                4,
                unread: 1,
                group: true),
            Chat("direct", "Direct friend", "Hello", 3, unread: 1),
        },
    };

    /// <summary>Richer synthetic set for the M3D sorting checks.</summary>
    public static object SortDemo(long sequence) =>
        SortDemoSnapshot(sequence, aActivity: 50, hUnread: 8, includeK: false, includeE: true);

    /// <summary>Automatic update: activity changes and one newly eligible row.</summary>
    public static object SortDemoUpdated(long sequence) =>
        SortDemoSnapshot(sequence, aActivity: 90, hUnread: 9, includeK: true, includeE: true);

    /// <summary>Automatic update: one visible row becomes read.</summary>
    public static object SortDemoTrimmed(long sequence) =>
        SortDemoSnapshot(sequence, aActivity: 90, hUnread: 9, includeK: false, includeE: false);

    private static object SortDemoSnapshot(
        long sequence,
        long aActivity,
        int hUnread,
        bool includeK,
        bool includeE)
    {
        var chats = new List<object>
        {
            Chat("s-a", "Sort A", "Newest pin", aActivity, unread: 2, pinned: true, pinnedAt: 900),
            Chat("s-b", "Sort B", "Local pin", 40, unread: 5),
            Chat("s-c", "Sort C", "Local pin", 60, unread: 1),
            Chat("s-d", "Sort D", "Unpinned newest", 70, unread: 3),
        };
        if (includeE)
        {
            chats.Add(Chat("s-e", "Sort E", string.Empty, 30, unread: 0, marked: true));
        }

        chats.Add(Chat("s-f", "Sort F", "Pinned both", 20, unread: 4, pinned: true, pinnedAt: 800));
        chats.Add(Chat("s-g", "Sort G", "WhatsApp pin", 10, unread: 6, pinned: true, pinnedAt: 700));
        chats.Add(Chat("s-h", "Sort H", "Most unread", 5, unread: hUnread));
        if (includeK)
        {
            chats.Add(Chat("s-k", "Sort K", "Appeared while open", 45, unread: 7));
        }

        chats.Add(Chat("s-i", "Sort I read", "Read shortcut", 2, unread: 0));
        chats.Add(Chat("s-j", "Sort J read", "Read shortcut", 1, unread: 0));
        return new
        {
            schema = 1,
            sequence,
            generated_at = 1_700_000_000,
            state = "connected",
            locked = false,
            account = new { id = "fixture-account", label = "Test Account", multiple = false },
            chats = chats.ToArray(),
        };
    }

    public static object Navigation(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000,
        state = "connected",
        locked = false,
        account = new { id = "fixture-account", label = "Test Account", multiple = false },
        chats = new object[]
        {
            Chat("fixture:normal", "Normal", "Direct chat", 3, unread: 1),
            Chat("120363000000000001@g.us", "Group", "Group chat", 2, unread: 1),
            Chat("120363000000000002@lid", "Lid", "Privacy-id chat", 1, unread: 1),
        },
    };

    public static object SecondAccount(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000,
        state = "connected",
        locked = false,
        account = new { id = "fixture-account-b", label = "Second Test Account", multiple = true },
        chats = new object[]
        {
            Chat("fixture:b-one", "B one", "Second account message", 4, unread: 2),
            Chat("fixture:b-two", "B two", "Second account read", 2, unread: 0),
        },
    };

    public static object Locked(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000,
        state = "locked",
        locked = true,
        account = new { id = "fixture-account", label = "Leaked?", multiple = true },
        chats = new object[]
        {
            Chat("secret", "Should never appear", "private", 1, unread: 99),
        },
    };

    private static object Chat(
        string id,
        string name,
        string preview,
        long activity,
        int unread = 0,
        bool marked = false,
        bool muted = false,
        bool archived = false,
        bool locked = false,
        bool pinned = false,
        long pinnedAt = 0,
        bool group = false,
        string? sender = null) => new
        {
            id,
            name,
            preview,
            last_activity = activity,
            unread,
            marked_unread = marked,
            muted,
            archived,
            locked,
            pinned,
            pinned_at = pinnedAt,
            group,
            sender,
        };
}
