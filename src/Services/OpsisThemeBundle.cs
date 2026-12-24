using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// Portable .opsis-theme package of existing Opsis appearance + weather settings.
/// Pure JSON. Never extracts ZIP entries, imports DLLs, touches system binaries,
/// or activates a preset without explicit follow-up user action.
/// </summary>
public static class OpsisThemeBundle
{
    public sealed class PackageHeader
    {
        public int Schema { get; set; } = 1;
        public string Name { get; set; } = "";
        public string AppearanceSha256 { get; set; } = "";
        public string SceneSha256 { get; set; } = "";
        public DateTime ExportedUtc { get; set; } = DateTime.UtcNow;
    }
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static void ValidatePackagePath(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".opsis-theme", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use a .opsis-theme file.");
    }
    private static string Hash(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    private static void Add(ZipArchive zip, string name, string text)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(text);
    }

    public static void ExportCurrent(string name, string destination)
    {
        ValidatePackagePath(destination);
        Export(AppearancePresets.Capture(name), WeatherSceneComposer.Capture(name), destination);
    }

    /// <summary>Write a validated bundle from given settings; never overwrites and never applies anything.</summary>
    internal static void Export(AppearancePresets.Preset appearance, WeatherSceneComposer.Scene scene, string destination)
    {
        ValidatePackagePath(destination);
        AppearancePresets.Validate(appearance);
        WeatherSceneComposer.Validate(scene);
        if (!string.Equals(appearance.Name, scene.Name, StringComparison.Ordinal))
            throw new InvalidDataException("Theme appearance and scene names differ.");
        var a = JsonSerializer.Serialize(appearance, Json);
        var b = JsonSerializer.Serialize(scene, Json);
        var header = JsonSerializer.Serialize(new PackageHeader
        {
            Name = appearance.Name, AppearanceSha256 = Hash(a), SceneSha256 = Hash(b)
        }, Json);
        if (File.Exists(destination)) throw new IOException("Target bundle exists; refusing to overwrite.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "manifest.json", header);
            Add(zip, "appearance.json", a);
            Add(zip, "weather-scene.json", b);
        }
        var bytes = buffer.ToArray();
        _ = ValidateBundle(bytes);
        AtomicFile.WritePortableBytes(destination, bytes, overwrite: false,
            () => MotionDesk.Containers.NativeMigration.RejectReparsePath(destination));
    }

    private static string Read(ZipArchiveEntry entry)
    {
        if (entry.Length > 64 * 1024 || entry.CompressedLength > 128 * 1024)
            throw new InvalidDataException("Theme entry too large.");
        using var input = entry.Open();
        var bytes = new byte[64 * 1024 + 1];
        int count = input.ReadAtLeast(bytes, bytes.Length, false);
        if (count > 64 * 1024 || count != entry.Length) throw new InvalidDataException("Theme entry exceeds quota or declared length.");
        // Bundle schema 1 is UTF-8 (optional UTF-8 BOM). Reject invalid
        // bytes instead of hashing replacement characters after decoding.
        int offset = count >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
        return new UTF8Encoding(false, true).GetString(bytes, offset, count - offset);
    }

    internal static string ValidateBundle(byte[] data)
    {
        if (data.Length is <= 0 or > 1024 * 1024) throw new InvalidDataException("Theme package too large.");
        using var stream = new MemoryStream(data, writable: false);
        return ReadBundle(stream).Header.Name;
    }

    private static (PackageHeader Header, AppearancePresets.Preset Appearance, WeatherSceneComposer.Scene Scene) ReadBundle(Stream stream)
    {
        string manifestText, appearanceText, sceneText;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
        {
            var names = new[] { "manifest.json", "appearance.json", "weather-scene.json" };
            if (zip.Entries.Count != names.Length ||
                names.Any(name => zip.Entries.Count(x => x.FullName == name) != 1))
                throw new InvalidDataException("Unknown or duplicate theme entries.");
            manifestText = Read(zip.GetEntry("manifest.json")!);
            appearanceText = Read(zip.GetEntry("appearance.json")!);
            sceneText = Read(zip.GetEntry("weather-scene.json")!);
        }
        // Reject ambiguous JSON before any typed deserialization or preset writes.
        foreach (var json in new[] { manifestText, appearanceText, sceneText })
        {
            using var document = JsonDocument.Parse(json);
            PluginCapabilityManifest.RequireUniqueFields(document.RootElement);
        }
        var header = JsonSerializer.Deserialize<PackageHeader>(manifestText)
            ?? throw new InvalidDataException("Invalid theme manifest.");
        var appearance = JsonSerializer.Deserialize<AppearancePresets.Preset>(appearanceText)
            ?? throw new InvalidDataException("Missing appearance settings.");
        var scene = WeatherSceneComposer.Parse(sceneText);
        if (header.Schema != 1 || appearance.Schema != 1 ||
            !string.Equals(header.Name, appearance.Name, StringComparison.Ordinal) ||
            !string.Equals(header.Name, scene.Name, StringComparison.Ordinal) ||
            !Hash(appearanceText).Equals(header.AppearanceSha256, StringComparison.OrdinalIgnoreCase) ||
            !Hash(sceneText).Equals(header.SceneSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Theme integrity or schema validation failed.");
        AppearancePresets.Validate(appearance);
        return (header, appearance, scene);
    }

    // Review and install the same bounded data, never reread a mutable file
    // after consent. This is an integrity digest, not a publisher signature.
    public sealed class ReviewedTheme
    {
        private readonly byte[] _data;
        internal ReviewedTheme(byte[] data, string name)
        {
            _data = data.ToArray(); Name = name;
            Sha256 = Convert.ToHexString(SHA256.HashData(_data));
        }
        public string Name { get; }
        public string Sha256 { get; }
        internal byte[] CopyBytes() => _data.ToArray();
    }

    internal static ReviewedTheme ReviewBytes(byte[] data)
    {
        if (data.Length is <= 0 or > 1024 * 1024) throw new InvalidDataException("Theme package too large.");
        var snapshot = data.ToArray();
        return new ReviewedTheme(snapshot, ValidateBundle(snapshot));
    }

    public static ReviewedTheme Review(string file)
    {
        ValidatePackagePath(file);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(file);
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(file);
        if (stream.Length is <= 0 or > 1024 * 1024) throw new InvalidDataException("Theme package too large.");
        var bytes = new byte[1024 * 1024 + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count > 1024 * 1024) throw new InvalidDataException("Theme package too large.");
        return ReviewBytes(bytes.AsSpan(0, count).ToArray());
    }

    // Return fresh validated objects from the immutable, reviewed package.
    public static (AppearancePresets.Preset Appearance, WeatherSceneComposer.Scene Scene) ReadReviewedSettings(ReviewedTheme reviewed)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        using var stream = new MemoryStream(reviewed.CopyBytes(), writable: false);
        var (header, appearance, scene) = ReadBundle(stream);
        if (!string.Equals(header.Name, reviewed.Name, StringComparison.Ordinal))
            throw new InvalidDataException("Reviewed theme identity changed.");
        return (appearance, scene);
    }

    private static readonly object ImportGate = new();
    public sealed record ManagedVersion(string Id, string Version, string Name, string Sha256, string AppearanceDigest, string SceneDigest);
    private static string ManagedPath => Path.Combine(AppPaths.AppDataFolder, "gallery-managed-themes.json");
    private static string Digest<T>(T value) => Hash(JsonSerializer.Serialize(value, Json));
    private static bool ValidId(string id) => id is { Length: > 0 and <= 80 } &&
        id.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-');
    private static bool ValidHash(string hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);

    private static System.Collections.Generic.List<ManagedVersion> ReadManaged()
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(ManagedPath);
        if (!File.Exists(ManagedPath)) return new();
        using var stream = new FileStream(ManagedPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        const int limit = 128 * 1024;
        if (stream.Length is <= 0 or > limit) throw new InvalidDataException("Theme receipts exceed quota.");
        var bytes = new byte[limit + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count > limit) throw new InvalidDataException("Theme receipts exceed quota.");
        using var doc = JsonDocument.Parse(bytes.AsMemory(0, count));
        foreach (var row in doc.RootElement.EnumerateArray()) PluginCapabilityManifest.RequireUniqueFields(row);
        var list = doc.RootElement.Deserialize<System.Collections.Generic.List<ManagedVersion>>() ?? throw new InvalidDataException("Invalid theme receipts.");
        if (list.Count > 150 || list.Any(x => x == null || !ValidId(x.Id) || !Version.TryParse(x.Version, out _) ||
            x.Name is not { Length: > 0 and <= 50 } || !ValidHash(x.Sha256) || !ValidHash(x.AppearanceDigest) || !ValidHash(x.SceneDigest)) ||
            list.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count ||
            list.Select(x => x.Id.ToUpperInvariant() + "/" + x.Version).Distinct().Count() != list.Count)
            throw new InvalidDataException("Invalid or duplicate theme receipt.");
        return list;
    }

    private static string SerializeManaged(System.Collections.Generic.List<ManagedVersion> list)
    {
        var json = JsonSerializer.Serialize(list, Json);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 128 * 1024)
            throw new InvalidDataException("Theme receipts exceed quota.");
        return json;
    }

    // Compensation may remove only the exact objects created by this import.
    // A concurrent edit or replacement belongs to the user, not this operation.
    private static void RemoveCreatedAppearance(AppearancePresets.Preset expected)
    {
        if (!AppearancePresets.List().Contains(expected.Name, StringComparer.OrdinalIgnoreCase)) return;
        if (Digest(AppearancePresets.Read(expected.Name)) != Digest(expected))
            throw new IOException("Appearance changed during theme compensation; preserved.");
        AppearancePresets.Delete(expected.Name);
    }

    private static void RemoveCreatedScene(WeatherSceneComposer.Scene expected)
    {
        if (!WeatherSceneComposer.List().Contains(expected.Name, StringComparer.OrdinalIgnoreCase)) return;
        if (Digest(WeatherSceneComposer.Read(expected.Name)) != Digest(expected))
            throw new IOException("Weather scene changed during theme compensation; preserved.");
        WeatherSceneComposer.Delete(expected.Name);
    }

    private static void SaveManaged(System.Collections.Generic.List<ManagedVersion> list)
    {
        var json = SerializeManaged(list);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(ManagedPath);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(ManagedPath + ".bak");
        Directory.CreateDirectory(Path.GetDirectoryName(ManagedPath)!);
        AtomicFile.WriteAllText(ManagedPath, json);
    }

    public static ManagedVersion[] ListManaged()
    {
        lock (ImportGate) return ReadManaged().OrderBy(x => x.Id).ThenByDescending(x => Version.Parse(x.Version)).ToArray();
    }

    // Versions remain independent local presets. Updating never overwrites a user's
    // earlier version, and rolling back is selecting the earlier saved preset.
    internal static string InstallManaged(ReviewedTheme reviewed, string id, string version)
    {
        if (!ValidId(id) || !OpsisEcosystemGallery.CanonicalOfficialVersion(version))
            throw new InvalidDataException("Invalid official theme identity.");
        lock (ImportGate)
        {
            var receipts = ReadManaged();
            var prior = receipts.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && x.Version == version);
            if (prior != null)
            {
                if (prior.Sha256 != reviewed.Sha256) throw new InvalidDataException("Publisher reused a version with different bytes.");
                VerifyManaged(prior);
                return prior.Name;
            }
            if (receipts.Count >= 150) throw new InvalidOperationException("Managed theme limit reached.");
            using var stream = new MemoryStream(reviewed.CopyBytes(), writable: false);
            var (header, appearance, scene) = ReadBundle(stream);
            if (header.Name != reviewed.Name) throw new InvalidDataException("Theme identity changed.");
            string suffix = " v" + version;
            // Preset names allow letters, digits, spaces, hyphens and underscores.
            suffix = suffix.Replace('.', '-');
            string stem = header.Name[..Math.Min(header.Name.Length, 50 - suffix.Length)].TrimEnd();
            string name = stem + suffix;
            appearance.Name = scene.Name = name;
            AppearancePresets.Validate(appearance); WeatherSceneComposer.Validate(scene);
            if (AppearancePresets.List().Contains(name, StringComparer.OrdinalIgnoreCase) ||
                WeatherSceneComposer.List().Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new IOException("A local preset or scene already owns the version name.");
            // Admit the complete next receipt before writing either preset.
            // A successful installation must remain readable by ReadManaged.
            receipts.Add(new(id, version, name, reviewed.Sha256, Digest(appearance), Digest(scene)));
            _ = SerializeManaged(receipts);
            OpsisRecoveryHub.Snapshot("Before installing managed theme");
            AppearancePresets.SavePortable(appearance);
            bool sceneSaved = false;
            try
            {
                WeatherSceneComposer.Save(scene); sceneSaved = true;
                SaveManaged(receipts);
            }
            catch (Exception failure)
            {
                Compensate(failure,
                    () => { if (sceneSaved) RemoveCreatedScene(scene); },
                    () => RemoveCreatedAppearance(appearance));
                throw;
            }
            return name;
        }
    }

    private static (AppearancePresets.Preset Appearance, WeatherSceneComposer.Scene Scene) VerifyManaged(ManagedVersion receipt)
    {
        var appearance = AppearancePresets.Read(receipt.Name);
        var scene = WeatherSceneComposer.Read(receipt.Name);
        if (Digest(appearance) != receipt.AppearanceDigest || Digest(scene) != receipt.SceneDigest)
            throw new InvalidOperationException("Local theme has been edited. Preserve it; managed removal refused.");
        return (appearance, scene);
    }

    public static (AppearancePresets.Preset Appearance, WeatherSceneComposer.Scene Scene) ReadManagedSettings(ManagedVersion expected)
    {
        lock (ImportGate)
        {
            var receipt = ReadManaged().SingleOrDefault(x => x == expected)
                ?? throw new InvalidOperationException("Theme receipt changed; refresh.");
            return VerifyManaged(receipt);
        }
    }

    // Applying a retained earlier version is explicit and re-verifies the receipt.
    public static void ApplyManagedAppearance(ManagedVersion expected)
    {
        lock (ImportGate)
        {
            var settings = ReadManagedSettings(expected);
            AppearancePresets.ApplyReviewed(settings.Appearance);
        }
    }

    // Attempt every independent compensation even when one fails. Preserve
    // the original operation error and every recovery error for the Recovery Hub.
    internal static void Compensate(Exception failure, params Action[] recovery)
    {
        var errors = new System.Collections.Generic.List<Exception> { failure };
        foreach (var action in recovery)
        {
            try { action(); }
            catch (Exception rollback) { errors.Add(rollback); }
        }
        if (errors.Count > 1)
            throw new AggregateException("Theme operation and compensation failed; use Recovery Hub snapshot.", errors);
    }

    // The existing appearance and weather services remain the sole owners.
    internal static void ApplyCombined(Action appearance,Action weather,Action rollbackAppearance)
    {
        appearance();
        try { weather(); }
        catch(Exception failure)
        {
            try { rollbackAppearance(); }
            catch(Exception recovery) { throw new AggregateException("Combined theme failed; appearance recovery not verified.",failure,recovery); }
            throw;
        }
    }

    public static void ApplyManagedTheme(ManagedVersion expected)
    {
        lock(ImportGate)
        {
            var settings=ReadManagedSettings(expected);
            AppearancePresets.Validate(settings.Appearance);
            _=WeatherSceneComposer.TargetOf(settings.Scene);
            var before=AppearancePresets.Capture("Rollback");
            ApplyCombined(()=>AppearancePresets.ApplyReviewed(settings.Appearance),
                ()=>WeatherSceneComposer.ApplyReviewed(settings.Scene),()=>AppearancePresets.ApplyReviewed(before));
        }
    }

    public static void RemoveManaged(ManagedVersion expected)
    {
        lock (ImportGate)
        {
            var receipts = ReadManaged();
            var receipt = receipts.SingleOrDefault(x => x == expected) ?? throw new InvalidOperationException("Theme receipt changed; refresh.");
            var (appearance, scene) = VerifyManaged(receipt);
            OpsisRecoveryHub.Snapshot("Before removing managed theme");
            bool appearanceRemoved = false, sceneRemoved = false;
            try
            {
                AppearancePresets.Delete(receipt.Name); appearanceRemoved = true;
                WeatherSceneComposer.Delete(receipt.Name); sceneRemoved = true;
                receipts.Remove(receipt); SaveManaged(receipts);
            }
            catch (Exception failure)
            {
                Compensate(failure,
                    () => { if (sceneRemoved) WeatherSceneComposer.Save(scene); },
                    () => { if (appearanceRemoved) AppearancePresets.SavePortable(appearance); });
                throw;
            }
        }
    }
    public static string Import(string file) => ImportReviewed(Review(file));

    public static string ImportReviewed(ReviewedTheme reviewed)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        var data = reviewed.CopyBytes();
        if (!Convert.ToHexString(SHA256.HashData(data)).Equals(reviewed.Sha256, StringComparison.Ordinal))
            throw new InvalidDataException("Reviewed theme integrity changed.");
        using var stream = new MemoryStream(data, writable: false);
        var (header, appearance, scene) = ReadBundle(stream);
        if (!string.Equals(header.Name, reviewed.Name, StringComparison.Ordinal))
            throw new InvalidDataException("Reviewed theme identity changed.");
        SaveNew(appearance, scene, "Before importing reviewed theme");
        return header.Name;
    }

    /// <summary>Store one named preset and scene pair. Refuses existing names; no OS setting changes.</summary>
    internal static void SaveNew(AppearancePresets.Preset appearance, WeatherSceneComposer.Scene scene, string snapshotReason)
    {
        AppearancePresets.Validate(appearance);
        WeatherSceneComposer.Validate(scene);
        lock (ImportGate)
        {
        // Neither target may be overwritten.
        if (AppearancePresets.List().Contains(appearance.Name, StringComparer.OrdinalIgnoreCase) ||
            WeatherSceneComposer.List().Contains(scene.Name, StringComparer.OrdinalIgnoreCase))
            throw new IOException("A local preset or scene already uses this name.");
        OpsisRecoveryHub.Snapshot(snapshotReason);
        AppearancePresets.SavePortable(appearance);
        try { WeatherSceneComposer.Save(scene); }
        catch (Exception failure)
        {
            Compensate(failure, () => RemoveCreatedAppearance(appearance));
            throw;
        }
        }
    }
}
