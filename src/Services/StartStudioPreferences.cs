using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>Per-user Start Studio pinned shortcuts. Never stores executable blobs.</summary>
public static class StartStudioPreferences
{
    public sealed class Data
    {
        public int Schema { get; set; } = 1;
        public List<string> PinnedShortcuts { get; set; } = new();
        // Native Opsis launcher presentation; does not replace Windows Start.
        public string DisplayStyle { get; set; } = "List"; // List | Tiles | Compact
        public bool GroupByFolder { get; set; } = true;
        public string MenuStyle { get; set; } = "Off"; // Native invocation only
        public string CompanionMenuStyle { get; set; } = "Opsis"; // Independent OPSIS-owned presentation
        public string WindowChromeStyle { get; set; } = "Follow"; // Follow companion or choose an independent frame
        public bool RestoreWindowsAero { get; set; } // Independent visual effect, not a shell profile.
        public int WindowsAeroTintRgb { get; set; } = 0x7CB5DE;
        public int WindowsAeroTintStrength { get; set; } = 35;
        public int WindowsAeroShine { get; set; } = 55;
        public string WindowsAeroThumbnailMode { get; set; } = "Follow";
        public bool WindowsAeroDesktopButton { get; set; }
        public string WindowsAeroOwnPeekMode { get; set; } = "Follow";
        public string[] WindowsAeroNativeApps { get; set; } = Array.Empty<string>();
        public string[] PowerActions { get; set; } = new[] { "Lock", "Sign out", "Restart", "Shut down" };
        public string StartButtonStyle { get; set; } = MotionDesk.UI.OpsisStartButtonArt.DefaultStyle; // Safe, Opsis-owned taskbar only
    }
    public static IReadOnlyList<string> CompanionMenuStyles { get; } = Array.AsReadOnly(new[] { "Opsis", "XP", "Vista", "7", "8", "10", "11" });
    public static IReadOnlyList<string> WindowChromeStyles { get; } = Array.AsReadOnly(new[] { "Follow", "Opsis", "XP", "Vista", "7", "8", "10", "11" });
    public static bool ValidWindowChromeStyle(string? style) => style != null && WindowChromeStyles.Contains(style);
    internal static string ResolveWindowChrome(Data data) => data.WindowChromeStyle == "Follow" ? data.CompanionMenuStyle : data.WindowChromeStyle;
    public static bool ValidCompanionMenuStyle(string? style) => style != null && CompanionMenuStyles.Contains(style);
    internal static string EffectiveCompanionMenu(string style, bool highContrast) =>
        !highContrast && ValidCompanionMenuStyle(style) ? style : "Opsis";
    public static IReadOnlyList<string> AvailablePowerActions { get; } = Array.AsReadOnly(new[] { "Lock", "Sign out", "Restart", "Shut down" });
    public static bool ValidPowerActions(string[]? actions) => actions != null && actions.Length <= AvailablePowerActions.Count &&
        actions.Distinct(StringComparer.Ordinal).Count() == actions.Length && actions.All(AvailablePowerActions.Contains);
    public static void SetPowerActions(string[] actions)
    {
        if (!ValidPowerActions(actions)) throw new InvalidDataException("Unsupported power action.");
        lock (Gate)
        {
            var data = Read();
            if (data.PowerActions.SequenceEqual(actions)) return;
            data.PowerActions = actions.ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    internal sealed record Shortcut(string Name, string Path, string Group);
    internal static Shortcut[] FilterShortcuts(IEnumerable<Shortcut> entries, IEnumerable<string> pins, string? group, bool pinnedOnly, string term)
    {
        var ranks = pins.Select((path,index)=>(path,index)).GroupBy(x=>x.path,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.First().index,StringComparer.OrdinalIgnoreCase);
        return entries.Where(x=>(!pinnedOnly||ranks.ContainsKey(x.Path)) &&
            (group==null||string.Equals(group,x.Group,StringComparison.CurrentCultureIgnoreCase)) &&
            MotionDesk.Widgets.DesktopLauncher.MatchesStartShortcut(x.Name,x.Group,term))
            .OrderBy(x=>ranks.TryGetValue(x.Path,out int rank)?rank:int.MaxValue)
            .ThenBy(x=>x.Group,StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    // The palette shares the existing bounded Start scanner. Taskbar shortcuts
    // are offered first; no path from a search string ever becomes a launch target.
    internal static Dictionary<string,string> PaletteApps(IEnumerable<string> pinned,
        IEnumerable<string> installed, IEnumerable<string> reservedLabels)
    {
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var reserved = reservedLabels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in pinned.Take(250).Concat(installed.Take(3000)))
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                !path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)) continue;
            var name = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrWhiteSpace(name) || name.Contains("uninstall",StringComparison.OrdinalIgnoreCase) ||
                reserved.Contains(name)) continue;
            result.TryAdd(name,path);
        }
        return result;
    }

    private static int _scanBusy;
    private static string[] Roots() => new[]
    {
        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
    }.Where(root => !string.IsNullOrWhiteSpace(root)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    // Single shared, bounded scan for Studio and the actual Opsis Start launcher.
    // No persistent index, watchers or background refresh when neither is open.
    internal static Shortcut[] ScanShortcuts(System.Threading.CancellationToken token)
    {
        // A popup reopened immediately after cancellation may briefly share the old scan's lifetime.
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (System.Threading.Interlocked.CompareExchange(ref _scanBusy, 1, 0) != 0)
        {
            token.ThrowIfCancellationRequested();
            if (wait.ElapsedMilliseconds >= 1000)
                throw new InvalidOperationException("A Start shortcut scan is already running. Try again after it completes.");
            // The UI may dispose its cancellation source while this worker unwinds.
            System.Threading.Thread.Sleep(25);
        }
        try
        {
            token.ThrowIfCancellationRequested();
            var items = new List<Shortcut>();
            int visited = 0;
            foreach (var root in Roots())
            {
                if (!Directory.Exists(root) || !PackagePaths.IsExistingUnlinkedPath(root, root)) continue;
                var pending = new Stack<(string Folder, int Depth)>();
                pending.Push((root, 0));
                while (pending.Count > 0 && items.Count < 3000 && visited < 20000)
                {
                    token.ThrowIfCancellationRequested();
                    var (folder, depth) = pending.Pop();
                    try
                    {
                        foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
                        {
                            token.ThrowIfCancellationRequested();
                            if (++visited > 20000 || items.Count >= 3000) break;
                            var attributes = File.GetAttributes(entry);
                            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                            if ((attributes & FileAttributes.Directory) != 0)
                            {
                                if (depth < 6) pending.Push((entry, depth + 1));
                                continue;
                            }
                            if (!entry.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                            string group = Path.GetRelativePath(root, folder);
                            items.Add(new Shortcut(Path.GetFileNameWithoutExtension(entry), entry, group == "." ? "General" : group));
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
            return items.DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally { System.Threading.Volatile.Write(ref _scanBusy, 0); }
    }

    internal static bool CanLaunchShortcut(string path) => SafePath(path) &&
        Roots().Any(root => PackagePaths.IsExistingUnlinkedPath(root, path)) && SafeLaunch.IsAllowed(path);

    private static readonly object Gate = new();
    private static string Config => Path.Combine(AppPaths.AppDataFolder, "start-studio.json");

    private static bool SafePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 2048 ||
            !Path.IsPathFullyQualified(path) || !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            return false;
        var candidate = Path.GetFullPath(path);
        var roots = Roots();
        return roots.Any(root => candidate.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) +
            Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    public static Data Read()
    {
        lock (Gate)
        {
            if (!File.Exists(Config)) return new Data();
            if (new FileInfo(Config).Length > 128 * 1024)
                throw new InvalidDataException("Start Studio settings too large.");
            var data = JsonSerializer.Deserialize<Data>(AtomicFile.ReadAllText(Config))
                ?? throw new InvalidDataException("Invalid Start Studio settings.");
            // Migrate the former bundled style without exposing it as a selectable shell/frame.
            if (data.WindowChromeStyle == "Opsis Aero")
            {
                data.WindowChromeStyle = "Opsis";
                data.RestoreWindowsAero = true;
            }
            if (data.WindowsAeroTintRgb is < 0 or > 0xFFFFFF || data.WindowsAeroTintStrength is < 0 or > 100 ||
                data.WindowsAeroShine is < 0 or > 100 || !ValidAeroThumbnailMode(data.WindowsAeroThumbnailMode) || !ValidOwnPeekMode(data.WindowsAeroOwnPeekMode) || !ValidAeroNativeApps(data.WindowsAeroNativeApps)) throw new InvalidDataException("Invalid Windows Aero appearance values.");
            if (data.Schema != 1 || data.PinnedShortcuts?.Count > 250 ||
                data.PinnedShortcuts == null || data.PinnedShortcuts.Any(p => !SafePath(p)) ||
                data.DisplayStyle is not ("List" or "Tiles" or "Compact") || !StartMenuKey.Styles.Contains(data.MenuStyle) ||
                !ValidCompanionMenuStyle(data.CompanionMenuStyle) || !ValidWindowChromeStyle(data.WindowChromeStyle) || !ValidPowerActions(data.PowerActions) || !MotionDesk.UI.OpsisStartButtonArt.IsValid(data.StartButtonStyle))
                throw new InvalidDataException("Invalid pinned shortcut metadata.");
            data.PinnedShortcuts = data.PinnedShortcuts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return data;
        }
    }

    internal static System.Windows.Forms.View LauncherView(string style) => style switch
    {
        "Tiles" => System.Windows.Forms.View.Tile,
        "Compact" => System.Windows.Forms.View.List,
        _ => System.Windows.Forms.View.Details
    };

    internal static bool MovePin(List<string> pins, string path, int direction)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        int index = pins.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        int target = index + direction;
        if (index < 0 || target < 0 || target >= pins.Count) return false;
        (pins[index], pins[target]) = (pins[target], pins[index]);
        return true;
    }

    // A saved shortcut can be temporarily unavailable. Move between visible
    // neighbours without deleting missing shortcuts or changing their slots.
    internal static bool MoveVisiblePin(List<string> pins, string path, int direction, IEnumerable<string> visible)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        var available = visible.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int index = pins.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || !available.Contains(pins[index])) return false;
        int target = index + direction;
        while (target >= 0 && target < pins.Count && !available.Contains(pins[target])) target += direction;
        if (target < 0 || target >= pins.Count) return false;
        (pins[index], pins[target]) = (pins[target], pins[index]);
        return true;
    }

    internal static bool MoveVisiblePinned(string path, int direction, IEnumerable<string> visible)
    {
        lock (Gate)
        {
            var data = Read();
            if (!MoveVisiblePin(data.PinnedShortcuts, path, direction, visible)) return false;
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
    }

    // Review the full pin order, including shortcuts temporarily absent from the scan.
    // Reordering/removal never admits new paths. Refuse stale dialogs rather than overwrite newer changes.
    internal static List<string> ReviewPinOrder(IEnumerable<string> current, IEnumerable<string> expected, IEnumerable<string> requested)
    {
        var original=current.ToArray();var before=expected.ToArray();var next=requested.ToArray();
        if(!original.SequenceEqual(before,StringComparer.OrdinalIgnoreCase))throw new InvalidOperationException("Pins changed; reopen the organizer.");
        var known=original.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(next.Length>250 || next.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=next.Length || next.Any(x=>!known.Contains(x)))
            throw new InvalidDataException("Only existing pins may be reordered or removed.");
        return next.Select(x=>original.First(y=>string.Equals(x,y,StringComparison.OrdinalIgnoreCase))).ToList();
    }

    internal static void SaveReviewedPinOrder(string[] expected,string[] requested)
    {
        lock(Gate)
        {
            var data=Read();var next=ReviewPinOrder(data.PinnedShortcuts,expected,requested);
            if(data.PinnedShortcuts.SequenceEqual(next,StringComparer.OrdinalIgnoreCase))return;
            OpsisRecoveryHub.Snapshot("Before organizing Start pins");
            data.PinnedShortcuts=next;
            AtomicFile.WriteAllText(Config,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
        }
    }

    public static bool MovePinned(string path, int direction)
    {
        lock (Gate)
        {
            var data = Read();
            if (!MovePin(data.PinnedShortcuts, path, direction)) return false;
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
    }

    public static bool IsPinned(string path) => Read().PinnedShortcuts.Contains(path, StringComparer.OrdinalIgnoreCase);

    public static void SetDisplay(string style, bool groupByFolder)
    {
        if (style is not ("List" or "Tiles" or "Compact"))
            throw new ArgumentOutOfRangeException(nameof(style));
        lock (Gate)
        {
            var data = Read();
            if (data.DisplayStyle == style && data.GroupByFolder == groupByFolder) return;
            data.DisplayStyle = style;
            data.GroupByFolder = groupByFolder;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config,
                JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    public static void SetMenuStyle(string style)
    {
        if (!StartMenuKey.Styles.Contains(style)) throw new ArgumentOutOfRangeException(nameof(style));
        lock (Gate)
        {
            var data = Read();
            if (data.MenuStyle == style) return;
            data.MenuStyle = style;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    // One atomic preference update: unrelated pinned shortcuts and power actions remain intact.
    internal static void SetShellAppearance(string menu, string chrome, string button, string display, bool group)
    {
        if (!ValidCompanionMenuStyle(menu) || !ValidWindowChromeStyle(chrome) ||
            !MotionDesk.UI.OpsisStartButtonArt.IsValid(button) || display is not ("List" or "Tiles" or "Compact"))
            throw new InvalidDataException("Invalid shell appearance.");
        lock (Gate)
        {
            var data = Read();
            if (data.CompanionMenuStyle == menu && data.WindowChromeStyle == chrome &&
                data.StartButtonStyle == button && data.DisplayStyle == display && data.GroupByFolder == group) return;
            data.CompanionMenuStyle = menu; data.WindowChromeStyle = chrome;
            data.StartButtonStyle = button; data.DisplayStyle = display; data.GroupByFolder = group;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    public static void SetCompanionMenuStyle(string style)
    {
        if (!ValidCompanionMenuStyle(style)) throw new ArgumentOutOfRangeException(nameof(style));
        lock (Gate)
        {
            var data = Read();
            if (data.CompanionMenuStyle == style) return;
            data.CompanionMenuStyle = style;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    internal static bool ValidAeroNativeApps(string[]? names) => names!=null && names.Length<=32 &&
        names.Distinct(StringComparer.OrdinalIgnoreCase).Count()==names.Length &&
        names.All(n=>n!=null && n.Length is >=5 and <=100 && n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) &&
            n.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_') &&
            n.ToLowerInvariant() is not ("explorer.exe" or "dwm.exe" or "winlogon.exe" or "csrss.exe" or "lsass.exe" or "logonui.exe" or "sihost.exe" or "taskmgr.exe" or "startmenuexperiencehost.exe" or "shellexperiencehost.exe" or "searchhost.exe" or "opsis.exe"));
    internal static void SetAeroNativeApps(string[] names)
    {
        if(!ValidAeroNativeApps(names))throw new ArgumentException("Enter up to 32 distinct ordinary executable names, e.g. notepad.exe.");
        lock(Gate)
        {
            var data=Read();
            data.WindowsAeroNativeApps=names.ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
        }
    }

    internal static bool ValidAeroThumbnailMode(string? mode) => mode is "Follow" or "Off" or "Compact" or "Large";
    internal static bool ValidOwnPeekMode(string? mode)=>mode is "Follow" or "Allow" or "Suppress" or "KeepVisible";
    internal static void SetAeroOwnPeekMode(string mode)
    {
        if(!ValidOwnPeekMode(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        lock(Gate)
        {
            var data=Read();
            if(data.WindowsAeroOwnPeekMode==mode)return;
            data.WindowsAeroOwnPeekMode=mode;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
        }
    }
    internal static void SetAeroDesktopButton(bool enabled)
    {
        lock(Gate)
        {
            var data=Read();
            if(data.WindowsAeroDesktopButton==enabled)return;
            data.WindowsAeroDesktopButton=enabled;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
        }
    }

    internal static void SetAeroThumbnailMode(string mode)
    {
        if(!ValidAeroThumbnailMode(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        lock(Gate)
        {
            var data=Read();
            if(data.WindowsAeroThumbnailMode==mode)return;
            data.WindowsAeroThumbnailMode=mode;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
        }
    }

    internal static void SetWindowsAeroAppearance(int tint, int strength, int shine)
    {
        if (tint is < 0 or > 0xFFFFFF || strength is < 0 or > 100 || shine is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(tint));
        lock (Gate)
        {
            var data=Read();
            if (data.WindowsAeroTintRgb==tint && data.WindowsAeroTintStrength==strength && data.WindowsAeroShine==shine) return;
            data.WindowsAeroTintRgb=tint; data.WindowsAeroTintStrength=strength; data.WindowsAeroShine=shine;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data,new JsonSerializerOptions { WriteIndented=true }));
        }
    }

    internal static void SetWindowsAero(bool enabled)
    {
        lock (Gate)
        {
            var data = Read();
            data.RestoreWindowsAero = enabled;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    public static void SetWindowChromeStyle(string style)
    {
        if (!ValidWindowChromeStyle(style)) throw new ArgumentOutOfRangeException(nameof(style));
        lock (Gate)
        {
            var data = Read();
            if (data.WindowChromeStyle == style) return;
            data.WindowChromeStyle = style;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    public static void SetStartButton(string style)
    {
        if (!MotionDesk.UI.OpsisStartButtonArt.IsValid(style))
            throw new ArgumentOutOfRangeException(nameof(style));
        lock (Gate)
        {
            var data = Read();
            if (data.StartButtonStyle == style) return; // Avoid needless SSD writes.
            data.StartButtonStyle = style;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    // Build the complete next state before writing; never drop existing pins to
    // make room and never partially apply a selection that exceeds capacity.
    internal static List<string> BuildPinBatch(IEnumerable<string> current, IEnumerable<string> selected, bool pinned)
    {
        var next = current.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var paths = selected.Distinct(StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (pinned)
        {
            var known = next.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths) if (known.Add(path)) next.Add(path);
        }
        else next.RemoveAll(paths.Contains);
        if (next.Count > 250) throw new InvalidOperationException("Maximum 250 pinned shortcuts.");
        return next;
    }

    internal static bool SetPinnedBatch(IEnumerable<string> selected, bool pinned)
    {
        var paths = selected.Distinct(StringComparer.OrdinalIgnoreCase).Take(151).ToArray();
        if (paths.Length == 0) return false;
        if (paths.Length > 150 || paths.Any(path => !SafePath(path) || (pinned && !CanLaunchShortcut(path))))
            throw new InvalidOperationException("One or more shortcuts are no longer available.");
        lock (Gate)
        {
            var data = Read();
            var next = BuildPinBatch(data.PinnedShortcuts, paths, pinned);
            if (data.PinnedShortcuts.SequenceEqual(next, StringComparer.OrdinalIgnoreCase)) return false;
            data.PinnedShortcuts = next;
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
    }

    public static void SetPinned(string path, bool pinned)
    {
        if (!SafePath(path) || (pinned && !CanLaunchShortcut(path))) throw new InvalidOperationException("Shortcut is not in the Windows Start Menu.");
        lock (Gate)
        {
            var d = Read();
            if (d.PinnedShortcuts.Contains(path, StringComparer.OrdinalIgnoreCase) == pinned) return;
            d.PinnedShortcuts.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            if (pinned) d.PinnedShortcuts.Add(path);
            if (d.PinnedShortcuts.Count > 250) throw new InvalidOperationException("Maximum 250 pinned shortcuts.");
            Directory.CreateDirectory(Path.GetDirectoryName(Config)!);
            AtomicFile.WriteAllText(Config, JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
