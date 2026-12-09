using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>Revocable permission only for the limited, message-based Opsis SDK API.
/// WebView2's network and browser permissions remain denied regardless of the grant.
/// Grants are bound to the exact names and content of all served package resources.</summary>
internal static class WidgetConsentStore
{
    private static readonly object Sync = new();
    private static string PathName => Path.Combine(AppPaths.AppDataFolder, "widget-consent.json");
    private static Dictionary<string,string> Read()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(PathName)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    internal sealed record PackageDigest(string Fingerprint, IReadOnlyDictionary<string,string> Resources)
    {
        internal bool Matches(string relative, byte[] bytes) =>
            Resources.TryGetValue(relative, out var expected) &&
            string.Equals(expected, Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.Ordinal);
    }

    internal static string Fingerprint(string folder, string entry) => Inspect(folder, entry).Fingerprint;

    // Stream each resource, retain only its hash, never cache package bytes.
    // Bounds are the same as the import format; reject reparse points before descending.
    internal static PackageDigest Inspect(string folder, string entry)
    {
        const long maxBytes = 40L * 1024 * 1024;
        if (!PackagePaths.IsExistingUnlinkedPath(folder, folder))
            throw new InvalidDataException("Invalid widget root");
        var resources = new SortedDictionary<string,string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(folder);
        long total = 0;
        int count = 0;
        while (pending.TryPop(out var directory))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++count > 300) throw new InvalidDataException("Too many widget resources");
                string relative = Path.GetRelativePath(folder, path).Replace('\\', '/');
                if (WidgetPackageFormat.LocalFile(folder, relative) == null ||
                    !names.Add(relative) || !PackagePaths.IsExistingUnlinkedPath(folder, path))
                    throw new InvalidDataException("Invalid widget resource path");
                if (Directory.Exists(path)) { pending.Push(path); continue; }
                if (WidgetPackageFormat.BrowserType(path) == null)
                    throw new InvalidDataException("Invalid widget resource type");
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                long size = input.Length;
                if (size < 0 || size > maxBytes - total) throw new InvalidDataException("Widget exceeds 40 MB");
                string hash = Convert.ToHexString(SHA256.HashData(input));
                if (input.Position != size || input.Length != size) throw new InvalidDataException("Widget resource changed during inspection");
                total += size;
                resources.Add(relative, hash);
            }
        }
        if (!resources.ContainsKey(WidgetPackageFormat.ManifestName) || !resources.ContainsKey(entry))
            throw new InvalidDataException("Missing widget manifest or entry page");
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData(Encoding.UTF8.GetBytes("opsis-widget-consent-v2\n"));
        foreach (var item in resources)
            digest.AppendData(Encoding.UTF8.GetBytes(item.Key + "\n" + item.Value + "\n"));
        return new PackageDigest(Convert.ToHexString(digest.GetHashAndReset()), resources);
    }
    internal static bool Allowed(string id, string fingerprint)
    { lock (Sync) { var grants = Read(); return grants.TryGetValue(id, out var digest) && digest == fingerprint; } }
    internal static void Grant(string id, string fingerprint)
    {
        lock (Sync)
        {
            var grants = Read(); grants[id] = fingerprint;
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            AtomicFile.WriteAllText(PathName, JsonSerializer.Serialize(grants));
        }
    }
    internal static void Revoke(string id)
    {
        lock (Sync)
        {
            var grants = Read(); grants.Remove(id);
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            AtomicFile.WriteAllText(PathName, JsonSerializer.Serialize(grants));
        }
    }
}
