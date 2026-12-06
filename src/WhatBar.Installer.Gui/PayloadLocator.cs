using WhatBar.Installer;

namespace WhatBar.Installer.Gui;

/// <summary>
/// Finds the compatible backend payload next to the setup utility so ordinary
/// users do not have to type a path that is already part of the release.
/// Explicit engine validation still governs every candidate.
/// </summary>
internal static class PayloadLocator
{
    public static IReadOnlyList<string> Find(string baseDirectory)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(baseDirectory) || !Directory.Exists(baseDirectory))
        {
            return found;
        }

        AddIfPayload(baseDirectory, found);
        var normalizedBase = baseDirectory.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        var parent = Directory.GetParent(normalizedBase)?.FullName;
        if (!string.IsNullOrWhiteSpace(parent))
        {
            AddIfPayload(parent, found);
            try
            {
                foreach (var directory in Directory.EnumerateDirectories(parent))
                {
                    AddIfPayload(directory, found);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(baseDirectory))
            {
                AddIfPayload(directory, found);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return found
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddIfPayload(string directory, List<string> found)
    {
        if (File.Exists(Path.Combine(directory, InstallerPaths.PayloadManifestName)))
        {
            found.Add(Path.GetFullPath(directory));
        }
    }
}
