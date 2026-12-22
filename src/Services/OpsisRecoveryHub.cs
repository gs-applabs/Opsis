using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace MotionDesk.Services;

/// <summary>
/// Unified recovery for Opsis-owned settings, and read-only Windows shell inventory.
/// Never overwrite Windows Resource Protection files: only CBS/DISM/SFC or System Restore
/// can repair Windows. An inventory is diagnostic, not a substitute for a restore point.
/// </summary>
public static partial class OpsisRecoveryHub
{
    public sealed record FileEntry(string RelativePath, string Sha256);
    public sealed class SnapshotManifest
    {
        public string Id { get; set; } = "";
        public string Reason { get; set; } = "";
        public string WindowsBuild { get; set; } = "";
        // Optional for compatibility with historical local and v1 portable
        // manifests. Never infer the source application version from Windows.
        public string? SourceAppVersion { get; set; }
        public DateTime CreatedUtc { get; set; }
        public List<FileEntry> Files { get; set; } = new();
    }
    public sealed record SystemFile(string Name, string Version, string Sha256, bool Available);
    public sealed class SystemInventory
    {
        public DateTime RecordedUtc { get; set; }
        public string Fingerprint { get; set; } = "";
        public List<SystemFile> Files { get; set; } = new();
    }
    private static readonly object Sync = new();
    public static string Root => Path.Combine(AppPaths.AppDataFolder, "RecoveryHub");
    private static string SnapshotsRoot => Path.Combine(Root, "snapshots");
    private static string InventoryFile => Path.Combine(Root, "system-inventory.json");
    private static string ImpactReportFile => Path.Combine(Root, "windows-update-impact.txt");

    public static string WindowsFingerprint()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        string V(string name) => Convert.ToString(key?.GetValue(name)) ?? "?";
        return "Build=" + V("CurrentBuildNumber") + ";UBR=" + V("UBR") +
               ";Display=" + V("DisplayVersion") + ";Lab=" + V("BuildLabEx");
    }
    private static string Sha(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static bool IsAllowed(string path)
    {
        if (string.IsNullOrEmpty(path) || !OpsisEcosystemGallery.SafeRelative(path) ||
            path.Contains('\\') || path.Any(char.IsControl)) return false;
        var p = path;
        if (p.Contains("..", StringComparison.Ordinal) || p.StartsWith('/') || p.Contains(':') ||
            p.Split('/').Any(part => part.Length == 0 || part != part.Trim() || part.EndsWith('.'))) return false;
        if (p is "settings.json" or "wallpaper.json" or "module-core.json" or "automations.json" or "automation.json" or "window-rules.json" or "start-studio.json" or "taskbar-designer.json" or "taskbar-monitor-profiles.json" or "native-start-original.json" or "native-shell-theme-backups.json" or "native-shell-typed-backups.json" or "explorer-session.json" or "explorer-named-sessions.json" or "native-taskbar-autohide.json" or "screensaver-studio.json" or "gallery-managed-themes.json" or "zone-presets.json") return true;
        if (p is "native-profiles/explorer-view-before-opsis.json" or
            "native-profiles/taskbar-before-opsis.json" or "deskstrip/config.json" or "deskstrip/config.json.bak") return true;
        if (p.StartsWith("profiles/", StringComparison.Ordinal) && p.Count(ch => ch == '/') == 1)
        {
            var file = p[9..];
            if (file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) file = file[..^4];
            return file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                file.Length > 5 && AutomationService.IsExactProfileName(file[..^5]);
        }
        if (p.StartsWith("widget-designs/", StringComparison.OrdinalIgnoreCase) &&
            p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && p.Count(ch => ch == '/') == 1)
            return true;
        if (p.StartsWith("weather-scenes/", StringComparison.OrdinalIgnoreCase) &&
            p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && p.Count(ch => ch == '/') == 1)
            return true;
        return p.StartsWith("appearance-presets/", StringComparison.OrdinalIgnoreCase) &&
               p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && p.Count(ch => ch == '/') == 1;
    }

    private static string SourceFor(string relative) => relative switch
    {
        "native-profiles/explorer-view-before-opsis.json" => ExplorerViewProfiles.BackupPath,
        "native-profiles/taskbar-before-opsis.json" => TaskbarViewProfiles.BackupPath,
        _ => Path.Combine(AppPaths.AppDataFolder, relative.Replace('/', Path.DirectorySeparatorChar))
    };

    private static IEnumerable<string> OwnedFiles()
    {
        if (File.Exists(ExplorerViewProfiles.BackupPath))
            yield return "native-profiles/explorer-view-before-opsis.json";
        if (File.Exists(TaskbarViewProfiles.BackupPath))
            yield return "native-profiles/taskbar-before-opsis.json";
        yield return "settings.json";
        yield return "module-core.json";
        yield return "wallpaper.json";
        yield return "automations.json";
        yield return "automation.json";
        yield return "window-rules.json";
        yield return "start-studio.json";
        yield return "taskbar-designer.json";
        yield return "taskbar-monitor-profiles.json";
        yield return "native-start-original.json";
        yield return "native-shell-theme-backups.json";
        yield return "native-shell-typed-backups.json";
        yield return "explorer-session.json";
        yield return "explorer-named-sessions.json";
        yield return "native-taskbar-autohide.json";
        yield return "screensaver-studio.json";
        yield return "gallery-managed-themes.json";
        yield return "zone-presets.json";
        var widgetFolder = Path.Combine(AppPaths.AppDataFolder, "widget-designs");
        if (Directory.Exists(widgetFolder) && (File.GetAttributes(widgetFolder) & FileAttributes.ReparsePoint) == 0)
            foreach (var path in Directory.EnumerateFiles(widgetFolder, "*.json", SearchOption.TopDirectoryOnly).Take(250))
                yield return "widget-designs/" + Path.GetFileName(path);

        var sceneFolder = Path.Combine(AppPaths.AppDataFolder, "weather-scenes");
        if (Directory.Exists(sceneFolder) && (File.GetAttributes(sceneFolder) & FileAttributes.ReparsePoint) == 0)
            foreach (var path in Directory.EnumerateFiles(sceneFolder, "*.json", SearchOption.TopDirectoryOnly).Take(250))
                yield return "weather-scenes/" + Path.GetFileName(path);
        var folder = Path.Combine(AppPaths.AppDataFolder, "appearance-presets");
        if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) yield break;
        foreach (var path in Directory.EnumerateFiles(folder, "*.json", SearchOption.TopDirectoryOnly).Take(250))
            yield return "appearance-presets/" + Path.GetFileName(path);
    }

    public static SnapshotManifest Snapshot(string reason) => SnapshotCore(reason, OwnedFiles().Where(IsAllowed));

    // Explicit, local manual backup extends the existing small snapshot
    // owner to saved named workspaces and dock settings. Automatic safety
    // snapshots keep their original, bounded scope. Last Session and
    // internal workspace records have their own runtime lifecycle.
    private static IEnumerable<string> ManualExtraFiles()
    {
        yield return "deskstrip/config.json";
        yield return "deskstrip/config.json.bak";
        var folder=Path.Combine(AppPaths.AppDataFolder,"profiles");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(folder);
        if(!Directory.Exists(folder))yield break;
        int count=0;
        foreach(var file in Directory.EnumerateFiles(folder,"*",SearchOption.TopDirectoryOnly))
        {
            var name=Path.GetFileName(file);
            var relative="profiles/"+name;
            if(!IsAllowed(relative))continue;
            string profile=name.EndsWith(".bak",StringComparison.OrdinalIgnoreCase)?name[..^9]:name[..^5];
            if(profile.Equals("Last Session",StringComparison.OrdinalIgnoreCase)||
                profile.StartsWith("__opsis",StringComparison.OrdinalIgnoreCase))continue;
            if(++count>600)throw new InvalidDataException("Too many named workspace files for a settings snapshot.");
            yield return relative;
        }
    }

    internal static SnapshotManifest SnapshotManualSettings()
    {
        lock(Sync)
        {
            var files=OwnedFiles().Concat(ManualExtraFiles()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            // Count existing admitted files before publishing anything. Never
            // silently omit a named profile due to the manifest limit.
            var existing=new List<string>();
            foreach(var relative in files)
            {
                if(!IsAllowed(relative))continue;
                var source=SourceFor(relative);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(source);
                if(File.Exists(source))existing.Add(relative);
                if(existing.Count>600)throw new InvalidDataException("Settings snapshot file quota exceeded.");
            }
            return SnapshotCore("Manual user backup",existing);
        }
    }
    internal static SnapshotManifest SnapshotShellOwnerHandoff() =>
        SnapshotCore("Before switching OPSIS shell owners and visual profiles",new[]{"settings.json","start-studio.json","taskbar-designer.json","taskbar-monitor-profiles.json"});

    // A profile-specific restore must not roll back unrelated desktop settings.
    internal static SnapshotManifest SnapshotWorkspaceProfile(string name)
    {
        var relative = "profiles/" + name + ".json";
        if (!IsAllowed(relative)) throw new InvalidDataException("Invalid workspace recovery path.");
        return SnapshotCore("Workspace profile: " + name, new[] { relative, relative + ".bak" });
    }

    private static SnapshotManifest SnapshotCore(string reason, IEnumerable<string> files)
    {
        lock (Sync)
        {
            if (reason.Length is < 1 or > 120) throw new ArgumentOutOfRangeException(nameof(reason));
            var id = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..10];
            var directory = Path.Combine(SnapshotsRoot, id);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(directory);
            Directory.CreateDirectory(directory);
            var manifest = new SnapshotManifest
            {
                Id = id, Reason = reason, WindowsBuild = WindowsFingerprint(),
                SourceAppVersion = AppVersion.Number.ToString(), CreatedUtc = DateTime.UtcNow
            };
            long total = 0;
            foreach (var relative in files.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!IsAllowed(relative)) throw new InvalidDataException("Unsupported snapshot path.");
                var source = SourceFor(relative);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(source);
                if (!File.Exists(source)) continue;
                MotionDesk.Containers.NativeMigration.RejectReparsePath(source);
                var info = new FileInfo(source);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (info.Length > 4 * 1024 * 1024 || (total += info.Length) > 24 * 1024 * 1024)
                    throw new InvalidDataException("Opsis backup storage quota exceeded.");
                var destination = Path.Combine(directory, "files", relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination, false);
                manifest.Files.Add(new FileEntry(relative, Sha(destination)));
            }
            var serialized = JsonSerializer.Serialize(manifest);
            if (manifest.Files.Count > 600 || System.Text.Encoding.UTF8.GetByteCount(serialized) > 128 * 1024)
                throw new InvalidDataException("Snapshot manifest quota exceeded.");
            AtomicFile.WriteAllText(Path.Combine(directory, "manifest.json"), serialized);
            return manifest;
        }
    }

    public static IReadOnlyList<SnapshotManifest> List()
    {
        if (!Directory.Exists(SnapshotsRoot)) return Array.Empty<SnapshotManifest>();
        var list = new List<SnapshotManifest>();
        foreach (var folder in Directory.EnumerateDirectories(SnapshotsRoot).Take(500))
        {
            try
            {
                list.Add(ReadSnapshotManifest(Path.GetFileName(folder)));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { }
        }
        return list.OrderByDescending(x => x.CreatedUtc).ToArray();
    }

    // List and restore share the same bounded manifest admission; no payload writes during listing.
    private static bool ValidSnapshotId(string? id)=>id is {Length:>0 and <=60}&&
        id.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-');

    private static SnapshotManifest ReadSnapshotManifest(string id)
    {
        if (!ValidSnapshotId(id))throw new InvalidDataException("Invalid snapshot identifier.");
        var path = Path.Combine(SnapshotsRoot, id, "manifest.json");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ReadSnapshotManifest(stream,id);
    }

    private static SnapshotManifest ReadSnapshotManifest(Stream stream,string? expectedId)
    {
        if (stream.Length is <= 0 or > 128 * 1024) throw new InvalidDataException("Invalid manifest size.");
        using var doc = JsonDocument.Parse(stream);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Files", out var entries) || entries.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Malformed manifest.");
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid manifest entry.");
            PluginCapabilityManifest.RequireUniqueFields(entry);
        }
        var manifest = doc.RootElement.Deserialize<SnapshotManifest>() ?? throw new InvalidDataException("Missing manifest.");
        if (!ValidSnapshotId(manifest.Id)||(expectedId!=null&&manifest.Id!=expectedId)||
            manifest.Reason is not { Length: >0 and <=120 }||manifest.WindowsBuild is not {Length:<=512}||
            (manifest.SourceAppVersion!=null&&(manifest.SourceAppVersion.Length>32||
                !Version.TryParse(manifest.SourceAppVersion,out _)))||
            manifest.Files == null || manifest.Files.Count > 600)
            throw new InvalidDataException("Malformed manifest.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in manifest.Files)
            if (entry == null || !IsAllowed(entry.RelativePath) || !VerifiedRollbackService.ValidDigest(entry.Sha256) ||
                !seen.Add(Path.GetFullPath(SourceFor(entry.RelativePath))))
                throw new InvalidDataException("Unsupported or duplicate restore path or digest.");
        return manifest;
    }

    internal sealed record RestoreReviewRow(string RelativePath,string State,string SavedDigest,string? CurrentDigest);
    internal sealed record RestoreReview(string Id,string Reason,DateTime CreatedUtc,string WindowsBuild,
        RestoreReviewRow[] Rows,string Token,string? SourceAppVersion,string CurrentAppVersion,string? CurrentWindowsBuild)
    {
        internal int Changes=>Rows.Count(x=>x.State!="Identical");
        internal string AppVersionRelation=>SourceAppVersion==null?"Unknown":
            Version.TryParse(SourceAppVersion,out var saved)&&Version.TryParse(CurrentAppVersion,out var current)&&saved==current
                ?"Same":"Different";
        internal string WindowsBuildRelation=>string.IsNullOrEmpty(WindowsBuild)||string.IsNullOrEmpty(CurrentWindowsBuild)
            ?"Unknown":string.Equals(WindowsBuild,CurrentWindowsBuild,StringComparison.Ordinal)?"Same":"Different";
    }

    private static List<(byte[] bytes,string dest,string relative)> ReadVerifiedRestore(SnapshotManifest manifest)
    {
        var folder=Path.Combine(SnapshotsRoot,manifest.Id);
        var validated=new List<(byte[] bytes,string dest,string relative)>();
        long total=0;
        foreach(var entry in manifest.Files)
        {
            var source=Path.Combine(folder,"files",entry.RelativePath.Replace('/',Path.DirectorySeparatorChar));
            var destination=SourceFor(entry.RelativePath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(destination);
            var bytes=ReadRestoreBytes(source);
            if((total+=bytes.Length)>24*1024*1024)throw new InvalidDataException("Backup restore quota exceeded.");
            if(!RestoreDigest(bytes).Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Backup integrity verification failed.");
            validated.Add((bytes,destination,entry.RelativePath));
        }
        return validated;
    }

    private static RestoreReview PrepareReview(string id,out List<(byte[] bytes,string dest,string relative)> verified,
        out Dictionary<string,byte[]?> expected)
    {
        if(ReadSettingsRestoreJournal()?.Phase=="Pending")throw new IOException("An interrupted settings restore requires startup recovery.");
        var manifest=ReadSnapshotManifest(id);
        verified=ReadVerifiedRestore(manifest);
        expected=new(StringComparer.OrdinalIgnoreCase);
        var rows=new List<RestoreReviewRow>();
        long total=0;
        foreach(var item in verified)
        {
            byte[]? live=null;
            try{live=ReadRestoreBytes(item.dest);}
            catch(FileNotFoundException){}
            catch(DirectoryNotFoundException){}
            if((total+=live?.Length??0)>24*1024*1024)throw new InvalidDataException("Live settings review quota exceeded.");
            expected.Add(item.dest,live);
            string saved=RestoreDigest(item.bytes);
            string? current=live==null?null:RestoreDigest(live);
            rows.Add(new(item.relative,current==null?"Create":current==saved?"Identical":"Replace",saved,current));
        }
        var ordered=rows.OrderBy(x=>x.RelativePath,StringComparer.Ordinal).ToArray();
        // Token covers exact snapshot identity, metadata, verified payload and
        // live before-images. No absolute paths or contents leave the service.
        string currentVersion=AppVersion.Number.ToString();
        string? currentWindows=null;
        try{currentWindows=WindowsFingerprint();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {RotatingLogger.Write("Recovery Windows fingerprint unavailable: "+ex.GetType().Name);}
        var token=RestoreDigest(JsonSerializer.SerializeToUtf8Bytes(new{manifest.Id,manifest.Reason,
            manifest.CreatedUtc,manifest.WindowsBuild,manifest.SourceAppVersion,CurrentAppVersion=currentVersion,
            CurrentWindowsBuild=currentWindows,Rows=ordered}));
        return new(manifest.Id,manifest.Reason,manifest.CreatedUtc,manifest.WindowsBuild,ordered,token,
            manifest.SourceAppVersion,currentVersion,currentWindows);
    }

    internal static RestoreReview ReviewOwnedSettings(string id)
    {
        lock(Sync)return PrepareReview(id,out _,out _);
    }

    internal static void RestoreReviewedSettings(string id,string token)
    {
        lock(Sync)
        {
            var review=PrepareReview(id,out var verified,out var expected);
            if(!string.Equals(token,review.Token,StringComparison.Ordinal))
                throw new IOException("Snapshot or current settings changed; review again.");
            var changed=review.Rows.Where(x=>x.State!="Identical").Select(x=>x.RelativePath).ToHashSet(StringComparer.Ordinal);
            if(changed.Count==0)return;
            // Same existing safety snapshot, journal, before-image and
            // rollback owner. Identical and unrelated settings stay untouched.
            ApplyVerifiedSettingsBatch("Automatic backup before settings restore",
                verified.Where(x=>changed.Contains(x.relative)).ToList(),expected);
            // The UI review/restore runs synchronously on the WinForms
            // owner thread. Once committed, retire stale in-memory dock
            // settings without saving them back over restored files.
            if(changed.Contains("deskstrip/config.json")||changed.Contains("deskstrip/config.json.bak"))
                MotionDesk.Widgets.DeskStripHostEngine.CloseAfterReviewedRestoreIfCreated();
        }
    }

    public static void RestoreOwnedSettings(string id)
    {
        lock(Sync)
        {
            if(ReadSettingsRestoreJournal()?.Phase=="Pending")
                throw new IOException("An interrupted settings restore requires startup recovery before another restore.");
            var verified=ReadVerifiedRestore(ReadSnapshotManifest(id));
            ApplyVerifiedSettingsBatch("Automatic backup before settings restore",verified,null);
        }
    }

    // ShellPicker uses the same durable journal and recovery path as ordinary
    // owned-settings restore. Only the three explicitly owned appearance files
    // are admitted; the companion/native owner still has its own journal.
    private static readonly string[] ShellVisualPaths={"start-studio.json","taskbar-designer.json","taskbar-monitor-profiles.json"};
    private static readonly string[] ShellOwnerPaths={"settings.json","start-studio.json"};
    private static readonly string[] ShellUnifiedPaths={"settings.json","start-studio.json","taskbar-designer.json","taskbar-monitor-profiles.json"};
    internal static Dictionary<string,byte[]?> CaptureUnifiedShellFiles()=>CaptureShellFiles(ShellUnifiedPaths);
    internal static void ApplyUnifiedShellFiles(IReadOnlyDictionary<string,byte[]?> expected,IReadOnlyDictionary<string,byte[]> changes)
        =>ApplyShellFiles(ShellUnifiedPaths,"Before unified shell owner and visual profile",expected,changes);
    internal static Dictionary<string,byte[]?> CaptureShellVisualFiles()=>CaptureShellFiles(ShellVisualPaths);
    internal static Dictionary<string,byte[]?> CaptureShellOwnerFiles()=>CaptureShellFiles(ShellOwnerPaths);
    private static Dictionary<string,byte[]?> CaptureShellFiles(string[] paths)
    {
        lock(Sync)
        {
            if(ReadSettingsRestoreJournal()?.Phase=="Pending")throw new IOException("Settings recovery pending.");
            var result=new Dictionary<string,byte[]?>(StringComparer.OrdinalIgnoreCase);
            foreach(string relative in paths)
            {
                string path=SourceFor(relative);byte[]? bytes=null;
                try{bytes=ReadRestoreBytes(path);}catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
                result.Add(relative,bytes);
            }
            return result;
        }
    }
    internal static void ApplyShellVisualFiles(IReadOnlyDictionary<string,byte[]?> expected,IReadOnlyDictionary<string,byte[]> changes)
        =>ApplyShellFiles(ShellVisualPaths,"Before unified shell visual profile",expected,changes);
    internal static void ApplyShellOwnerFiles(IReadOnlyDictionary<string,byte[]?> expected,IReadOnlyDictionary<string,byte[]> changes)
        =>ApplyShellFiles(ShellOwnerPaths,"Before OPSIS native owner preference handoff",expected,changes);
    private static void ApplyShellFiles(string[] paths,string reason,IReadOnlyDictionary<string,byte[]?> expected,IReadOnlyDictionary<string,byte[]> changes)
    {
        lock(Sync)
        {
            if(ReadSettingsRestoreJournal()?.Phase=="Pending")throw new IOException("Settings recovery pending.");
            if(expected.Count!=paths.Length || !paths.All(expected.ContainsKey) ||
                changes.Keys.Any(k=>!paths.Contains(k,StringComparer.Ordinal)) ||
                changes.Values.Any(v=>v.Length==0||v.Length>128*1024))throw new InvalidDataException("Invalid shell settings plan.");
            foreach(var pair in expected)
                if(!RestoreBytesMatch(SourceFor(pair.Key),pair.Value))throw new IOException("Shell visual file changed: "+pair.Key);
            if(changes.Count==0)return;
            var validated=changes.Select(p=>(bytes:p.Value,dest:SourceFor(p.Key),relative:p.Key)).ToList();
            var before=expected.ToDictionary(p=>SourceFor(p.Key),p=>p.Value,StringComparer.OrdinalIgnoreCase);
            ApplyVerifiedSettingsBatch(reason,validated,before);
        }
    }

    private static void ApplyVerifiedSettingsBatch(string reason,List<(byte[] bytes,string dest,string relative)> validated,
        IReadOnlyDictionary<string,byte[]?>? expected)
    {
        var safety = SnapshotCore(reason, validated.Select(item => item.relative));
        var safetyEntries = safety.Files.ToDictionary(e => Path.GetFullPath(SourceFor(e.RelativePath)),
            StringComparer.OrdinalIgnoreCase);
        var original = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, dest, _) in validated)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(dest);
            byte[]? prior = null;
            if (safetyEntries.TryGetValue(Path.GetFullPath(dest), out var saved))
            {
                string backup = Path.Combine(SnapshotsRoot, safety.Id, "files", saved.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                MotionDesk.Containers.NativeMigration.RejectReparsePath(backup);
                // Flush the actual safety copy before durable intent can reference it.
                using (var durable = new FileStream(backup, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
                    durable.Flush(flushToDisk: true);
                prior = ReadRestoreBytes(backup);
                if (!Convert.ToHexString(SHA256.HashData(prior)).Equals(saved.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Pre-restore snapshot integrity failed.");
            }
            if (!RestoreBytesMatch(dest, prior))
                throw new IOException("Restore target changed after snapshot: " + dest);
            if(expected!=null && (!expected.TryGetValue(dest,out var previous) ||
                (prior==null?previous!=null:previous==null||!prior.AsSpan().SequenceEqual(previous))))
                throw new IOException("Shell visual target changed during preparation: "+dest);
            original.Add(dest, prior);
        }

        // Persist the whole before/after plan before the first live mutation.
        var intent = new SettingsRestoreJournal(1, Guid.NewGuid().ToString("N"), safety.Id, "Pending",
            validated.Select(item => new SettingsRestoreEntry(item.relative,
                original[item.dest] is byte[] prior ? RestoreDigest(prior) : null,
                RestoreDigest(item.bytes))).ToArray());
        WriteSettingsRestoreJournal(intent);
        try
        {
            int replaced = 0;
            foreach (var (bytes, dest, _) in validated)
            {
                if (!RestoreBytesMatch(dest, original[dest]))
                    throw new IOException("Restore target changed before replacement: " + dest);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                AtomicFile.WriteRecoveryBytes(dest, bytes, () =>
                {
                    if (!RestoreBytesMatch(dest, original[dest]))
                        throw new IOException("Restore target changed before swap: " + dest);
                });
                if (++replaced == 1) SettingsRestoreCrashForTests("after-first-replacement");
            }
            foreach (var (bytes, dest, _) in validated)
                if (!RestoreBytesMatch(dest, bytes))
                    throw new IOException("Restore verification failed: " + dest);
            WriteSettingsRestoreJournal(intent with { Phase = "Committed" });
        }
        catch (Exception failure)
        {
            try { RollbackSettingsRestore(intent); }
            catch (Exception rollback)
            {
                WindowsUpdateGuard.HoldForRecovery();
                throw new AggregateException("Settings restore compensation failed; safety snapshot " + safety.Id,
                    failure, rollback);
            }
            throw;
        }
        finally { AppSettings.InvalidateReadCache(); }
    }

    private static byte[] ReadRestoreBytes(string path)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > 4 * 1024 * 1024) throw new InvalidDataException("Restore file quota exceeded.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Restore file changed while reading.");
        return bytes;
    }

    private static bool RestoreBytesMatch(string path, byte[]? expected)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        try { var actual = ReadRestoreBytes(path); return expected != null && actual.AsSpan().SequenceEqual(expected); }
        catch (FileNotFoundException) { return expected == null; }
        catch (DirectoryNotFoundException) { return expected == null; }
    }

    // Pre-upgrade archive is intentionally separate from the small settings
    // restore format: it includes opaque files and empty folders, and is never
    // interpreted as permission to execute a binary or delete a source.
    internal sealed record UpgradeRoot(string Name, string Source);
    internal sealed record UpgradeEntry(string Root, string RelativePath, bool Directory, long Bytes, string? Sha256);
    internal sealed record UpgradeManifest(int Schema, DateTime CreatedUtc, UpgradeRoot[] Roots, UpgradeEntry[] Entries, string? RegistrySha256 = null);
    private const int UpgradeEntryLimit = 20000;
    private const long UpgradeByteLimit = 4L * 1024 * 1024 * 1024;

    internal static string CreateUserUpgradeArchive()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return CreateUpgradeArchiveCore(Path.Combine(local, "OpsisUpgradeRecovery"), CaptureUserUpgradeRegistry, UserUpgradeRoots());
    }

    private static UpgradeRoot[] UserUpgradeRoots()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(roaming) || string.IsNullOrWhiteSpace(local))
            throw new IOException("User profile paths unavailable.");
        // Do not access AppPaths: lazy migration may move old directories.
        return [
            new("roaming-opsis", Path.Combine(roaming, "Opsis")),
            new("roaming-motiondesk", Path.Combine(roaming, "MotionDeskStudio")),
            new("roaming-studio", Path.Combine(roaming, "Opsis Studio")),
            new("local-opsis", Path.Combine(local, "Opsis"))
        ];
    }

    internal sealed record UpgradeRegistryAddress(string Key, string Name);
    internal sealed record UpgradeRegistryValue(UpgradeRegistryAddress Address, RegistryValueKind? Kind, string? Payload);
    internal sealed record UpgradeRegistrySnapshot(string UserSid, UpgradeRegistryValue[] Values);
    private const int RegistryPayloadLimit = 64 * 1024;
    private static readonly UpgradeRegistryAddress[] InstallerRegistryValues =
    [
        new(@"Software\Microsoft\Windows\CurrentVersion\Run", "Opsis"),
        new(@"Software\Microsoft\Windows\CurrentVersion\Run", "MotionDesk Studio"),
        new(@"Software\Microsoft\Windows\CurrentVersion\Run", "Opsis - Desktop Customization"),
        new(@"Control Panel\Desktop", "SCRNSAVE.EXE"),
        new(@"Software\Opsis\ScreensaverBackup", "SelectedPath"),
        new(@"Software\Opsis\ScreensaverBackup", "OriginalPresent"),
        new(@"Software\Opsis\ScreensaverBackup", "OriginalValue"),
        new(@"Software\Classes\DesktopBackground\shellex\ContextMenuHandlers\Opsis", ""),
        new(@"Software\Classes\DesktopBackground\shellex\ContextMenuHandlers\Opsis", "Executable"),
        new(@"Software\Classes\DesktopBackground\shellex\ContextMenuHandlers\Opsis", "Greek"),
        new(@"Software\Classes\CLSID\{7F45B246-0BA9-4C86-AB71-09F969610F62}\InprocServer32", ""),
        new(@"Software\Classes\CLSID\{7F45B246-0BA9-4C86-AB71-09F969610F62}\InprocServer32", "ThreadingModel")
    ];

    private static string CurrentUserSid()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? throw new IOException("Windows user SID unavailable.");
    }

    private static UpgradeRegistrySnapshot CaptureUserUpgradeRegistry()
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        return CaptureUpgradeRegistry(hive, CurrentUserSid(), InstallerRegistryValues);
    }

    private static UpgradeRegistryValue ReadUpgradeRegistry(RegistryKey hive, UpgradeRegistryAddress address)
    {
        using var key = hive.OpenSubKey(address.Key);
        var value = key?.GetValue(address.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value == null)
        {
            if (key != null && key.GetValueNames().Contains(address.Name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Registry value exists but could not be decoded.");
            return new(address, null, null);
        }
        var kind = key!.GetValueKind(address.Name);
        string payload = kind switch
        {
            RegistryValueKind.String or RegistryValueKind.ExpandString when value is string v => JsonSerializer.Serialize(v),
            RegistryValueKind.DWord when value is int v => JsonSerializer.Serialize(v),
            RegistryValueKind.QWord when value is long v => JsonSerializer.Serialize(v),
            RegistryValueKind.Binary when value is byte[] v => JsonSerializer.Serialize(v),
            RegistryValueKind.MultiString when value is string[] v => JsonSerializer.Serialize(v),
            _ => throw new InvalidDataException("Unsupported registry value type.")
        };
        if (payload.Length > RegistryPayloadLimit) throw new InvalidDataException("Registry value exceeds backup limit.");
        return new(address, kind, payload);
    }

    internal static UpgradeRegistrySnapshot CaptureUpgradeRegistry(RegistryKey hive, string userSid,
        params UpgradeRegistryAddress[] addresses)
    {
        if (addresses.Length is < 1 or > 64 || addresses.Select(a => a.Key + "\0" + a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != addresses.Length ||
            string.IsNullOrWhiteSpace(userSid))
            throw new ArgumentException("Invalid registry backup scope.");
        return new(userSid, addresses.Select(a => ReadUpgradeRegistry(hive, a)).ToArray());
    }

    // Private decoder for the restricted replay helper. Treat the archive as data,
    // never as authority to select registry destinations or executable commands.
    private static object DecodeUpgradeRegistry(UpgradeRegistryValue entry)
    {
        if (entry.Payload == null || entry.Payload.Length > RegistryPayloadLimit)
            throw new InvalidDataException("Invalid registry backup payload.");
        object? decoded = entry.Kind switch
        {
            RegistryValueKind.String or RegistryValueKind.ExpandString => JsonSerializer.Deserialize<string>(entry.Payload),
            RegistryValueKind.DWord => JsonSerializer.Deserialize<int>(entry.Payload),
            RegistryValueKind.QWord => JsonSerializer.Deserialize<long>(entry.Payload),
            RegistryValueKind.Binary => JsonSerializer.Deserialize<byte[]>(entry.Payload),
            RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(entry.Payload),
            _ => throw new InvalidDataException("Unsupported registry restore type.")
        };
        return decoded ?? throw new InvalidDataException("Invalid registry restore value.");
    }

    // A caller must explicitly supply the approved values, not just paths.
    // The real installer does not invoke replay until old executable ownership
    // and rollback authorization are independently verified. Test fixtures use
    // a disposable HKCU key; no production autostart command is replayed here.
    internal static void RestoreMissingUpgradeRegistry(RegistryKey hive, string userSid,
        UpgradeRegistrySnapshot snapshot, params UpgradeRegistryValue[] approved)
    {
        if (snapshot == null || snapshot.Values == null || snapshot.UserSid != userSid ||
            approved.Length > 64 || snapshot.Values.Length > 64)
            throw new InvalidDataException("Registry backup user or scope mismatch.");
        var saved = new Dictionary<UpgradeRegistryAddress, UpgradeRegistryValue>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in snapshot.Values)
        {
            if (item == null || item.Address == null || item.Address.Key == null || item.Address.Name == null ||
                !paths.Add(item.Address.Key + "\0" + item.Address.Name) ||
                !saved.TryAdd(item.Address, item))
                throw new InvalidDataException("Duplicate or invalid registry backup address.");
        }
        var before = new Dictionary<string, UpgradeRegistryValue>();
        var changes = new Dictionary<string, UpgradeRegistryValue>();
        var decoded = new Dictionary<string, object>();
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in approved)
        {
            if (!saved.TryGetValue(item.Address, out var original) || original != item ||
                !selected.Add(item.Address.Key + "\0" + item.Address.Name))
                throw new InvalidDataException("Registry restore value not independently approved.");
            if (item.Kind == null)
            {
                if (item.Payload != null) throw new InvalidDataException("Malformed absent registry value.");
                continue; // never remove an existing value merely because the old one was absent
            }
            string id = changes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            decoded.Add(id, DecodeUpgradeRegistry(item));
            var current = ReadUpgradeRegistry(hive, item.Address);
            if (current.Kind != null && current != item)
                throw new InvalidDataException("Registry restore conflicts with a live value.");
            before.Add(id, current);
            changes.Add(id, item);
        }
        ShellPreferenceTransaction.Apply(before, changes,
            id => ReadUpgradeRegistry(hive, changes[id].Address),
            (id, value) =>
            {
                if (value.Kind == null)
                {
                    using var existing = hive.OpenSubKey(value.Address.Key, writable: true);
                    existing?.DeleteValue(value.Address.Name, throwOnMissingValue: false);
                }
                else
                {
                    using var key = hive.CreateSubKey(value.Address.Key);
                    key.SetValue(value.Address.Name, decoded[id], value.Kind.Value);
                    key.Flush();
                }
            },
            () => { });
    }

    // Restore typed registry values only when the current state equals either
    // the trusted previous state or the independently observed replacement.
    // The caller supplies the approved scope and both snapshots; a journal
    // or an arbitrary registry export alone is not write authorization.
    // No subtree deletion, execution of commands or privilege escalation.
    internal static void RollbackUpgradeRegistry(RegistryKey hive, string identity,
        UpgradeRegistrySnapshot previous, UpgradeRegistrySnapshot replacement,
        params UpgradeRegistryAddress[] scope) =>
        RollbackUpgradeRegistryCore(hive, identity, previous, replacement, scope, validateOnly: false);

    private static void RollbackUpgradeRegistryCore(RegistryKey hive, string identity,
        UpgradeRegistrySnapshot previous, UpgradeRegistrySnapshot replacement,
        UpgradeRegistryAddress[] scope, bool validateOnly, Action? additionalGuard = null)
    {
        lock (Sync)
        {
            if (string.IsNullOrWhiteSpace(identity) || scope.Length is < 1 or > 64 ||
                scope.Any(a => a == null || string.IsNullOrWhiteSpace(a.Key) || a.Name == null) ||
                scope.Select(a => a.Key + "\0" + a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != scope.Length)
                throw new InvalidDataException("Invalid registration rollback scope.");

            Dictionary<UpgradeRegistryAddress, UpgradeRegistryValue> Index(UpgradeRegistrySnapshot snapshot)
            {
                if (snapshot == null || snapshot.UserSid != identity || snapshot.Values == null ||
                    snapshot.Values.Length != scope.Length)
                    throw new InvalidDataException("Registry rollback identity or scope mismatch.");
                var result = new Dictionary<UpgradeRegistryAddress, UpgradeRegistryValue>();
                foreach (var value in snapshot.Values)
                {
                    if (value == null || value.Address == null || !scope.Contains(value.Address) ||
                        !result.TryAdd(value.Address, value))
                        throw new InvalidDataException("Unexpected registry rollback value.");
                    if (value.Kind == null)
                    {
                        if (value.Payload != null) throw new InvalidDataException("Malformed absent registry value.");
                    }
                    else _ = DecodeUpgradeRegistry(value);
                }
                return result;
            }

            var old = Index(previous);
            var next = Index(replacement);
            var before = new Dictionary<string, UpgradeRegistryValue>();
            var changes = new Dictionary<string, UpgradeRegistryValue>();
            foreach (var address in scope)
            {
                var current = ReadUpgradeRegistry(hive, address);
                if (current != old[address] && current != next[address])
                    throw new InvalidDataException("Registry rollback refuses external change: " + address.Name);
                string id = changes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                before.Add(id, current);
                changes.Add(id, old[address]);
            }

            if (validateOnly) return;
            // Reuse the verified compare/write/readback and reverse-on-failure
            // transaction. Decoding the supplied value also supports recovery
            // to the replacement state if an attempted write fails.
            ShellPreferenceTransaction.Apply(before, changes,
                id => ReadUpgradeRegistry(hive, changes[id].Address),
                (id, value) =>
                {
                    if (value.Kind == null)
                    {
                        using var key = hive.OpenSubKey(value.Address.Key, writable: true);
                        if (key != null)
                        {
                            key.DeleteValue(value.Address.Name, throwOnMissingValue: false);
                            key.Flush();
                        }
                    }
                    else
                    {
                        using var key = hive.CreateSubKey(value.Address.Key);
                        key.SetValue(value.Address.Name, DecodeUpgradeRegistry(value), value.Kind.Value);
                        key.Flush();
                    }
                }, additionalGuard ?? (() => { }));

            foreach (var address in scope)
                if (ReadUpgradeRegistry(hive, address) != old[address])
                    throw new IOException("Registry rollback verification failed: " + address.Name);
        }
    }

    // Read the production sidecar only for the current Windows identity.
    // The transaction coordinator must still bind the archive digest to its
    // own durable journal and independently authorize each executable value.
    internal static UpgradeRegistrySnapshot ReadUserUpgradeRegistry(string archive)
    {
        archive = Path.GetFullPath(archive);
        RejectUpgradeLinks(archive);
        if (!Directory.Exists(archive) || archive.EndsWith(".pending", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Upgrade archive was not published.");
        var manifestPath = Path.Combine(archive, "manifest.json");
        var registryPath = Path.Combine(archive, "registry.json");
        RejectUpgradeLinks(manifestPath);
        RejectUpgradeLinks(registryPath);
        UpgradeManifest manifest;
        using (var input = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (input.Length is <= 0 or > 16 * 1024 * 1024)
                throw new InvalidDataException("Invalid upgrade manifest size.");
            manifest = JsonSerializer.Deserialize<UpgradeManifest>(input)
                ?? throw new InvalidDataException("Invalid upgrade manifest.");
        }
        if (manifest.Schema != 1 || manifest.RegistrySha256 is not { Length: 64 } ||
            !manifest.RegistrySha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Missing registry backup digest.");
        using var stream = new FileStream(registryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > 8 * 1024 * 1024 ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), manifest.RegistrySha256,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Registry backup digest mismatch.");
        stream.Position = 0;
        var snapshot = JsonSerializer.Deserialize<UpgradeRegistrySnapshot>(stream)
            ?? throw new InvalidDataException("Missing registry backup.");
        if (snapshot.UserSid != CurrentUserSid() || snapshot.Values == null ||
            snapshot.Values.Length != InstallerRegistryValues.Length ||
            !snapshot.Values.Select(v => v?.Address).SequenceEqual(InstallerRegistryValues))
            throw new InvalidDataException("Registry backup identity or scope mismatch.");
        foreach (var entry in snapshot.Values)
        {
            if (entry.Kind == null)
            {
                if (entry.Payload != null) throw new InvalidDataException("Malformed absent registry value.");
            }
            else _ = DecodeUpgradeRegistry(entry);
        }
        return snapshot;
    }

    private static FileAttributes? UpgradeAttributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void RejectUpgradeLinks(string path)
    {
        for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
            if (UpgradeAttributes(p) is FileAttributes a && (a & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Upgrade archive refuses linked paths.");
    }

    private static bool UpgradeContains(string parent, string child)
    {
        var relative = Path.GetRelativePath(parent, child);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    // Only call as the original user, after stopping all writers. This is a
    // bounded, verified byte archive, not an OS snapshot or a transaction lock.
    // Failed preparation deliberately leaves a .pending folder for inspection;
    // a final directory is published only after both passes agree.
    internal static string CreateUpgradeArchive(string destinationRoot, params UpgradeRoot[] roots) =>
        CreateUpgradeArchiveCore(destinationRoot, null, roots);

    internal static string CreateUpgradeArchiveCore(string destinationRoot, Func<UpgradeRegistrySnapshot>? captureRegistry,
        params UpgradeRoot[] roots)
    {
        lock (Sync)
        {
            destinationRoot = Path.GetFullPath(destinationRoot);
            if (roots.Length is < 1 or > 16) throw new ArgumentException("Invalid upgrade roots.");
            roots = roots.Select(r => new UpgradeRoot(r.Name, Path.GetFullPath(r.Source))).ToArray();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots)
            {
                if (root.Name.Length is < 1 or > 48 || !root.Name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ||
                    !names.Add(root.Name) || UpgradeContains(root.Source, destinationRoot) ||
                    UpgradeContains(destinationRoot, root.Source))
                    throw new ArgumentException("Invalid or overlapping upgrade roots.");
                RejectUpgradeLinks(root.Source);
                if (roots.Any(other => !ReferenceEquals(other, root) &&
                    UpgradeContains(root.Source, other.Source)))
                    throw new ArgumentException("Overlapping source roots.");
            }
            RejectUpgradeLinks(destinationRoot);
            Directory.CreateDirectory(destinationRoot);
            RejectUpgradeLinks(destinationRoot);
            var id = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N");
            var staging = Path.Combine(destinationRoot, id + ".pending");
            var final = Path.Combine(destinationRoot, id);
            Directory.CreateDirectory(staging);
            RejectUpgradeLinks(staging);

            List<UpgradeEntry> Scan(bool copy)
            {
                var entries = new List<UpgradeEntry>();
                long total = 0;
                void Walk(UpgradeRoot root, string source, string relative, int depth)
                {
                    if (depth > 64 || entries.Count >= UpgradeEntryLimit || !ValidUpgradeRelative(relative))
                        throw new InvalidDataException("Upgrade archive entry quota exceeded.");
                    RejectUpgradeLinks(source);
                    var attr = UpgradeAttributes(source) ?? throw new IOException("Upgrade source disappeared.");
                    var target = Path.Combine(staging, "files", root.Name, relative);
                    if ((attr & FileAttributes.Directory) != 0)
                    {
                        entries.Add(new UpgradeEntry(root.Name, relative, true, 0, null));
                        if (copy) { RejectUpgradeLinks(target); Directory.CreateDirectory(target); }
                        foreach (var child in Directory.EnumerateFileSystemEntries(source))
                            Walk(root, child, Path.Combine(relative, Path.GetFileName(child)), depth + 1);
                        return;
                    }
                    using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                    long bytes = input.Length;
                    if (bytes < 0 || bytes > UpgradeByteLimit - total)
                        throw new InvalidDataException("Upgrade archive byte quota exceeded.");
                    total += bytes;
                    var hash = Convert.ToHexString(SHA256.HashData(input));
                    if (copy)
                    {
                        input.Position = 0;
                        RejectUpgradeLinks(target);
                        using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        { input.CopyTo(output); output.Flush(flushToDisk: true); }
                    }
                    RejectUpgradeLinks(target);
                    if (new FileInfo(target).Length != bytes ||
                        !string.Equals(Sha(target), hash, StringComparison.Ordinal))
                        throw new InvalidDataException("Upgrade archive checksum mismatch.");
                    entries.Add(new UpgradeEntry(root.Name, relative, false, bytes, hash));
                }
                foreach (var root in roots)
                {
                    RejectUpgradeLinks(root.Source);
                    if (UpgradeAttributes(root.Source) is not FileAttributes a) continue;
                    if ((a & FileAttributes.Directory) == 0) throw new IOException("Upgrade root is not a directory.");
                    Walk(root, root.Source, "", 0);
                }
                return entries.OrderBy(e => e.Root, StringComparer.Ordinal)
                    .ThenBy(e => e.RelativePath, StringComparer.Ordinal).ToList();
            }

            var registryBefore = captureRegistry?.Invoke();
            var copied = Scan(true);
            var verified = Scan(false);
            if (!copied.SequenceEqual(verified))
                throw new IOException("Upgrade source changed during backup.");
            string? registryHash = null;
            if (registryBefore != null)
            {
                var registryAfter = captureRegistry!.Invoke();
                if (registryBefore.UserSid != registryAfter.UserSid ||
                    !registryBefore.Values.SequenceEqual(registryAfter.Values))
                    throw new IOException("Registry changed during upgrade backup.");
                var registryPath = Path.Combine(staging, "registry.json");
                using (var output = new FileStream(registryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { JsonSerializer.Serialize(output, registryBefore); output.Flush(flushToDisk: true); }
                registryHash = Sha(registryPath);
            }
            var manifest = new UpgradeManifest(1, DateTime.UtcNow, roots, copied.ToArray(), registryHash);
            using (var output = new FileStream(Path.Combine(staging, "manifest.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(output, manifest); output.Flush(flushToDisk: true); }
            RejectUpgradeLinks(staging);
            RejectUpgradeLinks(final);
            Directory.Move(staging, final);
            return final;
        }
    }

    private static bool ValidUpgradeRelative(string relative)
    {
        if (relative == "") return true; // root directory only
        if (relative.Length > 1024 || Path.IsPathRooted(relative) || relative.Contains('/') ||
            relative.Contains(':')) return false;
        foreach (var part in relative.Split('\\'))
        {
            if (part.Length == 0 || part.Length > 255 || part is "." or ".." ||
                part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            var stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                 "123456789¹²³".Contains(stem[3]))) return false;
        }
        return true;
    }

    private sealed record UpgradeRestoreItem(UpgradeEntry Entry, string Backup, string Destination);

    private static List<UpgradeRestoreItem> PrepareUpgradeRestore(string archive, UpgradeRoot[] expectedRoots)
    {
        archive = Path.GetFullPath(archive);
        RejectUpgradeLinks(archive);
        if (!Directory.Exists(archive) || archive.EndsWith(".pending", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Upgrade archive was not published.");
        var manifestPath = Path.Combine(archive, "manifest.json");
        RejectUpgradeLinks(manifestPath);
        UpgradeManifest manifest;
        using (var stream = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length is <= 0 or > 16 * 1024 * 1024)
                throw new InvalidDataException("Invalid upgrade manifest size.");
            manifest = JsonSerializer.Deserialize<UpgradeManifest>(stream)
                ?? throw new InvalidDataException("Invalid upgrade manifest.");
        }
        if (manifest.Schema != 1 || manifest.Roots == null || manifest.Entries == null ||
            expectedRoots.Length is < 1 or > 16 || manifest.Roots.Length != expectedRoots.Length ||
            manifest.Entries.Length > UpgradeEntryLimit)
            throw new InvalidDataException("Invalid upgrade manifest schema or count.");

        if (manifest.RegistrySha256 != null)
        {
            var registryPath = Path.Combine(archive, "registry.json");
            RejectUpgradeLinks(registryPath);
            if (manifest.RegistrySha256.Length != 64 || !manifest.RegistrySha256.All(Uri.IsHexDigit) ||
                !File.Exists(registryPath) || new FileInfo(registryPath).Length > 8 * 1024 * 1024 ||
                !string.Equals(Sha(registryPath), manifest.RegistrySha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Registry sidecar integrity verification failed.");
        }
        var roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in expectedRoots)
        {
            if (root.Name.Length is < 1 or > 48 || !root.Name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
                throw new ArgumentException("Invalid expected root.");
            string source = Path.GetFullPath(root.Source);
            RejectUpgradeLinks(source);
            if (UpgradeContains(source, archive) || UpgradeContains(archive, source) ||
                roots.Values.Any(p => UpgradeContains(p, source) || UpgradeContains(source, p)) ||
                !roots.TryAdd(root.Name, source))
                throw new ArgumentException("Invalid or overlapping restore roots.");
        }
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in manifest.Roots)
        {
            if (root == null || root.Name == null || root.Source == null ||
                !roots.TryGetValue(root.Name, out var expected) ||
                !seenRoots.Add(root.Name) ||
                !string.Equals(expected, root.Source, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Archive roots do not match caller-approved roots.");
        }

        var items = new List<UpgradeRestoreItem>();
        var byPath = new Dictionary<string, UpgradeRestoreItem>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in manifest.Entries)
        {
            if (entry == null || entry.Root == null || entry.RelativePath == null ||
                !roots.TryGetValue(entry.Root, out var root) || !ValidUpgradeRelative(entry.RelativePath) ||
                (!entry.Directory && entry.RelativePath == ""))
                throw new InvalidDataException("Invalid upgrade archive entry.");
            if (entry.Directory ? entry.Bytes != 0 || entry.Sha256 != null :
                entry.Bytes < 0 || entry.Bytes > UpgradeByteLimit - total ||
                entry.Sha256 == null || entry.Sha256.Length != 64 || !entry.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid upgrade entry metadata.");
            if (!entry.Directory) total += entry.Bytes;
            string backup = Path.Combine(archive, "files", entry.Root, entry.RelativePath);
            string destination = Path.Combine(root, entry.RelativePath);
            RejectUpgradeLinks(backup);
            RejectUpgradeLinks(destination);
            var item = new UpgradeRestoreItem(entry, backup, destination);
            if (!byPath.TryAdd(backup, item))
                throw new InvalidDataException("Duplicate archive entry.");
            items.Add(item);
        }
        foreach (var item in items)
        {
            if (item.Entry.RelativePath != "" &&
                (!byPath.TryGetValue(Path.GetDirectoryName(item.Backup)!, out var parent) || !parent.Entry.Directory))
                throw new InvalidDataException("Archive entry is missing its parent directory.");
        }

        // Verify all archive payloads, and reject unlisted files/directories.
        // No destination is changed during this entire preflight.
        var payload = Path.Combine(archive, "files");
        RejectUpgradeLinks(payload);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(string directory, int depth)
        {
            if (depth > 66) throw new InvalidDataException("Archive tree too deep.");
            foreach (var child in Directory.EnumerateFileSystemEntries(directory))
            {
                if (visited.Count >= UpgradeEntryLimit || !byPath.TryGetValue(child, out var item) || !visited.Add(child))
                    throw new InvalidDataException("Unlisted or excessive archive payload.");
                RejectUpgradeLinks(child);
                bool isDirectory = (File.GetAttributes(child) & FileAttributes.Directory) != 0;
                if (isDirectory != item.Entry.Directory)
                    throw new InvalidDataException("Archive entry type mismatch.");
                if (isDirectory) Walk(child, depth + 1);
                else VerifyUpgradeFile(child, item.Entry);
            }
        }
        if (Directory.Exists(payload)) Walk(payload, 0);
        if (visited.Count != items.Count) throw new InvalidDataException("Archive payload missing.");
        foreach (var item in items)
        {
            var attr = UpgradeAttributes(item.Destination);
            if (attr == null) continue;
            if (((attr.Value & FileAttributes.Directory) != 0) != item.Entry.Directory)
                throw new IOException("Restore conflicts with existing entry type.");
            if (!item.Entry.Directory) VerifyUpgradeFile(item.Destination, item.Entry);
        }
        return items;
    }

    private static void VerifyUpgradeFile(string path, UpgradeEntry entry)
    {
        RejectUpgradeLinks(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != entry.Bytes ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), entry.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Upgrade archive or existing destination checksum mismatch.");
    }

    // Only the original non-elevated user may use this in the eventual
    // transaction coordinator. Caller supplies trusted roots, never the manifest.
    // Existing matching bytes are a no-op; differing bytes are a hard conflict.
    // On interruption, rerunning is safe for already published matching files.
    // No registry writes, deletion of live files, or execution of restored files.
    internal static void RestoreUpgradeArchiveMissing(string archive, params UpgradeRoot[] expectedRoots)
    {
        lock (Sync)
        {
            var items = PrepareUpgradeRestore(archive, expectedRoots);
            foreach (var item in items.Where(x => x.Entry.Directory)
                         .OrderBy(x => x.Destination.Length))
            {
                RejectUpgradeLinks(item.Destination);
                Directory.CreateDirectory(item.Destination);
                RejectUpgradeLinks(item.Destination);
            }
            foreach (var item in items.Where(x => !x.Entry.Directory))
            {
                RejectUpgradeLinks(item.Destination);
                if (File.Exists(item.Destination))
                {
                    VerifyUpgradeFile(item.Destination, item.Entry);
                    continue;
                }
                var temporary = Path.Combine(Path.GetDirectoryName(item.Destination)!,
                    ".opsis-restore-" + Guid.NewGuid().ToString("N") + ".part");
                bool created = false;
                try
                {
                    RejectUpgradeLinks(item.Backup);
                    using (var source = new FileStream(item.Backup, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        if (source.Length != item.Entry.Bytes) throw new InvalidDataException("Archive changed.");
                        source.CopyTo(target);
                        target.Flush(flushToDisk: true);
                    }
                    VerifyUpgradeFile(temporary, item.Entry);
                    RejectUpgradeLinks(item.Destination);
                    File.Move(temporary, item.Destination, overwrite: false);
                    created = false;
                }
                finally
                {
                    if (created)
                        try { RejectUpgradeLinks(temporary); File.Delete(temporary); }
                        catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }
    }

    // Installer migration uses a dedicated immutable step journal instead of
    // AtomicFile.ReadAllText's settings fallback: an unpublished .tmp or older
    // .bak must never authorize a destructive operation.
    internal enum UpgradePhase
    {
        Prepared, Quiesced, BackupVerified, ReplacementIntent, ReplacementCompleted,
        DataVerified, Completed, RollbackIntent, RolledBack
    }
    internal sealed record UpgradeJournalStep(int Sequence, UpgradePhase Phase, string UserSid,
        string InstalledVersion, string TargetVersion, string InstallDirectory,
        string? ArchiveManifestSha256, string? PreviousInstallerSha256, string? PreviousStepSha256,
        string? RegistrationSha256 = null);

    private static bool ValidUpgradeDigest(string? hash) =>
        hash is { Length: 64 } && hash.All(Uri.IsHexDigit);

    private static bool ValidUpgradeTransition(UpgradePhase from, UpgradePhase to) => (from, to) switch
    {
        (UpgradePhase.Prepared, UpgradePhase.Quiesced) => true,
        (UpgradePhase.Quiesced, UpgradePhase.BackupVerified) => true,
        (UpgradePhase.BackupVerified, UpgradePhase.ReplacementIntent) => true,
        (UpgradePhase.ReplacementIntent, UpgradePhase.ReplacementCompleted) => true,
        (UpgradePhase.ReplacementCompleted, UpgradePhase.DataVerified) => true,
        (UpgradePhase.DataVerified, UpgradePhase.Completed) => true,
        (UpgradePhase.ReplacementIntent or UpgradePhase.ReplacementCompleted or UpgradePhase.DataVerified,
            UpgradePhase.RollbackIntent) => true,
        (UpgradePhase.RollbackIntent, UpgradePhase.RolledBack) => true,
        _ => false
    };

    private static void ValidateUpgradeStep(UpgradeJournalStep step, UpgradeJournalStep? previous, string? digest)
    {
        if (step == null || string.IsNullOrWhiteSpace(step.UserSid) || step.UserSid.Length > 184 ||
            !Version.TryParse(step.InstalledVersion, out var oldVersion) ||
            !Version.TryParse(step.TargetVersion, out var targetVersion) ||
            oldVersion < new Version(2, 4, 6) || targetVersion < oldVersion ||
            string.IsNullOrWhiteSpace(step.InstallDirectory) || !Path.IsPathFullyQualified(step.InstallDirectory) ||
            !string.Equals(Path.GetFullPath(step.InstallDirectory), step.InstallDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid upgrade journal identity.");
        if (previous == null)
        {
            if (step.Sequence != 0 || step.Phase != UpgradePhase.Prepared ||
                step.PreviousStepSha256 != null || step.ArchiveManifestSha256 != null ||
                step.PreviousInstallerSha256 != null || step.RegistrationSha256 != null)
                throw new InvalidDataException("Invalid initial upgrade journal step.");
            return;
        }
        if (step.Sequence != previous.Sequence + 1 || !ValidUpgradeTransition(previous.Phase, step.Phase) ||
            step.UserSid != previous.UserSid || step.InstalledVersion != previous.InstalledVersion ||
            step.TargetVersion != previous.TargetVersion || step.InstallDirectory != previous.InstallDirectory ||
            step.PreviousStepSha256 != digest)
            throw new InvalidDataException("Invalid upgrade journal transition or chain.");
        if (step.Phase == UpgradePhase.Quiesced)
        {
            if (step.ArchiveManifestSha256 != null || step.PreviousInstallerSha256 != null || step.RegistrationSha256 != null)
                throw new InvalidDataException("Unexpected premature upgrade evidence.");
        }
        else if (!ValidUpgradeDigest(step.ArchiveManifestSha256) || !ValidUpgradeDigest(step.PreviousInstallerSha256) ||
                 (previous.ArchiveManifestSha256 != null && previous.ArchiveManifestSha256 != step.ArchiveManifestSha256) ||
                 (previous.PreviousInstallerSha256 != null && previous.PreviousInstallerSha256 != step.PreviousInstallerSha256))
            throw new InvalidDataException("Upgrade evidence missing or changed.");
        // Older read-only journals remain readable, but new bound evidence
        // cannot be introduced after backup verification or subsequently changed.
        if ((step.RegistrationSha256 != null && !ValidUpgradeDigest(step.RegistrationSha256)) ||
            (step.Phase != UpgradePhase.BackupVerified && step.RegistrationSha256 != previous.RegistrationSha256))
            throw new InvalidDataException("Registration evidence missing or changed.");
    }

    private static (UpgradeJournalStep? Step, string? Digest) ReadUpgradeJournalCore(string directory)
    {
        RejectUpgradeLinks(directory);
        if (!Directory.Exists(directory)) return (null, null);
        // Pending files are not committed authority, even when valid JSON.
        var files = Directory.EnumerateFiles(directory, "*.json").Take(17)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        if (files.Length > 16) throw new InvalidDataException("Too many upgrade journal records.");
        UpgradeJournalStep? previous = null;
        string? digest = null;
        foreach (var file in files)
        {
            if (Path.GetFileName(file) != $"step-{(previous?.Sequence ?? -1) + 1:D3}.json")
                throw new InvalidDataException("Missing or unexpected upgrade journal step.");
            RejectUpgradeLinks(file);
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is <= 0 or > 16 * 1024) throw new InvalidDataException("Invalid journal record size.");
            // Reject ambiguous JSON even in the last record, which has no
            // successor hash to expose a changed representation.
            UpgradeJournalStep step;
            try
            {
                using var record = JsonDocument.Parse(stream);
                if (record.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Invalid upgrade journal record.");
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in record.RootElement.EnumerateObject())
                    if (!names.Add(property.Name))
                        throw new InvalidDataException("Duplicate upgrade journal field.");
                step = record.RootElement.Deserialize<UpgradeJournalStep>()
                    ?? throw new InvalidDataException("Invalid upgrade journal record.");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Malformed upgrade journal record.", ex);
            }
            ValidateUpgradeStep(step, previous, digest);
            stream.Position = 0;
            digest = Convert.ToHexString(SHA256.HashData(stream));
            previous = step;
        }
        return (previous, digest);
    }

    internal static UpgradeJournalStep? ReadUpgradeJournal(string directory)
    {
        lock (Sync) return ReadUpgradeJournalCore(Path.GetFullPath(directory)).Step;
    }

    // Only records observations/intents; no executable or deletion authority.
    // Caller must independently verify package ownership, current identity and
    // archive data before recording each milestone. Single coordinator required.
    internal static UpgradeJournalStep AppendUpgradeJournal(string directory, UpgradeJournalStep proposed)
    {
        lock (Sync)
        {
            directory = Path.GetFullPath(directory);
            RejectUpgradeLinks(directory);
            Directory.CreateDirectory(directory);
            RejectUpgradeLinks(directory);
            var (previous, digest) = ReadUpgradeJournalCore(directory);
            var step = proposed with { PreviousStepSha256 = digest };
            ValidateUpgradeStep(step, previous, digest);
            string final = Path.Combine(directory, $"step-{step.Sequence:D3}.json");
            string staging = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".pending");
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(stream, step); stream.Flush(flushToDisk: true); }
            RejectUpgradeLinks(final);
            File.Move(staging, final, overwrite: false);
            return step;
        }
    }

    // Non-destructive process inventory: names only select candidates. Exact
    // registered install path and readable start time identify a candidate.
    // A foreign/unknown instance blocks quiescence rather than being killed.
    internal sealed record UpgradeProcess(int Id, string Name, string? Image, long? StartedUtcTicks, bool Owned);
    internal static bool IsUpgradeProcessPath(string registeredDirectory, string? image)
    {
        if (string.IsNullOrWhiteSpace(image) || !Path.IsPathFullyQualified(image)) return false;
        string root = Path.GetFullPath(registeredDirectory);
        string actual = Path.GetFullPath(image);
        return UpgradeImageNames
            .Any(name => string.Equals(Path.Combine(root, name), actual, StringComparison.OrdinalIgnoreCase));
    }

    internal static UpgradeProcess[] InspectUpgradeProcesses(string registeredDirectory)
    {
        registeredDirectory = Path.GetFullPath(registeredDirectory);
        RejectUpgradeLinks(registeredDirectory);
        var results = new List<UpgradeProcess>();
        foreach (string name in new[] { "Opsis", "OpsisContainers" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    string? image = null;
                    long? started = null;
                    bool owned = false;
                    try
                    {
                        if (process.HasExited) continue;
                        image = process.MainModule?.FileName;
                        started = process.StartTime.ToUniversalTime().Ticks;
                        if (image != null && IsUpgradeProcessPath(registeredDirectory, image))
                        {
                            RejectUpgradeLinks(image);
                            owned = File.Exists(image);
                        }
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or
                        IOException or UnauthorizedAccessException or NotSupportedException)
                    { owned = false; }
                    results.Add(new(process.Id, name, image, started, owned));
                }
            }
        }
        return results.ToArray();
    }

    // Known official release package digests are independent of the installed
    // folder. The same pinned packages are used by the real-release VM gate.
    internal static string? KnownUpgradeSetupDigest(string version) => version switch
    {
        "2.4.6.1" => "44149c1ce99e85732c5425aa28c40b79565d9607e2e5b7b26414917564602599",
        "2.8.0.2510" => "e380a7aac4159646bb5eaa61772c57701c514e3ab6b319b71ffec5ff0cacc3a9",
        _ => null
    };

    internal static FileStream OpenKnownUpgradeSetup(string version, string setupPath)
    {
        var digest = KnownUpgradeSetupDigest(version)
            ?? throw new InvalidDataException("No independently pinned rollback package for this version.");
        RejectUpgradeLinks(setupPath);
        var length = new FileInfo(setupPath).Length;
        if (length is <= 0 or > 512L * 1024 * 1024)
            throw new InvalidDataException("Rollback installer size outside limits.");
        return UpdateInstallerService.OpenVerified(setupPath, digest);
    }

    internal sealed record UpgradeImageEvidence(string RelativePath, long Bytes, string Sha256);
    private static readonly string[] UpgradeImageNames =
        ["Opsis.exe", "OpsisContainers.exe", @"containers\OpsisContainers.exe"];

    // Identical byte inventories from clean official installers on Windows
    // Server 2022 and 2025, run 46583327538, jobs 142423047939/142423048306.
    internal static UpgradeImageEvidence[] KnownUpgradeImages(string version) => version switch
    {
        "2.4.6.1" =>
        [
            new("Opsis.exe", 189952, "282a3c7b71af5b73fb1b00611353c2ab09f726c600f3c9c395765adc51508e13"),
            new(@"containers\OpsisContainers.exe", 189952, "2fc8a672df4bfeffce3a1fe32602c0becfa46974569547f401dd45a20a20fb78")
        ],
        "2.8.0.2510" =>
        [
            new("Opsis.exe", 101376, "a768ffe0fd655ca2df93ee80bb5a211576bc74244578464e0f82f4397f1654b8")
        ],
        _ => throw new InvalidDataException("No independently certified executable inventory for this release.")
    };

    private const string UpgradeUninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{A9E8F765-1234-4567-89AB-CDEF01234567}_is1";

    internal sealed record RegisteredUpgrade(string Version, string Directory);

    // Registry is a locator, not authorization. Only the exact registered
    // machine-wide directory and known release evidence can pass this preflight.
    internal static RegisteredUpgrade VerifyRegisteredUpgrade(string requestedDirectory, string requestedVersion)
    {
        var registration = ReadRegisteredUpgradeIdentity(requestedDirectory, requestedVersion);
        VerifyUpgradeImages(registration.Directory, KnownUpgradeImages(registration.Version));
        return registration;
    }

    private static RegisteredUpgrade ReadRegisteredUpgradeIdentity(string requestedDirectory, string requestedVersion)
    {
        string directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(requestedDirectory));
        RejectUpgradeLinks(directory);
        using var machine64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var machine32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var user64 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var user32 = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry32);
        using var registration = machine64.OpenSubKey(UpgradeUninstallKey);
        using var duplicateMachine = machine32.OpenSubKey(UpgradeUninstallKey);
        using var duplicateUser64 = user64.OpenSubKey(UpgradeUninstallKey);
        using var duplicateUser32 = user32.OpenSubKey(UpgradeUninstallKey);
        if (registration == null || duplicateMachine != null || duplicateUser64 != null || duplicateUser32 != null)
            throw new InvalidDataException("Missing or ambiguous OPSIS installation identity.");
        var version = registration.GetValue("DisplayVersion") as string;
        var location = registration.GetValue("InstallLocation") as string;
        if (version != requestedVersion || string.IsNullOrWhiteSpace(location) ||
            !Path.IsPathFullyQualified(location) ||
            !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(location)), directory,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Registered installation does not match upgrade request.");
        return new(requestedVersion, directory);
    }

    // Capture only the exact machine-wide Inno registration, not its parent
    // uninstall tree. This read-only sidecar does not authorize elevated replay.
    // The full typed snapshot is bound to the existing journal before staging.
    private static string CaptureRegisteredUpgradeEvidence(RegisteredUpgrade installation, string evidencePath, bool allowCreate)
    {
        _ = ReadRegisteredUpgradeIdentity(installation.Directory, installation.Version);
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        UpgradeRegistrySnapshot Read()
        {
            using var key = hive.OpenSubKey(UpgradeUninstallKey)
                ?? throw new InvalidDataException("Missing upgrade registration.");
            if (key.SubKeyCount != 0 || key.ValueCount is < 1 or > 64)
                throw new InvalidDataException("Unexpected registration scope.");
            var names = key.GetValueNames().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            if (names.Length is < 1 or > 64)
                throw new InvalidDataException("Unexpected registration value count.");
            var snapshot = CaptureUpgradeRegistry(hive, CurrentUserSid(),
                names.Select(name => new UpgradeRegistryAddress(UpgradeUninstallKey, name)).ToArray());
            if (snapshot.Values.Any(v => v.Kind == null))
                throw new InvalidDataException("Registration changed during capture.");
            return snapshot;
        }
        var first = Read();
        var second = Read();
        _ = ReadRegisteredUpgradeIdentity(installation.Directory, installation.Version);
        if (first.UserSid != second.UserSid || !first.Values.SequenceEqual(second.Values))
            throw new InvalidDataException("Registration changed during capture.");
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(first);
        if (data.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("Registration evidence exceeds limit.");
        RejectUpgradeLinks(evidencePath);
        if (UpgradeAttributes(evidencePath) == null)
        {
            if (!allowCreate) throw new InvalidDataException("Registration backup missing.");
            string temporary = evidencePath + "." + Guid.NewGuid().ToString("N") + ".pending";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            RejectUpgradeLinks(evidencePath);
            File.Move(temporary, evidencePath, overwrite: false);
        }
        RejectUpgradeLinks(evidencePath);
        using var existing = new FileStream(evidencePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (existing.Length != data.Length ||
            !SHA256.HashData(existing).SequenceEqual(SHA256.HashData(data)))
            throw new InvalidDataException("Registration differs from saved evidence.");
        return Convert.ToHexString(SHA256.HashData(data));
    }

    // Gate for an original-user coordinator. Do not send a shutdown message
    // to unknown or foreign instances; headless or cross-session instances
    // must be closed through their supported mechanism before continuing.
    // Repeated inventory is intentionally fail-closed, not a process lock.
    internal static void RequireUpgradeQuiescent(RegisteredUpgrade installation)
    {
        VerifyRegisteredUpgrade(installation.Directory, installation.Version);
        if (InspectUpgradeProcesses(installation.Directory).Length != 0)
            throw new IOException("OPSIS or legacy Containers is still running; close all instances before upgrading.");
    }

    // expected must come from an independently trusted release inventory, not
    // from a scan of this same installed folder or from the local journal.
    // Read-only preflight, not an ownership grant for deletion or execution.
    internal static void VerifyUpgradeImages(string registeredDirectory,
        params UpgradeImageEvidence[] expected)
    {
        string root = Path.GetFullPath(registeredDirectory);
        RejectUpgradeLinks(root);
        if (!Directory.Exists(root) || expected.Length is < 1 or > 3)
            throw new InvalidDataException("Missing installed image evidence.");
        var known = new Dictionary<string, UpgradeImageEvidence>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in expected)
        {
            if (item == null || !UpgradeImageNames.Contains(item.RelativePath, StringComparer.OrdinalIgnoreCase) ||
                !ValidUpgradeDigest(item.Sha256) || item.Bytes is <= 0 or > 512L * 1024 * 1024 ||
                !known.TryAdd(item.RelativePath, item))
                throw new InvalidDataException("Invalid or duplicate installed image evidence.");
        }
        if (!known.ContainsKey("Opsis.exe"))
            throw new InvalidDataException("Missing primary executable evidence.");
        foreach (string relative in UpgradeImageNames)
        {
            string path = Path.Combine(root, relative);
            RejectUpgradeLinks(path);
            var attr = UpgradeAttributes(path);
            if (!known.TryGetValue(relative, out var item))
            {
                if (attr != null) throw new InvalidDataException("Unexpected legacy executable.");
                continue;
            }
            if (attr == null || (attr.Value & FileAttributes.Directory) != 0)
                throw new InvalidDataException("Expected installed executable missing.");
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != item.Bytes ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), item.Sha256,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Installed executable digest mismatch.");
        }
    }

    // Complete pristine payload manifests produced independently by both VMs
    // in run 46826295034. Exact manifest bytes are pinned; local inventory
    // cannot grant permission to retire arbitrary user files.
    internal static string? KnownUpgradePayloadDigest(string version) => version switch
    {
        "2.4.6.1" => "4B214EB7B48F4B8E8F20B61D4296A20A301CCB1391D228ACAD25D1248711DF3D",
        "2.8.0.2510" => "613BC19D1DFA1C068D7A5EAC8D6E6B55E35087108C753FE57E7C901C9E721BC0",
        _ => null
    };

    // Narrow retirement inventory: only files shipped in the old Containers
    // subdirectory. This immutable inventory was extracted from the matching
    // two-VM manifest for 2.4.6.1. Never remove the directory recursively.
    internal static UpgradeImageEvidence[] KnownLegacyContainerPayload(string version) => version switch
    {
        "2.4.6.1" =>
        [
            new(@"containers\Microsoft.Windows.SDK.NET.dll", 24877600, "0ec371d93798852e36461c8adddbeadce0f963a04752f0b64e54fe19c1c834a7"),
            new(@"containers\NAudio.Asio.dll", 34304, "ca03780217139b37f7f5b6921d59defb8d24988315b16b167a77fa88caa7d00f"),
            new(@"containers\NAudio.Core.dll", 187904, "fcf493fc47a2f478a65303886b975fbdbf714cbb1f2d79f7fce97e4bb16b01a8"),
            new(@"containers\NAudio.dll", 7680, "c001e49d31497f608b14066b0f10304c0ccb7e3b9df9d5fec5cf3196f92961b8"),
            new(@"containers\NAudio.Midi.dll", 46592, "f246e29921797b173b54229685e997a11f9cc388fa1e589c212328abd7a94ebe"),
            new(@"containers\NAudio.Wasapi.dll", 179200, "618ef0e49d64e7a66dfe64bbf6ae81705b9d9683d8a9f321e5c3024d666bdf82"),
            new(@"containers\NAudio.WinForms.dll", 34304, "b313f530227fd31fc2b6fa74547f4c8a964cde7696c07624dfc19b693fe9c468"),
            new(@"containers\NAudio.WinMM.dll", 57344, "749a01ebbb5edd8b1a03c5263b04de6acadecf52e4cc84d7412bc6e93f180958"),
            new(@"containers\Newtonsoft.Json.dll", 695336, "72cf291d4bab0edd08a9b07c6173e1e7ad1abb7ab727fd7044bf6305d7515661"),
            new(@"containers\OpsisContainers.deps.json", 5932, "066590b7bef06f3a8d3b481bcf80f70537143434758a8b3ac5c7d04bb7e7be1e"),
            new(@"containers\OpsisContainers.dll", 4160512, "d34de1ad4951bc41d4bf2f6f5bd2a889f2e229b72c5e86d4fbe3e737c84d01a0"),
            new(@"containers\OpsisContainers.exe", 189952, "2fc8a672df4bfeffce3a1fe32602c0becfa46974569547f401dd45a20a20fb78"),
            new(@"containers\OpsisContainers.runtimeconfig.json", 519, "96bc2946dff8790400d652ec7f8de7bb043e954980d59470c112788b68a1fbd3"),
            new(@"containers\WinRT.Runtime.dll", 528944, "bcf3a14e8712a90837fc5c0d8c8a24696af2bd7f74e9767597ec81ededfb23db")
        ],
        "2.8.0.2510" => [],
        _ => throw new InvalidDataException("Unknown legacy Containers payload; automatic retirement refused.")
    };

    // Reversible staging of the independently pinned Containers payload.
    // Called only by a coordinator that has established registration, archive
    // integrity, exclusive maintenance, verified rollback package and durable
    // intent. Until integrated, exercise solely in isolated VM fixtures.
    // Every file exists in exactly one location, so interrupted moves can be
    // resumed or reversed. Never overwrite, execute or recursively delete.
    internal static void StageLegacyContainers(string version, string installDirectory,
        string stagingDirectory, bool restore = false) =>
        _ = StageVerifiedRetirement(installDirectory, stagingDirectory, KnownLegacyContainerPayload(version), restore, allowAbsent: false);

    // One staging owner for both initial legacy Containers retirement and
    // old-only residual cleanup. No deletion, no overwrite.
    private static int StageVerifiedRetirement(string installDirectory, string stagingDirectory,
        UpgradeImageEvidence[] inventory, bool restore, bool allowAbsent)
    {
        lock (Sync)
        {
            string root = Path.GetFullPath(installDirectory);
            string stage = Path.GetFullPath(stagingDirectory);
            RejectUpgradeLinks(root);
            RejectUpgradeLinks(stage);
            if (!Directory.Exists(root) || UpgradeContains(root, stage) || UpgradeContains(stage, root) ||
                string.Equals(root, stage, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetPathRoot(root), Path.GetPathRoot(stage), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Legacy retirement requires disjoint same-volume roots.");
            if (inventory.Length == 0) return 0;

            int present = 0;
            var moves = new List<(string Source, string Target, UpgradeImageEvidence Evidence)>();
            foreach (var item in inventory)
            {
                string live = Path.Combine(root, item.RelativePath);
                string retired = Path.Combine(stage, item.RelativePath + ".retired");
                RejectUpgradeLinks(live);
                RejectUpgradeLinks(retired);
                bool hasLive = UpgradeAttributes(live) != null;
                bool hasRetired = UpgradeAttributes(retired) != null;
                if (!hasLive && !hasRetired && allowAbsent) continue;
                if (hasLive == hasRetired)
                    throw new InvalidDataException("Ambiguous legacy retirement state: " + item.RelativePath);
                VerifyUpgradePayloadFile(hasLive ? live : retired, item);
                present++;
                if (restore ? hasRetired : hasLive)
                    moves.Add((restore ? retired : live, restore ? live : retired, item));
            }

            // The complete manifest is checked before any move. Recheck each
            // source and target immediately before use; no unknown-file action.
            // A caller must still exclude concurrent hostile filesystem changes.
            foreach (var move in moves)
            {
                VerifyUpgradePayloadFile(move.Source, move.Evidence);
                RejectUpgradeLinks(move.Target);
                Directory.CreateDirectory(Path.GetDirectoryName(move.Target)!);
                RejectUpgradeLinks(move.Target);
                File.Move(move.Source, move.Target, overwrite: false);
                VerifyUpgradePayloadFile(move.Target, move.Evidence);
            }
            return present;
        }
    }

    // Only the independently pinned previous manifest grants ownership of
    // candidate old-only files. The target inventory must come from an
    // independently trusted package, not the live installation. Caller
    // must establish exclusive maintenance and transaction authority.
    // VM fixture use only until the production handoff is certified.
    internal static int StageLegacyResiduals(string version, string installDirectory,
        string stagingDirectory, string previousManifestPath, UpgradeImageEvidence[] target)
    {
        lock (Sync)
        {
            var installed = ReadRegisteredUpgradeIdentity(installDirectory, "3.0.0.3600");
            string stage = Path.GetFullPath(stagingDirectory);
            string transaction = Path.GetDirectoryName(stage) ?? throw new InvalidDataException("Missing transaction root.");
            RejectUpgradeLinks(transaction);
            if (!Directory.Exists(transaction) || Path.GetFileName(stage) != "residual-retirement" ||
                UpgradeContains(transaction, installed.Directory) || UpgradeContains(installed.Directory, transaction))
                throw new InvalidDataException("Invalid residual transaction location.");
            foreach (var userRoot in UserUpgradeRoots())
                if (UpgradeContains(transaction, userRoot.Source) || UpgradeContains(userRoot.Source, transaction))
                    throw new InvalidDataException("Residual transaction overlaps user data.");
            string lockPath = Path.Combine(transaction, "coordinator.lock");
            RejectUpgradeLinks(lockPath);
            using var coordinatorLock = new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var step = ReadUpgradeJournal(Path.Combine(transaction, "journal"));
            if (step == null || step.UserSid != CurrentUserSid() || step.InstalledVersion != version ||
                step.TargetVersion != installed.Version || step.Phase != UpgradePhase.ReplacementIntent ||
                !string.Equals(step.InstallDirectory, installed.Directory, StringComparison.OrdinalIgnoreCase) ||
                step.PreviousInstallerSha256 != KnownUpgradeSetupDigest(version) || step.RegistrationSha256 == null)
                throw new InvalidDataException("Residual retirement requires a bound replacement intent.");
            string registration = Path.Combine(transaction, "previous-registration.json");
            RejectUpgradeLinks(registration);
            using (var stream = new FileStream(registration, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (stream.Length is <= 0 or > 8 * 1024 * 1024 ||
                    !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), step.RegistrationSha256, StringComparison.Ordinal))
                    throw new InvalidDataException("Residual retirement registration evidence changed.");
            if (InspectUpgradeProcesses(installed.Directory).Length != 0)
                throw new IOException("Close OPSIS before residual staging.");
            var old = ReadKnownUpgradePayload(version, previousManifestPath);
            foreach (var item in old.Files)
                VerifyUpgradePayloadFile(Path.Combine(transaction, "previous-payload", item.RelativePath), item);
            var targetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (target.Length is < 1 or > 30000)
                throw new InvalidDataException("Invalid target inventory count.");
            long total = 0;
            foreach (var item in target)
            {
                if (item == null || string.IsNullOrEmpty(item.RelativePath) || !ValidUpgradeRelative(item.RelativePath) ||
                    !ValidUpgradeDigest(item.Sha256) || item.Bytes < 0 ||
                    item.Bytes > 8L * 1024 * 1024 * 1024 - total || !targetNames.Add(item.RelativePath))
                    throw new InvalidDataException("Invalid target inventory entry.");
                total += item.Bytes;
                VerifyUpgradePayloadFile(Path.Combine(installed.Directory, item.RelativePath), item);
            }
            if (!targetNames.Contains("Opsis.exe"))
                throw new InvalidDataException("Primary target executable missing.");
            var residual = old.Files.Where(item => !targetNames.Contains(item.RelativePath)).ToArray();
            int count = StageVerifiedRetirement(installed.Directory, stagingDirectory, residual, restore: false, allowAbsent: true);
            foreach (var item in target) VerifyUpgradePayloadFile(Path.Combine(installed.Directory, item.RelativePath), item);
            return count;
        }
    }

    internal sealed record UpgradePayloadManifest(int Schema, string Release,
        string InstallerSha256, long TotalBytes, UpgradeImageEvidence[] Files);

    internal static UpgradePayloadManifest ReadKnownUpgradePayload(string version, string manifestPath)
    {
        RejectUpgradeLinks(manifestPath);
        using var stream = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ReadKnownUpgradePayloadStream(version, stream);
    }

    internal static UpgradePayloadManifest ReadEmbeddedLegacyPayload()
    {
        using var resource = typeof(OpsisRecoveryHub).Assembly.GetManifestResourceStream("opsis-legacy-payload-2.4.6.1")
            ?? throw new InvalidDataException("Certified embedded legacy payload missing.");
        if (resource.Length is <= 0 or > 8192) throw new InvalidDataException("Invalid embedded resource size.");
        using var reader = new StreamReader(resource);
        using var compressed = new MemoryStream(Convert.FromBase64String(reader.ReadToEnd()), writable: false);
        using var gzip = new System.IO.Compression.GZipStream(compressed, System.IO.Compression.CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        var buffer = new byte[4096];
        int n;
        while ((n = gzip.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (decoded.Length + n > 64 * 1024) throw new InvalidDataException("Embedded manifest exceeds limit.");
            decoded.Write(buffer, 0, n);
        }
        decoded.Position = 0;
        return ReadKnownUpgradePayloadStream("2.4.6.1", decoded);
    }

    private static UpgradePayloadManifest ReadKnownUpgradePayloadStream(string version, Stream stream)
    {
        var pinned = KnownUpgradePayloadDigest(version)
            ?? throw new InvalidDataException("No independently certified complete payload for this release.");
        if (stream.Length is <= 0 or > 8 * 1024 * 1024 ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), pinned, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Legacy payload manifest digest mismatch.");
        stream.Position = 0;
        var manifest = JsonSerializer.Deserialize<UpgradePayloadManifest>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Missing legacy payload manifest.");
        if (manifest.Schema != 1 || manifest.Release != "v" + version ||
            !string.Equals(manifest.InstallerSha256, KnownUpgradeSetupDigest(version), StringComparison.OrdinalIgnoreCase) ||
            manifest.Files == null || manifest.Files.Length is < 1 or > 30000 ||
            manifest.TotalBytes is < 0 or > 8L * 1024 * 1024 * 1024)
            throw new InvalidDataException("Invalid legacy payload manifest identity.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var item in manifest.Files)
        {
            if (item == null || string.IsNullOrEmpty(item.RelativePath) || !ValidUpgradeRelative(item.RelativePath) ||
                !ValidUpgradeDigest(item.Sha256) || item.Bytes < 0 || item.Bytes > manifest.TotalBytes - total ||
                !paths.Add(item.RelativePath))
                throw new InvalidDataException("Invalid legacy payload entry.");
            total += item.Bytes;
        }
        if (total != manifest.TotalBytes || !paths.Contains("Opsis.exe"))
            throw new InvalidDataException("Incomplete legacy payload inventory.");
        return manifest;
    }

    private static void VerifyUpgradePayloadFile(string path, UpgradeImageEvidence item)
    {
        RejectUpgradeLinks(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != item.Bytes ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), item.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Installed legacy payload differs from the official release: " + item.RelativePath);
    }

    // Preserve the full pinned old payload before any retirement intent.
    // Unknown files are never copied or modified. Existing verified copies
    // are reusable after interruption; conflicting copies fail closed.
    internal static void CaptureLegacyPayload(string version, string installDirectory,
        string backupDirectory, string manifestPath)
    {
        lock (Sync)
        {
            var manifest = ReadKnownUpgradePayload(version, manifestPath);
            CaptureVerifiedPayload(installDirectory, backupDirectory, manifest.Files);
        }
    }

    // Shared bounded copy primitive; caller supplies independently verified
    // inventory, and must exclude concurrent writers. No registration changes.
    internal static void CaptureVerifiedPayload(string sourceDirectory, string backupDirectory,
        UpgradeImageEvidence[] inventory)
    {
        lock (Sync)
        {
            string root = Path.GetFullPath(sourceDirectory);
            string backup = Path.GetFullPath(backupDirectory);
            RejectUpgradeLinks(root);
            RejectUpgradeLinks(backup);
            if (!Directory.Exists(root) || UpgradeContains(root, backup) || UpgradeContains(backup, root) ||
                inventory.Length is < 1 or > 30000)
                throw new InvalidDataException("Unsafe payload backup scope.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var item in inventory)
            {
                if (item == null || string.IsNullOrEmpty(item.RelativePath) || !ValidUpgradeRelative(item.RelativePath) ||
                    !names.Add(item.RelativePath) || !ValidUpgradeDigest(item.Sha256) ||
                    item.Bytes < 0 || item.Bytes > 8L * 1024 * 1024 * 1024 - total)
                    throw new InvalidDataException("Invalid payload backup inventory.");
                total += item.Bytes;
                VerifyUpgradePayloadFile(Path.Combine(root, item.RelativePath), item);
                string target = Path.Combine(backup, item.RelativePath);
                RejectUpgradeLinks(target);
                if (UpgradeAttributes(target) != null) VerifyUpgradePayloadFile(target, item);
            }
            foreach (var item in inventory)
            {
                string source = Path.Combine(root, item.RelativePath);
                string target = Path.Combine(backup, item.RelativePath);
                RejectUpgradeLinks(target);
                if (UpgradeAttributes(target) != null)
                {
                    VerifyUpgradePayloadFile(target, item);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                RejectUpgradeLinks(target);
                string temp = Path.Combine(Path.GetDirectoryName(target)!, ".opsis-payload-" + Guid.NewGuid().ToString("N") + ".part");
                bool created = false;
                try
                {
                    RejectUpgradeLinks(source);
                    using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        if (input.Length != item.Bytes) throw new InvalidDataException("Payload changed before backup.");
                        input.CopyTo(output);
                        output.Flush(flushToDisk: true);
                    }
                    VerifyUpgradePayloadFile(temp, item);
                    RejectUpgradeLinks(target);
                    File.Move(temp, target, overwrite: false);
                    created = false;
                }
                finally
                {
                    if (created)
                        try { RejectUpgradeLinks(temp); File.Delete(temp); }
                        catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
            foreach (var item in inventory)
            {
                VerifyUpgradePayloadFile(Path.Combine(root, item.RelativePath), item);
                VerifyUpgradePayloadFile(Path.Combine(backup, item.RelativePath), item);
            }
        }
    }

    // Restore only missing independently pinned files. Existing different
    // bytes are conflicts, not permission to overwrite the new installation.
    // The entire backup and all destinations are checked before publication.
    internal static void RestoreMissingLegacyPayload(string version, string installDirectory,
        string backupDirectory, string manifestPath)
    {
        lock (Sync)
        {
            var manifest = ReadKnownUpgradePayload(version, manifestPath);
            RestoreMissingVerifiedPayload(installDirectory, backupDirectory, manifest.Files);
        }
    }

    internal static void RestoreMissingVerifiedPayload(string installDirectory, string backupDirectory,
        UpgradeImageEvidence[] inventory)
    {
        lock (Sync)
        {
            string root = Path.GetFullPath(installDirectory);
            string backup = Path.GetFullPath(backupDirectory);
            RejectUpgradeLinks(root);
            RejectUpgradeLinks(backup);
            if (!Directory.Exists(root) || !Directory.Exists(backup) ||
                UpgradeContains(root, backup) || UpgradeContains(backup, root) ||
                inventory.Length is < 1 or > 30000)
                throw new InvalidDataException("Unsafe payload restore scope.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var item in inventory)
            {
                if (item == null || string.IsNullOrEmpty(item.RelativePath) || !ValidUpgradeRelative(item.RelativePath) ||
                    !names.Add(item.RelativePath) || !ValidUpgradeDigest(item.Sha256) ||
                    item.Bytes < 0 || item.Bytes > 8L * 1024 * 1024 * 1024 - total)
                    throw new InvalidDataException("Invalid payload restore inventory.");
                total += item.Bytes;
                VerifyUpgradePayloadFile(Path.Combine(backup, item.RelativePath), item);
                string target = Path.Combine(root, item.RelativePath);
                RejectUpgradeLinks(target);
                if (UpgradeAttributes(target) != null) VerifyUpgradePayloadFile(target, item);
            }
            // The same verified, non-overwriting publication primitive can
            // copy in either direction once the complete preflight succeeds.
            CaptureVerifiedPayload(backup, root, inventory);
        }
    }

    // Offline rollback primitive for an interrupted or completed replacement.
    // Both inventories must come from independently trusted package evidence.
    // Never derive ownership from a scan of the live directory. The caller
    // must independently hold exclusive maintenance and authorize this action.
    // This does not restore Inno registration, user data or OS metadata.
    internal static void RollbackVerifiedReplacement(string installDirectory, string previousBackup,
        string replacementQuarantine, UpgradeImageEvidence[] previous, UpgradeImageEvidence[] replacement,
        bool validateOnly = false)
    {
        lock (Sync)
        {
            string root = Path.GetFullPath(installDirectory);
            string backup = Path.GetFullPath(previousBackup);
            string quarantine = Path.GetFullPath(replacementQuarantine);
            var locations = new[] { root, backup, quarantine };
            foreach (var location in locations) RejectUpgradeLinks(location);
            if (!Directory.Exists(root) || !Directory.Exists(backup) ||
                !string.Equals(Path.GetPathRoot(root), Path.GetPathRoot(quarantine), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Replacement rollback needs existing roots and same-volume quarantine.");
            for (int i = 0; i < locations.Length; i++)
                for (int j = i + 1; j < locations.Length; j++)
                    if (UpgradeContains(locations[i], locations[j]) || UpgradeContains(locations[j], locations[i]))
                        throw new InvalidDataException("Replacement rollback roots overlap.");

            Dictionary<string, UpgradeImageEvidence> Index(UpgradeImageEvidence[] inventory)
            {
                if (inventory.Length is < 1 or > 30000)
                    throw new InvalidDataException("Invalid rollback inventory count.");
                var result = new Dictionary<string, UpgradeImageEvidence>(StringComparer.OrdinalIgnoreCase);
                long total = 0;
                foreach (var item in inventory)
                {
                    if (item == null || string.IsNullOrEmpty(item.RelativePath) || !ValidUpgradeRelative(item.RelativePath) ||
                        !ValidUpgradeDigest(item.Sha256) || item.Bytes < 0 ||
                        item.Bytes > 8L * 1024 * 1024 * 1024 - total || !result.TryAdd(item.RelativePath, item))
                        throw new InvalidDataException("Invalid rollback inventory entry.");
                    total += item.Bytes;
                }
                return result;
            }

            var old = Index(previous);
            var next = Index(replacement);
            var names = new HashSet<string>(old.Keys.Concat(next.Keys), StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                // Refuse file/directory transitions, including across inventories.
                for (string? ancestor = Path.GetDirectoryName(name); !string.IsNullOrEmpty(ancestor); ancestor = Path.GetDirectoryName(ancestor))
                    if (names.Contains(ancestor)) throw new InvalidDataException("Conflicting rollback file and directory paths.");
            }
            foreach (var item in previous) VerifyUpgradePayloadFile(Path.Combine(backup, item.RelativePath), item);

            bool Matches(string path, UpgradeImageEvidence item)
            {
                RejectUpgradeLinks(path);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                return stream.Length == item.Bytes &&
                    string.Equals(Convert.ToHexString(SHA256.HashData(stream)), item.Sha256, StringComparison.OrdinalIgnoreCase);
            }

            var moves = new List<(string Source, string Target, UpgradeImageEvidence Evidence)>();
            foreach (string name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                old.TryGetValue(name, out var before);
                next.TryGetValue(name, out var after);
                string live = Path.Combine(root, name);
                string held = Path.Combine(quarantine, name);
                RejectUpgradeLinks(live);
                RejectUpgradeLinks(held);
                bool hasLive = UpgradeAttributes(live) != null;
                bool hasHeld = UpgradeAttributes(held) != null;
                if (hasHeld)
                {
                    if (after == null) throw new InvalidDataException("Unexpected quarantined rollback file.");
                    VerifyUpgradePayloadFile(held, after);
                }
                if (!hasLive) continue; // Missing files are restored below; partial installs are supported.
                if (before != null && Matches(live, before)) continue;
                if (after == null || hasHeld || !Matches(live, after))
                    throw new InvalidDataException("Unknown or conflicting replacement bytes: " + name);
                moves.Add((live, held, after));
            }

            if (validateOnly) return;
            // Preflight everything before the first move. Retain replacement
            // bytes for inspection/retry; never delete or overwrite them.
            foreach (var move in moves)
            {
                VerifyUpgradePayloadFile(move.Source, move.Evidence);
                RejectUpgradeLinks(move.Target);
                Directory.CreateDirectory(Path.GetDirectoryName(move.Target)!);
                RejectUpgradeLinks(move.Target);
                File.Move(move.Source, move.Target, overwrite: false);
                VerifyUpgradePayloadFile(move.Target, move.Evidence);
            }
            RestoreMissingVerifiedPayload(root, backup, previous);
            foreach (var item in replacement)
                if (!old.ContainsKey(item.RelativePath) && UpgradeAttributes(Path.Combine(root, item.RelativePath)) != null)
                    throw new InvalidDataException("Replacement-only file remains after rollback.");
        }
    }

    // Coordinate file and registration recovery as one retryable phase.
    // Only a trusted, exclusive-maintenance caller may supply the independently
    // approved inventories and registry scope. This is not an elevated entry
    // point or a production installer authorization. User data and Inno
    // metadata still need separate verification before RolledBack is recorded.
    internal static void RollbackReplacementResources(string transactionDirectory, string installDirectory,
        string identity, RegistryKey hive, UpgradeRegistrySnapshot previousRegistry,
        UpgradeRegistrySnapshot replacementRegistry, UpgradeRegistryAddress[] scope,
        UpgradeImageEvidence[] previous, UpgradeImageEvidence[] replacement)
    {
        lock (Sync)
        {
            string transaction = Path.GetFullPath(transactionDirectory);
            string root = Path.GetFullPath(installDirectory);
            RejectUpgradeLinks(transaction);
            RejectUpgradeLinks(root);
            if (!Directory.Exists(transaction) || UpgradeContains(transaction, root) || UpgradeContains(root, transaction))
                throw new InvalidDataException("Unsafe rollback transaction root.");
            string lockPath = Path.Combine(transaction, "coordinator.lock");
            RejectUpgradeLinks(lockPath);
            using var coordinatorLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            string journal = Path.Combine(transaction, "journal");
            var step = ReadUpgradeJournal(journal);
            if (step == null || step.UserSid != identity ||
                !string.Equals(step.InstallDirectory, root, StringComparison.OrdinalIgnoreCase) ||
                step.Phase is not (UpgradePhase.ReplacementIntent or UpgradePhase.ReplacementCompleted or UpgradePhase.DataVerified or UpgradePhase.RollbackIntent) ||
                step.RegistrationSha256 == null ||
                step.RegistrationSha256 != Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(previousRegistry))))
                throw new InvalidDataException("Rollback transaction identity or registration evidence mismatch.");
            string backup = Path.Combine(transaction, "previous-payload");
            string held = Path.Combine(transaction, "replacement-quarantine");
            // Preflight BOTH resources before the first mutation. A subsequent
            // external change still fails closed at the individual resource.
            RollbackVerifiedReplacement(root, backup, held, previous, replacement, validateOnly: true);
            RollbackUpgradeRegistryCore(hive, identity, previousRegistry, replacementRegistry, scope, validateOnly: true);
            if (step.Phase != UpgradePhase.RollbackIntent)
                _ = AppendUpgradeJournal(journal, step with { Sequence = step.Sequence + 1, Phase = UpgradePhase.RollbackIntent });
            RollbackVerifiedReplacement(root, backup, held, previous, replacement);
            RollbackUpgradeRegistryCore(hive, identity, previousRegistry, replacementRegistry, scope, validateOnly: false);
            // Intentionally keep RollbackIntent: no false claim of complete
            // rollback before original-user data and installer state are verified.
        }
    }

    // Only the pinned files are inspected. Unlisted files are not assumed to be
    // owned, and are never touched. This preflight does not authorize removal.
    internal static void VerifyRegisteredUpgradePayload(RegisteredUpgrade installation, string manifestPath)
    {
        RequireUpgradeQuiescent(installation);
        var manifest = ReadKnownUpgradePayload(installation.Version, manifestPath);
        foreach (var item in manifest.Files)
            VerifyUpgradePayloadFile(Path.Combine(installation.Directory, item.RelativePath), item);
    }

    // Production preparation, deliberately non-destructive. The embedded
    // release inventory is independently pinned; no external manifest required.
    // Only the current preparation executable, running outside the old
    // installation tree, may be excluded. No other PID is ignored.
    internal static bool IsPreparationProcess(UpgradeProcess process, string installedDirectory, int selfPid, string? selfImage)
    {
        if (process.Id != selfPid || process.Owned || process.StartedUtcTicks == null ||
            string.IsNullOrWhiteSpace(selfImage) || string.IsNullOrWhiteSpace(process.Image) ||
            !Path.IsPathFullyQualified(selfImage) || !Path.IsPathFullyQualified(process.Image)) return false;
        string image = Path.GetFullPath(selfImage);
        return !UpgradeContains(Path.GetFullPath(installedDirectory), image) &&
            string.Equals(image, Path.GetFullPath(process.Image), StringComparison.OrdinalIgnoreCase);
    }

    private static void RequirePreparationQuiet(RegisteredUpgrade installation, bool excludeSelf)
    {
        _ = VerifyRegisteredUpgrade(installation.Directory, installation.Version);
        if (InspectUpgradeProcesses(installation.Directory).Any(p => !excludeSelf ||
            !IsPreparationProcess(p, installation.Directory, Environment.ProcessId, Environment.ProcessPath)))
            throw new IOException("Close all other OPSIS and legacy Containers instances before preparation.");
    }

    internal static bool IsLocalPreparationPath(string path) => Path.IsPathFullyQualified(path) &&
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/') &&
        !path.AsSpan(2).Contains(':');

    internal static RegisteredUpgrade VerifyEmbeddedLegacyPreparation(string installDirectory, string previousSetup, bool excludeSelf = false)
    {
        if (!IsLocalPreparationPath(installDirectory) || !IsLocalPreparationPath(previousSetup))
            throw new InvalidDataException("Choose absolute local installation and rollback setup paths.");
        var installed = VerifyRegisteredUpgrade(installDirectory, "2.4.6.1");
        using var setup = OpenKnownUpgradeSetup(installed.Version, previousSetup);
        RequirePreparationQuiet(installed, excludeSelf);
        foreach (var item in ReadEmbeddedLegacyPayload().Files)
            VerifyUpgradePayloadFile(Path.Combine(installed.Directory, item.RelativePath), item);
        RequirePreparationQuiet(installed, excludeSelf);
        return installed;
    }

    private static void RequireOriginalUserPreparationContext()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (identity.IsSystem || new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Run preparation as the original desktop user, without elevation.");
        // Do not infer the original user from an elevated administrator's HKCU.
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OPSIS_APPDATA")))
            throw new InvalidOperationException("Preparation requires the normal user profile.");
    }

    internal static string PrepareOriginalUserLegacyUpgrade(string installDirectory, string previousSetup)
    {
        RequireOriginalUserPreparationContext();
        var installed = VerifyEmbeddedLegacyPreparation(installDirectory, previousSetup, excludeSelf: true);
        string archive = CreateUserUpgradeArchive();
        _ = VerifyCurrentUserRetirementArchive(archive);
        _ = VerifyEmbeddedLegacyPreparation(installed.Directory, previousSetup, excludeSelf: true);
        return archive; // no installation, removal, or retirement intent
    }

    // Clean-install recovery, not an in-place upgrade or elevated retirement.
    // Only missing user files are restored; never replay old registry values.
    internal static void RestoreOriginalUserLegacyData(string archive, string expectedDigest)
    {
        RequireOriginalUserPreparationContext();
        if (!IsLocalPreparationPath(archive) || !ValidUpgradeDigest(expectedDigest))
            throw new InvalidDataException("Invalid recovery archive identity.");
        archive = Path.GetFullPath(archive);
        string recovery = Path.GetFullPath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpsisUpgradeRecovery"));
        if (!string.Equals(Path.GetDirectoryName(archive), recovery, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Archive outside the original user's recovery root.");
        using var mutex = new System.Threading.Mutex(true, @"Local\Opsis.SingleInstance", out bool first);
        if (!first) throw new IOException("Close Opsis before restoring archived data.");
        try
        {
            foreach (string name in new[] { "Opsis", "OpsisContainers" })
                foreach (var process in Process.GetProcessesByName(name))
                    using (process)
                        if (process.Id != Environment.ProcessId && !process.HasExited)
                            throw new IOException("Close all Opsis and old Containers processes before restoration.");
            string manifest = Path.Combine(archive, "manifest.json");
            RejectUpgradeLinks(manifest);
            // Keep the reviewed manifest open without write/delete sharing.
            using var evidence = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (evidence.Length is <= 0 or > 16 * 1024 * 1024 ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(evidence)), expectedDigest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Recovery archive manifest does not match the reviewed digest.");
            _ = ReadUserUpgradeRegistry(archive); // validates original SID/scope; no registry write
            RestoreUpgradeArchiveMissing(archive, UserUpgradeRoots());
        }
        finally { mutex.ReleaseMutex(); }
    }

    // Read-only second-phase verification in the same original user's context.
    // The digest is an expected identity, never an elevation authorization.
    internal static string RecheckOriginalUserLegacyPreparation(string installDirectory, string previousSetup,
        string archive, string expectedDigest)
    {
        RequireOriginalUserPreparationContext();
        if (!IsLocalPreparationPath(archive) || !ValidUpgradeDigest(expectedDigest))
            throw new InvalidDataException("Invalid recovery archive identity.");
        var installed = VerifyEmbeddedLegacyPreparation(installDirectory, previousSetup, excludeSelf: true);
        string actual = VerifyCurrentUserRetirementArchive(archive);
        if (!string.Equals(actual, expectedDigest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Recovery archive manifest does not match the reviewed digest.");
        _ = VerifyEmbeddedLegacyPreparation(installed.Directory, previousSetup, excludeSelf: true);
        if (!string.Equals(VerifyCurrentUserRetirementArchive(archive), actual, StringComparison.Ordinal))
            throw new InvalidDataException("Recovery evidence changed during recheck.");
        return actual;
    }

    // Check an original-user archive against the complete current set of
    // approved roots, not merely the entries already named in its manifest.
    // Called before the first destructive intent; never treats a changed
    // current profile as permission to overwrite it.
    internal static string VerifyCurrentUserRetirementArchive(string archive)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string recovery = Path.GetFullPath(Path.Combine(local, "OpsisUpgradeRecovery"));
        archive = Path.GetFullPath(archive);
        if (!string.Equals(Path.GetDirectoryName(archive), recovery, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Archive outside the original user's recovery root.");
        var manifest = Path.Combine(archive, "manifest.json");
        RejectUpgradeLinks(manifest);
        string before = Sha(manifest);
        var roots = UserUpgradeRoots();
        var items = PrepareUpgradeRestore(archive, roots);
        var expected = new HashSet<string>(items.Select(item => item.Destination), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(string path, int depth)
        {
            if (depth > 64 || seen.Count >= UpgradeEntryLimit || !expected.Contains(path) || !seen.Add(path))
                throw new InvalidDataException("Current user data differs from verified archive.");
            RejectUpgradeLinks(path);
            if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                foreach (string child in Directory.EnumerateFileSystemEntries(path)) Walk(child, depth + 1);
        }
        foreach (var root in roots)
            if (UpgradeAttributes(root.Source) != null) Walk(Path.GetFullPath(root.Source), 0);
        if (seen.Count != expected.Count)
            throw new InvalidDataException("Current user data missing from verified archive.");
        var saved = ReadUserUpgradeRegistry(archive);
        var current = CaptureUserUpgradeRegistry();
        if (saved.UserSid != current.UserSid || !saved.Values.SequenceEqual(current.Values) ||
            !string.Equals(before, Sha(manifest), StringComparison.Ordinal))
            throw new InvalidDataException("User registry or recovery manifest changed.");
        return before;
    }

    // Scoped coordinator for reversible retirement of the old Containers
    // payload BEFORE the new installer writes anything. Does not install,
    // execute an old setup, authorize elevation, or finalize overall upgrade.
    // Caller must hold a maintenance window, run in the original user's
    // context and independently exclude concurrent writers/restarts.
    // Currently invoked by the actual registered-installation VM harness only.
    internal static void AdvanceRegisteredLegacyRetirement(string installDirectory, string version,
        string previousSetup, string payloadManifest, string archive, string transactionRoot, bool rollback = false)
    {
        lock (Sync)
        {
            if (version != "2.4.6.1")
                throw new InvalidDataException("Retirement coordinator supports only the certified legacy version.");
            var installed = ReadRegisteredUpgradeIdentity(installDirectory, version);
            string transaction = Path.GetFullPath(transactionRoot);
            RejectUpgradeLinks(transaction);
            if (UpgradeContains(installed.Directory, transaction) || UpgradeContains(transaction, installed.Directory) ||
                UpgradeContains(archive, transaction) || UpgradeContains(transaction, archive) ||
                !string.Equals(Path.GetPathRoot(installed.Directory), Path.GetPathRoot(transaction), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe retirement transaction location.");
            foreach (var root in UserUpgradeRoots())
                if (UpgradeContains(root.Source, transaction) || UpgradeContains(transaction, root.Source))
                    throw new InvalidDataException("Retirement transaction overlaps user data.");
            Directory.CreateDirectory(transaction);
            RejectUpgradeLinks(transaction);
            string journal = Path.Combine(transaction, "journal");
            string stage = Path.Combine(transaction, "retired");
            string lockFile = Path.Combine(transaction, "coordinator.lock");
            RejectUpgradeLinks(lockFile);
            using var coordinatorLock = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            using var verifiedSetup = OpenKnownUpgradeSetup(version, previousSetup);
            var payload = ReadKnownUpgradePayload(version, payloadManifest);
            var embedded = ReadEmbeddedLegacyPayload();
            if (embedded.Release != payload.Release || embedded.TotalBytes != payload.TotalBytes ||
                !embedded.Files.SequenceEqual(payload.Files))
                throw new InvalidDataException("Embedded and independently pinned payload inventories differ.");
            var oldFiles = KnownLegacyContainerPayload(version);
            var selected = new HashSet<string>(oldFiles.Select(item => item.RelativePath), StringComparer.OrdinalIgnoreCase);
            if (!oldFiles.All(item => payload.Files.Contains(item)))
                throw new InvalidDataException("Retirement inventory does not match certified payload.");
            string sid = CurrentUserSid();
            string archiveHash = VerifyCurrentUserRetirementArchive(archive);
            string setupHash = KnownUpgradeSetupDigest(version)!;
            var step = ReadUpgradeJournal(journal);
            if (step != null && (step.UserSid != sid || step.InstalledVersion != version ||
                step.TargetVersion != "3.0.0.3600" || step.InstallDirectory != installed.Directory ||
                (step.ArchiveManifestSha256 != null && step.ArchiveManifestSha256 != archiveHash) ||
                (step.PreviousInstallerSha256 != null && step.PreviousInstallerSha256 != setupHash)))
                throw new InvalidDataException("Retirement transaction identity or evidence changed.");

            string registrationPath = Path.Combine(transaction, "previous-registration.json");
            string? registrationHash = null;
            void RequireQuiet()
            {
                _ = ReadRegisteredUpgradeIdentity(installed.Directory, version);
                if (InspectUpgradeProcesses(installed.Directory).Length != 0)
                    throw new IOException("Close all OPSIS and old Containers instances before retirement.");
            }
            UpgradeJournalStep Next(UpgradeJournalStep current, UpgradePhase phase, bool bind = false) =>
                AppendUpgradeJournal(journal, current with
                {
                    Sequence = current.Sequence + 1, Phase = phase,
                    ArchiveManifestSha256 = bind ? archiveHash : current.ArchiveManifestSha256,
                    PreviousInstallerSha256 = bind ? setupHash : current.PreviousInstallerSha256,
                    RegistrationSha256 = bind ? registrationHash : current.RegistrationSha256
                });

            RequireQuiet();
            if (step == null || step.Phase is UpgradePhase.Prepared or UpgradePhase.Quiesced)
                registrationHash = CaptureRegisteredUpgradeEvidence(installed, registrationPath, allowCreate: true);
            else if (step.RegistrationSha256 != null)
            {
                registrationHash = CaptureRegisteredUpgradeEvidence(installed, registrationPath, allowCreate: false);
                if (registrationHash != step.RegistrationSha256)
                    throw new InvalidDataException("Registration backup digest changed.");
            }
            else if (!rollback)
                throw new InvalidDataException("Unbound older transaction; new retirement refused.");
            foreach (var item in payload.Files.Where(item => !selected.Contains(item.RelativePath)))
                VerifyUpgradePayloadFile(Path.Combine(installed.Directory, item.RelativePath), item);
            if (rollback)
            {
                if (step == null || step.Phase is not (UpgradePhase.ReplacementIntent or UpgradePhase.RollbackIntent or UpgradePhase.RolledBack))
                    throw new InvalidDataException("No reversible Containers retirement intent.");
                if (step.Phase == UpgradePhase.ReplacementIntent) step = Next(step, UpgradePhase.RollbackIntent);
                StageLegacyContainers(version, installed.Directory, stage, restore: true);
                VerifyRegisteredUpgradePayload(installed, payloadManifest);
                if (step.Phase != UpgradePhase.RolledBack) _ = Next(step, UpgradePhase.RolledBack);
                return;
            }

            if (step == null || step.Phase is UpgradePhase.Prepared or UpgradePhase.Quiesced or UpgradePhase.BackupVerified)
            {
                VerifyRegisteredUpgradePayload(installed, payloadManifest);
                CaptureLegacyPayload(version, installed.Directory, Path.Combine(transaction, "previous-payload"), payloadManifest);
                if (step == null)
                    step = AppendUpgradeJournal(journal, new(0, UpgradePhase.Prepared, sid, version,
                        "3.0.0.3600", installed.Directory, null, null, null));
                if (step.Phase == UpgradePhase.Prepared) step = Next(step, UpgradePhase.Quiesced);
                if (step.Phase == UpgradePhase.Quiesced) step = Next(step, UpgradePhase.BackupVerified, bind: true);
                RequireQuiet();
                if (VerifyCurrentUserRetirementArchive(archive) != archiveHash)
                    throw new InvalidDataException("Recovery evidence changed before retirement intent.");
                if (registrationHash == null || CaptureRegisteredUpgradeEvidence(installed, registrationPath, allowCreate: false) != registrationHash)
                    throw new InvalidDataException("Registration evidence changed before retirement intent.");
                step = Next(step, UpgradePhase.ReplacementIntent);
            }
            if (step.Phase != UpgradePhase.ReplacementIntent)
                throw new InvalidDataException("Retirement transaction cannot be advanced from this phase.");
            RequireQuiet();
            foreach (var item in payload.Files)
                VerifyUpgradePayloadFile(Path.Combine(transaction, "previous-payload", item.RelativePath), item);
            StageLegacyContainers(version, installed.Directory, stage);
            // The journal deliberately stays at ReplacementIntent. The new
            // application has not been installed or validated at this point.
        }
    }

    private static readonly string[] MonitoredNames =
    {
        "explorer.exe", "shell32.dll", "twinui.pcshell.dll",
        "windows.storage.dll", "user32.dll", "uxtheme.dll"
    };

    // Metadata identity for the same six monitored shell files. Full SHA256
    // inventory remains asynchronous; no content hash on each native write.
    internal static string ReadShellCompatibilityStamp()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var rows = new List<string>();
        foreach (var name in MonitoredNames)
        {
            var info = new FileInfo(Path.Combine(name == "explorer.exe" ? windows : system, name));
            if (!info.Exists)
            {
                if (name is "explorer.exe" or "shell32.dll")
                    throw new IOException("Required shell component unavailable: " + name);
                rows.Add(name + ":missing");
                continue;
            }
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length <= 0)
                throw new IOException("Unexpected shell component: " + name);
            rows.Add(name + ":" + info.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                info.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", rows))));
    }

    /// <summary>
    /// Archive a bounded selection of original Windows shell binaries for forensics.
    /// Do NOT restore these copies over protected system files: use DISM/SFC/System
    /// Restore to repair Windows. The archive is not a full OS/system image backup.
    /// </summary>
    public static SystemInventory BackupMonitoredWindowsOriginals()
    {
        lock (Sync)
        {
            var fingerprint = WindowsFingerprint();
            var folderId = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(fingerprint)))[..20];
            var target = Path.Combine(Root, "WindowsOriginals", folderId);
            var manifestPath = Path.Combine(target, "manifest.json");
            if (File.Exists(manifestPath))
            {
                if (new FileInfo(manifestPath).Length > 64 * 1024)
                    throw new InvalidDataException("Windows originals manifest exceeds limit.");
                var old = JsonSerializer.Deserialize<SystemInventory>(File.ReadAllText(manifestPath));
                if (old != null && old.Fingerprint == fingerprint) return old;
            }
            var result = new SystemInventory { RecordedUtc = DateTime.UtcNow, Fingerprint = fingerprint };
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var bytes = 0L;
            foreach (var name in MonitoredNames)
            {
                var source = name == "explorer.exe" ? Path.Combine(windows, name) : Path.Combine(system, name);
                if (!File.Exists(source)) { result.Files.Add(new SystemFile(name, "", "", false)); continue; }
                var info = new FileInfo(source);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    info.Length > 96 * 1024 * 1024 || (bytes += info.Length) > 320 * 1024 * 1024)
                    throw new InvalidDataException("Windows original file archive exceeded safety limit.");
                var sha = Sha(source);
                var destination = Path.Combine(target, "files", name);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (!File.Exists(destination)) File.Copy(source, destination, false);
                if (!Sha(destination).Equals(sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Windows archive checksum mismatch: " + name);
                result.Files.Add(new SystemFile(name,
                    FileVersionInfo.GetVersionInfo(source).FileVersion ?? "", sha, true));
            }
            Directory.CreateDirectory(target);
            AtomicFile.WriteAllText(manifestPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            return result;
        }
    }

    public static SystemInventory InspectWindowsShell()
    {
        var inventory = new SystemInventory { RecordedUtc = DateTime.UtcNow, Fingerprint = WindowsFingerprint() };
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var name in MonitoredNames)
        {
            var path = name == "explorer.exe" ? Path.Combine(windows, name)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
            try
            {
                var file = new FileInfo(path);
                inventory.Files.Add(file.Exists
                    ? new SystemFile(name, FileVersionInfo.GetVersionInfo(path).FileVersion ?? "", Sha(path), true)
                    : new SystemFile(name, "", "", false));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { inventory.Files.Add(new SystemFile(name, "", "", false)); }
        }
        Directory.CreateDirectory(Root);
        AtomicFile.WriteAllText(InventoryFile, JsonSerializer.Serialize(inventory));
        return inventory;
    }

    public static string ReadLastUpdateImpact()
    {
        if (!File.Exists(ImpactReportFile)) return "No prior Windows shell change report recorded.";
        if (new FileInfo(ImpactReportFile).Length > 64 * 1024)
            throw new InvalidDataException("Update impact report too large.");
        return File.ReadAllText(ImpactReportFile);
    }

    public static string InspectUpdateImpact()
    {
        var previous = File.Exists(InventoryFile)
            ? JsonSerializer.Deserialize<SystemInventory>(File.ReadAllText(InventoryFile)) : null;
        var current = InspectWindowsShell();
        if (previous == null) return "Baseline Windows inventory recorded. No previous snapshot to compare.";
        var messages = new List<string>();
        if (previous.Fingerprint != current.Fingerprint)
            messages.Add("Windows build/update fingerprint changed: " + previous.Fingerprint + " -> " + current.Fingerprint);
        foreach (var item in current.Files)
        {
            var before = previous.Files.FirstOrDefault(x => x.Name == item.Name);
            if (before == null || before.Sha256 != item.Sha256 || before.Version != item.Version)
                messages.Add("Changed: " + item.Name + " (" + (before?.Version ?? "unknown") + " -> " + item.Version + ")");
        }
        var report = messages.Count == 0 ? "No monitored Windows shell changes detected."
            : "Recorded UTC " + DateTime.UtcNow.ToString("O") + Environment.NewLine +
              string.Join(Environment.NewLine, messages);
        // Keep the last meaningful update report; repeated checks against an
        // already-updated baseline must not erase evidence of the prior change.
        if (messages.Count > 0)
            AtomicFile.WriteAllText(ImpactReportFile, report);
        return report;
    }
}
