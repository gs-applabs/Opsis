using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// The command palette's opt-out-free, LOCAL recently-used commands. Stores only
/// command identifiers (never command arguments, filenames or target paths), keeps
/// at most 30 entries and lets users remove any single entry from the palette.
/// </summary>
internal static class CommandHistoryStore
{
    private sealed record Record(string Id, DateTime UsedUtc);
    private static readonly object Gate = new();
    private static string PathOnDisk => Path.Combine(AppPaths.AppDataFolder, "command-history.json");
    private const int MaxEntries = 30;
    private const int MaxBytes = 64 * 1024;

    private static List<Record> Read()
    {
        try
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(PathOnDisk);
            if (!File.Exists(PathOnDisk)) return new();
            using var input = new FileStream(PathOnDisk, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length is <= 0 or > MaxBytes) return new();
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1) return new();
            ReadOnlyMemory<byte> json = bytes;
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) json = json.Slice(3);
            var entries = JsonSerializer.Deserialize<List<Record>>(json.Span);
            return (entries ?? new()).Where(e => e != null && ValidId(e.Id))
                .OrderByDescending(e => e.UsedUtc)
                .DistinctBy(e => e.Id, StringComparer.OrdinalIgnoreCase).Take(MaxEntries).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException) { return new(); }
    }

    private static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160 &&
        !id.StartsWith("app:", StringComparison.OrdinalIgnoreCase) && !id.Any(char.IsControl);

    private static void Write(IEnumerable<Record> entries)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(PathOnDisk);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(PathOnDisk + ".bak");
        AtomicFile.WriteAllText(PathOnDisk, JsonSerializer.Serialize(entries.Take(MaxEntries).ToArray()));
    }

    public static void Clear()
    {
        lock (Gate) Write(Array.Empty<Record>());
    }

    public static IReadOnlyList<string> RecentIds()
    {
        lock (Gate) return Read().Select(x => x.Id).ToArray();
    }

    public static void RecordUse(string id)
    {
        // An app name is not an acceptable value here: only built-in and plugin
        // commands are recorded. Applications launched outside Opsis are not tracked.
        if (!ValidId(id)) return;
        lock (Gate)
        {
            var entries = Read();
            entries.RemoveAll(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            entries.Insert(0, new Record(id, DateTime.UtcNow));
            Write(entries);
        }
    }

    public static void Remove(string id)
    {
        lock (Gate)
        {
            var entries = Read();
            if (entries.RemoveAll(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) == 0) return;
            Write(entries);
        }
    }
}
