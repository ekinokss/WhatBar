using System.Diagnostics;
using System.Text;

namespace WhatBar.Widget.Standalone;

/// <summary>
/// Runs one fixed, read-only Windows PowerShell command from the system
/// installation. The executable path is explicit, execution-policy overrides
/// are not used, output and error are both drained, and the child process tree
/// is killed when the caller cancels or the bounded timeout expires.
/// </summary>
internal static class TrustedPowerShell
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    public static string ExecutablePath
    {
        get
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrWhiteSpace(windows)
                || !Path.IsPathFullyQualified(windows))
            {
                throw new InvalidOperationException("The Windows directory could not be resolved.");
            }

            var path = Path.GetFullPath(Path.Combine(
                windows,
                "System32",
                "WindowsPowerShell",
                "v1.0",
                "powershell.exe"));
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Windows PowerShell was not found.", path);
            }

            return path;
        }
    }

    public static async Task<(int ExitCode, string StandardOutput, string StandardError)> RunAsync(
        string script,
        CancellationToken cancellationToken,
        TimeSpan? timeout = null)
    {
        var executable = ExecutablePath;
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            },
        };
        process.StartInfo.ArgumentList.Add("-NoLogo");
        process.StartInfo.ArgumentList.Add("-NoProfile");
        process.StartInfo.ArgumentList.Add("-NonInteractive");
        process.StartInfo.ArgumentList.Add("-EncodedCommand");
        process.StartInfo.ArgumentList.Add(encoded);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? DefaultTimeout);
        try
        {
            process.Start();
            var stdout = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var stderr = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            return (process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Kill(process);
            throw new TimeoutException("The Windows package query timed out.");
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }
        catch
        {
            Kill(process);
            throw;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(2000);
            }
        }
        catch
        {
            // The process may have exited between the check and the kill.
        }
    }
}
