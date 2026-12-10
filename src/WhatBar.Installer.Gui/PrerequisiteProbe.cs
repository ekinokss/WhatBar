using System.Diagnostics;
using Microsoft.Win32;

namespace WhatBar.Installer.Gui;

internal sealed record PrerequisiteState(
    bool DotNetDesktop10,
    string DotNetDetail,
    bool VcRuntimeX64,
    string VcDetail)
{
    public bool Ready => DotNetDesktop10 && VcRuntimeX64;

    public static PrerequisiteState Detect()
    {
        var dotnet = DetectDotNet();
        var vc = DetectVcRuntime();
        return new PrerequisiteState(dotnet.Ok, dotnet.Detail, vc.Ok, vc.Detail);
    }

    private static (bool Ok, string Detail) DetectDotNet()
    {
        var roots = new[]
        {
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "dotnet", "shared", "Microsoft.WindowsDesktop.App"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "dotnet", "shared", "Microsoft.WindowsDesktop.App"),
        }.Distinct(StringComparer.OrdinalIgnoreCase);
        var versions = new List<Version>();
        foreach (var root in roots)
        {
            try
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    if (Version.TryParse(Path.GetFileName(directory), out var version)
                        && version.Major == 10)
                    {
                        versions.Add(version);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        var best = versions.OrderByDescending(version => version).FirstOrDefault();
        return best is null
            ? (false, "Microsoft .NET 10 Desktop Runtime (x64) was not found.")
            : (true, "Microsoft .NET 10 Desktop Runtime " + best + " (x64)");
    }

    private static (bool Ok, string Detail) DetectVcRuntime()
    {
        var dll = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "VCRUNTIME140.dll");
        try
        {
            if (File.Exists(dll))
            {
                var version = FileVersionInfo.GetVersionInfo(dll).FileVersion;
                if (!string.IsNullOrWhiteSpace(version)
                    && Version.TryParse(version, out var parsed)
                    && parsed.Major >= 14)
                {
                    return (true, "Microsoft Visual C++ 2015-2022 Redistributable (x64) " + version);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
            var installed = key?.GetValue("Installed");
            if (installed is int value && value == 1)
            {
                return (true, "Microsoft Visual C++ 2015-2022 Redistributable (x64)");
            }
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException)
        {
        }
        return (false, "Microsoft Visual C++ 2015-2022 Redistributable (x64) was not found.");
    }
}
