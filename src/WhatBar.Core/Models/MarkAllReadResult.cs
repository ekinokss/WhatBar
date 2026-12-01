namespace WhatBar.Core.Models;

/// <summary>The confirmed outcome of a user-requested global mark-all-read.</summary>
public enum MarkAllReadState
{
    Completed,
    Partial,
    Rejected,
    Uncertain,
}

/// <summary>
/// One global read result. No chat identifiers or message content cross the
/// bridge; the widget counter remains driven by the authoritative snapshot.
/// </summary>
public sealed record MarkAllReadResult(
    MarkAllReadState State,
    int Marked = 0,
    int LockedSkipped = 0,
    int Skipped = 0,
    int SyncFailed = 0,
    int PendingSync = 0,
    string? Error = null)
{
    public bool Succeeded => State is MarkAllReadState.Completed or MarkAllReadState.Partial;

    public static MarkAllReadResult Rejected(string error) =>
        new(MarkAllReadState.Rejected, Error: error);

    public static MarkAllReadResult Uncertain(string error) =>
        new(MarkAllReadState.Uncertain, Error: error);
}
