using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WhatBar.Installer;

/// <summary>
/// Reads and writes the exact Windows Credential Manager entries used by the
/// pinned ZapFast archive encryption. The entry is a generic credential with
/// target <c>archive-&lt;sha256(parent path)&gt;.rocks.zapfast.ZapFast</c> and a
/// raw 32-byte secret. Secrets are never logged or returned to UI code.
/// </summary>
public static class WindowsCredentialStore
{
    public const string ServiceName = "rocks.zapfast.ZapFast";
    public const string CredentialKind = "windows-credential-manager";
    private const int CredTypeGeneric = 1;
    private const uint CredPersistEnterprise = 3;
    private const int ErrorNotFound = 1168;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint OpenExisting = 3;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint FileShareDelete = 0x00000004;
    private const uint VolumeNameDos = 0x00000000;

    public static string TargetForStateDirectory(string stateDirectory)
    {
        var canonical = CanonicalizeDirectory(stateDirectory);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        var identity = "archive-" + Convert.ToHexString(digest).ToLowerInvariant();
        return identity + "." + ServiceName;
    }

    public static string UserForStateDirectory(string stateDirectory)
    {
        var target = TargetForStateDirectory(stateDirectory);
        return target[..target.IndexOf('.')];
    }

    public static byte[] ReadSecret(string target)
    {
        if (!CredReadW(target, CredTypeGeneric, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == ErrorNotFound)
            {
                throw new CredentialNotFoundException(
                    "The archive is encrypted but its Windows Credential Manager entry is missing: " + target);
            }
            throw new Win32Exception(error, "Windows Credential Manager could not read the archive key.");
        }
        try
        {
            var credential = Marshal.PtrToStructure<CREDENTIALW>(pointer);
            if (credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0)
            {
                return [];
            }
            var secret = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, secret, 0, secret.Length);
            return secret;
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public static void WriteSecret(string target, string userName, byte[] secret)
    {
        if (secret.Length is 0 or > 5120)
        {
            throw new ArgumentException("The credential secret length is not supported.", nameof(secret));
        }
        var targetPointer = Marshal.StringToCoTaskMemUni(target);
        var userPointer = Marshal.StringToCoTaskMemUni(userName);
        var copy = secret.ToArray();
        var blob = Marshal.AllocCoTaskMem(copy.Length);
        try
        {
            Marshal.Copy(copy, 0, blob, copy.Length);
            var credential = new CREDENTIALW
            {
                Type = CredTypeGeneric,
                TargetName = targetPointer,
                UserName = userPointer,
                CredentialBlob = blob,
                CredentialBlobSize = (uint)secret.Length,
                Persist = CredPersistEnterprise,
            };
            if (!CredWriteW(ref credential, 0))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(), "Windows Credential Manager could not write the archive key.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(copy);
            ZeroUnmanaged(blob, copy.Length);
            Marshal.FreeCoTaskMem(blob);
            Marshal.FreeCoTaskMem(userPointer);
            Marshal.FreeCoTaskMem(targetPointer);
        }
    }

    public static bool Delete(string target)
    {
        if (CredDeleteW(target, CredTypeGeneric, 0))
        {
            return true;
        }
        return Marshal.GetLastWin32Error() == ErrorNotFound;
    }

    public static byte[] Protect(byte[] secret) =>
        Transform(secret, protect: true);

    public static byte[] Unprotect(byte[] protectedSecret) =>
        Transform(protectedSecret, protect: false);

    private static byte[] Transform(byte[] input, bool protect)
    {
        var entropy = Encoding.UTF8.GetBytes("WhatBar.Backup.v2");
        var inputBlob = Blob(input);
        var entropyBlob = Blob(entropy);
        var output = default(DATA_BLOB);
        try
        {
            var ok = protect
                ? CryptProtectData(ref inputBlob, null, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, 0x1, ref output)
                : CryptUnprotectData(ref inputBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, 0x1, ref output);
            if (!ok)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    protect ? "Windows could not protect the recovery credential." : "Windows could not unprotect the recovery credential.");
            }
            var result = new byte[output.cbData];
            Marshal.Copy(output.pbData, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (inputBlob.pbData != IntPtr.Zero)
            {
                ZeroUnmanaged(inputBlob.pbData, inputBlob.cbData);
                Marshal.FreeHGlobal(inputBlob.pbData);
            }
            if (entropyBlob.pbData != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(entropyBlob.pbData);
            }
            if (output.pbData != IntPtr.Zero)
            {
                LocalFree(output.pbData);
            }
        }
    }

    private static void ZeroUnmanaged(IntPtr pointer, int length)
    {
        if (pointer == IntPtr.Zero || length <= 0)
        {
            return;
        }
        for (var index = 0; index < length; index++)
        {
            Marshal.WriteByte(pointer, index, 0);
        }
    }

    private static DATA_BLOB Blob(byte[] value)
    {
        var pointer = Marshal.AllocHGlobal(value.Length);
        Marshal.Copy(value, 0, pointer, value.Length);
        return new DATA_BLOB { cbData = value.Length, pbData = pointer };
    }

    private static string CanonicalizeDirectory(string path)
    {
        using var handle = CreateFileW(
            path,
            0,
            FileShareRead | FileShareWrite | FileShareDelete,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics,
            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The ZapFast state directory could not be opened.");
        }
        var buffer = new StringBuilder(1024);
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, VolumeNameDos);
        if (length == 0 || length >= buffer.Capacity)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "The ZapFast state directory path could not be resolved.");
        }
        return buffer.ToString().TrimEnd('\\');
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIALW
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref CREDENTIALW credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB dataIn,
        string? description,
        ref DATA_BLOB optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        ref DATA_BLOB dataOut);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB dataIn,
        IntPtr description,
        ref DATA_BLOB optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        ref DATA_BLOB dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle file,
        StringBuilder filePath,
        uint filePathLength,
        uint flags);
}

public sealed class CredentialNotFoundException(string message) : Exception(message);
