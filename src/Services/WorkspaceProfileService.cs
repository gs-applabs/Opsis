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
    // Legacy profiles omit this field and never change DeskZones.
    public List<ProfileZone>? Zones { get; set; }
}

public sealed record ProfileZone(string MonitorId,ZoneLayoutData? Layout);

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
        var screens=MonitorTopologyService.Current();
        var unique=screens.Where(s=>screens.Count(m=>m.Id.Equals(s.Id,StringComparison.OrdinalIgnoreCase))==1).Take(16).ToArray();
        var zones=ZoneLayoutStore.CaptureExplicit(unique.Select(s=>s.DeviceName));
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
            Monitors = screens.Select(x => new ProfileMonitor
            { Id=x.Id, DeviceName=x.DeviceName, Width=x.Bounds.Width, Height=x.Bounds.Height }).ToList(),
            Zones=unique.Select(x=>new ProfileZone(x.Id,zones[x.DeviceName])).ToList()
        };

        var target=Path.Combine(Root,name+".json");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(target);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(target+".bak");
        MotionDesk.Services.AtomicFile.WriteAllText(target, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
    }

    // Generate distinct ready-to-use profiles instead of three identical
    // captures of the live desktop. Creation never activates a profile.
    internal static WorkspaceProfile BuildReadyProfile(string name, AppSettings app,
        WallpaperSettingsSnapshot current, IReadOnlyList<MonitorTopologyService.Display> screens)
    {
        if (name is not ("Work" or "Gaming" or "Focus")) throw new ArgumentException("Unknown ready workspace.", nameof(name));
        var profile = new WorkspaceProfile
        {
            Name = name,
            AppSettings = new AppSettings { GridSnap = app.GridSnap, SnapThreshold = app.SnapThreshold, GridSize = app.GridSize },
            Wallpaper = new WallpaperSettingsSnapshot { VideoPath = current.VideoPath, PerformanceMode = current.PerformanceMode,
                Enabled = name == "Work" && current.Enabled },
            Zones = new()
        };
        var unique = screens.Where(s => screens.Count(m => m.Id.Equals(s.Id,StringComparison.OrdinalIgnoreCase)) == 1)
            .Where(s => s.WorkingArea.Width > 0 && s.WorkingArea.Height > 0).Take(16).ToArray();
        foreach (var display in unique)
        {
            profile.Monitors.Add(new ProfileMonitor { Id=display.Id,DeviceName=display.DeviceName,
                Width=display.Bounds.Width,Height=display.Bounds.Height });
            var area = display.WorkingArea;
            var layout = name switch
            {
                "Gaming" => ZoneLayoutStore.BuildTemplate("No layout"),
                "Focus" => ZoneLayoutStore.BuildTemplate("Focus"),
                _ => ZoneLayoutStore.RecommendedLayout(area.Width,area.Height)
            };
            profile.Zones.Add(new ProfileZone(display.Id,layout));
        }
        // Only existing built-in widgets; no location prompt, plugin or launch.
        var primary = unique.FirstOrDefault(s=>s.Primary) ?? unique.FirstOrDefault();
        if (primary == null || name == "Gaming") return profile;
        var workArea=primary.WorkingArea;
        int w=Math.Clamp(app.WidgetDefaultWidth,160,1200), h=Math.Clamp(app.WidgetDefaultHeight,100,900);
        if (workArea.Width < w || workArea.Height < h) return profile;
        var occupied=new List<Rectangle>();
        foreach(string id in name=="Focus" ? new[]{"clock"} : new[]{"clock","calendar","sysmon"})
        {
            var preferred=new Rectangle(workArea.Right-w-16,workArea.Top+16,w,h);
            var position=WidgetHostEngine.RecommendNewWidgetBounds(workArea,preferred,occupied);
            if(!workArea.Contains(position)||occupied.Any(r=>r.IntersectsWith(position))) continue;
            occupied.Add(position);
            profile.Widgets.Add(new WidgetSnapshot { WidgetId=id,X=position.X,Y=position.Y,Width=position.Width,Height=position.Height,
                MonitorId=primary.Id,MonitorDevice=primary.DeviceName,MonitorWidth=primary.Bounds.Width,MonitorHeight=primary.Bounds.Height,
                RelativeX=(position.X-workArea.Left)/(double)workArea.Width,RelativeY=(position.Y-workArea.Top)/(double)workArea.Height });
        }
        return profile;
    }

    public static int CreateReadyProfiles()
    {
        Directory.CreateDirectory(Root);
        var app=AppSettings.Load();
        var wallpaper=WallpaperSettings.Load();
        var current=new WallpaperSettingsSnapshot { VideoPath=wallpaper.VideoPath,PerformanceMode=wallpaper.PerformanceMode,
            Enabled=WallpaperHostEngine.Instance.IsEnabled };
        var screens=MonitorTopologyService.Current();
        int created=0;
        var existing=ListProfiles().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(string name in new[]{"Work","Gaming","Focus"})
        {
            string target=ManagedProfilePath(name);
            if(existing.Contains(name)||File.Exists(target)||File.Exists(target+".bak")||Directory.Exists(target))continue;
            var profile=BuildReadyProfile(name,app,current,screens);
            var bytes=JsonSerializer.SerializeToUtf8Bytes(profile,new JsonSerializerOptions{WriteIndented=true});
            AtomicFile.WritePortableBytes(target,bytes,overwrite:false,()=>
            {
                MotionDesk.Containers.NativeMigration.RejectReparsePath(target);
                MotionDesk.Containers.NativeMigration.RejectReparsePath(target+".bak");
                if(File.Exists(target+".bak"))throw new IOException("Recovery copy already exists.");
            });
            created++;
        }
        return created;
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
                ValidateZones(profile.Zones);
                return profile;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
            { /* try the previous saved copy without rewriting either file */ }
        }
        return null;
    }

    internal static void ValidateZones(List<ProfileZone>? zones)
    {
        if(zones==null)return;
        if(zones.Count>16 || zones.Any(z=>z==null || string.IsNullOrWhiteSpace(z.MonitorId)||z.MonitorId.Length>255) ||
            zones.Select(z=>z.MonitorId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=zones.Count)
            throw new InvalidDataException("Invalid profile zone identities.");
        foreach(var z in zones)if(z.Layout!=null)_=ZoneLayoutStore.CopyLayout(z.Layout);
    }

    internal static Dictionary<string,ZoneLayoutData?> ResolveZones(List<ProfileZone>? zones,IReadOnlyList<MonitorTopologyService.Display> screens)
    {
        ValidateZones(zones);
        var result=new Dictionary<string,ZoneLayoutData?>(StringComparer.OrdinalIgnoreCase);
        foreach(var zone in zones??new())
        {
            var matches=screens.Where(s=>s.Id.Equals(zone.MonitorId,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length!=1 || result.ContainsKey(matches[0].DeviceName))throw new InvalidOperationException("Profile zone monitor unavailable or ambiguous. Remap the profile first.");
            var layout=zone.Layout==null?null:ZoneLayoutStore.CopyLayout(zone.Layout);
            if(layout!=null)layout.Resolution=$"{matches[0].Bounds.Width}x{matches[0].Bounds.Height}";
            result.Add(matches[0].DeviceName,layout);
        }
        return result;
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

    internal sealed record ZoneChange(string Device, ZoneLayoutData? Before, ZoneLayoutData? After);
    internal sealed record SettingChange(string Key, string Before, string After);
    internal sealed record WorkspaceValues(bool GridSnap, int SnapThreshold, int GridSize,
        string VideoPath, string PerformanceMode, bool Enabled);
    internal sealed record ProfileReview(string Digest, IReadOnlyList<WidgetChange> Changes,
        IReadOnlyList<ZoneChange> Zones, IReadOnlyList<SettingChange> Settings);

    private static WorkspaceValues CurrentValues(AppSettings app, WallpaperSettings wallpaper, bool enabled) =>
        new(app.GridSnap, app.SnapThreshold, app.GridSize, wallpaper.VideoPath ?? "",
            wallpaper.PerformanceMode ?? "Balanced", enabled);

    private static WorkspaceValues TargetValues(WorkspaceProfile profile) =>
        new(profile.AppSettings.GridSnap, Math.Clamp(profile.AppSettings.SnapThreshold, 5, 50),
            Math.Clamp(profile.AppSettings.GridSize, 5, 100), profile.Wallpaper.VideoPath ?? "",
            profile.Wallpaper.PerformanceMode ?? "Balanced", profile.Wallpaper.Enabled);

    // Read-only, deterministic review of exactly the state the existing transaction changes.
    // Resolution metadata is not zone geometry; absent explicit layouts remain distinct.
    internal static ProfileReview BuildReview(WorkspaceProfile profile, string topology,
        IEnumerable<WidgetSnapshot> liveWidgets, IReadOnlyDictionary<string,ZoneLayoutData?> currentZones,
        IReadOnlyDictionary<string,ZoneLayoutData?> targetZones, WorkspaceValues current,
        Func<WidgetSnapshot,Rectangle> resolve)
    {
        var changes=CompareLayouts(liveWidgets,profile.Widgets,resolve)
            .OrderBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).ToArray();
        string? LayoutIdentity(ZoneLayoutData? layout) => layout==null?null:ZoneLayoutStore.ExportLayoutJson(layout);
        var zones=targetZones.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>
        {
            if(!currentZones.TryGetValue(x.Key,out var previous))
                throw new InvalidOperationException("Missing current zone snapshot.");
            return new ZoneChange(x.Key,previous==null?null:ZoneLayoutStore.CopyLayout(previous),
                x.Value==null?null:ZoneLayoutStore.CopyLayout(x.Value));
        }).Where(x=>!StringComparer.Ordinal.Equals(LayoutIdentity(x.Before),LayoutIdentity(x.After))).ToArray();
        var desired=TargetValues(profile);
        var settings=new List<SettingChange>();
        void Add(string key,string before,string after)
        {
            if(!StringComparer.Ordinal.Equals(before,after))settings.Add(new(key,before,after));
        }
        Add("GridSnap",current.GridSnap.ToString(),desired.GridSnap.ToString());
        Add("SnapThreshold",current.SnapThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture),
            desired.SnapThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("GridSize",current.GridSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
            desired.GridSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("VideoPath",current.VideoPath,desired.VideoPath);
        Add("PerformanceMode",current.PerformanceMode,desired.PerformanceMode);
        Add("Enabled",current.Enabled.ToString(),desired.Enabled.ToString());

        // Bind the confirmation to both the saved target and the reviewed live state.
        // Raw zone coordinates, not rounded presentation strings, participate in the hash.
        var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new {profile,topology,changes,zones,settings})));
        return new(digest,changes,zones,settings);
    }

    private static string ReviewTopology(IReadOnlyList<MonitorTopologyService.Display> screens) =>
        JsonSerializer.Serialize(screens.OrderBy(x=>x.Id,StringComparer.OrdinalIgnoreCase)
            .ThenBy(x=>x.DeviceName,StringComparer.OrdinalIgnoreCase));

    internal static ProfileReview Review(string name)
    {
        var profile=ReadValidated(Path.Combine(Root,Sanitize(name)+".json"))??throw new InvalidDataException("No valid current or previous profile.");
        var screens=MonitorTopologyService.Current();
        var targets=ResolveZones(profile.Zones,screens);
        var currentZones=targets.Count==0?new Dictionary<string,ZoneLayoutData?>(StringComparer.OrdinalIgnoreCase):
            ZoneLayoutStore.CaptureExplicit(targets.Keys);
        var current=CurrentValues(AppSettings.Load(),WallpaperSettings.Load(),WallpaperHostEngine.Instance.IsEnabled);
        return BuildReview(profile,ReviewTopology(screens),WidgetHostEngine.Instance.GetSnapshots(),
            currentZones,targets,current,WidgetHostEngine.ResolveSnapshotPlacement);
    }

    private static int _loadBusy;

    public static bool Load(string name) => LoadReviewed(name,null);

    internal static bool LoadReviewed(string name,string? expectedDigest)
    {
        if (RuntimeSessionPolicy.IsTerminating || System.Threading.Interlocked.CompareExchange(ref _loadBusy, 1, 0) != 0) return false;
        try { return LoadCore(name,expectedDigest); }
        finally { System.Threading.Volatile.Write(ref _loadBusy, 0); }
    }

    private static bool LoadCore(string name,string? expectedDigest)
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
        Dictionary<string,ZoneLayoutData?> targetZones,previousZones;
        bool zonesApplied=false;
        try
        {
            var screens=MonitorTopologyService.Current();
            targetZones=ResolveZones(profile.Zones,screens);
            previousZones=targetZones.Count==0?new(StringComparer.OrdinalIgnoreCase):ZoneLayoutStore.CaptureExplicit(targetZones.Keys);
            currentApp = AppSettings.Load();
            wallpaper = WallpaperSettings.Load();
            previousWidgets = WidgetHostEngine.Instance.GetSnapshots().ToArray();
            previousEnabled = WallpaperHostEngine.Instance.IsEnabled;
            if(expectedDigest!=null)
            {
                var now=BuildReview(profile,ReviewTopology(screens),previousWidgets,previousZones,targetZones,
                    CurrentValues(currentApp,wallpaper,previousEnabled),WidgetHostEngine.ResolveSnapshotPlacement);
                if(!StringComparer.Ordinal.Equals(expectedDigest,now.Digest))
                    throw new InvalidOperationException("Profile or live workspace changed since review.");
            }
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
            if(targetZones.Count>0) { ZoneLayoutStore.ApplyExplicit(targetZones);zonesApplied=true; }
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
            if(zonesApplied)RestorePart("zones",()=>ZoneLayoutStore.ApplyExplicit(previousZones));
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
        ValidateZones(profile.Zones);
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

    internal sealed record PortableReview(IReadOnlyList<ProfileMonitor> Monitors,
        IReadOnlyList<MonitorTopologyService.Display> Displays, IReadOnlyList<string> ZoneIds, string Digest);

    internal static PortableReview BuildPortableReview(WorkspaceProfile profile,IReadOnlyList<MonitorTopologyService.Display> displays)
    {
        var ids=profile.Monitors.Select(x=>x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var zones=(profile.Zones??new()).Select(x=>x.MonitorId).ToArray();
        if(zones.Any(x=>!ids.Contains(x)))
            throw new InvalidDataException("A DeskZones monitor is missing from the imported monitor list.");
        var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new {profile,topology=ReviewTopology(displays)})));
        return new(profile.Monitors.ToArray(),displays.ToArray(),zones,digest);
    }

    internal static PortableReview ReviewPortable(string sourcePath) =>
        BuildPortableReview(ReadPortable(sourcePath),MonitorTopologyService.Current());

    internal static bool IsReviewedMappingValid(PortableReview review,IReadOnlyDictionary<string,string> map)
    {
        var sources=review.Monitors.Select(x=>x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(map.Count!=sources.Count || map.Keys.Any(k=>!sources.Contains(k)))return false;
        foreach(var source in sources)
            if(!map.TryGetValue(source,out var target) ||
                review.Displays.Count(x=>x.Id.Equals(target,StringComparison.OrdinalIgnoreCase))!=1)
                return false;
        // Multiple widget-only monitors may share one screen, but explicit layouts cannot.
        var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var source in review.ZoneIds)
            if(!map.TryGetValue(source,out var target)||!targets.Add(target))return false;
        return true;
    }

    /// <summary>Import into local profile storage, remapping only monitor identities. Does not activate the profile.</summary>
    public static string ImportPortable(string sourcePath, IReadOnlyDictionary<string,string> map) =>
        ImportPortableReviewed(sourcePath,map,null);

    internal static string ImportPortableReviewed(string sourcePath,IReadOnlyDictionary<string,string> map,string? expectedDigest)
    {
        var profile = ReadPortable(sourcePath);
        var connected = MonitorTopologyService.Current();
        if(expectedDigest!=null)
        {
            var review=BuildPortableReview(profile,connected);
            if(!StringComparer.Ordinal.Equals(expectedDigest,review.Digest))
                throw new InvalidDataException("Profile or connected monitors changed since review. Open the mapping again.");
            if(!IsReviewedMappingValid(review,map))
                throw new InvalidDataException("Incomplete, ambiguous or conflicting monitor mapping.");
        }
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
        if(profile.Zones!=null)
        {
            profile.Zones=profile.Zones.Select(z=>map.TryGetValue(z.MonitorId,out var assigned)?z with {MonitorId=assigned}:z).ToList();
            ValidateZones(profile.Zones);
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
