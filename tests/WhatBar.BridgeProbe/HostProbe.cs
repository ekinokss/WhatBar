using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatBar.BridgeProbe;

/// <summary>
/// Drives two synthetic ZapFast bridges and verifies the real WhatBar plugin
/// running inside a disposable WidBar host. The widget build uses the
/// compile-time M3E3 recording sink and per-instance bridge paths.
/// </summary>
internal static class HostProbe
{
    private const string InstanceA = "probe-a";
    private const string InstanceB = "probe-b";

    private static readonly string Root =
        Environment.GetEnvironmentVariable("WHATBAR_PROBE_ROOT")
        ?? Path.Combine(Path.GetTempPath(), "WhatBarM3E3Probe");

    private static int _eventSequence;

    public static async Task<int> RunAsync(string[] args)
    {
        var seconds = 180;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--seconds"
                && index + 1 < args.Length
                && int.TryParse(args[index + 1], out var parsed))
            {
                seconds = parsed;
            }
        }

        var error = await RunAsync(TimeSpan.FromSeconds(seconds)).ConfigureAwait(false);
        if (error is not null)
        {
            return Program.Fail(error);
        }

        Console.WriteLine("PASS: disposable WidBar host / two-instance notification pipeline");
        return 0;
    }

    private static async Task<string?> RunAsync(TimeSpan timeout)
    {
        try
        {
            PrepareRoot();
            await using var serverA = new NotificationFixtureServer(BridgePath(InstanceA));
            await using var serverB = new NotificationFixtureServer(BridgePath(InstanceB));
            serverA.Publish(Snapshot("fixture-account-a", 1, alphaUnread: 1));
            serverB.Publish(Snapshot("fixture-account-b", 1, alphaUnread: 1));
            Console.WriteLine($"HOSTPROBE READY root={Root}");
            Console.WriteLine($"journalA={JournalPath(InstanceA)}");
            Console.WriteLine($"journalB={JournalPath(InstanceB)}");

            var deadline = DateTime.UtcNow + timeout;
            if (!await WaitForAsync(
                    () => serverA.EventSubscriptions >= 1
                        && serverB.EventSubscriptions >= 1
                        && serverA.HasSubscriber
                        && serverB.HasSubscriber,
                    deadline,
                    "both widget instances to own their synthetic bridges").ConfigureAwait(false))
            {
                return "the disposable host did not start both notification instances";
            }

            serverA.SendEvent(Event("fixture-account-a", "alpha", "a1", 1));
            serverB.SendEvent(Event("fixture-account-b", "alpha", "b1", 1));
            if (!await WaitForShowsAsync(InstanceA, 1, deadline).ConfigureAwait(false)
                || !await WaitForShowsAsync(InstanceB, 1, deadline).ConfigureAwait(false))
            {
                return "a live fixture event did not reach the recording sink";
            }

            var firstA = ReadJournal(InstanceA).First(record => record.Type == "show");
            var firstB = ReadJournal(InstanceB).First(record => record.Type == "show");
            if (firstA.Instance != InstanceA
                || firstB.Instance != InstanceB
                || firstA.Group == firstB.Group
                || !Safe(firstA.Group!).StartsWith("wbi", StringComparison.Ordinal)
                || firstA.Tag?.Length != 16
                || !firstA.Tag!.All(char.IsAsciiLetterOrDigit)
                || firstA.Title?.Contains("SYNTHETIC", StringComparison.Ordinal) != true)
            {
                return "the host sink records had wrong instance/group/privacy identity";
            }

            // Duplicate and grouped replacement.
            serverA.SendEvent(Event("fixture-account-a", "alpha", "a1", 1));
            await Task.Delay(300).ConfigureAwait(false);
            if (ReadJournal(InstanceA).Count(record => record.Type == "show") != 1)
            {
                return "a duplicate live event produced a second toast";
            }

            serverA.SendEvent(Event("fixture-account-a", "alpha", "a2", 2));
            if (!await WaitForShowsAsync(InstanceA, 2, deadline).ConfigureAwait(false))
            {
                return "a newer grouped message was not recorded";
            }

            var grouped = ReadJournal(InstanceA).Where(record => record.Type == "show").ToArray();
            if (grouped[1].Tag != grouped[0].Tag || grouped[1].Group != grouped[0].Group)
            {
                return "grouped replacement did not reuse the conversation tag/group";
            }

            var alphaTag = grouped[0].Tag!;

            // Current-generation activation against the synthetic fixture.
            serverA.Publish(Snapshot("fixture-account-a", 5, alphaUnread: 1));
            await Task.Delay(300).ConfigureAwait(false);
            var click = await SendCommandAsync(
                InstanceA,
                new { command = "click", account = "fixture-account-a", chat = "alpha" })
                .ConfigureAwait(false);
            if (click != "ok")
            {
                return $"the probe activation command failed: {click}";
            }

            if (!await WaitForAsync(
                    () => serverA.NavigationRequests.Count == 1,
                    deadline,
                    "the fixture navigation request").ConfigureAwait(false))
            {
                return "toast activation did not reach the synthetic bridge";
            }

            var navigation = serverA.NavigationRequests[0];
            if (navigation.AccountId != "fixture-account-a"
                || navigation.ChatId != "alpha"
                || navigation.Generation != 5)
            {
                return "toast activation used a stale or wrong exact-chat generation";
            }

            // Read withdrawal.
            serverA.Publish(Snapshot("fixture-account-a", 6, alphaUnread: 0));
            if (!await WaitForTagRemovalAsync(InstanceA, alphaTag, deadline).ConfigureAwait(false))
            {
                return "read state did not withdraw the host notification";
            }

            // Muted/archived filter behavior and a live settings withdrawal.
            serverA.SendEvent(Event("fixture-account-a", "bravo", "b2", 6));
            await Task.Delay(300).ConfigureAwait(false);
            if (ReadJournal(InstanceA).Any(record =>
                    record.Type == "show" && record.ChatId == "bravo"))
            {
                return "a muted chat produced a host notification";
            }

            serverA.SendEvent(Event("fixture-account-a", "charlie", "c1", 6));
            if (!await WaitForShowForChatAsync(InstanceA, "charlie", deadline).ConfigureAwait(false))
            {
                return "the archived test chat was not shown while its filter allowed it";
            }

            var charlieTag = ReadJournal(InstanceA)
                .Last(record => record.Type == "show" && record.ChatId == "charlie")
                .Tag!;
            var filteredSettings = SettingsJson(excludeArchived: true);
            var settingsResult = await SendCommandAsync(
                InstanceA,
                new { command = "settings", settings = filteredSettings }).ConfigureAwait(false);
            if (settingsResult != "ok")
            {
                return "the settings probe command failed";
            }

            if (!await WaitForTagRemovalAsync(InstanceA, charlieTag, deadline).ConfigureAwait(false))
            {
                return "the archived filter change did not withdraw the host notification";
            }

            // Disconnect withdrawal: ZapFast drops the event pipe when the
            // account disconnects; the fixture mirrors that privacy transition.
            var removalsBeforeDisconnect = ReadJournal(InstanceA)
                .Count(record => record.Type == "remove-group");
            serverA.Publish(Snapshot("fixture-account-a", 8, alphaUnread: 1, disconnected: true));
            serverA.DropSubscriber();
            if (!await WaitForGroupRemovalCountAsync(
                    InstanceA,
                    removalsBeforeDisconnect + 1,
                    deadline).ConfigureAwait(false))
            {
                return "disconnect did not withdraw the host notification group";
            }

            // Reconnect under the same account before the account switch.
            var subscriptionsBeforeReconnect = serverA.EventSubscriptions;
            serverA.Publish(Snapshot("fixture-account-a", 9, alphaUnread: 1));
            if (!await WaitForAsync(
                    () => serverA.EventSubscriptions > subscriptionsBeforeReconnect
                        && serverA.HasSubscriber,
                    deadline,
                    "the reconnected account to own the fixture").ConfigureAwait(false))
            {
                return "the widget did not re-own the synthetic bridge after a reconnect";
            }

            serverA.SendEvent(Event("fixture-account-a", "alpha", "a4", 9));
            if (!await WaitForShowForChatAsync(InstanceA, "alpha", deadline).ConfigureAwait(false))
            {
                return "the reconnected account's live event was not recorded";
            }

            var reconnectTag = ReadJournal(InstanceA)
                .Last(record => record.Type == "show"
                    && record.AccountId == "fixture-account-a")
                .Tag!;

            // Account switch under the same widget instance: the previous
            // account's toast is withdrawn and the new account re-owns.
            var subscriptionsBeforeSwitch = serverA.EventSubscriptions;
            serverA.Publish(Snapshot("fixture-account-a2", 11, alphaUnread: 1));
            serverA.DropSubscriber();
            if (!await WaitForTagRemovalAsync(InstanceA, reconnectTag, deadline).ConfigureAwait(false))
            {
                return "the account switch did not withdraw the previous account's notification";
            }

            if (!await WaitForAsync(
                    () => serverA.EventSubscriptions > subscriptionsBeforeSwitch
                        && serverA.HasSubscriber,
                    deadline,
                    "the switched account to own the fixture").ConfigureAwait(false))
            {
                return "the widget did not re-own the synthetic bridge after an account switch";
            }

            serverA.SendEvent(Event("fixture-account-a2", "alpha", "a3", 11));
            if (!await WaitForAsync(
                    () => ReadJournal(InstanceA).Any(record =>
                        record.Type == "show"
                        && record.AccountId == "fixture-account-a2"),
                    deadline,
                    "the switched-account toast").ConfigureAwait(false))
            {
                return "the switched account's live event was not recorded";
            }

            // Lock withdrawal: the real bridge closes the event connection on a
            // privacy transition; the fixture mirrors that.
            var removalsBeforeLock = ReadJournal(InstanceA)
                .Count(record => record.Type == "remove-group");
            serverA.Publish(LockedSnapshot(12));
            serverA.DropSubscriber();
            if (!await WaitForGroupRemovalCountAsync(
                    InstanceA,
                    removalsBeforeLock + 1,
                    deadline).ConfigureAwait(false))
            {
                return "lock did not withdraw the host notification group";
            }

            var afterLockGroupRemovals = ReadJournal(InstanceA)
                .Count(record => record.Type == "remove-group");

            // Two-instance cleanup: instance A's group removal must leave B's
            // recorded notification untouched.
            var bShowsBefore = ReadJournal(InstanceB).Count(record => record.Type == "show");
            var bRemovalsBefore = ReadJournal(InstanceB).Count(record => record.Type == "remove-group");
            var cleanupA = await SendCommandAsync(
                InstanceA,
                new { command = "cleanup" }).ConfigureAwait(false);
            if (cleanupA != "ok"
                || !await WaitForGroupRemovalCountAsync(
                    InstanceA,
                    afterLockGroupRemovals + 1,
                    deadline).ConfigureAwait(false))
            {
                return "instance A cleanup did not withdraw its own group";
            }

            if (ReadJournal(InstanceB).Count(record => record.Type == "show") != bShowsBefore
                || ReadJournal(InstanceB).Count(record => record.Type == "remove-group") != bRemovalsBefore)
            {
                return "instance A cleanup changed instance B's notifications";
            }

            // Explicit ownership release for both instances.
            var releaseA = await SendCommandAsync(InstanceA, new { command = "release" }).ConfigureAwait(false);
            var releaseB = await SendCommandAsync(InstanceB, new { command = "release" }).ConfigureAwait(false);
            if (releaseA != "ok" || releaseB != "ok")
            {
                return "the probe release command failed";
            }

            if (!await WaitForAsync(
                    () => !serverA.HasSubscriber && !serverB.HasSubscriber,
                    deadline,
                    "both synthetic event subscriptions to end").ConfigureAwait(false))
            {
                return "the probe instances did not release their event subscriptions";
            }

            var summary = new
            {
                root = Root,
                instanceA = new
                {
                    journal = JournalPath(InstanceA),
                    shows = ReadJournal(InstanceA).Count(record => record.Type == "show"),
                    removals = ReadJournal(InstanceA).Count(record => record.Type == "remove-group"),
                    navigation = serverA.NavigationRequests,
                    owners = serverA.OwnerRequests,
                    releases = serverA.ReleaseRequests,
                },
                instanceB = new
                {
                    journal = JournalPath(InstanceB),
                    shows = ReadJournal(InstanceB).Count(record => record.Type == "show"),
                    removals = ReadJournal(InstanceB).Count(record => record.Type == "remove-group"),
                    owners = serverB.OwnerRequests,
                    releases = serverB.ReleaseRequests,
                },
            };
            File.WriteAllText(
                Path.Combine(Root, "hostprobe-result.json"),
                JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("PASS: two instances, ownership, events, grouping, withdrawals, cleanup and activation");
            return null;
        }
        catch (Exception exception)
        {
            return $"host probe exception: {exception.Message}";
        }
    }

    private static void PrepareRoot()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch (IOException)
        {
        }

        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Path.Combine(Root, "journal"));
    }

    private static string Safe(string value) =>
        new(value.Select(character =>
            char.IsLetterOrDigit(character) ? character : '_').ToArray());

    private static string BridgePath(string instance) =>
        Path.Combine(Root, $"bridge-{Safe(instance)}.json");

    private static string JournalPath(string instance) =>
        Path.Combine(Root, "journal", $"probe-{Safe(instance)}.jsonl");

    private static string CommandPipe(string instance) =>
        $"whatbar-m3e3-probe-{Safe(instance)}";

    private static string SettingsJson(bool excludeArchived) => JsonSerializer.Serialize(new
    {
        excludeMuted = true,
        excludeArchived,
        customPinsOverrideFilters = false,
        notifyForMutedChats = false,
        enableWindowsMessageNotifications = true,
        groupNotificationsByConversation = true,
    });

    private static object Snapshot(
        string account,
        long sequence,
        int alphaUnread,
        bool disconnected = false) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000 + sequence,
        state = disconnected ? "disconnected" : "connected",
        locked = false,
        account = disconnected ? null : new { id = account, label = account, multiple = false },
        chats = disconnected
            ? Array.Empty<object>()
            : new object[]
            {
                Chat("alpha", "Alpha", alphaUnread, muted: false, archived: false),
                Chat("bravo", "Bravo muted", 2, muted: true, archived: false),
                Chat("charlie", "Charlie archived", 1, muted: false, archived: true),
            },
        foreground = false,
        foreground_chat = (string?)null,
        notification_owner = "zapfast",
    };

    private static object LockedSnapshot(long sequence) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000 + sequence,
        state = "locked",
        locked = true,
        account = (object?)null,
        chats = Array.Empty<object>(),
        foreground = false,
        foreground_chat = (string?)null,
        notification_owner = "zapfast",
    };

    private static object Chat(
        string id,
        string name,
        int unread,
        bool muted,
        bool archived) => new
    {
        id,
        name,
        preview = $"synthetic {id}",
        last_activity = 1_700_000_000,
        unread,
        marked_unread = false,
        muted,
        archived,
        locked = false,
        pinned = false,
        pinned_at = 0,
    };

    private static object Event(
        string account,
        string chat,
        string message,
        long generation) => new
    {
        schema = 1,
        type = "incoming",
        sequence = Interlocked.Increment(ref _eventSequence),
        generation,
        account_id = account,
        chat_id = chat,
        message_id = message,
        timestamp = 1_700_000_000 + generation,
        foreground = false,
        foreground_chat = (string?)null,
        muted = chat == "bravo",
        archived = chat == "charlie",
        group = false,
    };

    private static async Task<bool> WaitForAsync(
        Func<bool> condition,
        DateTime deadline,
        string what)
    {
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        Console.Error.WriteLine($"hostprobe timed out waiting for {what}");
        return false;
    }

    private static async Task<bool> WaitForShowsAsync(
        string instance,
        int count,
        DateTime deadline) =>
        await WaitForAsync(
            () => ReadJournal(instance).Count(record => record.Type == "show") >= count,
            deadline,
            $"{instance} show count {count}").ConfigureAwait(false);

    private static async Task<bool> WaitForShowForChatAsync(
        string instance,
        string chat,
        DateTime deadline) =>
        await WaitForAsync(
            () => ReadJournal(instance).Any(record =>
                record.Type == "show" && record.ChatId == chat),
            deadline,
            $"{instance} show for {chat}").ConfigureAwait(false);

    private static async Task<bool> WaitForGroupRemovalCountAsync(
        string instance,
        int minimumCount,
        DateTime deadline) =>
        await WaitForAsync(
            () => ReadJournal(instance).Count(record => record.Type == "remove-group") >= minimumCount,
            deadline,
            $"{instance} remove-group count {minimumCount}").ConfigureAwait(false);

    private static async Task<bool> WaitForTagRemovalAsync(
        string instance,
        string tag,
        DateTime deadline) =>
        await WaitForAsync(
            () => ReadJournal(instance).Any(record =>
                record.Type == "remove" && record.Tag == tag),
            deadline,
            $"{instance} remove tag {tag}").ConfigureAwait(false);

    private static List<ProbeRecord> ReadJournal(string instance)
    {
        var path = JournalPath(instance);
        if (!File.Exists(path))
        {
            return [];
        }

        var records = new List<ProbeRecord>();
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                try
                {
                    var record = JsonSerializer.Deserialize<ProbeRecord>(line);
                    if (record is not null)
                    {
                        records.Add(record);
                    }
                }
                catch (JsonException)
                {
                }
            }
        }
        catch (IOException)
        {
        }

        return records;
    }

    private static async Task<string> SendCommandAsync(string instance, object command)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var pipe = new NamedPipeClientStream(
            ".",
            CommandPipe(instance),
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5000, timeout.Token).ConfigureAwait(false);
        using var writer = new StreamWriter(
            pipe,
            new UTF8Encoding(false),
            bufferSize: 1024,
            leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n",
        };
        await writer.WriteLineAsync(JsonSerializer.Serialize(command)).ConfigureAwait(false);
        await writer.FlushAsync(timeout.Token).ConfigureAwait(false);
        using var reader = new StreamReader(
            pipe,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 1024,
            leaveOpen: true);
        var response = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
        return response ?? "no response";
    }

    private sealed class ProbeRecord
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("instance")]
        public string Instance { get; set; } = string.Empty;

        [JsonPropertyName("account_id")]
        public string? AccountId { get; set; }

        [JsonPropertyName("chat_id")]
        public string? ChatId { get; set; }

        [JsonPropertyName("tag")]
        public string? Tag { get; set; }

        [JsonPropertyName("group")]
        public string? Group { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }
    }
}
