using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>Explicit capture of local folder locations exposed by the Windows Shell
/// automation interface. No global input hook, COM injection or background polling.</summary>
public static class ExplorerSessionStore
{
    public const int MaximumFolders = 64;
    private static string FilePath => Path.Combine(AppPaths.AppDataFolder, "explorer-session.json");
    public const int MaximumNamedSessions = 32;
    private static string NamedPath => Path.Combine(AppPaths.AppDataFolder, "explorer-named-sessions.json");
    private static readonly object SessionGate = new();

    // Keep the original single-session file readable by older Opsis versions.
    // Named sessions are managed by this same owner, not a second restore engine.
    internal static bool ValidSessionName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 60 && name == name.Trim() && !name.Any(char.IsControl);

    private static Dictionary<string, string[]> ReadNamedCore()
    {
        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath);
        if (!File.Exists(NamedPath)) return result;
        using var doc = JsonDocument.Parse(ReadSessionText(NamedPath, 4 * 1024 * 1024));
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid Explorer named sessions.");
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            if (result.Count >= MaximumNamedSessions || !ValidSessionName(property.Name) ||
                property.Value.ValueKind != JsonValueKind.Array || property.Value.GetArrayLength() > MaximumFolders)
                throw new InvalidDataException("Invalid Explorer session metadata.");
            var paths = property.Value.Deserialize<string[]>() ?? throw new InvalidDataException("Invalid folder list.");
            if (paths.Length == 0 || paths.Any(path => !IsLocalFolderSyntax(path)) ||
                !result.TryAdd(property.Name, paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()))
                throw new InvalidDataException("Invalid or duplicate Explorer session.");
        }
        return result;
    }

    // Read the exact primary under a bounded shared-read handle. A damaged
    // primary remains intact for explicit Recovery Hub review; do not silently
    // restore unvalidated backup metadata during a catalog read.
    private static string ReadSessionText(string path, int maximum)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if (stream.Length is <= 0 || stream.Length > maximum) throw new InvalidDataException("Explorer session oversized or empty.");
        var bytes = new byte[maximum + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count > maximum) throw new InvalidDataException("Explorer session oversized.");
        return DecodeSessionText(bytes.AsSpan(0, count));
    }

    // Preserve BOM-marked legacy sessions without replacing damaged code units
    // with U+FFFD, which could silently change a reviewed folder or session name.
    internal static string DecodeSessionText(ReadOnlySpan<byte> bytes)
    {
        System.Text.Encoding encoding = new System.Text.UTF8Encoding(false, true);
        int offset = 0;
        if (bytes.StartsWith(new byte[]{0xFF,0xFE,0,0}))
        { encoding = new System.Text.UTF32Encoding(false, false, true); offset = 4; }
        else if (bytes.StartsWith(new byte[]{0,0,0xFE,0xFF}))
        { encoding = new System.Text.UTF32Encoding(true, false, true); offset = 4; }
        else if (bytes.StartsWith(new byte[]{0xEF,0xBB,0xBF})) offset = 3;
        else if (bytes.StartsWith(new byte[]{0xFF,0xFE}))
        { encoding = new System.Text.UnicodeEncoding(false, false, true); offset = 2; }
        else if (bytes.StartsWith(new byte[]{0xFE,0xFF}))
        { encoding = new System.Text.UnicodeEncoding(true, false, true); offset = 2; }
        try { return encoding.GetString(bytes[offset..]); }
        catch (System.Text.DecoderFallbackException ex)
        { throw new InvalidDataException("Explorer session contains invalid encoded text.", ex); }
    }

    private static void WriteNamedCore(Dictionary<string, string[]> sessions)
    {
        var json = JsonSerializer.Serialize(sessions);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024)
            throw new InvalidDataException("Explorer named sessions oversized.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(NamedPath + ".bak");
        AtomicFile.WriteAllText(NamedPath, json);
    }

    public static string[] ListNamed()
    {
        lock (SessionGate) return ReadNamedCore().Keys.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static string[] ReadNamed(string name)
    {
        if (!ValidSessionName(name)) throw new ArgumentException("Invalid session name.", nameof(name));
        lock (SessionGate)
        {
            if (!ReadNamedCore().TryGetValue(name, out var paths))
                throw new InvalidOperationException("Explorer session not found.");
            return paths;
        }
    }

    public static void SaveNamed(string name, IEnumerable<string> paths, bool replace = false)
    {
        if (!ValidSessionName(name)) throw new ArgumentException("Invalid session name.", nameof(name));
        // Retain unavailable/removable paths in an edited saved session. Device
        // admission still happens immediately before any actual restore request.
        var selected = paths.Where(IsLocalFolderSyntax).Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumFolders + 1).ToArray();
        if (selected.Length > MaximumFolders) throw new InvalidOperationException("Maximum 64 folders.");
        if (selected.Length == 0) throw new InvalidOperationException("No local Explorer folders selected.");
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (sessions.TryGetValue(name, out var existing))
            {
                if (!replace) throw new InvalidOperationException("Session exists; explicit replacement is required.");
                if (existing.SequenceEqual(selected, StringComparer.OrdinalIgnoreCase)) return;
            }
            else if (sessions.Count >= MaximumNamedSessions)
                throw new InvalidOperationException("Maximum 32 named sessions.");
            sessions[name] = selected;
            OpsisRecoveryHub.Snapshot("Before saving named Explorer session");
            WriteNamedCore(sessions);
        }
    }

    /// <summary>Rename one saved session atomically, retaining its original folder order.
    /// No replacement, folder access or native shell writes are performed.</summary>
    public static void RenameReviewedNamed(string name, string newName, string[] expected)
    {
        if (!ValidSessionName(name)) throw new ArgumentException("Invalid session name.");
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (!sessions.TryGetValue(name, out var actual) ||
                !actual.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Saved session changed; load and review again.");
            RenameNamed(name, newName);
        }
    }

    public static void RenameNamed(string name, string newName)
    {
        if (!ValidSessionName(name) || !ValidSessionName(newName))
            throw new ArgumentException("Invalid session name.");
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (!sessions.TryGetValue(name, out var paths))
                throw new InvalidOperationException("Explorer session not found.");
            var oldKey = sessions.Keys.First(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));
            if (string.Equals(oldKey, newName, StringComparison.Ordinal)) return;
            if (!string.Equals(oldKey, newName, StringComparison.OrdinalIgnoreCase) && sessions.ContainsKey(newName))
                throw new InvalidOperationException("A session with that name already exists.");
            sessions.Remove(oldKey);
            sessions.Add(newName, paths);
            OpsisRecoveryHub.Snapshot("Before renaming named Explorer session");
            WriteNamedCore(sessions);
        }
    }

    public sealed record PortableSession(int Schema, string Name, string[] Folders);

    internal static PortableSession ParsePortableNamed(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 512 * 1024)
            throw new InvalidDataException("Explorer session file exceeds quota.");
        using var doc = JsonDocument.Parse(json);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            doc.RootElement.EnumerateObject().Any(p => p.Name is not ("Schema" or "Name" or "Folders")))
            throw new InvalidDataException("Unsupported Explorer session fields.");
        var session = doc.RootElement.Deserialize<PortableSession>();
        if (session == null || session.Schema != 1 || !ValidSessionName(session.Name) ||
            session.Folders == null || session.Folders.Length is < 1 or > MaximumFolders ||
            session.Folders.Any(p => !IsLocalFolderSyntax(p)) ||
            session.Folders.Distinct(StringComparer.OrdinalIgnoreCase).Count() != session.Folders.Length)
            throw new InvalidDataException("Invalid ordered Explorer session.");
        return session;
    }

    private static void RequirePortableSessionPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local Explorer session JSON file.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
    }

    public static PortableSession ReadPortableNamed(string path)
    {
        RequirePortableSessionPath(path);
        return ParsePortableNamed(ReadSessionText(path, 512 * 1024));
    }

    public sealed record SessionLibrary(int Schema, PortableSession[] Sessions);
    public sealed record LibraryImportResult(int Added, int Existing, int Conflicts = 0);

    internal static SessionLibrary ParseLibrary(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024)
            throw new InvalidDataException("Explorer library exceeds quota.");
        using var doc = JsonDocument.Parse(json);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            doc.RootElement.EnumerateObject().Any(p=>p.Name is not ("Schema" or "Sessions")) ||
            !doc.RootElement.TryGetProperty("Schema",out var schema) || schema.ValueKind!=JsonValueKind.Number || !schema.TryGetInt32(out int version) || version!=1 ||
            !doc.RootElement.TryGetProperty("Sessions",out var rows) || rows.ValueKind!=JsonValueKind.Array || rows.GetArrayLength()>MaximumNamedSessions)
            throw new InvalidDataException("Invalid Explorer session library.");
        var sessions=rows.EnumerateArray().Select(row=>ParsePortableNamed(row.GetRawText())).ToArray();
        if (sessions.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=sessions.Length)
            throw new InvalidDataException("Duplicate session names in library.");
        return new SessionLibrary(1,sessions);
    }

    public static SessionLibrary ReadLibrary(string source)
    {
        RequirePortableSessionPath(source);
        return ParseLibrary(ReadSessionText(source,4*1024*1024));
    }

    public static void ExportLibrary(string destination)
    {
        RequirePortableSessionPath(destination);
        string json;
        lock (SessionGate)
        {
            var rows=ReadNamedCore().Select(x=>new PortableSession(1,x.Key,x.Value)).ToArray();
            json=JsonSerializer.Serialize(new SessionLibrary(1,rows));
            _=ParseLibrary(json);
        }
        AtomicFile.WritePortableBytes(destination, System.Text.Encoding.UTF8.GetBytes(json), overwrite: false,
            () => RequirePortableSessionPath(destination));
    }

    internal sealed record LibraryReviewRow(PortableSession Session,string State,string[] SavedFolders);
    internal sealed record LibraryReview(string Token,int ExistingCount,IReadOnlyList<LibraryReviewRow> Rows);
    internal static LibraryReview BuildLibraryReview(SessionLibrary library,IReadOnlyDictionary<string,string[]> saved)
    {
        var incoming=ParseLibrary(JsonSerializer.Serialize(library));
        var existing=saved.ToDictionary(x=>x.Key,x=>x.Value.ToArray(),StringComparer.OrdinalIgnoreCase);
        var rows=incoming.Sessions.Select(row=>
        {
            if(!existing.TryGetValue(row.Name,out var old))return new LibraryReviewRow(row,"New",Array.Empty<string>());
            return new LibraryReviewRow(row,old.SequenceEqual(row.Folders,StringComparer.OrdinalIgnoreCase)?"Identical":"Conflict",old);
        }).ToArray();
        // Canonical key ordering keeps the token independent of enumeration order.
        var token=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(existing.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).ToArray())));
        return new(token,existing.Count,rows);
    }

    internal static LibraryReview ReviewLibrary(SessionLibrary library)
    {
        lock(SessionGate)return BuildLibraryReview(library,ReadNamedCore());
    }

    internal static bool FitsLibraryCapacity(int existing,int additions) =>
        existing>=0 && additions>=0 && existing<=MaximumNamedSessions && additions<=MaximumNamedSessions-existing;

    // Non-destructive import. The same classification drives preview and write.
    // Review tokens reject stale catalogue state before any writes.
    public static LibraryImportResult MergeLibrary(SessionLibrary library) => MergeReviewedLibrary(library,null);

    internal static LibraryImportResult MergeReviewedLibrary(SessionLibrary library,string? expectedToken)
    {
        lock(SessionGate)
        {
            var sessions=ReadNamedCore();
            var review=BuildLibraryReview(library,sessions);
            if(expectedToken!=null && !StringComparer.Ordinal.Equals(expectedToken,review.Token))
                throw new InvalidOperationException("Saved library changed; reopen the import review.");
            int added=review.Rows.Count(x=>x.State=="New");
            int existing=review.Rows.Count(x=>x.State=="Identical");
            int conflicts=review.Rows.Count(x=>x.State=="Conflict");
            if(!FitsLibraryCapacity(sessions.Count,added))
                throw new InvalidOperationException("Maximum 32 named sessions; no sessions imported.");
            foreach(var row in review.Rows.Where(x=>x.State=="New"))
                sessions.Add(row.Session.Name,row.Session.Folders.ToArray());
            if(added>0){OpsisRecoveryHub.Snapshot("Before importing Explorer session library");WriteNamedCore(sessions);}
            return new LibraryImportResult(added,existing,conflicts);
        }
    }

    public static void ExportPortableNamed(string name, string destination)
    {
        RequirePortableSessionPath(destination);
        var session = new PortableSession(1, name, ReadNamed(name));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(session, new JsonSerializerOptions { WriteIndented = true });
        _ = ParsePortableNamed(System.Text.Encoding.UTF8.GetString(bytes));
        AtomicFile.WritePortableBytes(destination, bytes, overwrite: false,
            () => RequirePortableSessionPath(destination));
    }

    // Preview only: preserve current order and append distinct folders from
    // the selected saved session. No persistence or Explorer action here.
    // Compare the reviewed ordered session with the current saved metadata.
    // The same SessionGate owns the check and write; no stale overwrite.
    public static void ReplaceReviewedNamed(string name, IEnumerable<string> paths, string[] expected)
    {
        if (!ValidSessionName(name)) throw new ArgumentException("Invalid session name.");
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (!sessions.TryGetValue(name, out var actual) ||
                !actual.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Saved session changed; load and review again.");
            SaveNamed(name, paths, replace: true);
        }
    }

    public static string[] MergeFolderPreview(IEnumerable<string> current, IEnumerable<string> incoming)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var paths in new[] { current, incoming })
            foreach (var path in paths)
            {
                if (!IsLocalFolderSyntax(path)) throw new InvalidDataException("Invalid local session folder.");
                if (!seen.Add(path)) continue;
                if (result.Count >= MaximumFolders) throw new InvalidOperationException("Maximum 64 folders.");
                result.Add(path);
            }
        return result.ToArray();
    }

    internal sealed record SessionPreviewRow(string Path, bool Checked);
    // Shared review projection for captured folders and named sessions. Existing
    // unchecked rows are never implicitly reselected, even if captured again.
    internal static SessionPreviewRow[] MergeReviewedFolders(IEnumerable<SessionPreviewRow> current, IEnumerable<string> incoming)
    {
        var existing = current.ToArray();
        var merged = MergeFolderPreview(existing.Select(x => x.Path), incoming);
        var selected = existing.Where(x => x.Checked).Select(x => x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = existing.Select(x => x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return merged.Select(path => new SessionPreviewRow(path, !known.Contains(path) || selected.Contains(path))).ToArray();
    }

    public static void DuplicateNamed(string source, string destination)
    {
        if (!ValidSessionName(source) || !ValidSessionName(destination))
            throw new ArgumentException("Invalid session name.");
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (!sessions.TryGetValue(source, out var paths))
                throw new InvalidOperationException("Explorer session not found.");
            if (sessions.ContainsKey(destination) || sessions.Count >= MaximumNamedSessions)
                throw new InvalidOperationException("Session name already exists or session limit reached.");
            sessions.Add(destination, paths.ToArray());
            OpsisRecoveryHub.Snapshot("Before duplicating named Explorer session");
            WriteNamedCore(sessions);
        }
    }

    public static bool DeleteReviewedNamed(string name, string[] expected)
    {
        if (!ValidSessionName(name)) throw new ArgumentException("Invalid session name.");
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (!sessions.TryGetValue(name, out var actual) ||
                !actual.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Saved session changed; load and review again.");
            return DeleteNamed(name);
        }
    }

    public static bool DeleteNamed(string name)
    {
        if (!ValidSessionName(name)) throw new ArgumentException("Invalid session name.", nameof(name));
        lock (SessionGate)
        {
            var sessions = ReadNamedCore();
            if (!sessions.Remove(name)) return false;
            OpsisRecoveryHub.Snapshot("Before deleting named Explorer session");
            WriteNamedCore(sessions);
            return true;
        }
    }


    internal static bool IsLocalFolderSyntax(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 1024 || path.Any(char.IsControl) ||
            path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\')
            return false;
        if (path[3..].Contains(':') || path.Contains('/') || path.Contains('"') || path.Split('\\').Any(x => x is "." or ".."))
            return false;
        // Reject Windows aliases that can normalize to a different object.
        // A root or a single trailing directory separator remains valid.
        var tail = path[3..].TrimEnd('\\');
        if (tail.Length > 0 && tail.Split('\\').Any(part => !OpsisEcosystemGallery.SafeRelative(part))) return false;
        return Path.IsPathFullyQualified(path);
    }

    public static bool IsLocalFolderPath(string? path)
    {
        if (!IsLocalFolderSyntax(path)) return false;
        try { return new DriveInfo(Path.GetPathRoot(path!)!).DriveType is DriveType.Fixed or DriveType.Removable; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }

    public static string[] Normalize(IEnumerable<string> paths) =>
        paths.Where(IsLocalFolderPath).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaximumFolders).ToArray();

    /// <summary>Longest time the UI waits for the Shell automation: an Explorer that does not answer must never freeze Opsis.</summary>
    public const int CaptureTimeoutMs = 5000;
    private static int _captureBusy;
    internal static bool CaptureBusy => System.Threading.Volatile.Read(ref _captureBusy) != 0;

    /// <summary>Captures the open Explorer folders on a dedicated, short-lived STA thread bounded by <see cref="CaptureTimeoutMs"/>.</summary>
    public static string[] Capture() => Capture(()=>CaptureCore(), CaptureTimeoutMs);

    /// <summary>Runs <paramref name="work"/> on a background STA thread and gives up after <paramref name="timeoutMs"/> (the thread is abandoned, never joined for ever).</summary>
    public static string[] Capture(Func<string[]> work, int timeoutMs) =>
        RunShellOperation(work, timeoutMs) ?? Array.Empty<string>();

    // Same STA admission gate for capture and live view operations. Keep the
    // gate held until the actual COM worker exits, even after a UI timeout.
    internal static T RunShellOperation<T>(Func<T> work, int timeoutMs,
        System.Threading.ApartmentState apartment = System.Threading.ApartmentState.STA)
    {
        if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
            throw new InvalidOperationException("Compatibility review required.");
        ArgumentNullException.ThrowIfNull(work);
        if (timeoutMs <= 0 || timeoutMs > CaptureTimeoutMs) throw new ArgumentOutOfRangeException(nameof(timeoutMs));
        if (System.Threading.Interlocked.CompareExchange(ref _captureBusy, 1, 0) != 0)
            throw new InvalidOperationException("A previous Explorer capture is still running.");
        T result = default!; Exception? failure = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { result = work(); }
            catch (Exception e) { failure = e; }
            finally { System.Threading.Volatile.Write(ref _captureBusy, 0); }
        }) { IsBackground = true, Name = "Opsis Explorer capture" };
        try
        {
            thread.SetApartmentState(apartment);
            thread.Start();
        }
        catch
        {
            System.Threading.Volatile.Write(ref _captureBusy, 0);
            throw;
        }
        if (!thread.Join(timeoutMs)) throw new TimeoutException("Explorer did not answer within " + timeoutMs / 1000 + " s.");
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        return result;
    }

    internal static bool ValidNativeViewMode(int mode) => mode is >= 1 and <= 8;

    // IShellFolderViewDual2.CurrentViewMode is a documented automation property.
    // The existing Shell.Application owner handles explicit local folder views.
    public static int ReadNativeViewMode(string folder) =>
        NativeViewOperation(folder, (document, checkTarget, check) => ReadMode(document, checkTarget));

    public static int ApplyNativeViewMode(string folder, int expected, int requested)
    {
        if (!ValidNativeViewMode(expected) || !ValidNativeViewMode(requested))
            throw new ArgumentOutOfRangeException(nameof(requested));
        return NativeViewOperation(folder, (document, checkTarget, check) =>
            ChangeNativeViewMode(expected, requested, () => ReadMode(document, checkTarget),
                value => { WindowsUpdateGuard.RequireNativeWrite(); checkTarget(); ((dynamic)document).CurrentViewMode = (uint)value; }, check));
    }

    private static void CheckNativeViewWritable()
    {
        OpsisModCompatibility.RequireDirectNativeWrite("Explorer");
    }

    internal static int ChangeNativeViewMode(int expected, int requested, Func<int> read, Action<int> write, Action check)
    {
        if (!ValidNativeViewMode(expected) || !ValidNativeViewMode(requested))
            throw new ArgumentOutOfRangeException(nameof(requested));
        check();
        if (read() != expected) throw new InvalidOperationException("Explorer view changed; read it again before applying.");
        ShellPreferenceTransaction.Apply(new Dictionary<string,int> { ["view"] = expected },
            new Dictionary<string,int> { ["view"] = requested }, _ => read(), (_, value) => write(value), check);
        return read();
    }

    private static int ReadMode(object document, Action checkTarget)
    {
        checkTarget();
        int value = Convert.ToInt32(((dynamic)document).CurrentViewMode);
        if (!ValidNativeViewMode(value)) throw new InvalidOperationException("Unsupported native view mode.");
        return value;
    }

    private static readonly string[] NativeColumns =
        { "System.ItemNameDisplay", "System.DateModified", "System.ItemTypeText", "System.Size", "System.DateCreated" };

    // Some Shell builds append a second terminator to the canonical list.
    // Normalize only this exact equivalent; do not strip arbitrary empty fields.
    internal static string NormalizeNativeSort(string value) =>
        value.EndsWith(";;", StringComparison.Ordinal) && !value.EndsWith(";;;", StringComparison.Ordinal)
            ? value[..^1] : value;

    // Shell returns canonical property names, not localized column captions.
    // Unknown or complex original properties are deliberately read-only.
    internal static bool ValidNativeDetail(string property, string? value)
    {
        if (value == null || value.Length > 256 || value.Any(char.IsControl)) return false;
        if (property == "IconSize")
            return int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int size) &&
                size is >= 16 and <= 256 && value == size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (property == "GroupBy")
            return value == "System.Null" || NativeColumns.Contains(value, StringComparer.Ordinal);
        if (property != "SortColumns" || !value.StartsWith("prop:", StringComparison.Ordinal) || !value.EndsWith(';')) return false;
        var columns = value[5..^1].Split(';');
        return columns.Length is >= 1 and <= 5 && columns.All(x => NativeColumns.Contains(x.TrimStart('-'), StringComparer.Ordinal) &&
            (!x.StartsWith('-') || !x.StartsWith("--", StringComparison.Ordinal))) &&
            columns.Select(x => x.TrimStart('-')).Distinct(StringComparer.Ordinal).Count() == columns.Length;
    }

    private static string ReadDetail(object document, string property, Action checkTarget)
    {
        checkTarget();
        string result = property switch
        {
            "IconSize" => Convert.ToInt32(((dynamic)document).IconSize).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "SortColumns" => (string)((dynamic)document).SortColumns,
            "GroupBy" => (string)((dynamic)document).GroupBy,
            _ => throw new ArgumentOutOfRangeException(nameof(property))
        };
        if (result == null || result.Length > 256 || result.Any(char.IsControl)) throw new InvalidOperationException("Invalid native view response.");
        return property == "SortColumns" ? NormalizeNativeSort(result) : result;
    }

    public static string ReadNativeDetail(string folder, string property)
    {
        if (property is not ("IconSize" or "SortColumns" or "GroupBy")) throw new ArgumentOutOfRangeException(nameof(property));
        return NativeViewOperation(folder, (document, checkTarget, check) => ReadDetail(document, property, checkTarget));
    }

    internal static string ChangeNativeDetail(string property, string expected, string requested, Func<string> read, Action<string> write, Action check)
    {
        if (!ValidNativeDetail(property, expected) || !ValidNativeDetail(property, requested))
            throw new ArgumentException("Unsupported native view property or original value; no change made.");
        check();
        if (read() != expected) throw new InvalidOperationException("Explorer view changed; read it again before applying.");
        ShellPreferenceTransaction.Apply(new Dictionary<string,string> { [property] = expected },
            new Dictionary<string,string> { [property] = requested }, _ => read(), (_, value) => write(value), check);
        return read();
    }

    public static string ApplyNativeDetail(string folder, string property, string expected, string requested)
    {
        if (!ValidNativeDetail(property, expected) || !ValidNativeDetail(property, requested))
            throw new ArgumentException("Unsupported native view property or original value; no change made.");
        return NativeViewOperation(folder, (document, checkTarget, check) =>
            ChangeNativeDetail(property, expected, requested, () => ReadDetail(document, property, checkTarget), value =>
            {
                WindowsUpdateGuard.RequireNativeWrite();
                checkTarget();
                switch (property)
                {
                    case "IconSize": ((dynamic)document).IconSize = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                    case "SortColumns": ((dynamic)document).SortColumns = value; break;
                    case "GroupBy": ((dynamic)document).GroupBy = value; break;
                }
            }, check));
    }

    // Only direct, existing, local file/folder children; no verbs, rename,
    // execute, deletion, or modification of other items in the selection.
    internal static bool ValidNativeChildName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && name != "." && name != ".." &&
        name == name.Trim() && !name.EndsWith('.') && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !name.Any(char.IsControl);

    private static string[] ReadNativeSelectionCore(object document, string folder, Action checkTarget)
    {
        checkTarget();
        object? items = null;
        var result = new List<string>();
        try
        {
            items = ((dynamic)document).SelectedItems();
            if (items == null) throw new InvalidOperationException("Native selection unavailable.");
            int count = (int)((dynamic)items).Count;
            if (count < 0 || count > 256) throw new InvalidOperationException("Selection exceeds 256-item review limit.");
            string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            for (int i = 0; i < count; i++)
            {
                object? item = null;
                try
                {
                    item = ((dynamic)items).Item(i);
                    if (item == null) throw new InvalidOperationException("Native selection changed during read.");
                    string path = (string)((dynamic)item).Path;
                    if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), parent, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Selection contains a non-local or virtual item.");
                    string name = Path.GetFileName(path);
                    if (!ValidNativeChildName(name)) throw new InvalidOperationException("Unsupported selected item name.");
                    result.Add(name);
                }
                finally { Release(item); }
            }
            checkTarget();
            return result.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally { Release(items); }
    }

    public static string[] ReadNativeSelection(string folder) =>
        NativeViewOperation(folder, (document, checkTarget, check) => ReadNativeSelectionCore(document, folder, checkTarget));

    public static string[] SetNativeSelection(string folder, string childName, bool selected, bool expectedSelected)
    {
        if (!ValidNativeChildName(childName)) throw new ArgumentException("Choose a direct local child name.", nameof(childName));
        if (!IsLocalFolderPath(folder)) throw new ArgumentException("Choose a local folder.", nameof(folder));
        string path = Path.Combine(Path.GetFullPath(folder), childName);
        if (!PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(path)!, path))
            throw new InvalidOperationException("Child is missing or linked.");
        return NativeViewOperation(folder, (document, checkTarget, check) =>
        {
            object? shellFolder = null, item = null;
            try
            {
                var before = ReadNativeSelectionCore(document, folder, checkTarget);
                if (before.Contains(childName,StringComparer.OrdinalIgnoreCase) != expectedSelected)
                    throw new InvalidOperationException("Native selection changed; read it again before applying.");
                if (selected == expectedSelected) return before;
                shellFolder = ((dynamic)document).Folder;
                if (shellFolder == null) throw new InvalidOperationException("Native folder unavailable.");
                item = ((dynamic)shellFolder).ParseName(childName);
                if (item == null || !string.Equals(Path.GetFullPath((string)((dynamic)item).Path),path,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Native item did not match the requested local child.");
                check();
                if (!PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(path)!, path) ||
                    !before.SequenceEqual(ReadNativeSelectionCore(document,folder,checkTarget),StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Selection or child changed before applying.");
                // SVSI_SELECT + ENSUREVISIBLE, or SVSI_DESELECT; never deselect others.
                WindowsUpdateGuard.RequireNativeWrite();
                checkTarget();
                ((dynamic)document).SelectItem((dynamic)item, selected ? 9 : 0);
                var actual = ReadNativeSelectionCore(document,folder,checkTarget);
                var expected = (selected ? before.Append(childName) : before.Where(n => !string.Equals(n,childName,StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(n => n,StringComparer.OrdinalIgnoreCase);
                if (!actual.SequenceEqual(expected,StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Native selection readback differs; refresh before retrying.");
                return actual;
            }
            finally { Release(item); Release(shellFolder); }
        });
    }

    private sealed record ExplorerOwner(IntPtr Handle, uint Pid, uint Thread, long StartedUtcTicks);

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint pid);

    internal static bool SameExplorerOwner(long expectedStart, long actualStart, long expectedHandle, long actualHandle,
        uint expectedPid, uint actualPid, uint expectedThread, uint actualThread) =>
        expectedStart > 0 && expectedStart == actualStart && expectedHandle != 0 && expectedHandle == actualHandle &&
        expectedPid != 0 && expectedPid == actualPid && expectedThread != 0 && expectedThread == actualThread;

    private static string ExpectedExplorerPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    internal static bool IsExpectedExplorerImage(string? observed, string expected) =>
        !string.IsNullOrWhiteSpace(observed) && Path.IsPathFullyQualified(observed) &&
        string.Equals(Path.GetFullPath(observed), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);

    private static ExplorerOwner ReadOwner(object window)
    {
        var handle = new IntPtr(Convert.ToInt64(((dynamic)window).HWND));
        uint thread = GetWindowThreadProcessId(handle, out uint pid);
        if (handle == IntPtr.Zero || thread == 0 || pid == 0) throw new InvalidOperationException("Explorer owner disappeared.");
        using var process = Process.GetProcessById((int)pid);
        if (!IsExpectedExplorerImage(process.MainModule?.FileName, ExpectedExplorerPath))
            throw new InvalidOperationException("Unexpected Explorer process image.");
        long started = process.StartTime.ToUniversalTime().Ticks;
        if (GetWindowThreadProcessId(handle, out uint actualPid) != thread || actualPid != pid)
            throw new InvalidOperationException("Explorer owner changed during inspection.");
        return new ExplorerOwner(handle,pid,thread,started);
    }

    // Documented Shell interfaces; only the declared read-only methods are
    // called. The preceding slots preserve the SDK COM interface layout.
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowserPrefix
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
        [PreserveSig] int ContextSensitiveHelp(int enterMode);
        [PreserveSig] int InsertMenusSB(IntPtr menu, IntPtr widths);
        [PreserveSig] int SetMenuSB(IntPtr menu, IntPtr oleMenu, IntPtr active);
        [PreserveSig] int RemoveMenusSB(IntPtr menu);
        [PreserveSig] int SetStatusTextSB(IntPtr text);
        [PreserveSig] int EnableModelessSB(int enable);
        [PreserveSig] int TranslateAcceleratorSB(IntPtr message, ushort id);
        [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
        [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
        [PreserveSig] int GetControlWindow(uint id, out IntPtr hwnd);
        [PreserveSig] int SendControlMsg(uint id, uint message, UIntPtr wParam, IntPtr lParam, out IntPtr result);
        [PreserveSig] int QueryActiveShellView(out IntPtr view);
    }

    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellViewPrefix
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
    }

    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderViewPrefix
    {
        [PreserveSig] int GetCurrentViewMode(out uint mode);
        [PreserveSig] int SetCurrentViewMode(uint mode);
        [PreserveSig] int GetFolder(ref Guid iid, out IntPtr folder);
    }

    [ComImport, Guid("1AC3D9F0-175C-11D1-95BE-00609797EA4F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFolder2Prefix
    {
        [PreserveSig] int GetClassID(out Guid clsid);
        [PreserveSig] int Initialize(IntPtr pidl);
        [PreserveSig] int GetCurFolder(out IntPtr pidl);
    }

    [DllImport("shlwapi.dll", ExactSpelling=true)]
    private static extern int IUnknown_QueryService(IntPtr unknown, ref Guid service, ref Guid iid, out IntPtr result);
    [DllImport("shell32.dll", ExactSpelling=true)]
    private static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdn, out IntPtr name);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);

    // Tabbed Explorer keeps every tab's host window "visible"; the selected tab's
    // host is the first one in child Z order. Zero on builds without tab hosts.
    // The caller additionally matches the folder name against the selected tab.
    internal static IntPtr ActiveTabHost(IntPtr window) => FindWindowEx(window,IntPtr.Zero,"ShellTabWindowClass",null);

    private static bool InActiveTab(IntPtr window, IntPtr view)
    {
        if(!IsChild(window,view) || !IsWindowVisible(view))return false;
        var host=ActiveTabHost(window);
        return host==IntPtr.Zero || IsChild(host,view);
    }

    private sealed record VisibleFolder(IntPtr View, string? Path, string? Name);
    // allowVirtual: a visible view without a filesystem location (Home, This PC)
    // is reported with a null path; it is never converted into a path.
    private static VisibleFolder? ReadVisibleFolder(object browser, ExplorerOwner owner, bool allowVirtual=false)
    {
        IntPtr unknown=IntPtr.Zero, nativeBrowser=IntPtr.Zero, nativeView=IntPtr.Zero,
            nativeFolder=IntPtr.Zero, pidl=IntPtr.Zero, pathBuffer=IntPtr.Zero, nameBuffer=IntPtr.Zero;
        object? browserObject=null, viewObject=null, folderObject=null;
        try
        {
            unknown=Marshal.GetIUnknownForObject(browser);
            Guid service=new("4C96BE40-915C-11CF-99D3-00AA004AE837"); // SID_STopLevelBrowser
            Guid browserId=typeof(IShellBrowserPrefix).GUID;
            if(IUnknown_QueryService(unknown,ref service,ref browserId,out nativeBrowser)<0 || nativeBrowser==IntPtr.Zero)
                throw new NotSupportedException("Native Shell browser service not exposed.");
            browserObject=Marshal.GetObjectForIUnknown(nativeBrowser);
            if(((IShellBrowserPrefix)browserObject).QueryActiveShellView(out nativeView)<0 || nativeView==IntPtr.Zero)
                throw new NotSupportedException("Active Shell view not exposed.");
            viewObject=Marshal.GetObjectForIUnknown(nativeView);
            var view=(IShellViewPrefix)viewObject;
            if(view.GetWindow(out var hwnd)<0 || hwnd==IntPtr.Zero)
                throw new NotSupportedException("Active Shell view window not exposed.");
            if(!InActiveTab(owner.Handle,hwnd))return null;
            if(GetWindowThreadProcessId(hwnd,out uint pid)==0 || pid!=owner.Pid)
                throw new InvalidOperationException("Unexpected native folder view owner.");
            string? displayName=null;
            VisibleFolder? Virtual() => allowVirtual && view.GetWindow(out var same)>=0 && same==hwnd &&
                InActiveTab(owner.Handle,hwnd) && ReadOwner(browser)==owner
                ? new VisibleFolder(hwnd,null,displayName) : null;
            if(viewObject is not IFolderViewPrefix folderView)
                return Virtual() ?? throw new NotSupportedException("Native folder view interface unavailable.");
            Guid persistId=typeof(IPersistFolder2Prefix).GUID;
            if(folderView.GetFolder(ref persistId,out nativeFolder)<0 || nativeFolder==IntPtr.Zero)
                return Virtual() ?? throw new NotSupportedException("Current Shell folder identity not exposed.");
            folderObject=Marshal.GetObjectForIUnknown(nativeFolder);
            if(((IPersistFolder2Prefix)folderObject).GetCurFolder(out pidl)<0 || pidl==IntPtr.Zero)
                throw new NotSupportedException("Current Shell folder PIDL not exposed.");
            if(SHGetNameFromIDList(pidl,0,out nameBuffer)>=0 && nameBuffer!=IntPtr.Zero) // SIGDN_NORMALDISPLAY
                displayName=Marshal.PtrToStringUni(nameBuffer);
            // SIGDN_FILESYSPATH: virtual and non-filesystem folders are refused.
            if(SHGetNameFromIDList(pidl,0x80058000u,out pathBuffer)<0 || pathBuffer==IntPtr.Zero)
                return Virtual() ?? throw new NotSupportedException("Active tab is not a filesystem folder.");
            string? path=Marshal.PtrToStringUni(pathBuffer);
            if(!IsLocalFolderPath(path) || !Directory.Exists(path!) ||
                !PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(path!)!,path!))
                throw new NotSupportedException("Active tab is not an existing unlinked local folder.");
            if(view.GetWindow(out var after)<0 || after!=hwnd || !InActiveTab(owner.Handle,hwnd) ||
                ReadOwner(browser)!=owner)
                throw new InvalidOperationException("Active Shell view changed during inspection.");
            return new VisibleFolder(hwnd,Path.TrimEndingDirectorySeparator(Path.GetFullPath(path!)),displayName);
        }
        finally
        {
            if(pathBuffer!=IntPtr.Zero)Marshal.FreeCoTaskMem(pathBuffer);
            if(nameBuffer!=IntPtr.Zero)Marshal.FreeCoTaskMem(nameBuffer);
            if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);
            Release(folderObject); if(nativeFolder!=IntPtr.Zero)Marshal.Release(nativeFolder);
            Release(viewObject); if(nativeView!=IntPtr.Zero)Marshal.Release(nativeView);
            Release(browserObject); if(nativeBrowser!=IntPtr.Zero)Marshal.Release(nativeBrowser);
            if(unknown!=IntPtr.Zero)Marshal.Release(unknown);
        }
    }

    // Retry window for read-only discovery while a tab is switching or appearing.
    private const int VisibleTabSettleMs = 3000;

    /// <summary>Filesystem location (null for a virtual folder) and Shell display name of the selected tab.</summary>
    internal readonly record struct TabLocation(string? Path, string? Name);

    internal static TabLocation ReadActiveNativeFolder(ExplorerNativeTabs.Window expected) =>
        WithVisibleTab(expected,false,(browser,target,visible,clock)=>new TabLocation(visible.Path,visible.Name));

    internal static TabLocation ReadSelectedTabLocation(ExplorerNativeTabs.Window expected) =>
        WithVisibleTab(expected,true,(browser,target,visible,clock)=>new TabLocation(visible.Path,visible.Name));

    // Navigates only the browser object that owns the visible view of this window,
    // i.e. the selected tab. expectedSource null means "a virtual folder".
    internal static string NavigateSelectedTab(ExplorerNativeTabs.Window expected, string? expectedSource, string destinationFolder)
    {
        string destination=RequireNavigationFolder(destinationFolder);
        return WithVisibleTab(expected,true,(browser,target,visible,clock)=>
            NavigateTabVerified(expectedSource,destination,visible.Path,
                ()=>
                {
                    try
                    {
                        var now=ReadVisibleFolder(browser,target,true);
                        return now==null ? (false,null) : (true,now.Path);
                    }
                    // The view is being replaced ("changed during inspection"): not an
                    // observation. Keep reading; an unverified result still times out.
                    catch(Exception e) when(e is COMException or NotSupportedException or InvalidOperationException)
                    { return (false,null); }
                },
                ()=>
                {
                    RequireNavigationFolder(destination);
                    CheckNativeViewWritable();
                    if(ReadOwner(browser)!=target || clock.ElapsedMilliseconds>=CaptureTimeoutMs-750)
                        throw new InvalidOperationException("Explorer tab changed or expired before navigation.");
                    ((dynamic)browser).Navigate2(destination);
                },
                ()=>
                {
                    if(clock.ElapsedMilliseconds>=CaptureTimeoutMs-400)return false;
                    Thread.Sleep(100);
                    return true;
                }));
    }

    internal static string NavigateTabVerified(string? source,string destination,string? before,
        Func<(bool Observed,string? Path)> read,Action dispatch,Func<bool> wait)
    {
        bool Same(string? expected,string? actual) => expected==null ? actual==null :
            actual!=null && MatchesCapturedFolder(expected,actual);
        if(!Same(source,before))throw new InvalidOperationException("Explorer tab location changed; refresh before navigating.");
        if(before!=null && MatchesCapturedFolder(destination,before))return before;
        dispatch();
        do
        {
            var now=read();
            if(!now.Observed)continue;
            if(now.Path!=null && MatchesCapturedFolder(destination,now.Path))return now.Path;
            if(!Same(source,now.Path))
                throw new InvalidOperationException("Explorer tab navigated elsewhere; no automatic retry.");
        }while(wait());
        throw new TimeoutException("Explorer tab navigation not verified; refresh, do not replay automatically.");
    }

    private static T WithVisibleTab<T>(ExplorerNativeTabs.Window expected,bool allowVirtual,
        Func<object,ExplorerOwner,VisibleFolder,Stopwatch,T> work) =>
        RunShellOperation(()=>
        {
            var clock=Stopwatch.StartNew();
            var target=new ExplorerOwner(new IntPtr(expected.Handle),expected.Pid,expected.Thread,expected.Started);
            object? shell=null, windows=null, selected=null;
            try
            {
                var type=Type.GetTypeFromProgID("Shell.Application") ??
                    throw new PlatformNotSupportedException("Shell automation unavailable.");
                shell=Activator.CreateInstance(type) ?? throw new InvalidOperationException("Shell automation unavailable.");
                VisibleFolder? result=null;
                while(result==null)
                {
                    try
                    {
                        windows=((dynamic)shell).Windows();
                        int count=(int)((dynamic)windows!).Count;
                        if(count<0 || count>MaximumFolders*4)throw new InvalidOperationException("Shell inventory incomplete.");
                        for(int i=0;i<count;i++)
                        {
                            if(clock.ElapsedMilliseconds>=CaptureTimeoutMs-750)throw new TimeoutException("Active folder observation expired.");
                            object? browser=null;
                            try
                            {
                                browser=((dynamic)windows!).Item(i);
                                if(browser==null || Convert.ToInt64(((dynamic)browser).HWND)!=expected.Handle)continue;
                                if(ReadOwner(browser)!=target ||
                                    !IsExpectedExplorerImage((string)((dynamic)browser).FullName,ExpectedExplorerPath))
                                    throw new InvalidOperationException("Explorer owner changed.");
                                var first=ReadVisibleFolder(browser,target,allowVirtual);
                                if(first==null)continue;
                                var second=ReadVisibleFolder(browser,target,allowVirtual);
                                if(second==null || first.View!=second.View || !SameLocation(first.Path,second.Path))
                                    throw new InvalidOperationException("Active folder changed; refresh.");
                                if(result!=null && (result.View!=second.View || !SameLocation(result.Path,second.Path)))
                                    throw new InvalidOperationException("More than one visible Shell folder view; cannot identify selected tab.");
                                result=second;
                                if(selected==null){ selected=browser; browser=null; }
                            }
                            finally { Release(browser); }
                        }
                        if(result==null)throw new NotSupportedException("No visible native Shell folder view for this window.");
                    }
                    catch(Exception e) when(e is NotSupportedException or InvalidOperationException or COMException)
                    {
                        result=null; Release(selected); selected=null;
                        if(clock.ElapsedMilliseconds>=VisibleTabSettleMs)
                        {
                            if(e is COMException)throw new NotSupportedException("Native Shell view not exposed.",e);
                            throw;
                        }
                        Thread.Sleep(150);
                    }
                    finally { Release(windows); windows=null; }
                }
                return work(selected!,target,result,clock);
            }
            finally { Release(selected);Release(windows);Release(shell); }
        },CaptureTimeoutMs);

    private static bool SameLocation(string? a,string? b) => a==null ? b==null : b!=null && MatchesCapturedFolder(a,b);

    private static bool SameDocument(object a, object b)
    {
        if (ReferenceEquals(a,b)) return true;
        if (!Marshal.IsComObject(a) || !Marshal.IsComObject(b)) return false;
        IntPtr x = IntPtr.Zero, y = IntPtr.Zero;
        try
        {
            x = Marshal.GetIUnknownForObject(a);
            y = Marshal.GetIUnknownForObject(b);
            return x == y;
        }
        finally
        {
            if (y != IntPtr.Zero) Marshal.Release(y);
            if (x != IntPtr.Zero) Marshal.Release(x);
        }
    }

    private static T NativeViewOperation<T>(string folder, Func<object,Action,Action,T> operation) =>
        NativeFolderOperation(folder,(browser,document,checkTarget,check,checkOwner,clock)=>
            operation(document,checkTarget,check));

    private static T NativeFolderOperation<T>(string folder,
        Func<object,object,Action,Action,Action,Stopwatch,T> operation, bool strictInventory=false)
    {
        if (!IsLocalFolderPath(folder) || !Directory.Exists(folder) ||
            !PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(folder)!, folder))
            throw new ArgumentException("Choose an existing unlinked local Explorer folder.");
        string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var elapsed = Stopwatch.StartNew();
        return RunShellOperation(() =>
        {
            object? shell = null, windows = null, selected = null, document = null;
            bool SameFolder(object window)
            {
                string executable = (string)((dynamic)window).FullName;
                if (!IsExpectedExplorerImage(executable, ExpectedExplorerPath)) return false;
                string address = (string)((dynamic)window).LocationURL;
                return Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IsFile && !uri.IsUnc &&
                    string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(uri.LocalPath)), target, StringComparison.OrdinalIgnoreCase);
            }
            try
            {
                var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new PlatformNotSupportedException("Shell automation unavailable.");
                shell = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Cannot open Shell automation.");
                windows = ((dynamic)shell).Windows();
                int count = (int)((dynamic)windows!).Count;
                if (count < 0 || count > MaximumFolders * 4) throw new InvalidOperationException("Too many Shell windows to identify one view safely.");
                for (int i = 0; i < count; i++)
                {
                    object? window = null;
                    try
                    {
                        window = ((dynamic)windows!).Item(i);
                        if (window == null || !SameFolder(window)) continue;
                        if (selected != null) throw new InvalidOperationException("More than one Explorer view matches this folder. Close duplicate views first.");
                        selected = window; window = null;
                    }
                    catch (Exception ex) when (!strictInventory && (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)) { }
                    finally { Release(window); }
                }
                if (selected == null) throw new InvalidOperationException("Open the folder in Explorer before reading or editing its native view.");
                var owner = ReadOwner(selected);
                document = ((dynamic)selected).Document;
                if (document == null) throw new InvalidOperationException("Native folder view unavailable.");
                void CheckOwner()
                {
                    var current = ReadOwner(selected);
                    if (!SameExplorerOwner(owner.StartedUtcTicks,current.StartedUtcTicks,owner.Handle.ToInt64(),current.Handle.ToInt64(),
                        owner.Pid,current.Pid,owner.Thread,current.Thread))
                        throw new InvalidOperationException("Explorer restarted or the window identity changed; operation refused.");
                }
                void CheckTarget()
                {
                    CheckOwner();
                    if (!SameFolder(selected) || !PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(target)!, target))
                        throw new InvalidOperationException("Explorer navigated away or the folder changed; operation refused.");
                    object? active = null;
                    try
                    {
                        active = ((dynamic)selected).Document;
                        if (active == null || !SameDocument(document,active))
                            throw new InvalidOperationException("Explorer view or tab changed; refresh before retrying.");
                    }
                    finally { Release(active); }
                }
                void Check()
                {
                    CheckNativeViewWritable();
                    if (elapsed.ElapsedMilliseconds >= CaptureTimeoutMs - 250)
                        throw new TimeoutException("Explorer operation expired before writing.");
                    CheckTarget();
                }
                CheckTarget();
                return operation(selected, document, CheckTarget, Check, CheckOwner, elapsed);
            }
            finally { Release(document); Release(selected); Release(windows); Release(shell); }
        }, CaptureTimeoutMs);
    }

    private static string RequireNavigationFolder(string folder)
    {
        if (!IsLocalFolderPath(folder) || !Directory.Exists(folder) ||
            !PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(folder)!,folder))
            throw new ArgumentException("Choose an existing unlinked local folder.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
    }

    // Only the identified Shell browser object is navigated; never invoke
    // input shortcuts, create a new window, or infer inactive tab ownership.
    public static string NavigateNativeFolder(string sourceFolder, string destinationFolder)
    {
        string source=RequireNavigationFolder(sourceFolder), destination=RequireNavigationFolder(destinationFolder);
        return NativeFolderOperation(source,(browser,document,checkTarget,check,checkOwner,clock)=>
        {
            string? ReadLocation()
            {
                checkOwner();
                string address=(string)((dynamic)browser).LocationURL;
                if (!Uri.TryCreate(address,UriKind.Absolute,out var uri) || !uri.IsFile || uri.IsUnc ||
                    !IsLocalFolderSyntax(uri.LocalPath)) return null;
                object? view=null, folder=null, item=null;
                try
                {
                    view=((dynamic)browser).Document;
                    if(view==null)return null;
                    folder=((dynamic)view).Folder;
                    if(folder==null)return null;
                    item=((dynamic)folder).Self;
                    if(item==null)return null;
                    string path=(string)((dynamic)item).Path;
                    checkOwner();
                    if(!string.Equals(address,(string)((dynamic)browser).LocationURL,StringComparison.Ordinal) ||
                        !MatchesCapturedFolder(uri.LocalPath,path)) return null;
                    return path;
                }
                finally { Release(item); Release(folder); Release(view); }
            }
            return NavigateVerified(source,destination,ReadLocation,()=>
            {
                RequireNavigationFolder(destination);
                check();
                if(clock.ElapsedMilliseconds>=CaptureTimeoutMs-250)
                    throw new TimeoutException("Explorer navigation expired before dispatch.");
                // IWebBrowser2.Navigate2 accepts a fully qualified local path.
                // No flags requesting new windows, network URLs or shell verbs.
                ((dynamic)browser).Navigate2(destination);
            },()=>
            {
                checkOwner();
                if(clock.ElapsedMilliseconds>=CaptureTimeoutMs-250)return false;
                Thread.Sleep(100);
                return clock.ElapsedMilliseconds<CaptureTimeoutMs-250;
            });
        },strictInventory:true);
    }

    internal static string NavigateVerified(string source,string destination,Func<string?> read,
        Action dispatch,Func<bool> wait)
    {
        string? before=read();
        if(before==null || !MatchesCapturedFolder(source,before))
            throw new InvalidOperationException("Explorer location changed; refresh before navigating.");
        if(MatchesCapturedFolder(source,destination))return before;
        dispatch();
        do
        {
            string? actual=read();
            if(actual!=null)
            {
                if(MatchesCapturedFolder(destination,actual))return actual;
                if(!MatchesCapturedFolder(source,actual))
                    throw new InvalidOperationException("Explorer navigated elsewhere; no automatic retry.");
            }
        }while(wait());
        throw new TimeoutException("Explorer navigation not verified; refresh, do not replay automatically.");
    }

    internal static bool MatchesCapturedFolder(string expected, string actual) =>
        IsLocalFolderSyntax(expected) && IsLocalFolderSyntax(actual) &&
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(actual)),StringComparison.OrdinalIgnoreCase);

    private static string[] CaptureCore(string? exactFolder = null)
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new PlatformNotSupportedException("Shell automation unavailable.");
        object? shell = null, windows = null;
        var locations = new List<string>();
        try
        {
            shell = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Cannot open Shell automation.");
            windows = ((dynamic)shell).Windows();
            int reportedCount = (int)((dynamic)windows!).Count;
            if (reportedCount < 0 || (exactFolder != null && reportedCount > MaximumFolders * 4))
                throw new InvalidOperationException("Explorer inventory incomplete; cannot verify folder presence.");
            int count = Math.Min(MaximumFolders * 4, reportedCount);
            for (int i = 0; i < count; i++)
            {
                object? window = null;
                try
                {
                    window = ((dynamic)windows!).Item(i);
                    if (window == null) continue;
                    string executable = (string)((dynamic)window).FullName;
                    if (!IsExpectedExplorerImage(executable, ExpectedExplorerPath)) continue;
                    string address = (string)((dynamic)window).LocationURL;
                    if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc ||
                        !IsLocalFolderSyntax(uri.LocalPath)) continue;
                    if (exactFolder != null && !MatchesCapturedFolder(exactFolder,uri.LocalPath)) continue;
                    // A Shell COM string alone does not establish a live Explorer view.
                    var before = ReadOwner(window);
                    string afterAddress = (string)((dynamic)window).LocationURL;
                    var after = ReadOwner(window);
                    if (before != after || !string.Equals(address,afterAddress,StringComparison.Ordinal))
                        throw new InvalidOperationException("Explorer folder changed during observation.");
                    locations.Add(uri.LocalPath);
                    if (exactFolder != null) break;
                }
                catch (Exception e) when (exactFolder == null && (e is COMException or InvalidCastException or
                    Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidOperationException or
                    System.ComponentModel.Win32Exception or ArgumentException or UnauthorizedAccessException)) { }
                catch (Exception e) when (exactFolder != null && (e is COMException or InvalidCastException or
                    Microsoft.CSharp.RuntimeBinder.RuntimeBinderException))
                {
                    // Unknown provider entry can make absence uncertain. Do not
                    // open a possible duplicate on an incomplete observation.
                    throw new InvalidOperationException("Explorer folder presence could not be established.",e);
                }
                finally { Release(window); }
            }
        }
        finally { Release(windows); Release(shell); }
        return Normalize(locations);
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    internal static string[] ValidateSavedFolders(string[] paths)
    {
        if (paths.Length > MaximumFolders || paths.Any(x => !IsLocalFolderSyntax(x)))
            throw new InvalidDataException("Invalid saved folder.");
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static string[] Read()
    {
        lock (SessionGate)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(FilePath);
            if (!File.Exists(FilePath)) return Array.Empty<string>();
            var paths = JsonSerializer.Deserialize<string[]>(ReadSessionText(FilePath, 256 * 1024)) ?? throw new InvalidDataException("Invalid Explorer session.");
            // A disconnected removable drive is retained, not an invalid session.
            // RestoreDetailed checks actual drive admission before launch.
            return ValidateSavedFolders(paths);
        }
    }

    public static void Save(IEnumerable<string> paths) => SaveCore(paths,null);

    public static void SaveReviewed(IEnumerable<string> paths,IReadOnlyList<string> expected) =>
        SaveCore(paths,expected.ToArray());

    private static void SaveCore(IEnumerable<string> paths,string[]? expected)
    {
        var selected = paths.Where(IsLocalFolderSyntax).Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumFolders + 1).ToArray();
        if (selected.Length == 0 || selected.Length > MaximumFolders)
            throw new InvalidOperationException("Select between 1 and 64 local Explorer folders.");
        lock (SessionGate)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(FilePath);
            var current=Read();
            if(expected!=null && !current.SequenceEqual(expected,StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Default Explorer session changed; review again.");
            if (current.SequenceEqual(selected, StringComparer.OrdinalIgnoreCase)) return;
            OpsisRecoveryHub.Snapshot("Before saving Explorer folder session");
            MotionDesk.Containers.NativeMigration.RejectReparsePath(FilePath + ".bak");
            AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(selected));
        }
    }

    // Native Explorer decides whether to reuse a window or create one.
    // There is no supported public API to guarantee tabs on every Windows build.
    private static int _restoreBusy;
    public static int Restore(IEnumerable<string> paths) => Restore(paths, System.Threading.CancellationToken.None);

    public static int Restore(IEnumerable<string> paths, System.Threading.CancellationToken token) =>
        RestoreDetailed(paths, token).Opened;

    public sealed record RestoreResult(int Opened, int Skipped, int Failed, int Remaining, bool Interrupted)
    {
        // Opened retains the legacy launch-request count. Verified and
        // Unverified distinguish observed native presence from dispatch.
        public int Verified { get; init; }
        public int AlreadyOpen { get; init; }
        public int Unverified { get; init; }
    }

    private static bool ReadFolderPresence(string folder, int timeoutMs = CaptureTimeoutMs) =>
        RunShellOperation(()=>CaptureCore(folder).Any(p=>MatchesCapturedFolder(folder,p)),timeoutMs);

    private static bool ConfirmFolderPresence(string folder, CancellationToken token)
    {
        var clock=Stopwatch.StartNew();
        while (!token.IsCancellationRequested)
        {
            int remaining=CaptureTimeoutMs-(int)clock.ElapsedMilliseconds;
            if(remaining<=0) return false;
            if(ReadFolderPresence(folder,remaining)) return true;
            remaining=CaptureTimeoutMs-(int)clock.ElapsedMilliseconds;
            if(remaining<=0 || token.WaitHandle.WaitOne(Math.Min(150,remaining))) return false;
        }
        return false;
    }

    internal static RestoreResult RunRestoreBatch(IReadOnlyList<string> folders,
        Func<string, bool> available, Func<string, bool> launch, Func<bool> interrupted,
        Func<string,bool>? alreadyOpen = null, Func<string,bool>? confirm = null)
    {
        int opened = 0, skipped = 0, failed = 0, processed = 0, verified = 0, existing = 0, unverified = 0;
        static bool ObservationFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or
            ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException or
            TimeoutException or COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;
        foreach (var folder in folders)
        {
            if (interrupted()) break;
            try
            {
                if (!available(folder)) skipped++;
                else if (interrupted()) break;
                else if (alreadyOpen?.Invoke(folder)==true) existing++;
                else if (interrupted()) break;
                else if (launch(folder))
                {
                    opened++;
                    if (confirm != null)
                    {
                        try
                        {
                            if (!interrupted() && confirm(folder)) verified++;
                            else unverified++;
                        }
                        catch (Exception ex) when (ObservationFailure(ex))
                        {
                            unverified++;
                            RotatingLogger.Write("Explorer folder readback: " + ex.GetType().Name);
                        }
                    }
                }
                else failed++;
            }
            catch (Exception ex) when (ObservationFailure(ex))
            {
                failed++;
                RotatingLogger.Write("Explorer folder restore: " + ex.GetType().Name);
            }
            processed++;
        }
        return new RestoreResult(opened, skipped, failed, folders.Count - processed, processed < folders.Count)
        { Verified=verified, AlreadyOpen=existing, Unverified=unverified };
    }

    public static RestoreResult RestoreDetailed(IEnumerable<string> paths, CancellationToken token, bool reopenExisting = false)
    {
        if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold)
            throw new InvalidOperationException("Compatibility review required.");
        if (System.Threading.Interlocked.CompareExchange(ref _restoreBusy, 1, 0) != 0)
            throw new InvalidOperationException("An Explorer folder restore is already running.");
        try
        {
            // Validate syntax first so disconnected drives count as skipped,
            // not silently removed from the selected folder list.
            var folders = paths.Where(IsLocalFolderSyntax).Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaximumFolders).ToArray();
            return RunRestoreBatch(folders,
                folder => IsLocalFolderPath(folder) && Directory.Exists(folder) &&
                    PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(folder)!, folder),
                folder =>
                {
                    WindowsUpdateGuard.RequireNativeWrite();
                    var start = new ProcessStartInfo(ExpectedExplorerPath) { UseShellExecute = false };
                    start.ArgumentList.Add(folder);
                    using var process = Process.Start(start);
                    return process != null;
                },
                () => token.IsCancellationRequested || SafeModeService.IsSafeMode ||
                    WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold,
                alreadyOpen: reopenExisting ? null : folder=>ReadFolderPresence(folder),
                confirm: folder=>ConfirmFolderPresence(folder,token));
        }
        finally { System.Threading.Volatile.Write(ref _restoreBusy, 0); }
    }
}
