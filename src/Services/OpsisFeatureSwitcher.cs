using System;
using System.Collections.Generic;
using System.Linq;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

/// <summary>
/// Executable adapters for selected standalone Opsis modules. This is the bridge
/// from the capability registry to the real services, never a pretend toggle.
/// Only modules with an explicit reversible adapter are switchable here.
/// </summary>
public static class OpsisFeatureSwitcher
{
    public static IReadOnlyList<string> Switchable { get; } = new[]
    {
        "windows.hot-corners", "windows.window-rules", "automation.studio",
        "explorer.context-menu", "theme.dynamic-accent", "cursor.effects"
    };

    public static bool CanSwitch(string id) => Switchable.Contains(id, StringComparer.Ordinal);

    // Registry flags are a saved plan, not the current adapter preferences.
    // Read-only overlay for diagnostics: specialist pages may change a setting
    // without going through this switcher. Never rewrite preferences on scan.
    internal static OpsisModCore.ModuleConfiguration EffectiveConfiguration(
        OpsisModCore.ModuleConfiguration saved, Func<string, bool> readEnabled)
    {
        var effective = new OpsisModCore.ModuleConfiguration
        {
            Schema = saved.Schema,
            Enabled = new Dictionary<string, bool>(saved.Enabled, StringComparer.OrdinalIgnoreCase),
            Options = saved.Options
        };
        foreach (var id in Switchable) effective.Enabled[id] = readEnabled(id);
        return effective;
    }

    public static IReadOnlyList<string> InspectCompatibility()
    {
        var effective = EffectiveConfiguration(OpsisModCore.Read(), IsEnabled);
        var issues = new List<string>(OpsisModCore.Validate(effective,
            WindowsPlatformCapabilities.CurrentBuild, SafeModeService.IsSafeMode));
        if (!WindowsPlatformCapabilities.IsSupportedHost)
            issues.Add("Unsupported host: Windows 11 24H2 or later, x64 required.");
        if (WindowsUpdateGuard.RequiresReview)
            issues.Add("Windows compatibility review required; native changes held.");
        foreach (var finding in OpsisModCompatibility.Scan())
            issues.Add(finding.Risk + ": " + finding.Product + " / " + finding.Area + " — " + finding.Advice);
        return issues;
    }

    public static bool IsEnabled(string id)
    {
        var s = AppSettings.Load();
        return id switch
        {
            "windows.hot-corners" => s.HotCornersEnabled,
            "windows.window-rules" => s.WindowRulesEnabled,
            "automation.studio" => s.OpsisAutomationsEnabled,
            "explorer.context-menu" => OpsisContextMenuStudio.IsEnabled(),
            "theme.dynamic-accent" => s.WallpaperAccentEnabled,
            "cursor.effects" => s.CursorFxEnabled,
            _ => false
        };
    }

    public static void Set(string id, bool enabled)
    {
        if (!CanSwitch(id)) throw new NotSupportedException("No operational adapter is registered for: " + id);
        if (enabled && !WindowsUpdateGuard.CanStartNativeMutation())
            throw new InvalidOperationException("This Windows session requires a Safe Mode/compatibility review.");
        bool previous = IsEnabled(id);
        if (previous == enabled) return;

        // Snapshot before user changes; all adapters use their existing safe
        // settings and never patch protected Windows Shell binaries.
        OpsisRecoveryHub.Snapshot("Before Opsis feature toggle " + id);
        OpsisModCore.SetModule(id, enabled, WindowsPlatformCapabilities.CurrentBuild, false);
        try
        {
            switch (id)
            {
                case "windows.hot-corners":
                    AppSettings.Update(s=>s.HotCornersEnabled=enabled); break;
                case "windows.window-rules":
                    WindowRulesEngine.Instance.SetEnabled(enabled);
                    break;
                case "automation.studio":
                    AppSettings.Update(s=>s.OpsisAutomationsEnabled=enabled); break;
                case "explorer.context-menu":
                    if (enabled) OpsisContextMenuStudio.Enable();
                    else OpsisContextMenuStudio.Disable();
                    break;
                case "theme.dynamic-accent":
                    if (enabled) WallpaperAccentEngine.ApplyCurrent();
                    else WallpaperAccentEngine.Disable();
                    break;
                case "cursor.effects":
                    AppSettings.Update(s=>s.CursorFxEnabled=enabled);
                    if (enabled) MotionDesk.UI.OpsisCursorFx.Start();
                    else MotionDesk.UI.OpsisCursorFx.Stop();
                    break;
            }
        }
        catch (Exception failure)
        {
            // Return the module registry to its original state if the adapter
            // could not be activated (e.g. unknown Start Menu ownership).
            try { OpsisModCore.SetModule(id, IsEnabled(id), WindowsPlatformCapabilities.CurrentBuild, false); }
            catch(Exception recovery) { throw new AggregateException("Adapter failed and registry reconciliation failed; inspect Recovery Hub.",failure,recovery); }
            throw;
        }
    }
}
