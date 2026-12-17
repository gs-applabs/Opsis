using MotionDesk.UI;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

// Coordinates existing owners. No independent hook, registry mutation, or replacement of Windows binaries.
internal static class ShellPicker
{
    internal sealed record Recipe(string Name, string Menu, string Chrome, string Button, string Display, bool Group,
        string BarStyle, string Alignment, int Thickness, int Width, bool TaskView, string Thumbnail);
    internal static readonly string[] Names = { "Windows (native)", "Opsis Spectrum", "Windows XP", "Windows Vista", "Windows 7", "Windows 8", "Windows 10", "Windows 11" };
    internal static Recipe For(string name) => name switch
    {
        "Opsis Spectrum" => new(name,"Opsis","Opsis","Spectrum Original","Tiles",true,"Glass","Center",48,100,true,"Compact"),
        "Windows XP" => new(name,"XP","XP","Era XP","List",true,"Classic","Left",40,144,false,"Off"),
        "Windows Vista" => new(name,"Vista","Vista","Era Vista","List",true,"Glass","Left",44,136,false,"Compact"),
        "Windows 7" => new(name,"7","7","Era 7","List",true,"Glass","Left",48,80,false,"Large"),
        "Windows 8" => new(name,"8","8","Era 8","Tiles",true,"Classic","Left",44,104,false,"Compact"),
        "Windows 10" => new(name,"10","10","Era 10","Tiles",true,"Compact","Left",44,104,true,"Compact"),
        // Distinct Windows 11-inspired companion menu, not native Start replacement code.
        "Windows 11" => new(name,"11","11","Win11 Fluent","Tiles",true,"Compact","Center",48,88,true,"Compact"),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };
    private static int _applying;
    private static bool SameStart(StartStudioPreferences.Data a,StartStudioPreferences.Data b) =>
        a.CompanionMenuStyle==b.CompanionMenuStyle && a.WindowChromeStyle==b.WindowChromeStyle &&
        a.StartButtonStyle==b.StartButtonStyle && a.DisplayStyle==b.DisplayStyle && a.GroupByFolder==b.GroupByFolder;
    private static bool MatchesStart(Recipe r,StartStudioPreferences.Data p) =>
        p.CompanionMenuStyle==r.Menu && p.WindowChromeStyle==r.Chrome && p.StartButtonStyle==r.Button &&
        p.DisplayStyle==r.Display && p.GroupByFolder==r.Group;
    private static bool SameMonitors(IReadOnlyDictionary<string,OpsisTaskbarDesigner.Profile> a,
        IReadOnlyDictionary<string,OpsisTaskbarDesigner.Profile> b) =>
        a.Count==b.Count && a.All(p=>b.TryGetValue(p.Key,out var value)&&OpsisTaskbarDesigner.Equivalent(p.Value,value));
    private static void SaveStart(StartStudioPreferences.Data p) =>
        StartStudioPreferences.SetShellAppearance(p.CompanionMenuStyle,p.WindowChromeStyle,p.StartButtonStyle,p.DisplayStyle,p.GroupByFolder);

    private static OpsisTaskbarDesigner.Profile Bar(Recipe r, OpsisTaskbarDesigner.Profile p)
    {
        // Preserve placement, accessibility and gestures; change coordinated visual fields.
        p.Style=r.BarStyle; p.Alignment=r.Alignment; p.Thickness=r.Thickness; p.ButtonWidth=r.Width;
        p.ShowTaskView=r.TaskView; p.ThumbnailStyle=r.Thumbnail; p.HoverPreview=r.Thumbnail!="Off";
        p.Name=r.Name; p.ShowClock=true; p.OpacityPercent=100; p.ButtonGap=2;
        OpsisTaskbarDesigner.Validate(p); return p;
    }
    private static bool Match(Recipe r, StartStudioPreferences.Data p, OpsisTaskbarDesigner.Profile b) =>
        p.CompanionMenuStyle==r.Menu && p.WindowChromeStyle==r.Chrome && p.StartButtonStyle==r.Button &&
        p.DisplayStyle==r.Display && p.GroupByFolder==r.Group && b.Style==r.BarStyle && b.Alignment==r.Alignment &&
        b.Thickness==r.Thickness && b.ButtonWidth==r.Width && b.ShowTaskView==r.TaskView &&
        b.ThumbnailStyle==r.Thumbnail && b.HoverPreview==(r.Thumbnail!="Off") && b.ShowClock &&
        b.OpacityPercent==100 && b.ButtonGap==2;
    internal static string Current()
    {
        if (!AppSettings.Load().ReplaceWindowsTaskbar) return Names[0];
        OpsisTaskbarDesigner.InvalidateVisualCaches();
        var p=StartStudioPreferences.Read(); var b=OpsisTaskbarDesigner.Read();
        var monitors=OpsisTaskbarDesigner.ReadMonitorProfiles();
        foreach(var name in Names.Skip(1))
        {
            var r=For(name);
            if(Match(r,p,b) && monitors.Values.All(m=>Match(r,p,m))) return name;
        }
        return "Custom / Προσαρμοσμένο";
    }
    internal sealed record DependencyReview(string Surface,string State,string Advice,bool Blocking);
    internal static IReadOnlyList<DependencyReview> InspectDependencies(string name)
    {
        if(!Names.Contains(name,StringComparer.Ordinal))throw new ArgumentOutOfRangeException(nameof(name));
        var result=new List<DependencyReview>();
        void Add(string surface,bool blocked,string advice)=>result.Add(new(surface,blocked?"Blocked":"Ready",advice,blocked));
        bool native=name==Names[0];
        Add("Session",Appearance.AppearanceService.IsolatedRun||RuntimeSessionPolicy.IsTerminating,
            "An isolated or closing session cannot change the shell.");
        if(native)
        {
            result.Add(new("Native Windows","Explicit handoff","Stop the companion taskbar; saved native and EPIFANEIA preferences are retained.",false));
            return result;
        }
        Add("Windows update / recovery",!WindowsUpdateGuard.CanStartNativeMutation()||!ShellAuthorityManager.JournalAllowsOverlay(),
            "Resolve pending compatibility review or the shell recovery journal.");
        Add("Companion service",!RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ReplacementTaskbar),
            "Check session permissions and safe mode.");
        Add("Native taskbar style",ShellEngine.TaskbarConfigured,"Turn off the native taskbar appearance owner or approve the OPSIS-owned handoff.");
        Add("Native taskbar gestures",TaskbarMouse.WheelVolume||TaskbarMouse.MiddleClickClose,"Disable conflicting native mouse gestures or approve the OPSIS-owned handoff.");
        Add("Native Start styling",ShellStartEngine.StartConfigured,"Return the native Start styling controls to Windows.");
        Add("Classic Start hook",StartStudioPreferences.Read().MenuStyle!="Off","Turn off the separate native Start hook.");
        var external=OpsisModCompatibility.RefreshScan().Where(OpsisModCompatibility.BlocksTaskbarOverlay).ToArray();
        Add("External providers",external.Length>0,external.Length==0?"No blocking entry found in current inventory.":
            string.Join("; ",external.Select(x=>x.Product+" — "+x.Advice).Take(12)));
        result.Add(new("Start / Taskbar / Explorer / Windows","Coordinated","Saved visual settings are applied as one Recovery Hub batch; current open following Explorer windows refresh.",false));
        result.Add(new(WindowsAeroEffects.Brand,"Independent","Its explicit Aero, desktop button and thumbnail overrides are preserved.",false));
        return result;
    }

    private static bool IsOwnedConflict(DependencyReview item)=>item.Blocking&&
        item.Surface is ("Native taskbar style" or "Native taskbar gestures" or "Native Start styling" or "Classic Start hook");
    internal static bool CanResolveOwnedConflicts(string name)
    {
        if(name==Names[0])return false;
        var blocked=InspectDependencies(name).Where(x=>x.Blocking).ToArray();
        return blocked.Length>0&&blocked.All(IsOwnedConflict)&&!AppSettings.Load().ReplaceWindowsTaskbar;
    }
    private sealed record NativeState(int Taskbar,int Shape,int Hide,int IconSize,int Clock,int Button,int Maximized,
        int Start,int Corner,int StartHide,bool Wheel,bool Middle,bool Plain);
    private static NativeState ReadNativeState(AppSettings s)=>new(s.TaskbarEngineLook,s.TaskbarEngineShape,s.TaskbarEngineHide,
        s.TaskbarEngineIconSize,s.TaskbarEngineClock,s.TaskbarEngineButton,s.TaskbarEngineMaximizedLook,
        s.StartEngineLook,s.StartEngineCorner,s.StartEngineHide,s.TaskbarWheelVolume,s.TaskbarMiddleClickClose,s.TaskbarEnginePlainPaint);
    private static readonly NativeState NeutralNative=new(0,0,0,0,0,0,-1,0,0,0,false,false,false);

    // Explicit, reviewed handoff of OPSIS-owned settings only. No external
    // mod disablement and no new native hook or injection. The safety backup
    // is retained if any step fails; never automatically restart a previous
    // native owner after an uncertain transition.
    private sealed record PreparedHandoff(Dictionary<string,byte[]?> Expected,Dictionary<string,byte[]> Changes,string SnapshotId);
    private static PreparedHandoff PrepareOwnedConflicts(string name,string snapshotId)
    {
        if(!CanResolveOwnedConflicts(name))throw new InvalidOperationException("Native owner handoff is not currently admissible.");
        var before=ReadNativeState(AppSettings.Load());
        var classic=StartStudioPreferences.Read().MenuStyle;
        try
        {
            if(!CanResolveOwnedConflicts(name)||before!=ReadNativeState(AppSettings.Load())||
                classic!=StartStudioPreferences.Read().MenuStyle)
                throw new IOException("Native shell settings changed after review.");
            ShellEngine.Suspend(); // stops existing OPSIS native Start/Taskbar/gesture owners
            ClassicStartMenu.CloseOpen();
            // The same owned-settings journal now protects the two native
            // preference files. No schema migration or unknown-property loss.
            var expected=OpsisRecoveryHub.CaptureUnifiedShellFiles();
            var current=AppSettings.Load();
            if(current.ReplaceWindowsTaskbar||ReadNativeState(current)!=before||StartStudioPreferences.Read().MenuStyle!=classic)
                throw new IOException("Native settings changed during handoff.");
            var changes=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            if(expected["settings.json"] is byte[] settingsBytes)
            {
                var obj=ReadHandoffObject(settingsBytes);
                if(obj["schemaVersion"]?.GetValue<int>()!=AppSettings.SchemaVersion)
                    throw new IOException("Settings schema is not current; reopen OPSIS before applying.");
                foreach(var field in new[]{"TaskbarEngineLook","TaskbarEngineShape","TaskbarEngineHide","TaskbarEngineIconSize",
                    "TaskbarEngineClock","TaskbarEngineButton","StartEngineLook","StartEngineCorner","StartEngineHide"})
                    obj[field]=0;
                obj["TaskbarEngineMaximizedLook"]=-1;
                foreach(var field in new[]{"TaskbarEnginePlainPaint","TaskbarEngineLoading","TaskbarWheelVolume","TaskbarMiddleClickClose"})
                    obj[field]=false;
                changes["settings.json"]=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(obj);
            }
            else if(before!=NeutralNative)throw new IOException("Native settings file unavailable.");
            if(classic!="Off")
            {
                var raw=expected["start-studio.json"]??throw new IOException("Classic Start preferences unavailable.");
                var obj=ReadHandoffObject(raw);
                if(obj["MenuStyle"]?.GetValue<string>()!=classic)throw new IOException("Classic Start changed.");
                obj["MenuStyle"]="Off";changes["start-studio.json"]=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(obj);
            }
            if(InspectDependencies(name).Any(x=>x.Blocking&&!IsOwnedConflict(x)))
                throw new IOException("New external or recovery blocker during handoff.");
            return new PreparedHandoff(expected,changes,snapshotId);
        }
        catch(Exception ex)
        {
            throw new InvalidOperationException("Native handoff incomplete. Companion activation was not attempted. Review saved state and Recovery Hub snapshot "+snapshotId+".",ex);
        }
    }

    private static System.Text.Json.Nodes.JsonObject ReadHandoffObject(byte[] bytes)
    {
        // The SettingsStore accepts a UTF-8 BOM; keep strict duplicate-field
        // validation here before manipulating the original JSON object.
        ReadOnlyMemory<byte> data=bytes;
        if(bytes.Length>=3&&bytes[0]==0xef&&bytes[1]==0xbb&&bytes[2]==0xbf)data=data.Slice(3);
        using var doc=System.Text.Json.JsonDocument.Parse(data);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        return System.Text.Json.Nodes.JsonNode.Parse(doc.RootElement.GetRawText()) as System.Text.Json.Nodes.JsonObject
            ??throw new InvalidDataException("Invalid settings object.");
    }
    internal static void Apply(string name,bool resolveOwnedConflicts=false)
    {
        if (System.Threading.Interlocked.CompareExchange(ref _applying,1,0)!=0)
            throw new InvalidOperationException("Shell picker already applying.");
        try
        {
            if (Appearance.AppearanceService.IsolatedRun || RuntimeSessionPolicy.IsTerminating)
                throw new InvalidOperationException("Shell changes unavailable in this session.");
            if(!Names.Contains(name,StringComparer.Ordinal))throw new ArgumentOutOfRangeException(nameof(name));
            if(name==Names[0])
            {
                ApplyCore(name,null);
                ShellPickerRuntimeJournal.AcknowledgeNativeFallback();
                return;
            }
            ShellPickerRuntimeJournal.RequireClear();
            var blockers=InspectDependencies(name).Where(x=>x.Blocking).ToArray();
            if(blockers.Length>0&&(!resolveOwnedConflicts||!CanResolveOwnedConflicts(name)))
                throw new InvalidOperationException(string.Join(Environment.NewLine,blockers.Select(x=>x.Surface+": "+x.Advice)));
            var safety=OpsisRecoveryHub.SnapshotShellOwnerHandoff();
            ShellPickerRuntimeJournal.Begin(name,safety.Id);
            try
            {
                PreparedHandoff? handoff=null;
                if(resolveOwnedConflicts&&InspectDependencies(name).Any(x=>x.Blocking))
                    handoff=PrepareOwnedConflicts(name,safety.Id);
                ShellPickerRuntimeJournal.Advance("ApplyingFiles");
                ApplyCore(name,handoff);
                if(!ReplacementTaskbar.ActivityDemand)
                    throw new IOException("Companion service was not scheduled.");
                ShellPickerRuntimeJournal.Advance("Completed");
            }
            catch(Exception ex)
            {
                // Leave persisted stage and snapshot intact. Stop only our
                // companion; never restart an uncertain native owner here.
                try { ReplacementTaskbar.Stop(); }
                catch(Exception stop){throw new AggregateException("Shell transition and companion stop failed. Snapshot: "+safety.Id,ex,stop);}
                throw new InvalidOperationException("Shell transition interrupted. Select Windows (native) before retrying. Recovery Hub snapshot "+safety.Id+". "+ex.Message,ex);
            }
            finally{ShellPickerRuntimeJournal.End();}
        }
        finally { System.Threading.Volatile.Write(ref _applying,0); }
    }
    private static void ApplyCore(string name,PreparedHandoff? handoff)
    {
        if (name==Names[0])
        {
            // Native fallback leaves the user's own Windows preferences intact.
            ShellAuthorityManager.SetReplacementPreference(false);
            if (AppSettings.Load().ReplaceWindowsTaskbar)
                throw new IOException("Native shell preference readback failed.");
            Refresh();
            return;
        }
        var recipe=For(name);
        void CheckBeforeCommit()
        {
            var blockers=InspectDependencies(name).Where(x=>x.Blocking&&(handoff==null||!IsOwnedConflict(x))).ToArray();
            if(blockers.Length>0)throw new InvalidOperationException(string.Join(Environment.NewLine,blockers.Select(x=>x.Surface+": "+x.Advice)));
            if(handoff==null)RequireCompanionAdmission();
            else if(AppSettings.Load().ReplaceWindowsTaskbar)throw new IOException("Native owner changed during preparation.");
        }
        CheckBeforeCommit();
        var expected=handoff?.Expected??OpsisRecoveryHub.CaptureShellVisualFiles();
        OpsisTaskbarDesigner.InvalidateVisualCaches();
        var start=StartStudioPreferences.Read();
        var before=OpsisTaskbarDesigner.Read();
        var monitors=OpsisTaskbarDesigner.ReadMonitorProfiles();
        bool wasEnabled=AppSettings.Load().ReplaceWindowsTaskbar;
        var next=Bar(recipe,OpsisTaskbarDesigner.Read());
        var nextMonitors=OpsisTaskbarDesigner.ReadMonitorProfiles().ToDictionary(x=>x.Key,x=>Bar(recipe,x.Value),StringComparer.OrdinalIgnoreCase);
        if (!StartStudioPreferences.ValidCompanionMenuStyle(recipe.Menu) || !StartStudioPreferences.ValidWindowChromeStyle(recipe.Chrome)
            || !OpsisStartButtonArt.IsValid(recipe.Button)) throw new InvalidDataException("Invalid built-in shell recipe.");
        var changes=handoff?.Changes??new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        if(!MatchesStart(recipe,start))
        {
            // Preserve independent EPIFANEIA, pins, and unknown fields. Merge
            // the already reviewed classic Start shutdown into this same file.
            var raw=changes.GetValueOrDefault("start-studio.json")??expected["start-studio.json"];
            var obj=raw!=null?ReadHandoffObject(raw):ReadHandoffObject(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(start));
            obj["CompanionMenuStyle"]=recipe.Menu;obj["WindowChromeStyle"]=recipe.Chrome;obj["StartButtonStyle"]=recipe.Button;
            obj["DisplayStyle"]=recipe.Display;obj["GroupByFolder"]=recipe.Group;
            changes["start-studio.json"]=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(obj,new System.Text.Json.JsonSerializerOptions{WriteIndented=true});
        }
        if(!OpsisTaskbarDesigner.Equivalent(before,next))
            changes["taskbar-designer.json"]=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(next,new System.Text.Json.JsonSerializerOptions{WriteIndented=true});
        if(!SameMonitors(monitors,nextMonitors))
            changes["taskbar-monitor-profiles.json"]=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(nextMonitors);
        CheckBeforeCommit();
        if(AppSettings.Load().ReplaceWindowsTaskbar!=wasEnabled)throw new IOException("Shell owner changed during preparation.");
        // When an owned handoff is needed, the native preferences and all
        // three visual files are committed together under one durable journal.
        // Runtime suspension and ShellAuthority activation stay independent.
        DesktopLauncher.CloseStart();
        try
        {
            if(handoff!=null)OpsisRecoveryHub.ApplyUnifiedShellFiles(expected,changes);
            else OpsisRecoveryHub.ApplyShellVisualFiles(expected,changes);
        }
        finally {OpsisTaskbarDesigner.InvalidateVisualCaches();}
        ShellPickerRuntimeJournal.Advance("FilesCommitted");
        try
        {
            if(handoff!=null)
            {
                AppSettings.PublishExternalSettingsCommit();
                if(ReadNativeState(AppSettings.Load())!=NeutralNative||
                    StartStudioPreferences.Read().MenuStyle!="Off"||ShellEngine.TaskbarConfigured||
                    ShellStartEngine.StartConfigured||TaskbarMouse.WheelVolume||TaskbarMouse.MiddleClickClose)
                    throw new IOException("Native preference readback failed.");
            }
            RequireCompanionAdmission();
            if(AppSettings.Load().ReplaceWindowsTaskbar!=wasEnabled)throw new IOException("Shell owner changed after visual commit.");
            ShellPickerRuntimeJournal.Advance("ActivatingOwner");
            if(!wasEnabled)ShellAuthorityManager.SetReplacementPreference(true);
            if(Current()!=name)throw new IOException("Shell profile readback failed.");
            Refresh();
        }
        catch(Exception ex)
        {
            // Do not undo a committed visual transaction or unrelated edits.
            // ShellAuthorityManager retains independent owner recovery.
            throw new InvalidOperationException("Visual profile saved; shell activation or refresh failed. Review owner state before retrying.",ex);
        }
    }

    private static void RequireCompanionAdmission()
    {
        if (Appearance.AppearanceService.IsolatedRun || RuntimeSessionPolicy.IsTerminating ||
            !WindowsUpdateGuard.CanStartNativeMutation() || !ShellAuthorityManager.JournalAllowsOverlay() ||
            !ShellAuthorityManager.CompatibilityAllowsOverlay(fresh:true) || StartStudioPreferences.Read().MenuStyle!="Off" ||
            !RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ReplacementTaskbar))
            throw new InvalidOperationException("Shell profile blocked by compatibility, recovery or a native shell owner.");
    }
    private static void Refresh()
    {
        EraChromeWindow.RefreshSavedChrome();
        // RefreshSettings rechecks admission before the existing bar refresh.
        // Do not repaint an old overlay before that owner check.
        ReplacementTaskbar.RefreshSettings();
        ReplacementTaskbar.RefreshStartButtonArt();
    }
}
