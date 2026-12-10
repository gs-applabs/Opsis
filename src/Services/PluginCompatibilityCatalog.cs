using System.Text.Json;
using System.Reflection;

namespace MotionDesk.Services;

/// <summary>
/// In-release compatibility table. It describes the planned branches and assembly
/// identities, NOT a claim that a plugin was successfully loaded on this PC.
/// Never probes the disk, registry or internet just to show the table.
/// </summary>
internal static class PluginCompatibilityCatalog
{
    internal sealed record Entry(string Name, string Repository, string Integration,
        string Branch, string? Dll, string? AssemblyVersion, string? ProductVersion,
        string Installation, string Validation);

    internal sealed record InstalledProbe(string State, string? FoundDll);

    /// <summary>
    /// Safe metadata-only ABI probe. Never loads a plugin assembly into Opsis,
    /// executes code, follows reparse-point folders or claims that E2E passed.
    /// This is a preliminary gate; installer/plugin host tests are separate.
    /// </summary>
    internal static InstalledProbe Probe(Entry entry)
    {
        if (entry.Dll is null)
            return new InstalledProbe("standalone / external process (no plugin DLL)", null);
        if (string.Equals(entry.Dll, "OpsisAppearancePlugin.dll", StringComparison.OrdinalIgnoreCase))
            return new InstalledProbe("built into Opsis; legacy plugin superseded", null);
        if (entry.Dll != Path.GetFileName(entry.Dll))
            return new InstalledProbe("invalid manifest DLL name", null);
        // Use the very same discovery roots and path restrictions as PluginHost.
        // Registry-registered locations are not automatically trusted.
        InstalledProbe? rejected = null;
        foreach (var (folder, _) in PluginHost.EnumerateCandidateFolders())
        {
            try
            {
                var dll = Path.Combine(folder, entry.Dll);
                if (!File.Exists(dll) || !PackagePaths.IsExistingUnlinkedPath(folder, dll)) continue;
                if (string.Equals(entry.Dll, PluginHost.CurrentCrawlerDll, StringComparison.OrdinalIgnoreCase) &&
                    !PluginHost.IsCurrentCrawlerPackage(dll))
                { rejected ??= new InstalledProbe("Unsupported Crawler product; requires 0.31.0 and ABI 1.0.0.0", dll); continue; }
                var meta = AssemblyName.GetAssemblyName(dll);
                string expectedName = Path.GetFileNameWithoutExtension(entry.Dll);
                if (!string.Equals(meta.Name, expectedName, StringComparison.OrdinalIgnoreCase))
                { rejected ??= new InstalledProbe("assembly name mismatch / blocked", dll); continue; }
                if (entry.AssemblyVersion is { } expected &&
                    !string.Equals(meta.Version?.ToString(4), expected, StringComparison.Ordinal))
                { rejected ??= new InstalledProbe("DLL ABI mismatch: " + meta.Version + " != " + expected, dll); continue; }
                return new InstalledProbe("assembly metadata compatible / host E2E pending", dll);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
            { rejected ??= new InstalledProbe("cannot verify DLL: " + ex.GetType().Name, Path.Combine(folder, entry.Dll)); }
        }
        if (rejected != null) return rejected;
        return new InstalledProbe("not installed", null);
    }

    internal static IReadOnlyList<Entry> Read()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "suite", "plugin-compatibility.json");
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 65536) return Array.Empty<Entry>();
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.GetProperty("schemaVersion").GetInt32() != 1)
                return Array.Empty<Entry>();
            var rows = new List<Entry>();
            foreach (var item in doc.RootElement.GetProperty("plugins").EnumerateArray())
            {
                static string? Str(JsonElement obj, string key) =>
                    obj.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                        ? value.GetString() : null;
                if (rows.Count >= 16) break;
                string? name = Str(item, "name");
                if (string.IsNullOrWhiteSpace(name) || name.Length > 150) continue;
                // Older catalogs may still list a superseded plugin: never advertise it as active.
                if (PluginHost.ReplacedPluginDlls.Any(d => string.Equals(d, Str(item, "dll"), StringComparison.OrdinalIgnoreCase))) continue;
                rows.Add(new Entry(name, Str(item, "repository") ?? "", Str(item, "integration") ?? "",
                    Str(item, "branch") ?? "", Str(item, "dll"), Str(item, "assemblyVersion"),
                    Str(item, "productVersion"), Str(item, "installation") ?? "", Str(item, "validation") ?? ""));
            }
            return rows;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        { return Array.Empty<Entry>(); }
    }
}
