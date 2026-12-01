using WhatBar.Core.Models;

namespace WhatBar.Core.Data;

/// <summary>
/// Holds the newest authoritative snapshot for queued UI work. Source events
/// may outpace the UI thread; a callback must apply this latest value rather
/// than a snapshot captured when the callback was queued. That prevents an
/// older authorized frame from being rendered after a lock, disconnect or
/// account transition.
/// </summary>
public sealed class LatestSnapshotState
{
    private WhatsAppSnapshot? _latest;

    public WhatsAppSnapshot? Latest => Volatile.Read(ref _latest);

    public void Update(WhatsAppSnapshot snapshot) =>
        Volatile.Write(ref _latest, snapshot);
}
