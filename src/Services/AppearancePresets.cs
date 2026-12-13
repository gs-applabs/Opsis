using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MotionDesk.Services;

/// <summary>
/// P2 appearance presets: portable, data-only snapshots of supported native Explorer/Taskbar
/// options and Opsis Hot Corners. Never loads executable code from a preset.
/// </summary>
public static class AppearancePresets
{
    public sealed record MaterialSet(DesktopMaterial Containers, DesktopMaterial DeskStrip, DesktopMaterial Widgets,
        string WidgetTheme, int WidgetTintPercent, string WidgetTintColor);

    public sealed class Preset
    {
        public int Schema { get; set; } = 1;
        public string Name { get; set; } = "";
        public int HideFileExt { get; set; }
        public int Hidden { get; set; } = 2;
        public int CompactMode { get; set; }
        public int ExplorerLaunchTo { get; set; } = 2;
        public int TaskbarAlignment { get; set; } = 1;
        public int TaskbarWidgets { get; set; } = 1;
        public int TaskbarTaskView { get; set; } = 1;
        public int TaskbarSearch { get; set; } = 1;
        // Optional additive fields preserve older portable presets.
        public int? ExplorerStatusBar { get; set; }
        public int? ExplorerSyncNotifications { get; set; }
        public int? ExplorerPreviewHandlers { get; set; }
        public int? TaskbarCombine { get; set; }
        public int? SecondaryTaskbarCombine { get; set; }
        public OpsisTaskbarDesigner.Profile? OpsisTaskbar { get; set; }
        public string? OpsisStartButtonStyle { get; set; }
        public bool HotCornersEnabled { get; set; }
        public string TopLeft { get; set; } = "None";
        public string TopRight { get; set; } = "None";
        public string BottomLeft { get; set; } = "None";
        public string BottomRight { get; set; } = "None";
        public int DwellMs { get; set; } = 700;
        public int EdgePixels { get; set; } = 5;
        public bool PauseOnFullscreen { get; set; } = true;
        // Null omitted to preserve the serialized digest of older managed receipts.
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public MaterialSet? Materials { get; set; }
    }

    private static string Folder => Path.Combine(AppPaths.AppDataFolder, "appearance-presets");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static string SafeName(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 50 || name is "." or ".." ||
            name.Any(ch => !char.IsLetterOrDigit(ch) && ch != ' ' && ch != '-' && ch != '_'))
            throw new ArgumentException("Preset names may contain only letters, numbers, spaces, hyphens and underscores.");
        return name;
    }

    private static string FilePath(string name) => Path.Combine(Folder, SafeName(name) + ".json");

    public static IReadOnlyList<string> List()
    {
        if (!Directory.Exists(Folder)) return Array.Empty<string>();
        return Directory.EnumerateFiles(Folder, "*.json", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(x => !string.IsNullOrEmpty(x))
            .Cast<string>().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static Preset Capture(string name)
    {
        var s = AppSettings.Load();
        return new Preset
        {
            Name = SafeName(name),
            HideFileExt = ExplorerViewProfiles.ReadOption("HideFileExt"),
            Hidden = ExplorerViewProfiles.ReadOption("Hidden"),
            CompactMode = ExplorerViewProfiles.ReadOption("UseCompactMode"),
            ExplorerLaunchTo = ExplorerViewProfiles.ReadOption("LaunchTo"),
            TaskbarAlignment = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("TaskbarAl") : 1,
            TaskbarWidgets = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("TaskbarDa") : 1,
            TaskbarTaskView = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("ShowTaskViewButton") : 1,
            TaskbarSearch = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("SearchboxTaskbarMode") : 1,
            ExplorerStatusBar = ExplorerViewProfiles.ReadOption("ShowStatusBar"),
            ExplorerSyncNotifications = ExplorerViewProfiles.ReadOption("ShowSyncProviderNotifications"),
            ExplorerPreviewHandlers = ExplorerViewProfiles.ReadOption("ShowPreviewHandlers"),
            TaskbarCombine = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("TaskbarGlomLevel") : null,
            SecondaryTaskbarCombine = TaskbarViewProfiles.IsWindows11 ? TaskbarViewProfiles.ReadOption("MMTaskbarGlomLevel") : null,
            OpsisTaskbar = OpsisTaskbarDesigner.Read(),
            OpsisStartButtonStyle = StartStudioPreferences.Read().StartButtonStyle,
            HotCornersEnabled = s.HotCornersEnabled,
            TopLeft = s.HotCornerTopLeft, TopRight = s.HotCornerTopRight,
            BottomLeft = s.HotCornerBottomLeft, BottomRight = s.HotCornerBottomRight,
            DwellMs = s.HotCornerDwellMilliseconds, EdgePixels = s.HotCornerEdgePixels,
            PauseOnFullscreen = s.HotCornersPauseOnFullscreen,
            Materials = CaptureMaterials(s)
        };
    }

    private static MaterialSet CaptureMaterials(AppSettings s) => new(
        (s.ContainerMaterial ?? new()).Normalized(), (s.DeskStripMaterial ?? new()).Normalized(),
        (s.WidgetMaterial ?? new()).Normalized(), s.WidgetsThemeMode, s.WidgetsTintPercent, s.WidgetsTintColor);

    public static void SaveCurrent(string name)
    {
        var p = Capture(name);
        SavePortable(p);
    }

    /// <summary>Import validated, data-only preset without applying system settings.</summary>
    public static void SavePortable(Preset preset)
    {
        Validate(preset);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(Folder);
        Directory.CreateDirectory(Folder);
        var path = FilePath(preset.Name);
        AtomicFile.WritePortableBytes(path, System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(preset, Json)), false,
            () => MotionDesk.Containers.NativeMigration.RejectReparsePath(path));
    }

    /// <summary>Export validated, data-only JSON without changing the desktop.</summary>
    public static void ExportPortable(string name, string destination)
    {
        var preset = Read(name);
        if (!string.Equals(Path.GetExtension(destination), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Appearance exports must use .json.", nameof(destination));
        if (File.Exists(destination))
            throw new IOException("The destination already exists.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        AtomicFile.WriteAllText(destination, JsonSerializer.Serialize(preset, Json));
    }

    /// <summary>Import untrusted data only after schema/size/value validation. Never apply it automatically.</summary>
    public static Preset ReadPortable(string source)
    {
        if (!Path.IsPathFullyQualified(source) || source.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(source), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a local appearance preset JSON file.", nameof(source));
        MotionDesk.Containers.NativeMigration.RejectReparsePath(source);
        using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(source);
        var bytes = new byte[32 * 1024 + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count is <= 0 or > 32 * 1024) throw new InvalidDataException("Appearance preset exceeds quota or is empty.");
        using var document = JsonDocument.Parse(bytes.AsMemory(0, count));
        PluginCapabilityManifest.RequireUniqueFields(document.RootElement);
        if (document.RootElement.TryGetProperty("OpsisTaskbar", out var taskbar) && taskbar.ValueKind != JsonValueKind.Null)
            PluginCapabilityManifest.RequireUniqueFields(taskbar);
        var preset = document.RootElement.Deserialize<Preset>() ?? throw new InvalidDataException("Invalid appearance preset JSON.");
        Validate(preset);
        return preset;
    }

    public static string ImportPortable(string source)
    {
        var preset = ReadPortable(source);
        SavePortable(preset);
        return preset.Name;
    }

    public static string Duplicate(string source, string destination)
    {
        var preset = Read(source);
        preset.Name = SafeName(destination);
        SavePortable(preset);
        return preset.Name;
    }

    public static Preset Read(string name)
    {
        var path = FilePath(name);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        const int max = 32 * 1024;
        var bytes = new byte[max + 1];
        int count = stream.ReadAtLeast(bytes, bytes.Length, false);
        if (count is <= 0 or > max) throw new InvalidDataException("Preset file too large or empty.");
        using var doc = JsonDocument.Parse(bytes.AsMemory(0,count));
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        var p = doc.RootElement.Deserialize<Preset>() ?? throw new InvalidDataException("Invalid appearance preset.");
        Validate(p);
        if (p.Name != SafeName(name)) throw new InvalidDataException("Preset name mismatch.");
        return p;
    }

    public static void Delete(string name)
    {
        var path = FilePath(name);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        File.Delete(path);
    }

    public static string Preview(string name) => Preview(Read(name));

    internal static string Preview(Preset p)
    {
        Validate(p);
        var s = AppSettings.Load();
        var lines = new List<string> { "Appearance preset: " + p.Name };
        void Show(string label, int before, int after) => lines.Add(label + ": " + before + " → " + after + (before == after ? " (unchanged)" : ""));
        Show("Explorer extensions", ExplorerViewProfiles.ReadOption("HideFileExt"), p.HideFileExt);
        Show("Explorer hidden files", ExplorerViewProfiles.ReadOption("Hidden"), p.Hidden);
        Show("Explorer compact view", ExplorerViewProfiles.ReadOption("UseCompactMode"), p.CompactMode);
        Show("Explorer launch location", ExplorerViewProfiles.ReadOption("LaunchTo"), p.ExplorerLaunchTo);
        if (TaskbarViewProfiles.IsWindows11)
        {
            Show("Taskbar alignment", TaskbarViewProfiles.ReadOption("TaskbarAl"), p.TaskbarAlignment);
            Show("Taskbar widgets", TaskbarViewProfiles.ReadOption("TaskbarDa"), p.TaskbarWidgets);
            Show("Taskbar task view", TaskbarViewProfiles.ReadOption("ShowTaskViewButton"), p.TaskbarTaskView);
            Show("Taskbar search", TaskbarViewProfiles.ReadOption("SearchboxTaskbarMode"), p.TaskbarSearch);
        }
        lines.Add("Hot Corners: " + (s.HotCornersEnabled ? "on" : "off") + " → " + (p.HotCornersEnabled ? "on" : "off"));
        lines.Add("Dwell: " + s.HotCornerDwellMilliseconds + "ms → " + p.DwellMs + "ms");
        lines.Add("Corner mappings: " + string.Join(", ", s.HotCornerTopLeft, s.HotCornerTopRight, s.HotCornerBottomLeft, s.HotCornerBottomRight) +
            " → " + string.Join(", ", p.TopLeft, p.TopRight, p.BottomLeft, p.BottomRight));
        Show("Corner edge (pixels)", s.HotCornerEdgePixels, p.EdgePixels);
        lines.Add("Pause on fullscreen: " + s.HotCornersPauseOnFullscreen + " → " + p.PauseOnFullscreen);
        if (p.ExplorerStatusBar is int status) Show("Explorer status bar", ExplorerViewProfiles.ReadOption("ShowStatusBar"), status);
        if (p.ExplorerSyncNotifications is int sync) Show("Explorer sync notifications", ExplorerViewProfiles.ReadOption("ShowSyncProviderNotifications"), sync);
        if (p.ExplorerPreviewHandlers is int handlers) Show("Explorer preview handlers", ExplorerViewProfiles.ReadOption("ShowPreviewHandlers"), handlers);
        if (TaskbarViewProfiles.IsWindows11)
        {
            if (p.TaskbarCombine is int combine) Show("Taskbar grouping", TaskbarViewProfiles.ReadOption("TaskbarGlomLevel"), combine);
            if (p.SecondaryTaskbarCombine is int secondary) Show("Secondary grouping", TaskbarViewProfiles.ReadOption("MMTaskbarGlomLevel"), secondary);
        }
        if (p.OpsisTaskbar != null) lines.Add("Opsis bar: " + p.OpsisTaskbar.Edge + " / " + p.OpsisTaskbar.Style + " / floating=" + p.OpsisTaskbar.Floating + " / segmented=" + p.OpsisTaskbar.Segmented + " / dynamic=" + p.OpsisTaskbar.DynamicSize);
        if (p.OpsisStartButtonStyle != null) lines.Add("Opsis Start button: " + p.OpsisStartButtonStyle);
        if (p.Materials is { } materials)
        {
            var current = CaptureMaterials(s);
            lines.Add("Containers material: " + current.Containers.Mode + " → " + materials.Containers.Mode + " / " + materials.Containers.Tint);
            lines.Add("DeskStrip material: " + current.DeskStrip.Mode + " → " + materials.DeskStrip.Mode + " / " + materials.DeskStrip.Tint);
            lines.Add("Widgets material: " + current.Widgets.Mode + " → " + materials.Widgets.Mode + " / " + materials.Widgets.Tint);
            lines.Add("Widget host: " + current.WidgetTheme + " → " + materials.WidgetTheme + " / tint " + materials.WidgetTintPercent + "% " + materials.WidgetTintColor);
        }
        lines.Add("Preview only — no system settings have changed.");
        return string.Join(Environment.NewLine, lines);
    }

    public static void Apply(string name) => ApplyReviewed(Read(name));

    internal static void ApplyReviewed(Preset target)
    {
        if (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) throw new InvalidOperationException("Windows compatibility review required.");
        var before = Capture("Rollback");
        // Validate the entire preset before touching any Windows or Opsis settings.
        Validate(target);
        if (Equivalent(before, target)) return; // No writes for an unchanged profile.
        OpsisRecoveryHub.Snapshot("Before appearance preset: " + target.Name);
        try
        {
            ApplyCore(target);
            if (!Equivalent(Capture("Readback"), target)) throw new InvalidOperationException("Appearance readback differs from requested preset.");
        }
        catch (Exception failure)
        {
            try
            {
                ApplyCore(before);
                if (!Equivalent(Capture("Readback"), before)) throw new InvalidOperationException("Appearance rollback readback differs.");
            }
            catch (Exception rollbackError)
            {
                throw new AggregateException("Appearance preset failed; rollback not verified. Use Recovery Hub and Explorer/Taskbar Restore.", failure, rollbackError);
            }
            throw;
        }
    }

    /// <summary>Side-effect-free value comparison; preset names are metadata only.</summary>
    public static bool Equivalent(Preset a, Preset b) =>
        a.HideFileExt == b.HideFileExt && a.Hidden == b.Hidden &&
        a.CompactMode == b.CompactMode && a.ExplorerLaunchTo == b.ExplorerLaunchTo &&
        (!TaskbarViewProfiles.IsWindows11 ||
            (a.TaskbarAlignment == b.TaskbarAlignment && a.TaskbarWidgets == b.TaskbarWidgets &&
             a.TaskbarTaskView == b.TaskbarTaskView && a.TaskbarSearch == b.TaskbarSearch)) &&
        (b.ExplorerStatusBar == null || a.ExplorerStatusBar == b.ExplorerStatusBar) &&
        (b.ExplorerSyncNotifications == null || a.ExplorerSyncNotifications == b.ExplorerSyncNotifications) &&
        (b.ExplorerPreviewHandlers == null || a.ExplorerPreviewHandlers == b.ExplorerPreviewHandlers) &&
        (!TaskbarViewProfiles.IsWindows11 || ((b.TaskbarCombine == null || a.TaskbarCombine == b.TaskbarCombine) &&
        (b.SecondaryTaskbarCombine == null || a.SecondaryTaskbarCombine == b.SecondaryTaskbarCombine))) &&
        (b.OpsisTaskbar == null || OpsisTaskbarDesigner.Equivalent(a.OpsisTaskbar, b.OpsisTaskbar)) &&
        (b.OpsisStartButtonStyle == null || a.OpsisStartButtonStyle == b.OpsisStartButtonStyle) &&
        a.HotCornersEnabled == b.HotCornersEnabled && a.TopLeft == b.TopLeft &&
        a.TopRight == b.TopRight && a.BottomLeft == b.BottomLeft &&
        a.BottomRight == b.BottomRight && a.DwellMs == b.DwellMs &&
        a.EdgePixels == b.EdgePixels && a.PauseOnFullscreen == b.PauseOnFullscreen &&
        (b.Materials == null || a.Materials == b.Materials);

    private static void ApplyCore(Preset p)
    {
        // Only changed options are written; no needless SSD or registry activity.
        var explorer = new Dictionary<string,int>
        {
            ["HideFileExt"]=p.HideFileExt, ["Hidden"]=p.Hidden, ["UseCompactMode"]=p.CompactMode, ["LaunchTo"]=p.ExplorerLaunchTo
        };
        if (p.ExplorerStatusBar is int status) explorer["ShowStatusBar"]=status;
        if (p.ExplorerSyncNotifications is int sync) explorer["ShowSyncProviderNotifications"]=sync;
        if (p.ExplorerPreviewHandlers is int handlers) explorer["ShowPreviewHandlers"]=handlers;
        ExplorerViewProfiles.ApplyOptions(explorer);
        if (TaskbarViewProfiles.IsWindows11)
        {
            var taskbar = new Dictionary<string,int>
            {
                ["TaskbarAl"]=p.TaskbarAlignment, ["TaskbarDa"]=p.TaskbarWidgets, ["ShowTaskViewButton"]=p.TaskbarTaskView,
                ["SearchboxTaskbarMode"]=p.TaskbarSearch
            };
            if (p.TaskbarCombine is int combine) taskbar["TaskbarGlomLevel"]=combine;
            if (p.SecondaryTaskbarCombine is int secondary) taskbar["MMTaskbarGlomLevel"]=secondary;
            TaskbarViewProfiles.ApplyOptions(taskbar);
        }
        if (p.OpsisTaskbar != null)
            OpsisTaskbarDesigner.Save(p.OpsisTaskbar);
        if (p.OpsisStartButtonStyle != null)
            StartStudioPreferences.SetStartButton(p.OpsisStartButtonStyle);
        MotionDesk.Widgets.ReplacementTaskbar.RefreshSettings();
        var s = AppSettings.Load();
        bool changed = s.HotCornersEnabled != p.HotCornersEnabled ||
            s.HotCornerTopLeft != p.TopLeft || s.HotCornerTopRight != p.TopRight ||
            s.HotCornerBottomLeft != p.BottomLeft || s.HotCornerBottomRight != p.BottomRight ||
            s.HotCornerDwellMilliseconds != p.DwellMs ||
            s.HotCornerEdgePixels != p.EdgePixels ||
            s.HotCornersPauseOnFullscreen != p.PauseOnFullscreen ||
            (p.Materials != null && CaptureMaterials(s) != p.Materials);
        if (!changed) return;
        AppSettings.Update(current =>
        {
            current.HotCornersEnabled = p.HotCornersEnabled;
            current.HotCornerTopLeft = p.TopLeft; current.HotCornerTopRight = p.TopRight;
            current.HotCornerBottomLeft = p.BottomLeft; current.HotCornerBottomRight = p.BottomRight;
            current.HotCornerDwellMilliseconds = p.DwellMs;
            current.HotCornerEdgePixels = p.EdgePixels;
            current.HotCornersPauseOnFullscreen = p.PauseOnFullscreen;
            if (p.Materials is { } m)
            {
                current.ContainerMaterial = m.Containers; current.DeskStripMaterial = m.DeskStrip; current.WidgetMaterial = m.Widgets;
                current.WidgetsThemeMode = m.WidgetTheme; current.WidgetsTintPercent = m.WidgetTintPercent; current.WidgetsTintColor = m.WidgetTintColor;
            }
        });
        if (p.Materials != null) MotionDesk.UI.ThemeManager.RaiseRepainted();
    }

    private static bool ValidMaterial(DesktopMaterial? material) => material != null && material == material.Normalized() &&
        new[] { material.TitleFont, material.ItemFont }.All(x => x == null || (x.Length <= 128 && !x.Any(char.IsControl)));

    internal static void Validate(Preset p)
    {
        if (p.Materials is { } m && (!ValidMaterial(m.Containers) || !ValidMaterial(m.DeskStrip) || !ValidMaterial(m.Widgets) ||
            m.WidgetTheme is not ("App" or "Windows" or "Dark" or "Light" or "Transparent") || m.WidgetTintPercent is < 0 or > 100 ||
            m.WidgetTintColor is not ("Black" or "Material" or "Red" or "Green" or "Teal" or "Blue" or "Bismark" or "White" or "Beige" or "Gray" or "Purple" or "Fuchsia" or "Yellow" or "Orange")))
            throw new InvalidDataException("Invalid portable desktop materials.");
        if (p.Schema != 1 || string.IsNullOrWhiteSpace(p.Name)) throw new InvalidDataException("Unsupported preset version.");
        SafeName(p.Name);
        if (p.ExplorerStatusBar is < 0 or > 1 || p.ExplorerSyncNotifications is < 0 or > 1 ||
            p.ExplorerPreviewHandlers is < 0 or > 1 || p.TaskbarCombine is < 0 or > 2 ||
            p.SecondaryTaskbarCombine is < 0 or > 2)
            throw new InvalidDataException("Invalid extended native shell preference.");
        if (p.OpsisTaskbar != null) OpsisTaskbarDesigner.Validate(p.OpsisTaskbar);
        if (p.OpsisStartButtonStyle != null && !MotionDesk.UI.OpsisStartButtonArt.IsValid(p.OpsisStartButtonStyle)) throw new InvalidDataException("Invalid Start button style.");
        if (p.HideFileExt is not (0 or 1) || p.Hidden is not (1 or 2) ||
            p.CompactMode is not (0 or 1) || p.ExplorerLaunchTo is not (1 or 2) ||
            p.TaskbarAlignment is not (0 or 1) || p.TaskbarWidgets is not (0 or 1) ||
            p.TaskbarTaskView is not (0 or 1) || p.TaskbarSearch < 0 || p.TaskbarSearch > 3 ||
            p.DwellMs < 300 || p.DwellMs > 2500 || p.EdgePixels < 2 || p.EdgePixels > 20)
            throw new InvalidDataException("Preset values out of range.");
        static bool ActionOk(string? action) => action is "None" or "OpenOpsis" or "ShowDesktop" or "TaskView";
        if (!ActionOk(p.TopLeft) || !ActionOk(p.TopRight) || !ActionOk(p.BottomLeft) || !ActionOk(p.BottomRight))
            throw new InvalidDataException("Unrecognized Hot Corner action.");
    }
}
