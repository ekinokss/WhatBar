namespace WhatBar.Core.Models;

/// <summary>The explicit outcome of a user-requested ZapFast chat navigation.</summary>
public sealed record ChatOpenResult(bool Success, string? Error = null)
{
    public static ChatOpenResult Opened() => new(true);

    public static ChatOpenResult Failed(string error) => new(false, error);
}
