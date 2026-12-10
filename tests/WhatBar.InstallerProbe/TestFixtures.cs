using System.Text.Json;
using WhatBar.Installer;

namespace WhatBar.InstallerProbe;

internal static class TestFixtures
{
    public const string Msix = @"C:\payload\WhatBar_0.1.0.0_x64.msix";
    public const string Source = @"C:\payload\zapfast";
    public const string SetupSource = @"C:\payload\WhatBar-Backend-Setup.exe";
    public const string MsixIdentityPublisher = "CN=WhatBar-Dev";

    public static void CreateMsix(
        FakeEnvironment environment,
        string path = Msix,
        string version = "0.1.0.0",
        string publisher = MsixIdentityPublisher)
    {
        CreateMsixCore(environment, path, version);
        environment.MsixIdentities[path] = new MsixIdentity(InstallerPaths.WhatBarPackageName, publisher, version, "x64");
    }

    public static void CreateMsix(
        RealFileEnvironment environment,
        string path = Msix,
        string version = "0.1.0.0",
        string publisher = MsixIdentityPublisher)
    {
        CreateMsixCore(environment, path, version);
        environment.MsixIdentities[path] = new MsixIdentity(InstallerPaths.WhatBarPackageName, publisher, version, "x64");
    }

    private static void CreateMsixCore(IInstallerEnvironment environment, string path, string version) =>
        environment.WriteAllText(path, "synthetic msix " + version);

    public static void CreateSetup(
        IInstallerEnvironment environment,
        string content = "synthetic consumer setup app",
        string path = SetupSource)
    {
        environment.CreateDirectory(Path.GetDirectoryName(path)!);
        environment.WriteAllText(path, content);
    }

    public static PayloadIdentity CreatePayload(
        IInstallerEnvironment environment,
        string directory,
        string version,
        IReadOnlyDictionary<string, string>? files = null)
    {
        files ??= new Dictionary<string, string>
        {
            ["zapfast.exe"] = "synthetic backend " + version,
            ["resources.dat"] = "synthetic resource " + version,
        };
        environment.CreateDirectory(directory);
        var declared = new List<object>();
        foreach (var (relative, content) in files)
        {
            var path = Path.Combine(directory, relative.Replace('/', '\\'));
            environment.CreateDirectory(Path.GetDirectoryName(path)!);
            environment.WriteAllText(path, content);
            SetVersion(environment, path, version);
            declared.Add(new
            {
                path = relative,
                size = environment.GetFileSize(path),
                sha256 = environment.GetFileSha256(path),
            });
        }
        var manifest = JsonSerializer.Serialize(new
        {
            schema = 1,
            component = "zapfast",
            version,
            files = declared,
        }, new JsonSerializerOptions { WriteIndented = true });
        environment.WriteAllText(Path.Combine(directory, InstallerPaths.PayloadManifestName), manifest);
        var identity = PayloadIdentityValidator.TryRead(environment, directory, out var error);
        if (identity is null) throw new InvalidOperationException("fixture payload invalid: " + error);
        return identity;
    }

    public static PayloadIdentity? CreatePayloadV2(
        IInstallerEnvironment environment,
        string directory,
        string version,
        string sourceTag = "v0.21.3",
        string sourceCommit = "a6f0f624a4a82dbdc5b0b08e721794fbe943348a",
        string toolchain = "1.98.0",
        string? binaryHashOverride = null,
        int compatibilityRevision = 1)
    {
        environment.CreateDirectory(directory);
        var files = new Dictionary<string, string>
        {
            ["zapfast.exe"] = "synthetic backend " + version,
            ["resources.dat"] = "synthetic resource " + version,
        };
        var declared = new List<object>();
        foreach (var (relative, content) in files)
        {
            var path = Path.Combine(directory, relative.Replace('/', '\\'));
            environment.WriteAllText(path, content);
            SetVersion(environment, path, version);
            declared.Add(new
            {
                path = relative,
                size = environment.GetFileSize(path),
                sha256 = environment.GetFileSha256(path),
            });
        }

        var executable = Path.Combine(directory, "zapfast.exe");
        var buildPath = Path.Combine(directory, PayloadIdentityValidator.BuildProvenanceName);
        environment.WriteAllText(buildPath, JsonSerializer.Serialize(new
        {
            schema = 1,
            component = "zapfast",
            version,
            source_tag = sourceTag,
            source_commit = sourceCommit,
            toolchain,
            compatibility_revision = compatibilityRevision,
            build_profile = "release",
            binary_sha256 = binaryHashOverride ?? environment.GetFileSha256(executable),
            source_manifest_sha256 = new string('B', 64),
            patch_set_sha256 = new string('C', 64),
        }, new JsonSerializerOptions { WriteIndented = true }));
        declared.Add(new
        {
            path = PayloadIdentityValidator.BuildProvenanceName,
            size = environment.GetFileSize(buildPath),
            sha256 = environment.GetFileSha256(buildPath),
        });

        var manifest = JsonSerializer.Serialize(new
        {
            schema = 2,
            component = "zapfast",
            version,
            build_provenance = PayloadIdentityValidator.BuildProvenanceName,
            files = declared,
        }, new JsonSerializerOptions { WriteIndented = true });
        environment.WriteAllText(Path.Combine(directory, InstallerPaths.PayloadManifestName), manifest);
        if (binaryHashOverride is not null)
        {
            return null;
        }
        var identity = PayloadIdentityValidator.TryRead(environment, directory, out var error);
        if (identity is null) throw new InvalidOperationException("fixture v2 payload invalid: " + error);
        return identity;
    }

    private static void SetVersion(IInstallerEnvironment environment, string path, string version)
    {
        switch (environment)
        {
            case FakeEnvironment fake:
                fake.Versions[path] = version;
                break;
            case RealFileEnvironment real:
                real.Versions[path] = version;
                break;
        }
    }

    public static void CreateCompatibility(FakeEnvironment environment, string version = "0.21.3")
    {
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        CreatePayload(environment, target, version);
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        environment.Versions[Path.Combine(target, "zapfast.exe")] = version;
    }

    public static void CreateCompatibility(RealFileEnvironment environment, string version = "0.21.3")
    {
        var target = InstallerPaths.ZapFastTargetDirectory(environment.LocalAppData);
        CreatePayload(environment, target, version);
        environment.WriteAllText(InstallerPaths.CompatibilityMarker(environment.LocalAppData),
            "WhatBar-compatible ZapFast. Updates are managed by WhatBar.\n");
        environment.Versions[Path.Combine(target, "zapfast.exe")] = version;
    }

    public static void AddProfile(IInstallerEnvironment environment)
    {
        environment.WriteAllText(
            Path.Combine(environment.RoamingAppData, "zapfast", "data", "archive.db"),
            "synthetic encrypted archive");
    }

    public static string CreateRecoveryPlan(
        IInstallerEnvironment environment,
        string name = "recovery",
        string? archiveContent = null,
        string? keyContent = null)
    {
        var backupRoot = Path.Combine(environment.LocalAppData, "Backups", name);
        environment.CreateDirectory(backupRoot);
        var archive = Path.Combine(backupRoot, "archive.db");
        var key = Path.Combine(backupRoot, "credential-key.bin");
        environment.WriteAllText(archive, archiveContent ?? "synthetic archive backup");
        environment.WriteAllText(key, keyContent ?? "synthetic credential key backup");
        var plan = Path.Combine(backupRoot, "recovery-plan.json");
        environment.WriteAllText(plan, JsonSerializer.Serialize(new
        {
            schema = 1,
            operator_verified = true,
            created_utc = DateTimeOffset.UtcNow.ToString("O"),
            profile_paths = new[] { Path.Combine(environment.RoamingAppData, "zapfast") },
            archive_backup_path = archive,
            archive_backup_sha256 = environment.GetFileSha256(archive),
            credential_key_backup_path = key,
            credential_key_backup_sha256 = environment.GetFileSha256(key),
        }, new JsonSerializerOptions { WriteIndented = true }));
        return plan;
    }

    public static void AddOfficialMsi(FakeEnvironment environment) =>
        AddOfficialMsiCore(environment, environment.UninstallEntries, environment.MsiProducts, environment.Versions);
    public static void AddOfficialMsi(RealFileEnvironment environment) =>
        AddOfficialMsiCore(environment, environment.UninstallEntries, environment.MsiProducts, environment.Versions);

    private static void AddOfficialMsiCore(
        IInstallerEnvironment environment,
        List<UninstallEntry> entries,
        Dictionary<string, MsiProductInfo> products,
        Dictionary<string, string> versions)
    {
        const string productCode = "{11111111-1111-1111-1111-111111111111}";
        const string folder = @"C:\Users\Test\AppData\Local\Programs\ZapFast";
        const string version = "0.21.1";
        var exe = Path.Combine(folder, "zapfast.exe");
        environment.WriteAllText(exe, "synthetic official backend");
        entries.Add(new UninstallEntry(
            "ZapFast",
            version,
            folder,
            productCode,
            $"msiexec.exe /x {productCode}",
            "ZapFast",
            WindowsInstaller: true,
            Source: "HKLM\\Uninstall\\" + productCode));
        products[productCode] = new MsiProductInfo("ZapFast", "ZapFast", version, folder);
        versions[exe] = version;
    }
}
