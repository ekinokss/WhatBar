using System.Diagnostics;
using Microsoft.Win32;

namespace WhatBar.Widget.Standalone;

internal sealed record OnboardingPrerequisites(
    bool DotNetDesktop10,
    string DotNetDetail,
    bool VcRuntimeX64,
    string VcDetail)
{
    public bool Ready => DotNetDesktop10 && VcRuntimeX64;

    public static OnboardingPrerequisites Detect()
    {
        var dotnet = DetectDotNet();
        var vc = DetectVc();
        return new OnboardingPrerequisites(dotnet.Ok, dotnet.Detail, vc.Ok, vc.Detail);
    }

    private static (bool Ok, string Detail) DetectDotNet()
    {
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "dotnet", "shared", "Microsoft.WindowsDesktop.App"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "dotnet", "shared", "Microsoft.WindowsDesktop.App"),
        };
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
                    if (Version.TryParse(Path.GetFileName(directory), out var version) && version.Major == 10)
                    {
                        versions.Add(version);
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
        var best = versions.OrderByDescending(version => version).FirstOrDefault();
        return best is null
            ? (false, "Microsoft .NET 10 Desktop Runtime (x64) is not installed.")
            : (true, "Microsoft .NET 10 Desktop Runtime " + best + " (x64) is installed.");
    }

    private static (bool Ok, string Detail) DetectVc()
    {
        var dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "VCRUNTIME140.dll");
        try
        {
            if (File.Exists(dll))
            {
                var version = FileVersionInfo.GetVersionInfo(dll).FileVersion;
                if (Version.TryParse(version, out var parsed) && parsed.Major >= 14)
                {
                    return (true, "Microsoft Visual C++ 2015-2022 Redistributable (x64) " + version + " is installed.");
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
            if (key?.GetValue("Installed") is int installed && installed == 1)
            {
                return (true, "Microsoft Visual C++ 2015-2022 Redistributable (x64) is installed.");
            }
        }
        catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException)
        {
        }
        return (false, "Microsoft Visual C++ 2015-2022 Redistributable (x64) is not installed.");
    }
}
