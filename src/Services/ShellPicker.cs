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
        // Windows 11 uses existing Opsis tile launcher; not a native Windows 11 Start clone.
        "Windows 11" => new(name,"Opsis","11","Win11 Fluent","Tiles",true,"Compact","Center",48,88,true,"Compact"),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };
    private static int _applying;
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
        var p=StartStudioPreferences.Read(); var b=OpsisTaskbarDesigner.Read();
        var monitors=OpsisTaskbarDesigner.ReadMonitorProfiles();
        foreach(var name in Names.Skip(1))
        {
            var r=For(name);
            if(Match(r,p,b) && monitors.Values.All(m=>Match(r,p,m))) return name;
        }
        return "Custom / Προσαρμοσμένο";
    }
    internal static void Apply(string name)
    {
        if (System.Threading.Interlocked.CompareExchange(ref _applying,1,0)!=0)
            throw new InvalidOperationException("Shell picker already applying.");
        try
        {
            if (Appearance.AppearanceService.IsolatedRun || RuntimeSessionPolicy.IsTerminating)
                throw new InvalidOperationException("Shell changes unavailable in this session.");
            ApplyCore(name);
        }
        finally { System.Threading.Volatile.Write(ref _applying,0); }
    }
    private static void ApplyCore(string name)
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
        RequireCompanionAdmission();
        var start=StartStudioPreferences.Read();
        var before=OpsisTaskbarDesigner.Read();
        var monitors=OpsisTaskbarDesigner.ReadMonitorProfiles();
        bool wasEnabled=AppSettings.Load().ReplaceWindowsTaskbar;
        // Validate every planned profile before persisting any of the coordinated changes.
        var next=Bar(recipe,OpsisTaskbarDesigner.Read());
        var nextMonitors=OpsisTaskbarDesigner.ReadMonitorProfiles().ToDictionary(x=>x.Key,x=>Bar(recipe,x.Value));
        if (!StartStudioPreferences.ValidCompanionMenuStyle(recipe.Menu) || !StartStudioPreferences.ValidWindowChromeStyle(recipe.Chrome)
            || !OpsisStartButtonArt.IsValid(recipe.Button)) throw new InvalidDataException("Invalid built-in shell recipe.");
        OpsisRecoveryHub.Snapshot("Before unified shell picker: "+name);
        // Snapshot and profile preparation may take time. Recheck the existing
        // owners immediately before the first coordinated persistence operation.
        RequireCompanionAdmission();
        if (AppSettings.Load().ReplaceWindowsTaskbar!=wasEnabled)
            throw new IOException("Shell owner preference changed during preparation.");
        try
        {
            DesktopLauncher.CloseStart();
            StartStudioPreferences.SetShellAppearance(recipe.Menu,recipe.Chrome,recipe.Button,recipe.Display,recipe.Group);
            OpsisTaskbarDesigner.Save(next);
            foreach(var pair in nextMonitors) OpsisTaskbarDesigner.SaveMonitorProfile(pair.Key,pair.Value);
            RequireCompanionAdmission();
            if(!wasEnabled) ShellAuthorityManager.SetReplacementPreference(true);
            if(Current()!=name) throw new IOException("Shell profile readback failed.");
            Refresh();
        }
        catch(Exception failure)
        {
            var errors=new List<Exception>{failure};
            void Undo(Action action) { try { action(); } catch(Exception ex) { errors.Add(ex); } }
            // Stop the companion on failure; never force another shell owner off.
            Undo(()=>ShellAuthorityManager.SetReplacementPreference(false));
            Undo(()=>SaveStart(start)); Undo(()=>OpsisTaskbarDesigner.Save(before));
            foreach(var pair in monitors) Undo(()=>OpsisTaskbarDesigner.SaveMonitorProfile(pair.Key,pair.Value));
            if(wasEnabled && errors.Count==1) Undo(()=>ShellAuthorityManager.SetReplacementPreference(true));
            Undo(Refresh);
            if(errors.Count>1) throw new AggregateException("Shell apply/rollback failed; recovery snapshot retained.",errors);
            throw;
        }
    }
    private static void RequireCompanionAdmission()
    {
        if (Appearance.AppearanceService.IsolatedRun || RuntimeSessionPolicy.IsTerminating ||
            !WindowsUpdateGuard.CanStartNativeMutation() || !ShellAuthorityManager.JournalAllowsOverlay() ||
            !ShellAuthorityManager.CompatibilityAllowsOverlay() || StartStudioPreferences.Read().MenuStyle!="Off" ||
            !RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ReplacementTaskbar))
            throw new InvalidOperationException("Shell profile blocked by compatibility, recovery or a native shell owner.");
    }
    private static void Refresh()
    {
        EraChromeWindow.RefreshSavedChrome();
        ReplacementTaskbar.RefreshStartButtonArt();
        ReplacementTaskbar.RefreshSettings();
    }
}
