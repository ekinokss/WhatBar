namespace WhatBar.Installer;

/// <summary>
/// Normalises paths and rejects traversal, overlap and reparse-point hazards
/// before a program directory is copied, moved or deleted.
/// </summary>
public static class PathSafety
{
    public static string Canonical(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0'))
        {
            throw new ArgumentException("A non-empty path is required.", nameof(path));
        }
        var full = Path.GetFullPath(path).TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(full) || Path.GetPathRoot(full)?.TrimEnd('\\') == full)
        {
            throw new ArgumentException($"A filesystem root is not a valid program path: {path}", nameof(path));
        }
        return full;
    }

    public static bool Overlaps(string left, string right)
    {
        var a = Canonical(left);
        var b = Canonical(right);
        return a.Equals(b, StringComparison.OrdinalIgnoreCase)
            || a.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase)
            || b.StartsWith(a + "\\", StringComparison.OrdinalIgnoreCase);
    }

    public static void EnsureNoReparsePoints(IInstallerFileSystem fileSystem, string path)
    {
        var full = Canonical(path);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            throw new InvalidOperationException($"Cannot resolve the volume root for {path}");
        }
        var current = root;
        foreach (var part in full[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (!fileSystem.FileExists(current) && !fileSystem.DirectoryExists(current))
            {
                break;
            }
            if (fileSystem.IsReparsePoint(current))
            {
                throw new InvalidOperationException($"Refusing a reparse-point path component: {current}");
            }
        }
    }

    public static void EnsureProgramDirectory(
        IInstallerFileSystem fileSystem,
        string path,
        params string[] allowedRoots)
    {
        var canonical = Canonical(path);
        PathSafety.EnsureNoReparsePoints(fileSystem, canonical);
        if (!allowedRoots.Any(root => IsUnderOrEqual(canonical, Canonical(root))))
        {
            throw new InvalidOperationException($"Refusing an unowned program path: {canonical}");
        }
    }

    public static bool IsUnderOrEqual(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
}
