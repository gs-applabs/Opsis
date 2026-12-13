using System.Text.Json;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

public sealed class WorkspaceProfile
{
    public string Name { get; set; } = "Default";
    public AppSettings AppSettings { get; set; } = new();
    public WallpaperSettingsSnapshot Wallpaper { get; set; } = new();
    public List<WidgetSnapshot> Widgets { get; set; } = new();
    public List<ProfileMonitor> Monitors { get; set; } = new();
}

public sealed class ProfileMonitor
{
    public string Id { get; set; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class WallpaperSettingsSnapshot
{
    public string VideoPath { get; set; } = string.Empty;
    public string PerformanceMode { get; set; } = "Balanced";
    public bool Enabled { get; set; }
}

public static class WorkspaceProfileService
{
    /// <summary>Raised only after the full transaction (including widgets and wallpaper) succeeded.</summary>
    public static event Action<string>? ProfileActivated;
    private static string Root => Path.Combine(AppPaths.AppDataFolder, "profiles");

    public static IReadOnlyList<string> ListProfiles()
    {
        Directory.CreateDirectory(Root);
        return ProfileNames(Directory.EnumerateFiles(Root));
    }

    internal static IReadOnlyList<string> ProfileNames(IEnumerable<string> files) => files.Select(Path.GetFileName)
        .Where(x => x != null && (x.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".json.bak", StringComparison.OrdinalIgnoreCase)))
        .Select(x => x!.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ? x[..^9] : x[..^5])
        .Where(x => !string.IsNullOrWhiteSpace(x))
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();

    // True αφού αποθηκεύτηκε το "Last Session" στην έξοδο (tray Exit) ΠΡΙΝ κλείσουν τα παράθυρα. Το
    // Application.Exit() κλείνει τα Forms με τυχαία σειρά — αν τα widgets έκλειναν πρώτα, το αποθηκευμένο
    // "Last Session" του MainWindow.FormClosed ήταν ΑΔΕΙΟ και τα widgets/containers χάνονταν στην επόμενη εκκίνηση.
    public static bool ExitSaveDone { get; set; }
    private static bool _preserveLastSession;
    internal static bool PreservesLastSession => _preserveLastSession;

    internal static bool MayRestoreSession(bool safeMode, bool restoreEnabled, bool exists) =>
        !safeMode && restoreEnabled && exists;

    internal static bool MaySaveLastSession(bool safeMode, bool alreadySaved, bool preserveLastSession = false) =>
        !safeMode && !alreadySaved && !preserveLastSession;

    internal static bool MayRestoreAtStartup(bool safeMode, bool reducedStartup) => !safeMode && !reducedStartup;

    internal static void RestoreStartupSession(bool reducedStartup = false)
    {
        // Reduced startup intentionally leaves the full saved workspace alone.
        // Do not save an incomplete workspace over it on exit, even if the
        // persisted startup preference changes during this session.
        _preserveLastSession = reducedStartup;
        if (!MayRestoreAtStartup(SafeModeService.IsSafeMode, reducedStartup)) return;
        var saved = AppSettings.Load();
        if (MayRestoreSession(false, saved.RestoreLastSession, (File.Exists(Path.Combine(Root, "Last Session.json")) ||
            File.Exists(Path.Combine(Root, "Last Session.json.bak")))))
        {
            _preserveLastSession = PreserveAfterStartupAttempt(() => Load("Last Session"));
        }
        else if (saved.ShowSystemMonitor && !WidgetHostEngine.Instance.HasRequestedWidget("sysmon"))
            WidgetHostEngine.Instance.RequestWidget("sysmon", 100, 100, 300, 200);
    }

    // A failed startup restore must not replace the only recovery copy on exit.
    internal static bool PreserveAfterStartupAttempt(Func<bool> restore)
    {
        try
        {
            if (restore()) return false;
            RotatingLogger.Write("Last Session restore failed; preserving existing profile on exit.");
        }
        catch (Exception ex) { RotatingLogger.WriteException("Last Session restore failed; preserving existing profile", ex); }
        return true;
    }

    internal static void SaveLastSessionOnce()
    {
        if (!MaySaveLastSession(SafeModeService.IsSafeMode, ExitSaveDone, _preserveLastSession)) return;
        Save("Last Session");
        ExitSaveDone = true;
    }

    public static void Save(string name)
    {
        name = Sanitize(name);
        Directory.CreateDirectory(Root);
        var wallpaper = WallpaperSettings.Load();
        var profile = new WorkspaceProfile
        {
            Name = name,
            AppSettings = AppSettings.Load(),
            Wallpaper = new WallpaperSettingsSnapshot
            {
                VideoPath = wallpaper.VideoPath,
                PerformanceMode = wallpaper.PerformanceMode,
                Enabled = WallpaperHostEngine.Instance.IsEnabled
            },
            Widgets = WidgetHostEngine.Instance.GetSnapshots().ToList(),
            Monitors = MonitorTopologyService.Current().Select(x => new ProfileMonitor
            { Id=x.Id, DeviceName=x.DeviceName, Width=x.Bounds.Width, Height=x.Bounds.Height }).ToList()
        };

        MotionDesk.Services.AtomicFile.WriteAllText(Path.Combine(Root, name + ".json"), JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static WorkspaceProfile? ReadValidated(string path)
    {
        // Never mutate a profile merely to preview it. A syntactically valid
        // but semantically invalid current file must not hide a valid backup.
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            try
            {
                if (!File.Exists(candidate) || !PackagePaths.IsExistingUnlinkedPath(
                        Path.GetDirectoryName(Path.GetFullPath(path))!, candidate)) continue;
                using var input = new FileStream(candidate, FileMode.Open, FileAccess.Read, FileShare.Read);
                const int limit = 16 * 1024 * 1024;
                if (input.Length is < 2 or > limit) continue;
                var data = new byte[(int)input.Length];
                input.ReadExactly(data);
                if (input.ReadByte() != -1) continue;
                using var document = JsonDocument.Parse(data);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("AppSettings", out _) ||
                    !root.TryGetProperty("Wallpaper", out _) ||
                    !root.TryGetProperty("Widgets", out _)) continue;
                // The portable and local forms share duplicate-field admission.
                PluginCapabilityManifest.RequireUniqueFields(root);
                foreach (var key in new[] { "AppSettings", "Wallpaper" })
                    PluginCapabilityManifest.RequireUniqueFields(root.GetProperty(key));
                var widgetRows = root.GetProperty("Widgets");
                if (widgetRows.ValueKind != JsonValueKind.Array) continue;
                foreach (var widget in widgetRows.EnumerateArray())
                    PluginCapabilityManifest.RequireUniqueFields(widget);
                if (root.TryGetProperty("Monitors", out var monitorRows))
                {
                    if (monitorRows.ValueKind != JsonValueKind.Array || monitorRows.GetArrayLength() > 16) continue;
                    foreach (var monitor in monitorRows.EnumerateArray())
                        PluginCapabilityManifest.RequireUniqueFields(monitor);
                }
                var profile = JsonSerializer.Deserialize<WorkspaceProfile>(data);
                if (profile?.AppSettings == null || profile.Wallpaper == null ||
                    profile.Widgets == null || profile.Widgets.Count > 120 ||
                    profile.Widgets.Any(w => w == null || string.IsNullOrWhiteSpace(w.WidgetId) ||
                        w.WidgetId.Length > 255 || w.Width < 1 || w.Height < 1 ||
                        w.Width > 16384 || w.Height > 16384)) continue;
                _ = WidgetHostEngine.CopyLayout(profile.Widgets);
                return profile;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
            { /* try the previous saved copy without rewriting either file */ }
        }
        return null;
    }

    internal sealed record WidgetChange(string Id, Rectangle? Before, Rectangle? After);
    internal static IReadOnlyList<WidgetChange> CompareLayouts(IEnumerable<WidgetSnapshot> before,
        IEnumerable<WidgetSnapshot> after, Func<WidgetSnapshot, Rectangle> resolve)
    {
        var old = WidgetHostEngine.CopyLayout(before).ToDictionary(x => x.WidgetId, resolve, StringComparer.OrdinalIgnoreCase);
        var next = WidgetHostEngine.CopyLayout(after).ToDictionary(x => x.WidgetId, resolve, StringComparer.OrdinalIgnoreCase);
        return old.Keys.Union(next.Keys, StringComparer.OrdinalIgnoreCase)
            .Select(id => new WidgetChange(id, old.TryGetValue(id, out var a) ? a : null,
                next.TryGetValue(id, out var b) ? b : null))
            .Where(x => x.Before != x.After).ToArray();
    }

    internal static IReadOnlyList<WidgetChange> PreviewChanges(string name)
    {
        var profile = ReadValidated(Path.Combine(Root, Sanitize(name) + ".json"))
            ?? throw new InvalidDataException("No valid current or previous profile.");
        return CompareLayouts(WidgetHostEngine.Instance.GetSnapshots(), profile.Widgets,
            WidgetHostEngine.ResolveSnapshotPlacement);
    }

    private static int _loadBusy;

    public static bool Load(string name)
    {
        if (RuntimeSessionPolicy.IsTerminating || System.Threading.Interlocked.CompareExchange(ref _loadBusy, 1, 0) != 0) return false;
        try { return LoadCore(name); }
        finally { System.Threading.Volatile.Write(ref _loadBusy, 0); }
    }

    private static bool LoadCore(string name)
    {
        var path = Path.Combine(Root, Sanitize(name) + ".json");
        var profile = ReadValidated(path);
        if (profile == null)
        {
            VerifiedRollbackService.NoteProfileFailed(name);
            return false;
        }

        // Snapshot the live state before writing ANY new settings. If a widget/plugin throws
        // midway through a profile switch, restore both disk settings and the visible workspace.
        AppSettings currentApp;
        WallpaperSettings wallpaper;
        IReadOnlyList<WidgetSnapshot> previousWidgets;
        bool previousEnabled;
        try
        {
            currentApp = AppSettings.Load();
            wallpaper = WallpaperSettings.Load();
            previousWidgets = WidgetHostEngine.Instance.GetSnapshots().ToArray();
            previousEnabled = WallpaperHostEngine.Instance.IsEnabled;
        }
        catch (Exception ex) { AttachLog.Write("Profile snapshot failed: " + ex.GetType().Name); return false; }

        bool oldGridSnap = currentApp.GridSnap;
        int oldThreshold = currentApp.SnapThreshold, oldGridSize = currentApp.GridSize;
        string oldVideo = wallpaper.VideoPath, oldPerformance = wallpaper.PerformanceMode;
        try
        {
            // Only workspace-specific values are imported: language, theme and global user
            // settings must not silently revert to the values saved by an older profile.
            currentApp.GridSnap = profile.AppSettings.GridSnap;
            currentApp.SnapThreshold = Math.Clamp(profile.AppSettings.SnapThreshold, 5, 50);
            currentApp.GridSize = Math.Clamp(profile.AppSettings.GridSize, 5, 100);
            AppSettings.Update(s=> { s.GridSnap=currentApp.GridSnap;s.SnapThreshold=currentApp.SnapThreshold;s.GridSize=currentApp.GridSize; });

            wallpaper.VideoPath = profile.Wallpaper.VideoPath ?? string.Empty;
            wallpaper.PerformanceMode = profile.Wallpaper.PerformanceMode ?? "Balanced";
            wallpaper.Save();

            WidgetSnapEngine.EnableGridSnap = currentApp.GridSnap;
            WidgetSnapEngine.SnapThreshold = currentApp.SnapThreshold;
            WidgetSnapEngine.GridSize = currentApp.GridSize;
            WidgetHostEngine.Instance.RestoreSnapshots(profile.Widgets);
            WallpaperHostEngine.Instance.SetPerformanceMode(wallpaper.PerformanceMode);
            if (profile.Wallpaper.Enabled) WallpaperHostEngine.Instance.Enable();
            else WallpaperHostEngine.Instance.Disable();
            UiResourceAudit.Mark("profile-activated", name);
            CoreEventDispatch.Publish(ProfileActivated,name,ex=>AttachLog.Write("Profile notification failed: "+ex.GetType().Name));
            return true;
        }
        catch (Exception ex)
        {
            AttachLog.Write("Profile switch rolled back: " + ex.GetType().Name);
            void RestorePart(string part,Action restore)
            {
                try { restore(); }
                catch(Exception restoreEx){AttachLog.Write("Profile rollback needs recovery ("+part+"): "+restoreEx.GetType().Name);}
            }
            RestorePart("settings",()=>AppSettings.Update(s=>{s.GridSnap=oldGridSnap;s.SnapThreshold=oldThreshold;s.GridSize=oldGridSize;}));
            RestorePart("snap",()=>{WidgetSnapEngine.EnableGridSnap=oldGridSnap;WidgetSnapEngine.SnapThreshold=oldThreshold;WidgetSnapEngine.GridSize=oldGridSize;});
            RestorePart("wallpaper settings",()=>{wallpaper.VideoPath=oldVideo;wallpaper.PerformanceMode=oldPerformance;wallpaper.Save();});
            RestorePart("widgets",()=>WidgetHostEngine.Instance.RestoreSnapshots(previousWidgets));
            RestorePart("wallpaper mode",()=>WallpaperHostEngine.Instance.SetPerformanceMode(oldPerformance));
            RestorePart("wallpaper enabled",()=>{if(previousEnabled)WallpaperHostEngine.Instance.Enable();else WallpaperHostEngine.Instance.Disable();});
            VerifiedRollbackService.NoteProfileFailed(name);
            return false;
        }
    }

    /// <summary>Export the selected saved profile. Data is never overwritten without SaveFileDialog confirmation.</summary>
    public static void ExportPortable(string name, string destination)
    {
        var source = Path.Combine(Root, Sanitize(name) + ".json");
        var profile = ReadValidated(source) ?? throw new InvalidDataException("No valid current or previous profile.");
        if (!Path.IsPathFullyQualified(destination) || destination.StartsWith(@"\\", StringComparison.Ordinal))
            throw new InvalidDataException("Choose a local profile destination.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(profile, new JsonSerializerOptions { WriteIndented = true });
        _ = ParsePortable(bytes);
        AtomicFile.WritePortableBytes(destination, bytes, overwrite: true,
            () => MotionDesk.Containers.NativeMigration.RejectReparsePath(destination));
    }

    internal static WorkspaceProfile ParsePortable(byte[] data)
    {
        if (data.Length is < 2 or > 8 * 1024 * 1024) throw new InvalidDataException("Invalid profile size");
        using var doc = JsonDocument.Parse(data);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        foreach (var key in new[] { "AppSettings", "Wallpaper" })
        {
            if (!doc.RootElement.TryGetProperty(key, out var part)) throw new InvalidDataException("Missing profile field: " + key);
            PluginCapabilityManifest.RequireUniqueFields(part);
        }
        if (!doc.RootElement.TryGetProperty("Widgets", out var widgets) || widgets.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Missing widgets.");
        foreach (var widget in widgets.EnumerateArray()) PluginCapabilityManifest.RequireUniqueFields(widget);
        if (doc.RootElement.TryGetProperty("Monitors", out var monitors))
        {
            if (monitors.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Invalid monitors.");
            foreach (var monitor in monitors.EnumerateArray()) PluginCapabilityManifest.RequireUniqueFields(monitor);
        }
        var profile = doc.RootElement.Deserialize<WorkspaceProfile>() ?? throw new InvalidDataException("Missing profile data");
        if (profile.AppSettings == null || profile.Wallpaper == null || profile.Widgets == null || profile.Widgets.Count > 120 ||
            profile.Monitors == null || profile.Monitors.Count > 16 ||
            profile.Widgets.Any(w => w == null || string.IsNullOrWhiteSpace(w.WidgetId) || w.WidgetId.Length > 255 ||
                w.Width is < 1 or > 2400 || w.Height is < 1 or > 1600) ||
            profile.Monitors.Any(m => m == null || string.IsNullOrWhiteSpace(m.Id) || m.Id.Length > 255 ||
                m.DeviceName == null || m.DeviceName.Length > 255 || m.Width is < 1 or > 32768 || m.Height is < 1 or > 32768) ||
            profile.Monitors.GroupBy(m=>m.Id,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))
            throw new InvalidDataException("Invalid portable profile content");
        _ = WidgetHostEngine.CopyLayout(profile.Widgets);
        return profile;
    }

    private static WorkspaceProfile ReadPortable(string sourcePath)
    {
        if (!Path.IsPathFullyQualified(sourcePath) || sourcePath.StartsWith(@"\\", StringComparison.Ordinal))
            throw new InvalidDataException("Select a local profile.");
        for (string? item = Path.GetFullPath(sourcePath); item != null; item = Path.GetDirectoryName(item))
            if (PackagePaths.IsLink(item)) throw new InvalidDataException("Linked profile files are not supported.");
        using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        const int limit = 8 * 1024 * 1024;
        if (input.Length is < 2 or > limit) throw new InvalidDataException("Invalid profile size");
        var data = new byte[(int)input.Length];
        input.ReadExactly(data);
        if (input.ReadByte() != -1) throw new InvalidDataException("Profile changed during read.");
        return ParsePortable(data);
    }

    /// <summary>Import into local profile storage, remapping only monitor identities. Does not activate the profile.</summary>
    public static string ImportPortable(string sourcePath, IReadOnlyDictionary<string,string> map)
    {
        var profile = ReadPortable(sourcePath);
        var connected = MonitorTopologyService.Current();
        foreach (var widget in profile.Widgets)
        {
            if (widget.Width is < 1 or > 2400 || widget.Height is < 1 or > 1600) throw new InvalidDataException("Invalid widget dimensions");
            if (widget.MonitorId is { Length: > 0 } old && map.TryGetValue(old, out var assigned))
            {
                var match = connected.FirstOrDefault(x=>x.Id.Equals(assigned,StringComparison.OrdinalIgnoreCase));
                if (match == null) throw new InvalidDataException("Monitor mapping is not connected");
                widget.MonitorId=match.Id; widget.MonitorDevice=match.DeviceName;
                widget.MonitorWidth=match.Bounds.Width; widget.MonitorHeight=match.Bounds.Height;
            }
        }
        profile.Monitors=connected.Select(x=>new ProfileMonitor
            { Id=x.Id,DeviceName=x.DeviceName,Width=x.Bounds.Width,Height=x.Bounds.Height }).ToList();
        var basename=Sanitize(profile.Name);
        if (basename.StartsWith("__opsis",StringComparison.OrdinalIgnoreCase)) basename="Imported";
        basename=basename.Length>70 ? basename[..70] : basename;
        // Never silently overwrite an import made in the same second.
        var suffix=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8];
        var name=$"{basename}-import-{suffix}";
        profile.Name = name;
        Directory.CreateDirectory(Root);
        var destination = Path.Combine(Root, name + ".json");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(profile);
        _ = ParsePortable(bytes);
        AtomicFile.WritePortableBytes(destination, bytes, overwrite: false,
            () => MotionDesk.Containers.NativeMigration.RejectReparsePath(destination));
        return name;
    }

    public static IReadOnlyList<ProfileMonitor> PreviewPortableMonitors(string sourcePath)
    {
        return ReadPortable(sourcePath).Monitors.ToArray();
    }

    private static string ManagedProfilePath(string name)
    {
        if (name.Length > 100 || !AutomationService.IsExactProfileName(name) ||
            name.Equals("Last Session", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("__opsis", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a valid non-reserved workspace profile name.");
        var path = Path.Combine(Root, name + ".json");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path + ".bak");
        return path;
    }

    /// <summary>Copy saved metadata rather than recapturing the currently active desktop.</summary>
    public static void Duplicate(string source, string destination)
    {
        if (!AutomationService.IsExactProfileName(source)) throw new ArgumentException("Invalid source profile.");
        var from = Path.Combine(Root, source + ".json");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(from);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(from + ".bak");
        var profile = ReadValidated(from) ?? throw new InvalidDataException("No valid saved source profile.");
        var target = ManagedProfilePath(destination);
        if (File.Exists(target) || File.Exists(target + ".bak") || Directory.Exists(target))
            throw new IOException("A profile or recovery copy already exists with this name.");
        profile.Name = destination;
        // Never overwrite another profile, even if a concurrent operation creates it.
        var json = JsonSerializer.SerializeToUtf8Bytes(profile, new JsonSerializerOptions { WriteIndented = true });
        if (json.Length > 16 * 1024 * 1024) throw new InvalidDataException("Profile exceeds quota.");
        AtomicFile.WritePortableBytes(target, json, overwrite: false,
            () =>
            {
                MotionDesk.Containers.NativeMigration.RejectReparsePath(target);
                if (File.Exists(target + ".bak")) throw new IOException("Recovery copy already exists.");
            });
    }

    public static void SaveReviewed(string name, bool replace)
    {
        var path = ManagedProfilePath(name);
        if (!replace && (File.Exists(path) || File.Exists(path + ".bak")))
            throw new IOException("Profile already exists; explicit replacement required.");
        if (replace) OpsisRecoveryHub.SnapshotWorkspaceProfile(name);
        Save(name);
    }

    public static void DeleteReviewed(string name)
    {
        var path = ManagedProfilePath(name);
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return;
        OpsisRecoveryHub.SnapshotWorkspaceProfile(name);
        // A recovery copy cannot silently resurrect a deliberately removed profile.
        // Remove the backup first so failure leaves the primary accessible.
        if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        if (File.Exists(path)) File.Delete(path);
    }

    public static void Delete(string name)
    {
        var path = Path.Combine(Root, Sanitize(name) + ".json");
        // Legacy/internal cleanup must not leave a backup-only profile that can reappear.
        try
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(path + ".bak");
            File.Delete(path + ".bak");
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            RotatingLogger.WriteException("Workspace profile cleanup failed", ex);
        }
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string((value ?? "Default").Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(clean) ? "Default" : clean;
    }
}
