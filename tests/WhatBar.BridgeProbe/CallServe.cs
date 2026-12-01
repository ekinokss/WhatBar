using System.Text.Json;

namespace WhatBar.BridgeProbe;

/// <summary>
/// Publishes a synthetic replacement snapshot with a ringing call, then an
/// ended call, for a disposable WhatBar widget running inside a disposable
/// WidBar host. It never opens a call or a WhatsApp session.
/// </summary>
internal static class CallServe
{
    public static async Task<int> RunAsync(string[] args)
    {
        var root = Environment.GetEnvironmentVariable("WHATBAR_CALL_PROBE_ROOT")
            ?? Path.Combine(Path.GetTempPath(), "WhatBarM4AProbe");
        var instance = "callprobe";
        var seconds = 30;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--root"
                && index + 1 < args.Length)
            {
                root = args[index + 1];
            }
            else if (args[index] == "--instance"
                     && index + 1 < args.Length)
            {
                instance = args[index + 1];
            }
            else if (args[index] == "--seconds"
                     && index + 1 < args.Length
                     && int.TryParse(args[index + 1], out var parsed))
            {
                seconds = parsed;
            }
        }

        Directory.CreateDirectory(root);
        var safe = new string(instance
            .Select(character => char.IsLetterOrDigit(character) ? character : '_')
            .ToArray());
        var discovery = Path.Combine(root, $"bridge-{safe}.json");
        var actionLog = Path.Combine(root, "call-actions.jsonl");
        await using var server = new NotificationFixtureServer(discovery);
        server.CallActionReceived += record =>
        {
            try
            {
                File.AppendAllText(
                    actionLog,
                    JsonSerializer.Serialize(new
                    {
                        at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        account = record.AccountId,
                        call_id = record.CallId,
                        answer = record.Answer,
                    }) + "\n");
            }
            catch (IOException)
            {
            }
        };
        server.Publish(Snapshot(500, "probe-account", "ringing", 4));
        Console.WriteLine($"CALLSERVE READY discovery={discovery} actions={actionLog}");
        await Task.Delay(TimeSpan.FromSeconds(seconds)).ConfigureAwait(false);

        server.Publish(Snapshot(501, "probe-account", "ended", 4, "missed"));
        Console.WriteLine("CALLSERVE ENDED");
        await Task.Delay(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        return 0;
    }

    private static object Snapshot(
        long sequence,
        string account,
        string callState,
        long callGeneration,
        string? outcome = null) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000 + sequence,
        state = "connected",
        locked = false,
        account = new
        {
            id = account,
            label = "Synthetic M4A account",
            multiple = false,
        },
        chats = new object[]
        {
            new
            {
                id = "alpha",
                name = "Synthetic caller",
                preview = "Synthetic call fixture",
                last_activity = 1_700_000_000,
                unread = 1,
                marked_unread = false,
                muted = false,
                archived = false,
                locked = false,
                pinned = false,
                pinned_at = 0,
            },
        },
        foreground = false,
        foreground_chat = (string?)null,
        notification_owner = "zapfast",
        call = new
        {
            schema = 1,
            generation = callGeneration,
            id = $"call-{callGeneration}",
            token = callState == "ringing" ? $"token-{callGeneration}" : null,
            state = callState,
            direction = "incoming",
            video = false,
            chat = "alpha",
            caller = (string?)null,
            outcome,
            anonymous = false,
        },
    };
}
