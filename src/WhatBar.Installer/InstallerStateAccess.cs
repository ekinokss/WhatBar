using System.Security.AccessControl;
using System.Security.Principal;

namespace WhatBar.Installer;

/// <summary>
/// The installer state directory is per-user, but installations created by an
/// elevated or older setup can carry a DACL whose only user entry is a
/// transient logon-session SID. That SID changes at the next logon, leaving the
/// journal and lock inaccessible to the normal user. This helper enforces a
/// persistent current-user SID on the state directory and its existing
/// children. It never touches the WhatsApp profile or the recovery backup.
/// </summary>
public static class InstallerStateAccess
{
    public const string RepairCommandName = "repair-state";

    public static void EnsureAccessible(string localAppData)
    {
        var path = InstallerPaths.InstallerStateDirectory(localAppData);
        var existed = Directory.Exists(path);
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            throw RepairRequired(path, error);
        }
        if (!existed)
        {
            try
            {
                ApplyAcl(path, recursive: false);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or PrivilegeNotHeldException)
            {
                throw RepairRequired(path, error);
            }
        }

        if (CanWrite(path) && JournalReadable(path))
        {
            return;
        }

        try
        {
            ApplyAcl(path, recursive: true);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or PrivilegeNotHeldException)
        {
            throw RepairRequired(path, error);
        }

        if (!CanWrite(path) || !JournalReadable(path))
        {
            throw RepairRequired(path, null);
        }
    }

    public static void EnsureCreated(string localAppData)
    {
        var path = InstallerPaths.InstallerStateDirectory(localAppData);
        if (Directory.Exists(path))
        {
            EnsureAccessible(localAppData);
            return;
        }
        try
        {
            Directory.CreateDirectory(path);
            ApplyAcl(path, recursive: false);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or PrivilegeNotHeldException)
        {
            throw RepairRequired(path, error);
        }
    }

    /// <summary>
    /// One-time elevated repair. It rewrites only the DACL of the installer
    /// state directory and its children; journal, lock and log contents are not
    /// modified. Existing non-transient entries are replaced by an explicit
    /// protected DACL for the persistent user SID, Administrators and SYSTEM.
    /// </summary>
    public static void Repair(string localAppData)
    {
        var path = InstallerPaths.InstallerStateDirectory(localAppData);
        Directory.CreateDirectory(path);
        ApplyAcl(path, recursive: true);
        if (!CanWrite(path) || !JournalReadable(path))
        {
            throw RepairRequired(path, null);
        }
    }

    /// <summary>Test hook for a synthetic stale state directory.</summary>
    internal static void RepairDirectory(string path)
    {
        Directory.CreateDirectory(path);
        ApplyAcl(path, recursive: true);
        if (!CanWrite(path) || !JournalReadable(path))
        {
            throw RepairRequired(path, null);
        }
    }

    public static bool CanWrite(string path)
    {
        var probe = Path.Combine(path, ".access-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(0);
            }
            File.Delete(probe);
            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public static bool JournalReadable(string path)
    {
        var journal = Path.Combine(path, "journal.json");
        if (!File.Exists(journal))
        {
            return true;
        }
        try
        {
            using var stream = new FileStream(
                journal, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    public static string Describe(string localAppData)
    {
        var path = InstallerPaths.InstallerStateDirectory(localAppData);
        try
        {
            var security = new DirectoryInfo(path).GetAccessControl();
            using var identity = WindowsIdentity.GetCurrent();
            var user = identity.User?.Value ?? "unknown";
            var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>()
                .Select(rule =>
                {
                    var sid = rule.IdentityReference.Value;
                    var transient = IsTransientLogonSession(sid) ? " transient" : string.Empty;
                    return $"{sid}:{rule.FileSystemRights}:{rule.AccessControlType}{transient}";
                });
            return $"owner={security.GetOwner(typeof(NTAccount))?.Value ?? "unknown"}; user_sid={user}; " +
                $"can_write={CanWrite(path)}; journal_readable={JournalReadable(path)}; rules={string.Join(",", rules)}";
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or IdentityNotMappedException)
        {
            return $"owner=unreadable; can_write={CanWrite(path)}; journal_readable={JournalReadable(path)}; " +
                $"error={error.GetType().Name}";
        }
    }

    public static bool IsTransientLogonSession(string sid) =>
        sid.StartsWith("S-1-5-5-", StringComparison.Ordinal);

    private static void ApplyAcl(string path, bool recursive)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User
            ?? throw new InvalidOperationException("The current Windows user has no security identifier.");
        var directorySecurity = BuildDirectorySecurity(user);
        new DirectoryInfo(path).SetAccessControl(directorySecurity);
        if (!recursive)
        {
            return;
        }
        foreach (var entry in Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories))
        {
            if (Directory.Exists(entry))
            {
                new DirectoryInfo(entry).SetAccessControl(BuildDirectorySecurity(user));
            }
            else
            {
                new FileInfo(entry).SetAccessControl(BuildFileSecurity(user));
            }
        }
    }

    private static DirectorySecurity BuildDirectorySecurity(SecurityIdentifier user)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        AddRule(security, user, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit);
        return security;
    }

    private static FileSecurity BuildFileSecurity(SecurityIdentifier user)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        AddRule(security, user, InheritanceFlags.None);
        return security;
    }

    private static void AddRule(FileSystemSecurity security, SecurityIdentifier user, InheritanceFlags inheritance)
    {
        security.AddAccessRule(new FileSystemAccessRule(
            user,
            FileSystemRights.FullControl,
            inheritance,
            PropagationFlags.None,
            AccessControlType.Allow));
        foreach (var sid in new[]
                 {
                     new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                     new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                 })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                inheritance,
                PropagationFlags.None,
                AccessControlType.Allow));
        }
    }

    private static InstallerStateAccessException RepairRequired(string path, Exception? inner)
    {
        var message =
            $"The installer state directory is not accessible to the current user: {path}. " +
            $"Run `WhatBar-Installer.exe {RepairCommandName}` once from an elevated prompt. " +
            "The repair changes only this directory's ACL; the installer journal and recovery data are preserved.";
        return inner is null
            ? new InstallerStateAccessException(message)
            : new InstallerStateAccessException(message + " " + inner.Message, inner);
    }
}

public sealed class InstallerStateAccessException : Exception
{
    public InstallerStateAccessException(string message) : base(message)
    {
    }

    public InstallerStateAccessException(string message, Exception inner) : base(message, inner)
    {
    }
}
