using System.Security.Cryptography;
using System.Text;

namespace WhatBar.Installer;

/// <summary>
/// The production filesystem operations, shared by the real environment and
/// the isolated real-filesystem probe. It never follows a reparse point while
/// copying or enumerating a program tree.
/// </summary>
public sealed class InstallerFileSystem : IInstallerFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public string? ReadAllText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public byte[]? ReadAllBytes(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void WriteAllText(string path, string text)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrWhiteSpace(parent))
        {
            Directory.CreateDirectory(parent);
        }
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public IReadOnlyList<string> EnumerateFiles(string path, bool recursive)
    {
        var result = new List<string>();
        if (!Directory.Exists(path))
        {
            return result;
        }
        Walk(path, recursive, result);
        return result;
    }

    public string? GetFileSha256(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public long? GetFileSize(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void CopyDirectory(string source, string destination)
    {
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException(source);
        }
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new IOException($"The staging destination already exists: {destination}");
        }
        CopyTree(source, destination);
    }

    public void MoveDirectory(string source, string destination)
    {
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException(source);
        }
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new IOException($"The move destination already exists: {destination}");
        }
        Directory.Move(source, destination);
    }

    public void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    public bool IsReparsePoint(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return false;
            }
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void Walk(string directory, bool recursive, List<string> result)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException($"Refusing to traverse a reparse point: {directory}");
        }
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException($"Refusing a reparse-point file: {file}");
            }
            result.Add(file);
        }
        if (!recursive)
        {
            return;
        }
        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            Walk(child, recursive: true, result);
        }
    }

    private void CopyTree(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException($"Refusing to copy a reparse point: {source}");
        }
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException($"Refusing a reparse-point file: {file}");
            }
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: false);
        }
        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }
}
