using System.Text.Json;
using System.Reflection;

namespace MotionDesk.Services;

/// <summary>
/// A transparent DECLARATION, not an OS sandbox. In-process managed DLLs can
/// call Windows APIs directly. User-granted plugin approval remains SHA-bound;
/// users must disable an installed plugin and restart Opsis to unload its code.
/// </summary>
internal static class PluginCapabilityManifest
{
    // API negotiation is independent of the existing assembly ABI 1.0.0.0.
    // SDK1 legacy contract negotiation is separate from the SDK2 worker protocol.
    internal const int SupportedApi = 1;
    internal static bool SupportsApi(int minimum, int maximum) => minimum >= 1 && minimum <= SupportedApi && maximum >= SupportedApi;

    internal sealed record WorkerDeclaration(string Id, string Name, string Version, string EntryPoint, string? FeedKey = null);

    internal static WorkerDeclaration? ReadWorker(string folder)
    {
        var path = Path.Combine(folder,"opsis-sdk.json");
        if (!File.Exists(path)) return null;
        using var doc = ReadBoundedDeclaration(folder,path);
        var root=doc.RootElement;
        RequireUniqueFields(root);
        if (!root.TryGetProperty("schemaVersion",out var schema) || schema.ValueKind!=JsonValueKind.Number || !schema.TryGetInt32(out int v) || v!=2)
            return null;
        string Field(string key) => root.TryGetProperty(key,out var item) && item.ValueKind==JsonValueKind.String ? item.GetString()! : "";
        if (!root.TryGetProperty("minApi",out var min) || !min.TryGetInt32(out int minimum) ||
            !root.TryGetProperty("maxApi",out var max) || !max.TryGetInt32(out int maximum) ||
            minimum!=2 || maximum<2 || Field("execution")!="isolated-worker" || Field("surface")!="headless")
            throw new InvalidDataException("SDK2 requires the headless isolated worker protocol.");
        string id=Field("id"), name=Field("name"), version=Field("version"), entry=Field("entrypoint");
        if (id.Length is <1 or >80 || id.Any(c=>!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')) ||
            name.Length is <1 or >120 || name.Any(char.IsControl) ||
            !Version.TryParse(version,out _) || !ValidDependencyFile(entry) || !entry.EndsWith("Plugin.dll",StringComparison.OrdinalIgnoreCase) ||
            !PackagePaths.IsExistingUnlinkedPath(folder,Path.Combine(folder,entry)) ||
            !File.Exists(Path.Combine(folder,entry)) || new FileInfo(Path.Combine(folder,entry)).Length is <=0 or >100L*1024*1024)
            throw new InvalidDataException("Invalid SDK2 worker identity or entrypoint.");
        if (!HostVersionAllowed(AppVersion.Number, ReadOptionalVersion(root,"minHostVersion"),ReadOptionalVersion(root,"maxHostVersion")))
            throw new InvalidDataException("Worker does not support this host version.");
        string? feedKey=null;
        if(root.TryGetProperty("feedKey",out var feed))
        {
            if(feed.ValueKind!=JsonValueKind.String || !ValidFeedKey(feed.GetString()))
                throw new InvalidDataException("Invalid SDK2 feed key.");
            feedKey=feed.GetString();
        }
        if (root.TryGetProperty("dependencies", out var dependencies))
            ValidateWorkerDependencies(folder, entry, dependencies);
        return new(id,name,version,entry,feedKey);
    }

    // SDK2 optional package-local managed dependency inventory. This is not
    // a cross-plugin activation graph or an OS security boundary. The whole
    // package (including this manifest) still requires hash-bound approval.
    private sealed record WorkerDependency(string File, Version Minimum, Version Maximum,
        string Sha256, string[] Requires);

    internal static void ValidateWorkerDependencies(string folder, string entryPoint, JsonElement dependencies)
    {
        if (dependencies.ValueKind != JsonValueKind.Array || dependencies.GetArrayLength() > 32)
            throw new InvalidDataException("Invalid SDK2 dependency list.");
        var graph = new Dictionary<string, WorkerDependency>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in dependencies.EnumerateArray())
        {
            RequireUniqueFields(item);
            if (item.EnumerateObject().Any(p => p.Name is not ("file" or "minAssemblyVersion" or "maxAssemblyVersion" or "sha256" or "requires")))
                throw new InvalidDataException("Unknown SDK2 dependency field.");
            string Field(string key) => item.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()! : "";
            string file = Field("file"), digest = Field("sha256");
            if (!ValidDependencyFile(file) || string.Equals(file, entryPoint, StringComparison.OrdinalIgnoreCase) ||
                !ValidDigest(digest) || !Version.TryParse(Field("minAssemblyVersion"), out var minimum) ||
                !Version.TryParse(Field("maxAssemblyVersion"), out var maximum) ||
                minimum.Revision < 0 || maximum.Revision < 0 || minimum > maximum)
                throw new InvalidDataException("Invalid SDK2 dependency identity, digest or version range.");
            var requires = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (item.TryGetProperty("requires", out var edges))
            {
                if (edges.ValueKind != JsonValueKind.Array || edges.GetArrayLength() > 32)
                    throw new InvalidDataException("Invalid SDK2 dependency edges.");
                foreach (var edge in edges.EnumerateArray())
                    if (edge.ValueKind != JsonValueKind.String || !ValidDependencyFile(edge.GetString()) ||
                        !requires.Add(edge.GetString()!))
                        throw new InvalidDataException("Invalid or duplicate SDK2 dependency edge.");
            }
            if (!graph.TryAdd(file, new(file, minimum, maximum, digest, requires.ToArray())))
                throw new InvalidDataException("Duplicate SDK2 dependency file.");
        }
        // Check the graph before opening any payload. A maximum of 32 nodes
        // bounds recursion, and each node is visited once.
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Visit(string file)
        {
            if (visited.Contains(file)) return;
            if (!graph.TryGetValue(file, out var dependency))
                throw new InvalidDataException("Undeclared SDK2 dependency edge: " + file);
            if (!visiting.Add(file))
                throw new InvalidDataException("Cyclic SDK2 dependency graph: " + file);
            foreach (var edge in dependency.Requires) Visit(edge);
            visiting.Remove(file);
            visited.Add(file);
        }
        foreach (var file in graph.Keys) Visit(file);
        long total = 0;
        foreach (var dependency in graph.Values)
        {
            string path = Path.Combine(folder, dependency.File);
            if (!PackagePaths.IsExistingUnlinkedPath(folder, path) || !File.Exists(path))
                throw new InvalidDataException("Missing or unsafe SDK2 dependency: " + dependency.File);
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length is <=0 or >100L*1024*1024 || (total += input.Length) > 256L*1024*1024)
                throw new InvalidDataException("SDK2 dependency payload quota exceeded.");
            if (!string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)),
                dependency.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SDK2 dependency checksum mismatch: " + dependency.File);
            var identity = AssemblyName.GetAssemblyName(path);
            if (!string.Equals(identity.Name, Path.GetFileNameWithoutExtension(dependency.File), StringComparison.OrdinalIgnoreCase) ||
                identity.Version is not { } actual || actual < dependency.Minimum || actual > dependency.Maximum)
                throw new InvalidDataException("SDK2 dependency identity/version mismatch: " + dependency.File);
        }
    }

    internal static bool ValidFeedKey(string? value) => value is { Length: >0 and <=80 } &&
        value.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    internal static void RequireCompatibleApi(string folder) => _ = ReadCompatibleWorker(folder);

    // Reuse a validated declaration within one admission/audit operation.
    // The host and worker still independently revalidate at their boundaries.
    internal static WorkerDeclaration? ReadCompatibleWorker(string folder)
    {
        if (ReadWorker(folder) is { } worker) return worker;
        var path = Path.Combine(folder, "opsis-sdk.json");
        if (!File.Exists(path)) return null; // legacy contract adapter
        using var doc = ReadBoundedDeclaration(folder, path);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version) || version != 1 ||
            !root.TryGetProperty("minApi", out var min) || min.ValueKind != JsonValueKind.Number || !min.TryGetInt32(out int minimum) ||
            !root.TryGetProperty("maxApi", out var max) || max.ValueKind != JsonValueKind.Number || !max.TryGetInt32(out int maximum) || !SupportsApi(minimum, maximum) ||
            !root.TryGetProperty("execution", out var execution) || execution.ValueKind != JsonValueKind.String || execution.GetString() != "trusted-in-process")
            throw new InvalidDataException("Unsupported plugin API or execution model.");
        RequireUniqueFields(root);
        Version? minimumHost = ReadOptionalVersion(root, "minHostVersion");
        Version? maximumHost = ReadOptionalVersion(root, "maxHostVersion");
        if (!HostVersionAllowed(AppVersion.Number, minimumHost, maximumHost))
            throw new InvalidDataException("Plugin does not support this Opsis host version.");
        if (!root.TryGetProperty("dependencies", out var dependencies)) return null;
        if (dependencies.ValueKind != JsonValueKind.Array || dependencies.GetArrayLength() > 32)
            throw new InvalidDataException("Invalid SDK dependency list.");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dependency in dependencies.EnumerateArray())
        {
            if (dependency.ValueKind != JsonValueKind.Object ||
                !dependency.TryGetProperty("file", out var fileValue) || fileValue.ValueKind != JsonValueKind.String ||
                !dependency.TryGetProperty("assemblyVersion", out var versionValue) || versionValue.ValueKind != JsonValueKind.String ||
                !Version.TryParse(versionValue.GetString(), out var required) || required.Revision < 0)
                throw new InvalidDataException("Invalid declared dependency.");
            RequireUniqueFields(dependency);
            var file = fileValue.GetString()!;
            if (!ValidDependencyFile(file) || !files.Add(file)) throw new InvalidDataException("Invalid or duplicate dependency file.");
            string candidate = Path.Combine(folder, file);
            if (!PackagePaths.IsExistingUnlinkedPath(folder, candidate) || !File.Exists(candidate) ||
                new FileInfo(candidate).Length > 100L * 1024 * 1024)
                throw new InvalidDataException("Missing or unsafe dependency: " + file);
            if (dependency.TryGetProperty("sha256", out var sha))
            {
                if (sha.ValueKind != JsonValueKind.String || !ValidDigest(sha.GetString()))
                    throw new InvalidDataException("Invalid dependency checksum: " + file);
                using var input = new FileStream(candidate, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length is <= 0 or > 100L * 1024 * 1024 ||
                    !string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)),
                        sha.GetString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Dependency checksum mismatch: " + file);
            }
            var identity = AssemblyName.GetAssemblyName(candidate);
            if (!string.Equals(identity.Name, Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase) ||
                identity.Version != required)
                throw new InvalidDataException("Dependency identity/version mismatch: " + file);
        }
        return null;
    }

    internal static bool ValidDigest(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);

    internal static void RequireUniqueFields(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected SDK object.");
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in root.EnumerateObject())
            if (!fields.Add(property.Name)) throw new InvalidDataException("Duplicate SDK manifest field.");
    }

    private static JsonDocument ReadBoundedDeclaration(string folder, string path)
    {
        if (!PackagePaths.IsExistingUnlinkedPath(folder, path) || new FileInfo(path).Length > 4096)
            throw new InvalidDataException("Unsafe plugin declaration.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 4096) throw new InvalidDataException("Unsafe plugin declaration.");
        var bytes = new byte[4097];
        int read = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (read > 4096) throw new InvalidDataException("Unsafe plugin declaration.");
        // Preserve the BOM encodings previously accepted by File.ReadAllText
        // for permissions, without reading any further bytes from the file.
        using var buffer = new MemoryStream(bytes, 0, read, writable: false);
        using var reader = new StreamReader(buffer, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return JsonDocument.Parse(reader.ReadToEnd());
    }

    private static Version? ReadOptionalVersion(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var value)) return null;
        if (value.ValueKind != JsonValueKind.String || !Version.TryParse(value.GetString(), out var result))
            throw new InvalidDataException("Invalid host version: " + key);
        return result;
    }

    private static Version FourParts(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    internal static bool HostVersionAllowed(Version host, Version? minimum, Version? maximum) =>
        (minimum == null || FourParts(host) >= FourParts(minimum)) &&
        (maximum == null || FourParts(host) <= FourParts(maximum));

    internal static bool ValidDependencyFile(string? file) => !string.IsNullOrWhiteSpace(file) &&
        file.Length <= 128 && file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
        file == Path.GetFileName(file) && file.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') &&
        !ReservedDeviceName(file);

    private static bool ReservedDeviceName(string file)
    {
        var stem = file.Split('.')[0].ToUpperInvariant();
        return stem is "" or "CON" or "PRN" or "AUX" or "NUL" ||
            stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
            stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsAsciiDigit(stem[3]);
    }


    internal static string[] NormalizeCapabilities(IEnumerable<string>? capabilities) =>
        (capabilities ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray();

    internal static bool KnownCapability(string capability) => capability is "network" or "audio" or "local-files";

    internal static string[] Read(string folder)
    {
        var path = Path.Combine(folder, "opsis-permissions.json");
        if (!File.Exists(path)) return Array.Empty<string>();
        using var doc = ReadBoundedDeclaration(folder, path);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid plugin permission declaration.");
        var caps = new List<string>(3);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            string key = property.Name.ToLowerInvariant() switch
            {
                "network" => "network",
                "audio" => "audio",
                "localfiles" => "local-files",
                _ => throw new InvalidDataException("Unsupported plugin permission: " + property.Name)
            };
            if (!seen.Add(key) || property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Invalid or duplicate plugin permission: " + property.Name);
            if (property.Value.GetBoolean()) caps.Add(key);
        }
        return NormalizeCapabilities(caps);
    }

    internal static string Summary(string folder)
    {
        try
        {
            var caps = Read(folder);
            return caps.Length == 0 ? "Not declared / Δεν δηλώθηκαν" : string.Join(", ", caps);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { return "Invalid declaration: " + ex.GetType().Name; }
    }
}
