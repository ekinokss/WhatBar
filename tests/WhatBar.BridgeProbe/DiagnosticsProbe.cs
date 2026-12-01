using System.Text.Json;
using WhatBar.Core.Diagnostics;
using WhatBar.Core.Settings;

namespace WhatBar.BridgeProbe;

/// <summary>
/// Deterministic checks for the bounded WhatBar diagnostic store and the
/// committed-vs-draft settings distinction.
/// </summary>
internal static class DiagnosticsProbe
{
    public static async Task<int> RunAsync()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "WhatBarM5AArtifacts",
            "diagnostics-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            var now = new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);
            var exportDirectory = Path.Combine(root, "exports");
            var store = new DiagnosticLogStore(
                Path.Combine(root, "internal"),
                TimeSpan.FromMinutes(10),
                1024,
                () => now,
                exportDirectory);

            if (store.Enabled
                || await store.WriteAsync(DiagnosticEvent.Start)
                || (await store.ExportAsync()).Status != DiagnosticExportStatus.NoLogs)
            {
                return Program.Fail("diagnostics were not default-off and empty");
            }

            if (!(await store.SetCommittedEnabledAsync(true)).Success || !store.Enabled)
            {
                return Program.Fail("committed diagnostics could not be enabled");
            }

            for (var index = 0; index < 8; index++)
            {
                now = now.AddSeconds(1);
                if (!await store.WriteAsync(DiagnosticEvent.SnapshotApplied))
                {
                    return Program.Fail("an allowlisted diagnostic event was not written");
                }
            }

            if (await store.WriteAsync((DiagnosticEvent)999))
            {
                return Program.Fail("an unknown diagnostic event was accepted");
            }

            var internalLines = File.ReadAllLines(store.InternalPath);
            if (internalLines.Length != 8
                || internalLines.Any(line => !IsAllowlisted(line))
                || internalLines.Any(line => line.Contains("fixture-account", StringComparison.Ordinal)))
            {
                return Program.Fail("diagnostic records were not categorical-only");
            }

            var exported = await store.ExportAsync();
            if (exported.Status != DiagnosticExportStatus.Exported
                || string.IsNullOrWhiteSpace(exported.Path)
                || !File.Exists(exported.Path)
                || File.ReadAllLines(exported.Path).Any(line => !IsAllowlisted(line)))
            {
                return Program.Fail("explicit diagnostic export failed or was not filtered");
            }

            var exportedPath = exported.Path!;
            now = now.AddMinutes(20);
            await store.WriteAsync(DiagnosticEvent.Start);
            if (File.ReadAllLines(store.InternalPath).Length > 1)
            {
                return Program.Fail("diagnostic age retention did not prune old records");
            }

            now = now.AddMinutes(1);
            for (var index = 0; index < 80; index++)
            {
                await store.WriteAsync(DiagnosticEvent.MessageSuppressed);
            }

            if (new FileInfo(store.InternalPath).Length > 1024)
            {
                return Program.Fail("diagnostic size retention exceeded its cap");
            }

            if (!(await store.SetCommittedEnabledAsync(false)).Success
                || File.Exists(store.InternalPath)
                || !File.Exists(exportedPath)
                || await store.WriteAsync(DiagnosticEvent.Error))
            {
                return Program.Fail("committed disable did not delete owned records or preserve exports");
            }

            await Task.Delay(50);
            if (File.Exists(store.InternalPath))
            {
                return Program.Fail("a diagnostic write resurrected deleted records");
            }

            if (!(await store.SetCommittedEnabledAsync(true)).Success)
            {
                return Program.Fail("diagnostics could not be re-enabled for the race test");
            }

            var writes = Enumerable.Range(0, 40)
                .Select(_ => store.WriteAsync(DiagnosticEvent.SnapshotApplied))
                .ToArray();
            var disable = store.SetCommittedEnabledAsync(false);
            await Task.WhenAll(writes);
            await disable;
            if (File.Exists(store.InternalPath) || store.Enabled)
            {
                return Program.Fail("a concurrent write survived committed disable");
            }

            // Burst: Log must bound outstanding writes and the store must keep
            // a hard size cap without scanning per event.
            var burstStore = new DiagnosticLogStore(
                Path.Combine(root, "burst"),
                TimeSpan.FromDays(1),
                512,
                () => now,
                Path.Combine(root, "burst-exports"));
            if (!(await burstStore.SetCommittedEnabledAsync(true)).Success)
            {
                return Program.Fail("burst diagnostics could not be enabled");
            }
            for (var index = 0; index < 500; index++)
            {
                burstStore.Log(DiagnosticEvent.MessageSuppressed);
            }
            await Task.Delay(300);
            if (!burstStore.Enabled
                || (File.Exists(burstStore.InternalPath)
                    && new FileInfo(burstStore.InternalPath).Length > 512))
            {
                return Program.Fail("diagnostic burst exceeded its bound or disabled logging");
            }
            await burstStore.DisposeAsync();

            // Concurrent exports from two instances must never overwrite one
            // another.
            var exportA = new DiagnosticLogStore(
                Path.Combine(root, "export-a"),
                TimeSpan.FromDays(1),
                4096,
                () => now,
                Path.Combine(root, "shared-exports"));
            var exportB = new DiagnosticLogStore(
                Path.Combine(root, "export-b"),
                TimeSpan.FromDays(1),
                4096,
                () => now,
                Path.Combine(root, "shared-exports"));
            await exportA.SetCommittedEnabledAsync(true);
            await exportB.SetCommittedEnabledAsync(true);
            await exportA.WriteAsync(DiagnosticEvent.Start);
            await exportB.WriteAsync(DiagnosticEvent.Start);
            var ownExports = await Task.WhenAll(
                exportA.ExportAsync(),
                exportB.ExportAsync());
            if (ownExports.Any(exportedItem =>
                    exportedItem.Status != DiagnosticExportStatus.Exported
                    || string.IsNullOrWhiteSpace(exportedItem.Path)
                    || !File.Exists(exportedItem.Path))
                || string.Equals(
                    ownExports[0].Path,
                    ownExports[1].Path,
                    StringComparison.OrdinalIgnoreCase))
            {
                return Program.Fail("concurrent diagnostic exports collided");
            }
            await exportA.DisposeAsync();
            await exportB.DisposeAsync();

            // A failed retention rewrite must stop logging and leave a
            // truthful availability failure rather than growing forever.
            var retentionStore = new DiagnosticLogStore(
                Path.Combine(root, "retention"),
                TimeSpan.FromDays(1),
                256,
                () => now,
                Path.Combine(root, "retention-exports"));
            await retentionStore.SetCommittedEnabledAsync(true);
            for (var index = 0; index < 12; index++)
            {
                await retentionStore.WriteAsync(DiagnosticEvent.MessageSuppressed);
            }
            Directory.CreateDirectory(retentionStore.InternalPath + ".tmp");
            await retentionStore.WriteAsync(DiagnosticEvent.Start);
            var retention = await retentionStore.GetAvailabilityAsync();
            if (retentionStore.Enabled
                || retention.Failure is null
                || !retention.HasRecords)
            {
                return Program.Fail("retention failure was not surfaced or did not stop writes");
            }
            var beforeGrowth = new FileInfo(retentionStore.InternalPath).Length;
            if (await retentionStore.WriteAsync(DiagnosticEvent.Error)
                || new FileInfo(retentionStore.InternalPath).Length != beforeGrowth)
            {
                return Program.Fail("retention failure allowed further growth");
            }
            await retentionStore.DisposeAsync();

            // A committed disable that cannot delete the internal file must say
            // so and report the records that remain.
            var deleteStore = new DiagnosticLogStore(
                Path.Combine(root, "delete-failure"),
                TimeSpan.FromDays(1),
                4096,
                () => now,
                Path.Combine(root, "delete-exports"));
            await deleteStore.SetCommittedEnabledAsync(true);
            await deleteStore.WriteAsync(DiagnosticEvent.Start);
            File.SetAttributes(deleteStore.InternalPath, FileAttributes.ReadOnly);
            var failedDelete = await deleteStore.SetCommittedEnabledAsync(false);
            var deleteAvailability = await deleteStore.GetAvailabilityAsync();
            if (failedDelete.Success
                || !deleteAvailability.HasRecords
                || deleteAvailability.Failure is null)
            {
                return Program.Fail("failed committed deletion was reported as success");
            }
            File.SetAttributes(deleteStore.InternalPath, FileAttributes.Normal);
            await deleteStore.SetCommittedEnabledAsync(false);
            await deleteStore.DisposeAsync();

            var tracker = new SettingsCommitTracker(
                "{\"enableDiagnosticLogging\":true}");
            var draft = tracker.Observe(
                "{\"enableDiagnosticLogging\":false}",
                "{\"enableDiagnosticLogging\":true}");
            var committedOff = tracker.Observe(
                "{\"enableDiagnosticLogging\":false}",
                "{\"enableDiagnosticLogging\":false}");
            var cancel = tracker.Observe(
                "{\"enableDiagnosticLogging\":true}",
                "{\"enableDiagnosticLogging\":false}");
            var cancelledOn = new SettingsCommitTracker(
                "{\"enableDiagnosticLogging\":true}").Observe(
                "{\"enableDiagnosticLogging\":true}",
                "{\"enableDiagnosticLogging\":true}");
            var draftOn = new SettingsCommitTracker(
                "{\"enableDiagnosticLogging\":false}").Observe(
                "{\"enableDiagnosticLogging\":true}",
                "{\"enableDiagnosticLogging\":false}");
            if (draft.IsCommitted
                || draft.DiagnosticsChanged
                || !committedOff.IsCommitted
                || !committedOff.DiagnosticsChanged
                || committedOff.DiagnosticsEnabled
                || cancel.IsCommitted
                || cancel.DiagnosticsChanged
                || !cancelledOn.IsCommitted
                || cancelledOn.DiagnosticsChanged
                || draftOn.IsCommitted
                || draftOn.DiagnosticsChanged)
            {
                return Program.Fail("committed and draft diagnostic settings were not distinguished");
            }

            await store.DisposeAsync();
            Console.WriteLine("PASS: diagnostics default off, allowlisted, bounded, exportable and non-resurrecting");
            return 0;
        }
        catch (Exception)
        {
            return Program.Fail("diagnostic probe failed with an exception");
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

    private static bool IsAllowlisted(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var names = root.EnumerateObject().Select(property => property.Name).OrderBy(name => name);
            if (!names.SequenceEqual(new[] { "at", "event", "outcome" }))
            {
                return false;
            }

            var eventName = root.GetProperty("event").GetString();
            var outcome = root.GetProperty("outcome").GetString();
            return Enum.TryParse<DiagnosticEvent>(eventName, ignoreCase: true, out var parsedEvent)
                && Enum.IsDefined(typeof(DiagnosticEvent), parsedEvent)
                && Enum.TryParse<DiagnosticOutcome>(outcome, ignoreCase: true, out var parsedOutcome)
                && Enum.IsDefined(typeof(DiagnosticOutcome), parsedOutcome);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
