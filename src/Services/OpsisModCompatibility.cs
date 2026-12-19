using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Security.Principal;
using Microsoft.Win32;

namespace MotionDesk.Services;

/// <summary>
/// Advisory, read-only native mod coexistence diagnostics. Identifies a handful
/// of known shell tools; does not inspect their private data, inject into their
/// processes or falsely assume all Windhawk mods conflict with Opsis.
/// </summary>
public static class OpsisModCompatibility
{
    public sealed record Finding(string Product, string Risk, string Area, string Advice);
    private static readonly (string Name, string Risk, string Area, string Advice)[] Known =
    {
        ("StartAllBack", "High", "Start / Taskbar / Explorer",
            "Avoid running another shell/taskbar replacement simultaneously; keep native Windows taskbar fallback."),
        ("ExplorerPatcher", "High", "Start / Taskbar / Explorer",
            "Disable competing shell replacement before activating Opsis taskbar overlays."),
        ("Open-Shell", "Review", "Start",
            "Use one Start menu owner; do not activate another native Start modification alongside Open-Shell."),
        ("Classic Shell", "Review", "Start",
            "Use one Start menu owner; check legacy Explorer integration separately."),
        ("PowerToys.FancyZones", "Review", "Window placement",
            "Avoid concurrent automatic placement rules; leave manually arranged windows unchanged."),
        ("Windhawk", "Review", "Per-mod shell changes",
            "Review which individual Windhawk mods are enabled; non-shell mods may safely coexist."),
        ("Rainmeter", "Low", "Desktop widgets",
            "Rainmeter widgets can coexist; avoid duplicating high-frequency monitors or overlapping desktop regions."),
        ("OpenGlass", "Review", "Window material", "Choose one window material owner."),
        ("DWMBlurGlass", "Review", "Window material", "Choose one window material owner."),
        ("Mica For Everyone", "Review", "Window material", "Choose one window material owner."),
        ("TranslucentTB", "Review", "Taskbar material",
            "Choose one owner for taskbar transparency; overlapping materials can flicker.")
    };

    public static IReadOnlyList<Finding> Evaluate(IEnumerable<string> names)
    {
        var found = new Dictionary<string, Finding>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            foreach (var product in Known)
                if (name.Contains(product.Name, StringComparison.OrdinalIgnoreCase))
                    found.TryAdd(product.Name, new Finding(product.Name, product.Risk, product.Area, product.Advice));
        }
        return found.Values.OrderBy(x => x.Risk == "High" ? 0 : x.Risk == "Review" ? 1 : 2)
            .ThenBy(x => x.Product).ToArray();
    }

    // Explicit catalog of known overlap candidates. Do not infer conflicts from
    // substring matches or claim that a configured mod is currently injected.
    private static readonly Dictionary<string, string> WindhawkAreas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dwm-restore-rounded-corners"] = "Window material",
        ["aero-flyout-fix"] = "Window material",
        ["windows-11-start-menu-styler"] = "Start",
        ["windows-11-file-explorer-styler"] = "Explorer",
        ["explorer-command-bar"] = "Explorer",
        ["explorer-tabs-session-saver"] = "Explorer",
        ["confirm-closing-multiple-explorer-tabs"] = "Explorer",
        ["windows-11-taskbar-styler"] = "Taskbar",
        ["taskbar-icon-size"] = "Taskbar",
        ["taskbar-clock-customization"] = "Taskbar",
        ["taskbar-labels"] = "Taskbar",
        ["taskbar-tray-system-icon-tweaks"] = "System tray",
        ["windows-11-notification-center-styler"] = "Notification center",
        ["taskbar-volume-control"] = "Taskbar",
        ["disable-taskbar-thumbnails"] = "Taskbar",
        ["taskbar-margin"] = "Taskbar",
        ["taskbar-drag-lock"] = "Taskbar",
        ["taskbar-notification-icon-spacing"] = "System tray"
    };

    // A native theme command may only change one explicitly selected mod.
    // Unknown Windhawk mods are advisory for passive inventory but are not
    // assumed compatible with a new shell write.
    internal static bool BlocksNativeTheme(string targetId, Finding finding)
    {
        if (finding.Risk == "High") return true;
        if (!WindhawkAreas.TryGetValue(targetId, out var area)) return true;
        if (finding.Product is "Open-Shell" or "Classic Shell") return area == "Start" || area == "Explorer";
        if (finding.Product == "TranslucentTB") return area is "Taskbar" or "System tray";
        if (!finding.Product.StartsWith("Windhawk: ", StringComparison.OrdinalIgnoreCase)) return false;
        string other = finding.Product["Windhawk: ".Length..];
        if (other.Equals(targetId, StringComparison.OrdinalIgnoreCase)) return false;
        if (!WindhawkAreas.TryGetValue(other, out var otherArea)) return true;
        return area == otherArea ||
            (area is "Taskbar" or "System tray") && (otherArea is "Taskbar" or "System tray");
    }

    // Direct native writes do not own any Windhawk mod, even the one
    // targeting this exact area. Unknown configured mods are not assumed safe.
    internal static bool BlocksDirectNativeWrite(string area, Finding finding)
    {
        if (area is not ("Start" or "Taskbar" or "Explorer" or "Notification center")) return true;
        if (finding.Risk=="High") return true;
        if (finding.Product is "Open-Shell" or "Classic Shell") return area is "Start" or "Explorer";
        if (finding.Product=="TranslucentTB") return area=="Taskbar";
        if (!finding.Product.StartsWith("Windhawk: ",StringComparison.OrdinalIgnoreCase)) return false;
        string mod=finding.Product["Windhawk: ".Length..];
        if (!WindhawkAreas.TryGetValue(mod,out var other)) return true;
        return area==other || (area=="Taskbar" && other=="System tray");
    }

    internal static void RequireDirectNativeWrite(string area)
    {
        WindowsUpdateGuard.RequireNativeWrite();
        var conflict=Scan().FirstOrDefault(f=>BlocksDirectNativeWrite(area,f));
        if(conflict!=null) throw new InvalidOperationException("Competing native "+area+" customization: "+conflict.Product);
        WindowsUpdateGuard.RequireNativeWrite();
    }

    internal static bool AeroNativeMaterialAllowed()
    {
        try
        {
            return !ScanCached().Any(f=>f.Risk=="High" ||
                (f.Product.StartsWith("Windhawk: ",StringComparison.OrdinalIgnoreCase)&&
                f.Area is ("Unknown mod" or "Window material" or "Explorer")) ||
                f.Product is ("OpenGlass" or "DWMBlurGlass" or "Mica For Everyone"));
        }
        catch{return false;}
    }

    internal static bool BlocksNativeTaskbarMaterial(Finding finding) =>
        finding.Risk == "High" || finding.Product == "TranslucentTB" ||
        (finding.Product.StartsWith("Windhawk: ", StringComparison.OrdinalIgnoreCase) &&
         (finding.Area is "Taskbar" or "System tray" or "Unknown mod"));

    // Only explicit competing visual/geometry providers cause an automatic hold.
    // Other known mods remain advisory; a configured mod is not proof of injection.
    private static readonly HashSet<string> ExclusiveTaskbarMods = new(StringComparer.OrdinalIgnoreCase)
    { "windows-11-taskbar-styler", "taskbar-margin", "taskbar-drag-lock" };

    public static bool BlocksTaskbarOverlay(Finding finding) =>
        finding.Risk == "High" || (finding.Risk == "Hold" && finding.Area == "Taskbar");

    public static IReadOnlyList<Finding> EvaluateWindhawkMods(IEnumerable<(string Id, bool? Disabled)> mods)
    {
        return mods.Where(m => !string.IsNullOrWhiteSpace(m.Id) && m.Id.Length <= 128)
            .GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Any(m => m.Disabled != true))
            .Select(g =>
            {
                bool configured = g.Any(m => m.Disabled == false);
                var known = WindhawkAreas.TryGetValue(g.Key, out var area);
                return new Finding("Windhawk: " + g.Key, ExclusiveTaskbarMods.Contains(g.Key) ? "Hold" : "Review", area ?? "Unknown mod",
                    (configured ? "Configured enabled; runtime injection not verified. " : "Enabled state unknown. ") +
                    (known ? "Check overlap with Opsis before changing this shell area."
                           : "Review this mod manually; no automatic compatibility assumption."));
            }).OrderBy(f => f.Product, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    // Upstream storage_manager.cpp / core/services/storage.rs: portable
    // <AppDataPath>/Engine/Mods/<id>.ini [Mod], installed registry Engine/Mods.
    // Current Windhawk user scope is non-portable only and opt-in (UserScoped).
    public static bool? ResolveWindhawkDisabled(int? global, int? userScoped, int? userDisabled, bool nuked)
    {
        if (nuked) return true;
        int? effective = userScoped is not null and not 0 && userDisabled.HasValue ? userDisabled : global;
        return effective.HasValue ? effective.Value != 0 : null;
    }

    // Both upstream generations identify an installed mod by its non-empty
    // configured library filename, not by a leftover registry key or INI.
    // This is configuration evidence only; never load or resolve the library.
    internal static bool HasWindhawkLibrary(object? value) => value is string name && name.Length > 0;

    private static Dictionary<string, string> ReadIniSection(string path, string section)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        const int limit = 256 * 1024;
        if (stream.Length > limit) throw new InvalidDataException("Windhawk configuration exceeds quota.");
        var bytes = new byte[limit + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count > limit) throw new InvalidDataException("Windhawk configuration exceeds quota.");
        using var reader = new StreamReader(new MemoryStream(bytes, 0, count, writable: false), detectEncodingFromByteOrderMarks: true);
        bool inside = false;
        while (reader.ReadLine() is string raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("[") && line.EndsWith("]")) { inside = line[1..^1].Equals(section, StringComparison.OrdinalIgnoreCase); continue; }
            if (!inside || line.StartsWith(";")) continue;
            int equals = line.IndexOf('=');
            if (equals <= 0) continue;
            var key = line[..equals].Trim();
            if (new[] { "Disabled", "Nuked", "Portable", "AppDataPath", "EnginePath", "LibraryFileName" }.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                if (!result.TryAdd(key, line[(equals + 1)..].Trim().Trim('"')))
                    throw new InvalidDataException("Ambiguous Windhawk configuration key.");
            }
        }
        return result;
    }

    private static int? Number(Dictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var text) && int.TryParse(text, out var number) ? number : null;

    private static bool LocalPath(string path) =>
        Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\", StringComparison.Ordinal) &&
        new DriveInfo(Path.GetPathRoot(path)!).DriveType is DriveType.Fixed or DriveType.Removable;

    // No whole-disk scan. Inspect only known installation paths or the running
    // Windhawk executable's actual directory, with bounded local INI reads.
    private static IEnumerable<(string Id, bool? Disabled)> ScanPortableWindhawk()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var root = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(root)) roots.Add(Path.Combine(root, "Windhawk"));
        }
        try
        {
            foreach (var process in Process.GetProcessesByName("windhawk"))
                using (process)
                    try
                    {
                        var path = process.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path) && Path.GetDirectoryName(path) is string parent) roots.Add(parent);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        var candidates = new List<(string Id, bool? Disabled)>();
        foreach (var root in roots.Take(16))
        {
            try
            {
                if (!LocalPath(root)) continue;
                var storage = ReadIniSection(Path.Combine(root, "windhawk.ini"), "Storage");
                if (Number(storage, "Portable") is not int portable || portable == 0 ||
                    !storage.TryGetValue("AppDataPath", out var configured) || string.IsNullOrWhiteSpace(configured)) continue;
                var path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured), root);
                if (!LocalPath(path)) continue;
                var mods = Path.Combine(path, "Engine", "Mods");
                if (!Directory.Exists(mods)) continue;
                MotionDesk.Containers.NativeMigration.RejectReparsePath(mods);
                foreach (var file in Directory.EnumerateFiles(mods, "*.ini", SearchOption.TopDirectoryOnly).Take(1000))
                {
                    var id = Path.GetFileNameWithoutExtension(file);
                    try
                    {
                        var values = ReadIniSection(file, "Mod");
                        if (!values.TryGetValue("LibraryFileName", out var library) || !HasWindhawkLibrary(library)) continue;
                        bool nuked = values.TryGetValue("Nuked", out var reason) && !string.IsNullOrWhiteSpace(reason);
                        candidates.Add((id, ResolveWindhawkDisabled(Number(values, "Disabled"), null, null, nuked)));
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
                    {
                        // An unreadable known config is uncertainty, never evidence of disabled.
                        candidates.Add((id, null));
                        RotatingLogger.Write("Optional Windhawk config unreadable: " + ex.GetType().Name);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
            { RotatingLogger.Write("Optional portable Windhawk inventory: " + ex.Message); }
        }
        return candidates;
    }

    // Keep passive inventory separate from the existing guard findings. Disabled
    // configurations must be visible to the user but must never trigger a hold.
    public sealed record WindhawkInventoryEntry(string Id, string Area, string State, string Advice);
    public sealed record CompatibilityInventory(IReadOnlyList<Finding> Tools, IReadOnlyList<WindhawkInventoryEntry> Windhawk);

    public static IReadOnlyList<WindhawkInventoryEntry> DescribeWindhawkInventory(IEnumerable<(string Id, bool? Disabled)> mods)
    {
        return mods.Where(m => !string.IsNullOrWhiteSpace(m.Id) && m.Id.Length <= 128)
            .GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                bool configured = g.Any(m => m.Disabled == false);
                bool unknown = g.Any(m => m.Disabled == null);
                string state = configured ? "Configured enabled" : unknown ? "Unknown" : "Disabled";
                string area = WindhawkAreas.TryGetValue(g.Key, out var known) ? known : "Unknown mod";
                string advice = state == "Disabled" ? "Disabled in discovered configuration; no conflict hold from this entry."
                    : area == "Unknown mod" ? "Review manually. No compatibility or runtime injection claim."
                    : "Check overlap in " + area + "; runtime injection not verified.";
                return new WindhawkInventoryEntry(g.Key, area, state, advice);
            }).OrderBy(x => x.Area).ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    // A configured enabled entry is not proof of injection. For writes,
    // conflicting scope/view results or unreadable enable flags are ambiguous.
    internal static bool IsWindhawkUnambiguouslyEnabled(string id)
    {
        if(string.IsNullOrWhiteSpace(id))return false;
        var entries=ReadWindhawkCandidates().Where(x=>x.Id.Equals(id,StringComparison.OrdinalIgnoreCase)).ToArray();
        return entries.Length>0&&entries.All(x=>x.Disabled==false);
    }

    // Existing backups are keyed by mod/setting, not by external provider scope.
    // Until scope-bound migration is implemented, portable and user-scoped
    // configurations remain diagnostic-only in the optional adapter.
    internal static bool IsGlobalScope(int? portable,object? userScoped)
        =>portable==0&&(userScoped==null||userScoped is int flag&&flag==0);
    internal static void RequireGlobalWindhawkScope(string id,string hostPath)
    {
        string directory=Path.GetDirectoryName(hostPath)??throw new IOException("Provider folder unavailable.");
        var storage=ReadIniSection(Path.Combine(directory,"windhawk.ini"),"Storage");
        int? portable=Number(storage,"Portable");
        if(portable!=0)throw new NotSupportedException("Portable or unknown Windhawk storage scope: use Windhawk directly.");
        using var identity=WindowsIdentity.GetCurrent();
        var sid=identity.User?.Value??throw new IOException("Current Windows user scope unavailable.");
        int matches=0;
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
            using var mod=machine.OpenSubKey(@"SOFTWARE\Windhawk\Engine\Mods\"+id,false);
            if(mod==null||!HasWindhawkLibrary(mod.GetValue("LibraryFileName")))continue;
            matches++;
            using var user=mod.OpenSubKey(@"Users\"+sid,false);
            if(!IsGlobalScope(portable,user?.GetValue("UserScoped")))
                throw new NotSupportedException("Per-user or unknown Windhawk scope: use Windhawk directly; existing OPSIS backups are global-only.");
        }
        if(matches!=1)throw new IOException("Global Windhawk scope is absent or ambiguous.");
    }

    private static IReadOnlyList<(string Id, bool? Disabled)> ReadWindhawkCandidates()
    {
        var candidates = new List<(string Id, bool? Disabled)>();
        string? sid = null;
        try { using var identity = WindowsIdentity.GetCurrent(); sid = identity.User?.Value; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { }
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var root = machine.OpenSubKey(@"SOFTWARE\Windhawk\Engine\Mods", false);
                if (root == null) continue;
                foreach (var id in root.GetSubKeyNames().Take(1000))
                {
                    try
                    {
                        using var mod = root.OpenSubKey(id, false);
                        if (mod == null) { candidates.Add((id, null)); continue; }
                        if (!HasWindhawkLibrary(mod.GetValue("LibraryFileName"))) continue;
                        int? global = mod.GetValue("Disabled") is int flag ? flag : null;
                        bool nuked = mod.GetValue("Nuked") is string reason && !string.IsNullOrWhiteSpace(reason);
                        using var user = sid == null ? null : mod.OpenSubKey(@"Users\" + sid, false);
                        int? scoped = user?.GetValue("UserScoped") is int scope ? scope : null;
                        int? userDisabled = user?.GetValue("Disabled") is int disabled ? disabled : null;
                        candidates.Add((id, ResolveWindhawkDisabled(global, scoped, userDisabled, nuked)));
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                    {
                        // One unreadable mod must not suppress all subsequent mods
                        // in this registry view or appear to be disabled.
                        candidates.Add((id, null));
                        RotatingLogger.Write("Optional Windhawk registry mod unreadable: " + ex.GetType().Name);
                    }
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException or PlatformNotSupportedException)
            { RotatingLogger.Write("Optional Windhawk registry inventory inaccessible: " + e.Message); }
        }
        candidates.AddRange(ScanPortableWindhawk());
        return candidates;
    }

    private static readonly object CacheGate = new();
    private static IReadOnlyList<Finding>? _lastScan;
    private static long _lastScanTicks;

    /// <summary>Cache uninstall/process inventory to avoid synchronous repeat scans
    /// during native taskbar settings refresh. Explicit diagnostics call Scan()
    /// for fresh results instead.</summary>
    public static IReadOnlyList<Finding> ScanCached(int maxAgeSeconds = 45)
    {
        if (maxAgeSeconds is < 1 or > 600)
            throw new ArgumentOutOfRangeException(nameof(maxAgeSeconds));
        lock (CacheGate)
        {
            if (_lastScan != null &&
                Environment.TickCount64 - _lastScanTicks < maxAgeSeconds * 1000L)
                return _lastScan;
        }
        return RefreshScan();
    }

    // Explicit owner transitions use a fresh inventory and update the very
    // same cache used by the running taskbar; no second inventory owner.
    internal static IReadOnlyList<Finding> RefreshScan()
    {
        var result = Scan();
        lock (CacheGate)
        {
            _lastScan = result;
            _lastScanTicks = Environment.TickCount64;
        }
        return result;
    }

    public static IReadOnlyList<Finding> Scan() =>
        Evaluate(ReadInstalledToolNames()).Concat(EvaluateWindhawkMods(ReadWindhawkCandidates())).ToArray();

    public static CompatibilityInventory ScanInventory() =>
        new(Evaluate(ReadInstalledToolNames()), DescribeWindhawkInventory(ReadWindhawkCandidates()));

    private static IReadOnlyList<string> ReadInstalledToolNames()
    {
        var names = new List<string>();
        foreach (var path in new[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        })
        {
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using var root = hive.OpenSubKey(path);
                    if (root == null) continue;
                    foreach (var id in root.GetSubKeyNames().Take(3500))
                    {
                        using var entry = root.OpenSubKey(id);
                        if (entry?.GetValue("DisplayName") is string name && name.Length <= 250)
                            names.Add(name);
                    }
                }
                catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
                { RotatingLogger.Write("Optional shell mod inventory inaccessible: " + e.Message); }
            }
        }
        foreach (var name in new[] { "StartAllBackCfg", "ExplorerPatcher", "windhawk", "Rainmeter", "TranslucentTB",
            "Open-Shell", "ClassicStartMenu", "PowerToys.FancyZones" })
        {
            try
            {
                var running = Process.GetProcessesByName(name);
                if (running.Length > 0) names.Add(name == "ClassicStartMenu" ? "Classic Shell" : name);
                foreach (var process in running) process.Dispose();
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            { RotatingLogger.Write("Optional shell process scan: " + e.Message); }
        }
        return names;
    }
}
