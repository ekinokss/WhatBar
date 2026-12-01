using WhatBar.Core.Data;
using WhatBar.Core.Models;
using WhatBar.Core.Settings;

namespace WhatBar.BridgeProbe;

/// <summary>
/// M4A replacement-snapshot checks for the read-only call projection. It uses
/// the same synthetic discovery/snapshot pipe as the message probes and never
/// opens a call, a microphone or a second WhatsApp session.
/// </summary>
internal static class CallProbe
{
    public static async Task<string?> RunAsync()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "whatbar-m4a-callprobe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var discovery = Path.Combine(root, "bridge.json");
        try
        {
            await using var server = new NotificationFixtureServer(discovery);
            server.Publish(Snapshot(
                sequence: 10,
                account: "probe-account",
                call: Call(
                    generation: 10,
                    state: "ringing",
                    chat: "alpha",
                    anonymous: false)));
            await using var source = new ZapFastSummarySource(
                discovery,
                TimeSpan.FromMilliseconds(50));
            source.Start();
            if (!await WaitAsync(
                    () => source.Current.Availability == WhatsAppAvailability.Connected,
                    "the fixture snapshot").ConfigureAwait(false))
            {
                return "the call probe did not receive the fixture snapshot";
            }

            if (!await WaitAsync(
                    () => source.Current.Call is { State: CallState.Ringing },
                    "the ringing call").ConfigureAwait(false))
            {
                return "the ringing call projection was not parsed";
            }

            var call = source.Current.Call!;
            if (!call.Incoming
                || !call.Video
                || call.Anonymous
                || call.ChatId != "alpha"
                || string.IsNullOrWhiteSpace(call.CallId)
                || string.IsNullOrWhiteSpace(call.ActionToken))
            {
                return "the authorized call projection lost its identity or shape";
            }

            // One call id admits exactly one auto-open; duplicate ringing
            // frames do not reopen, but a new call with the same numeric
            // generation does because its opaque call id is different.
            var lifecycleFrame = new WhatsAppSnapshot(
                SummarySourceKind.ZapFast,
                WhatsAppAvailability.Connected,
                new AccountSummary("probe-account", "Probe"),
                Array.Empty<ChatSummary>(),
                DateTimeOffset.Now,
                1);
            var firstCall = new CallSummary(
                CallState.Ringing,
                7,
                Incoming: true,
                Video: false,
                CallId: "call-one",
                ActionToken: "token-one");
            var secondCall = firstCall with
            {
                CallId = "call-two",
                ActionToken = "token-two",
            };
            if (!CallPolicy.ShouldAutoOpen(lifecycleFrame, firstCall, null, out var firstKey)
                || CallPolicy.ShouldAutoOpen(lifecycleFrame, firstCall, firstKey, out _)
                || !CallPolicy.ShouldAutoOpen(lifecycleFrame, secondCall, firstKey, out _)
                || CallPolicy.ShouldAutoOpen(
                    lifecycleFrame,
                    firstCall with { State = CallState.Ended },
                    firstKey,
                    out _))
            {
                return "call auto-open identity did not follow the opaque call id";
            }

            var switchedFrame = lifecycleFrame with
            {
                Account = new AccountSummary("other-account", "Other"),
            };
            string? switchedKey;
            var switchOpened = CallPolicy.ShouldAutoOpen(
                switchedFrame,
                firstCall,
                firstKey,
                out switchedKey);
            if (switchOpened)
            {
                return "an account switch reopened the same unchanged call";
            }

            var settings = WhatBarSettings.Default;
            var projected = CallPolicy.Project(source.Current, settings);
            if (projected is null
                || projected.ChatId != "alpha"
                || CallPolicy.Title(source.Current, projected) != "Alpha")
            {
                return "the call policy did not resolve the authorized caller";
            }

            var hiddenDetails = CallPolicy.Project(
                source.Current,
                settings with { ShowCallerDetails = false });
            if (hiddenDetails is null
                || !hiddenDetails.Anonymous
                || hiddenDetails.ChatId is not null
                || hiddenDetails.CallerName is not null
                || CallPolicy.Title(source.Current, hiddenDetails) != "Incoming call")
            {
                return "S-043 off did not make the call anonymous";
            }

            if (CallPolicy.Project(
                    source.Current,
                    settings with { ShowIncomingCallAlerts = false }) is not null)
            {
                return "S-042 off still exposed a call";
            }

            // WhatBar's future control sends one exact-call command over the
            // existing authenticated command pipe. It never retries and has
            // no generic action surface.
            var actionClient = new ZapFastCallActionClient(discovery);
            var actionResult = await actionClient
                .SendAsync(
                    "probe-account",
                    "opaque-call",
                    "opaque-token",
                    10,
                    answer: true)
                .ConfigureAwait(false);
            if (!actionResult.Accepted
                || actionResult.Outcome != CallActionOutcome.AcceptedForDispatch
                || server.CallActionRequests.Count != 1
                || server.CallActionRequests[0] is not
                {
                    AccountId: "probe-account",
                    CallId: "opaque-call",
                    Token: "opaque-token",
                    Generation: 10,
                    Answer: true,
                })
            {
                return "the exact-call client did not send the expected one-shot request";
            }

            server.CallActionResponse =
                "{\"ok\":false,\"outcome\":\"rejected\",\"error\":\"synthetic rejection\"}";
            var rejectedAction = await actionClient
                .SendAsync(
                    "probe-account",
                    "call-rejected",
                    "token-rejected",
                    10,
                    answer: false)
                .ConfigureAwait(false);
            if (rejectedAction.Outcome != CallActionOutcome.Rejected
                || server.CallActionRequests.Count != 2)
            {
                return "an explicit call-action rejection was not reported as rejected";
            }

            // A response timeout after the request was written is never a
            // definite rejection; it is unknown and must not be retried.
            server.CallActionResponse =
                "{\"ok\":true,\"outcome\":\"accepted\",\"error\":null}";
            server.CallActionDelayMs = 300;
            var timedOutClient = new ZapFastCallActionClient(
                discovery,
                TimeSpan.FromMilliseconds(100));
            var timedOutAction = await timedOutClient
                .SendAsync(
                    "probe-account",
                    "call-timeout",
                    "token-timeout",
                    10,
                    answer: true)
                .ConfigureAwait(false);
            if (timedOutAction.Outcome != CallActionOutcome.OutcomeUnknown
                || server.CallActionRequests.Count != 3)
            {
                return "a call-action timeout was misreported as a definite result";
            }

            var unavailableClient = new ZapFastCallActionClient(
                Path.Combine(root, "missing-bridge.json"));
            var unavailable = await unavailableClient
                .SendAsync("probe-account", "call-missing", "token-missing", 10, true)
                .ConfigureAwait(false);
            if (unavailable.Outcome != CallActionOutcome.Rejected)
            {
                return "an unavailable bridge was not rejected before dispatch";
            }

            // A newer ended snapshot wins; an older ringing snapshot must never
            // revive it.
            server.Publish(Snapshot(
                sequence: 11,
                account: "probe-account",
                call: Call(
                    generation: 10,
                    state: "ended",
                    chat: "alpha",
                    anonymous: false,
                    outcome: "missed")));
            if (!await WaitAsync(
                    () => source.Current.Call is { State: CallState.Ended },
                    "the ended call").ConfigureAwait(false))
            {
                return "the ended call projection was not parsed";
            }

            server.Publish(Snapshot(
                sequence: 10,
                account: "probe-account",
                call: Call(
                    generation: 10,
                    state: "ringing",
                    chat: "alpha",
                    anonymous: false)));
            await Task.Delay(150).ConfigureAwait(false);
            if (source.Current.Call is not { State: CallState.Ended })
            {
                return "an older ringing snapshot revived an ended call";
            }

            // A locked chat is anonymous even when the source accidentally
            // carries its id; the policy is the last line of defence.
            server.Publish(Snapshot(
                sequence: 12,
                account: "probe-account",
                call: Call(
                    generation: 11,
                    state: "ringing",
                    chat: "locked-chat",
                    anonymous: true),
                lockedChat: true));
            if (!await WaitAsync(
                    () => source.Current.Call is { Generation: 11 },
                    "the locked-chat call").ConfigureAwait(false))
            {
                return "the locked-chat call projection was not parsed";
            }

            var locked = CallPolicy.Project(source.Current, settings);
            if (locked is null
                || !locked.Anonymous
                || locked.ChatId is not null
                || locked.CallerName is not null
                || string.IsNullOrWhiteSpace(locked.ActionToken)
                || source.Current.Call?.ChatId is not null)
            {
                return "a locked-chat call disclosed identity";
            }

            // Disconnect retires the call identity; the policy withholds the
            // generic state instead of leaving stale caller data on screen.
            server.Publish(Snapshot(
                sequence: 13,
                account: "probe-account",
                state: "disconnected",
                call: Call(
                    generation: 11,
                    state: "ringing",
                    chat: "locked-chat",
                    anonymous: true)));
            if (!await WaitAsync(
                    () => source.Current.Availability == WhatsAppAvailability.Disconnected,
                    "the disconnected state").ConfigureAwait(false))
            {
                return "the disconnected call snapshot was not parsed";
            }

            if (source.Current.Call?.ChatId is not null
                || CallPolicy.Project(source.Current, settings) is not null)
            {
                return "a disconnected snapshot retained a call identity or alert";
            }

            // Account replacement drops the old call projection.
            server.Publish(Snapshot(
                sequence: 14,
                account: "other-account",
                call: null));
            if (!await WaitAsync(
                    () => source.Current.Account?.AccountId == "other-account",
                    "the account switch").ConfigureAwait(false))
            {
                return "the account switch did not reach the source";
            }

            if (source.Current.Call is not null
                || CallPolicy.Project(source.Current, settings) is not null)
            {
                return "an account switch retained the previous account's call";
            }

            // App lock may show only a generic anonymous call.
            server.Publish(new
            {
                schema = 1,
                sequence = 15,
                generated_at = 1_700_000_015,
                state = "locked",
                locked = true,
                account = (object?)null,
                chats = Array.Empty<object>(),
                foreground = false,
                foreground_chat = (string?)null,
                notification_owner = "zapfast",
                call = Call(
                    generation: 11,
                    state: "ringing",
                    chat: "locked-chat",
                    anonymous: true),
            });
            if (!await WaitAsync(
                    () => source.Current.Availability == WhatsAppAvailability.Locked,
                    "the app lock").ConfigureAwait(false))
            {
                return "the locked call snapshot was not parsed";
            }

            var lockedApp = CallPolicy.Project(source.Current, settings);
            if (source.Current.Call?.ChatId is not null
                || lockedApp is null
                || !lockedApp.Anonymous
                || lockedApp.ActionToken is not null
                || CallPolicy.Title(source.Current, lockedApp) != "Incoming call")
            {
                return "app lock exposed call identity";
            }

            // An unknown call state is not a ringing call.
            server.Publish(Snapshot(
                sequence: 16,
                account: "other-account",
                call: Call(
                    generation: 12,
                    state: "unknown",
                    chat: null,
                    anonymous: true)));
            if (!await WaitAsync(
                    () => source.Current.Call is { State: CallState.Unknown },
                    "the unknown call").ConfigureAwait(false))
            {
                return "the unknown call state was not parsed";
            }

            if (CallPolicy.Project(source.Current, settings) is not null)
            {
                return "an unknown call state was presented as ringing";
            }

            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<bool> WaitAsync(
        Func<bool> condition,
        string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        Console.Error.WriteLine($"callprobe timed out waiting for {what}");
        return false;
    }

    private static object Snapshot(
        long sequence,
        string account,
        object? call,
        string state = "connected",
        bool lockedChat = false) => new
    {
        schema = 1,
        sequence,
        generated_at = 1_700_000_000 + sequence,
        state,
        locked = false,
        account = new
        {
            id = account,
            label = account,
            multiple = false,
        },
        chats = new object[]
        {
            new
            {
                id = "alpha",
                name = "Alpha",
                preview = "synthetic",
                last_activity = 1_700_000_000,
                unread = 1,
                marked_unread = false,
                muted = false,
                archived = false,
                locked = false,
                pinned = false,
                pinned_at = 0,
            },
            new
            {
                id = "locked-chat",
                name = "Locked chat",
                preview = "synthetic",
                last_activity = 1_700_000_000,
                unread = 1,
                marked_unread = false,
                muted = false,
                archived = false,
                locked = lockedChat,
                pinned = false,
                pinned_at = 0,
            },
        },
        foreground = false,
        foreground_chat = (string?)null,
        notification_owner = "zapfast",
        call,
    };

    private static object Call(
        long generation,
        string state,
        string? chat,
        bool anonymous,
        string? outcome = null,
        string? id = null,
        string? token = null) => new
    {
        schema = 1,
        generation,
        id = id ?? $"call-{generation}-{chat ?? "none"}",
        token = token ?? (state == "ringing"
            ? $"token-{generation}-{chat ?? "none"}"
            : null),
        state,
        direction = "incoming",
        video = true,
        chat,
        caller = (string?)null,
        outcome,
        anonymous,
    };
}
