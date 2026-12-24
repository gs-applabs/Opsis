using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// Explorer Studio tags and virtual collections. Metadata only, kept in the Opsis profile: tagged
/// files are never opened for writing, moved, renamed or given alternate streams. Windows property
/// tags are not used because writing them would change the files. Folder content queries remain
/// the existing Desktop Containers smart folders.
/// </summary>
public static class ExplorerCollections
{
    public const int MaximumFiles = 20000, MaximumTagsPerFile = 16, MaximumTagLength = 40, MaximumCollections = 64;
    private const int MaximumBytes = 8 * 1024 * 1024;

    public sealed record TaggedFile(string Path, string Volume, string[] Tags);
    public sealed record Collection(string Name, string[] Tags, bool MatchAll, string NameContains);
    public sealed record Match(string Path, string[] Tags, bool Available);
    private sealed record Library(int Schema, List<TaggedFile> Files, List<Collection> Collections);

    private static readonly object Gate = new();
    private static string StorePath => System.IO.Path.Combine(AppPaths.AppDataFolder, "explorer-collections.json");

    // Volume serial for a drive root, or "" when the drive is absent. Replaced by tests.
    internal static Func<string, string> VolumeOfRoot = ReadVolume;
    internal static Func<IEnumerable<string>> Roots = () => Environment.GetLogicalDrives();

    public static string[] NormalizeTags(IEnumerable<string> tags)
    {
        var result = tags.Select(t => (t ?? "").Trim()).Where(t => t.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (result.Length > MaximumTagsPerFile || result.Any(t => t.Length > MaximumTagLength || t.Any(char.IsControl)))
            throw new ArgumentException($"Use at most {MaximumTagsPerFile} tags of {MaximumTagLength} characters.");
        return result;
    }

    public static string[] TagsFor(string path)
    {
        lock (Gate)
        {
            var library = Read();
            int index = IndexOf(library, path);
            return index < 0 ? [] : library.Files[index].Tags;
        }
    }

    /// <summary>Replace the tags of one item; no tags removes its record. The item itself is untouched.</summary>
    public static void SetTags(string path, IEnumerable<string> tags)
    {
        if (!ExplorerSessionStore.IsLocalFolderSyntax(path)) throw new ArgumentException("Only local files and folders can be tagged.");
        var normalized = NormalizeTags(tags);
        lock (Gate)
        {
            var library = Read();
            int index = IndexOf(library, path);
            if (index >= 0) library.Files.RemoveAt(index);
            if (normalized.Length > 0)
            {
                if (library.Files.Count >= MaximumFiles) throw new InvalidDataException("Tag index limit reached.");
                library.Files.Add(new TaggedFile(path, VolumeOfRoot(System.IO.Path.GetPathRoot(path)!), normalized));
            }
            Write(library);
        }
    }

    public static string[] AllTags()
    {
        lock (Gate) return Read().Files.SelectMany(f => f.Tags).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static Collection[] Saved()
    {
        lock (Gate) return Read().Collections.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static void Save(Collection collection)
    {
        var value = Validate(collection);
        lock (Gate)
        {
            var library = Read();
            library.Collections.RemoveAll(c => c.Name.Equals(value.Name, StringComparison.CurrentCultureIgnoreCase));
            if (library.Collections.Count >= MaximumCollections) throw new InvalidDataException("Collection limit reached.");
            library.Collections.Add(value);
            Write(library);
        }
    }

    public static void Delete(string name)
    {
        lock (Gate)
        {
            var library = Read();
            if (library.Collections.RemoveAll(c => c.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) > 0)
                Write(library);
        }
    }

    /// <summary>
    /// Evaluate a collection against the tag index, without scanning any folder. An item on a
    /// removable drive that now has another letter is followed by volume serial; an item whose drive
    /// is absent stays in the result as unavailable.
    /// </summary>
    public static Match[] Query(Collection collection)
    {
        var query = Validate(collection with { Name = "query" });
        List<TaggedFile> files;
        lock (Gate) files = Read().Files;
        var volumes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Volume(string root) => volumes.TryGetValue(root, out var v) ? v : volumes[root] = VolumeOfRoot(root);
        string? RootOfVolume(string volume) => Roots().FirstOrDefault(root => Volume(root) == volume);

        var result = new List<Match>();
        foreach (var file in files)
        {
            bool Has(string tag) => file.Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase);
            if (query.Tags.Length > 0 && !(query.MatchAll ? query.Tags.All(Has) : query.Tags.Any(Has))) continue;
            if (query.NameContains.Length > 0 && !System.IO.Path.GetFileName(file.Path.TrimEnd('\\'))
                .Contains(query.NameContains, StringComparison.CurrentCultureIgnoreCase)) continue;

            string path = file.Path, root = System.IO.Path.GetPathRoot(path)!;
            bool sameVolume = file.Volume.Length == 0 || Volume(root) == file.Volume;
            if (!sameVolume && RootOfVolume(file.Volume) is { } moved)
            {
                path = moved + path[root.Length..];
                sameVolume = true;
            }
            result.Add(new Match(path, file.Tags, sameVolume && (File.Exists(path) || Directory.Exists(path))));
        }
        return result.OrderBy(m => m.Path, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static Collection Validate(Collection c)
    {
        string name = (c.Name ?? "").Trim(), contains = (c.NameContains ?? "").Trim();
        if (name.Length is < 1 or > 60 || name.Any(char.IsControl) || contains.Length > 100)
            throw new ArgumentException("Invalid collection name or filter.");
        var tags = NormalizeTags(c.Tags ?? []);
        if (tags.Length == 0 && contains.Length == 0) throw new ArgumentException("Choose a tag or a name filter.");
        return new Collection(name, tags, c.MatchAll, contains);
    }

    private static int IndexOf(Library library, string path) =>
        library.Files.FindIndex(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    // A damaged store is reported and left as it is; it is never replaced by an empty one.
    private static Library Read()
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(StorePath);
        if (!File.Exists(StorePath)) return new Library(1, [], []);
        using var stream = new FileStream(StorePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > MaximumBytes) throw new InvalidDataException("Tag index is empty or oversized.");
        var library = JsonSerializer.Deserialize<Library>(stream);
        if (library is not { Schema: 1, Files.Count: <= MaximumFiles, Collections.Count: <= MaximumCollections } ||
            library.Files.Any(f => f?.Tags == null || f.Volume == null || !ExplorerSessionStore.IsLocalFolderSyntax(f.Path)) ||
            library.Collections.Any(c => c?.Name == null || c.Tags == null || c.NameContains == null))
            throw new InvalidDataException("Invalid tag index.");
        return library;
    }

    private static void Write(Library library)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(library);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Tag index limit reached.");
        Directory.CreateDirectory(AppPaths.AppDataFolder);
        AtomicFile.WritePortableBytes(StorePath, bytes, overwrite: true,
            () => MotionDesk.Containers.NativeMigration.RejectReparsePath(StorePath));
    }

    private static string ReadVolume(string root)
    {
        try
        {
            // An empty card reader or ejected drive must not raise a system dialog.
            if (!new DriveInfo(root).IsReady) return "";
            var name = new StringBuilder(261);
            var system = new StringBuilder(261);
            return GetVolumeInformation(root, name, name.Capacity, out uint serial, out _, out _, system, system.Capacity)
                ? serial.ToString("X8") : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeInformation(string root, StringBuilder name, int nameSize, out uint serial,
        out uint maximumComponent, out uint flags, StringBuilder fileSystem, int fileSystemSize);
}
