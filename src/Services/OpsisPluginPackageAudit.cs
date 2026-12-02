using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace MotionDesk.Services;

/// <summary>
/// Inspect plugin package metadata without loading DLL code or overriding PluginHost.
/// PluginHost remains the sole runtime loader/approval authority.
/// </summary>
public static class OpsisPluginPackageAudit
{
    public sealed record Package(string FolderName, string Dll, string AssemblyVersion,
        string Status, string Explanation);

    private static readonly HashSet<string> PinnedEntrypoints = new(StringComparer.OrdinalIgnoreCase)
    {
        "OpsisNewsCrawler.OpsisPlugin.dll",
        "Chronikologio.OpsisPlugin.dll"
    };

    public static string Classify(string fileName, Version? version)
    {
        if (version == null) return "InvalidMetadata";
        if (!PinnedEntrypoints.Contains(fileName)) return "RequiresTrustReview";
        return version == new Version(1, 0, 0, 0) ? "CompatibleABI" : "IncompatibleABI";
    }

    private static bool IsAuditFailure(Exception ex) => ex is IOException or BadImageFormatException or
        UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Text.Json.JsonException or InvalidOperationException;

    // Same manifest and permission validator as the host. A valid declaration
    // is not approval; the audit does not load assemblies or start workers.
    public static IReadOnlyList<Package> InspectFolder(string folder)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        var results = new List<Package>();
        PluginCapabilityManifest.WorkerDeclaration? worker;
        string[] files;
        try
        {
            worker = PluginCapabilityManifest.ReadCompatibleWorker(folder);
            _ = PluginCapabilityManifest.Read(folder);
            files = worker != null ? new[] { Path.Combine(folder, worker.EntryPoint) } :
                Directory.EnumerateFiles(folder, "*Plugin.dll").Take(81).ToArray();
            if (files.Length > 80) throw new InvalidDataException("Plugin entrypoint quota exceeded.");
        }
        catch (Exception ex) when (IsAuditFailure(ex))
        {
            return new[] { new Package(name, "opsis-sdk.json / package", "unknown", "InvalidMetadata",
                "Package declaration, permissions or entrypoint inventory rejected: " + ex.GetType().Name) };
        }
        foreach (var file in files)
        {
            string status;
            Version? version = null;
            try
            {
                if (!PackagePaths.IsExistingUnlinkedPath(folder, file) ||
                    new FileInfo(file).Length is <=0 or >100L*1024*1024)
                    throw new InvalidDataException("Unsafe plugin DLL file path/size");
                version = AssemblyName.GetAssemblyName(file).Version;
                status = worker != null && version != null ? "RequiresTrustReview" : Classify(Path.GetFileName(file), version);
            }
            catch (Exception ex) when (IsAuditFailure(ex)) { status = "InvalidMetadata"; }
            results.Add(new Package(name, Path.GetFileName(file), version?.ToString() ?? "unknown", status,
                status switch
                {
                    "CompatibleABI" => "Version 1.0.0.0 matches Opsis's pinned host ABI; separate SHA trust approval still required.",
                    "IncompatibleABI" => "This known plugin will be skipped by PluginHost. Update its plugin assembly to 1.0.0.0.",
                    "RequiresTrustReview" when worker != null => "SDK2 headless declaration and declared dependencies validated; SHA-bound approval and actual worker activation still required.",
                    "RequiresTrustReview" => "Third-party plugin ABI cannot be certified from filename alone; PluginHost trust/contract checks apply.",
                    _ => "Unreadable or unsafe plugin assembly; do not load."
                }));
        }
        return results.OrderBy(x => x.Dll, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static IReadOnlyList<Package> Scan() => PluginHost.EnumerateCandidateFolders().Take(250)
        .SelectMany(candidate => InspectFolder(candidate.Item1))
        .OrderBy(x => x.FolderName, StringComparer.OrdinalIgnoreCase)
        .ThenBy(x => x.Dll, StringComparer.OrdinalIgnoreCase).ToArray();
}
