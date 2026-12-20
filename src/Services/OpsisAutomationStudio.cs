using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MotionDesk.Widgets;

namespace MotionDesk.Services;

/// <summary>
/// Safe data-only automation engine. No arbitrary processes, command execution,
/// downloadable scripts or privilege escalation. Works independently of plugins.
/// </summary>
public static class OpsisAutomationStudio
{
    public sealed class Rule
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public bool Enabled { get; set; }
        // Startup | DailyAt | WeekdayAt | WeekendAt
        public string Trigger { get; set; } = "DailyAt";
        public int Hour { get; set; } = 9;
        public int Minute { get; set; }
        // Monday bit 0 through Sunday bit 6. Only used for SelectedDaysAt.
        public int DaysMask { get; set; } = 127;
        // DailyAt: all days; WeekdayAt: Monday–Friday; WeekendAt: Saturday–Sunday
        // Scene | AppearancePreset | ThemeMode | HotCorners
        public string Action { get; set; } = "Scene";
        public string Target { get; set; } = "";
    }
    public sealed class Configuration
    {
        public int Schema { get; set; } = 1;
        public List<Rule> Rules { get; set; } = new();
    }

    private static readonly object Gate = new();
    private const int MaxConfigBytes = 128 * 1024;
    private static bool _executing;
    private static string? _lastReadFailure;
    private static readonly Dictionary<string, DateOnly> FiredDates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> FiredStartup = new(StringComparer.OrdinalIgnoreCase);
    private static string ConfigPath => Path.Combine(AppPaths.AppDataFolder, "automations.json");
    private static readonly HashSet<string> Triggers = new(StringComparer.Ordinal) { "Startup","DailyAt","WeekdayAt","WeekendAt","SelectedDaysAt" };
    private static readonly HashSet<string> Actions = new(StringComparer.Ordinal) { "Scene","AppearancePreset","ThemeMode","HotCorners","WorkspaceProfile" };

    public static Configuration Read()
    {
        lock (Gate)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            // Scheduled mutations must never revive old enabled rules from a
            // generic settings backup when the current configuration is damaged.
            try { return ReadBoundedConfiguration(ConfigPath); }
            catch (FileNotFoundException) { return new Configuration(); }
            catch (DirectoryNotFoundException) { return new Configuration(); }
        }
    }

    private static Configuration ParseConfiguration(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxConfigBytes)
            throw new InvalidDataException("Automation file exceeds quota.");
        using var document = JsonDocument.Parse(json);
        PluginCapabilityManifest.RequireUniqueFields(document.RootElement);
        foreach (var field in document.RootElement.EnumerateObject())
            if (field.Name.Equals("Rules", StringComparison.OrdinalIgnoreCase) && field.Value.ValueKind == JsonValueKind.Array)
                foreach (var rule in field.Value.EnumerateArray())
                    PluginCapabilityManifest.RequireUniqueFields(rule);
        var conf = document.RootElement.Deserialize<Configuration>() ?? throw new InvalidDataException("Invalid automation settings.");
        Validate(conf);
        return conf;
    }

    private static void RequirePortablePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a local automation JSON file.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
    }

    public static Configuration ReadPortable(string path)
    {
        RequirePortablePath(path);
        return ReadBoundedConfiguration(path);
    }

    private static Configuration ReadBoundedConfiguration(string path)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        var data = new byte[MaxConfigBytes + 1];
        int count = stream.ReadAtLeast(data, data.Length, false);
        if (count is <= 0 or > MaxConfigBytes) throw new InvalidDataException("Invalid automation file size.");
        int start=count>=3 && data[0]==0xef && data[1]==0xbb && data[2]==0xbf ? 3 : 0;
        try { return ParseConfiguration(new System.Text.UTF8Encoding(false,true).GetString(data,start,count-start)); }
        catch (System.Text.DecoderFallbackException ex) { throw new InvalidDataException("Invalid automation UTF-8.",ex); }
    }

    public static void ExportPortable(string destination)
    {
        RequirePortablePath(destination);
        var configuration = Read();
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(output, configuration, new JsonSerializerOptions { WriteIndented = true });
        output.Flush(true);
    }

    /// <summary>Merge reviewed rules as new identities, always disabled. No scheduling or action executes here.</summary>
    public static int ImportDisabled(Configuration reviewed)
    {
        Validate(reviewed);
        lock (Gate)
        {
            var current = Read();
            if (current.Rules.Count + reviewed.Rules.Count > 100)
                throw new InvalidDataException("Import would exceed the 100-rule limit.");
            foreach (var incoming in reviewed.Rules)
                current.Rules.Add(new Rule
                {
                    Name = incoming.Name, Enabled = false, Trigger = incoming.Trigger, Hour = incoming.Hour,
                    Minute = incoming.Minute, DaysMask = incoming.DaysMask, Action = incoming.Action, Target = incoming.Target
                });
            Save(current);
            return reviewed.Rules.Count;
        }
    }

    public static void Validate(Configuration conf)
    {
        if (conf.Schema != 1 || conf.Rules == null || conf.Rules.Count > 100)
            throw new InvalidDataException("Unsupported automations schema or count.");
        if (conf.Rules.Any(r => r == null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.Name) || r.Target == null))
            throw new InvalidDataException("Incomplete automation rule.");
        if (conf.Rules.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != conf.Rules.Count)
            throw new InvalidDataException("Duplicate rule identifiers.");
        foreach (var r in conf.Rules)
        {
            if (r.Id.Length is < 1 or > 64 || r.Id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ||
                r.Name.Length is < 1 or > 100 || r.Name.Any(char.IsControl) || r.Target.Any(char.IsControl) ||
                !Triggers.Contains(r.Trigger) || !Actions.Contains(r.Action) ||
                r.Hour is < 0 or > 23 || r.Minute is < 0 or > 59 ||
                r.Target.Length > 120 || r.DaysMask is < 1 or > 127) throw new InvalidDataException("Unsupported automation rule.");
            if (r.Action == "ThemeMode" && r.Target is not ("Light" or "Dark" or "Follow"))
                throw new InvalidDataException("Invalid theme action.");
            if (r.Action == "HotCorners" && r.Target is not ("On" or "Off"))
                throw new InvalidDataException("Invalid Hot Corners action.");
            if (r.Action == "WorkspaceProfile" && (!AutomationService.IsExactProfileName(r.Target) ||
                r.Target.Equals("Last Session", StringComparison.OrdinalIgnoreCase) || r.Target.StartsWith("__opsis", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Invalid scheduled workspace profile.");
            if (r.Action is "Scene" or "AppearancePreset" && string.IsNullOrWhiteSpace(r.Target))
                throw new InvalidDataException("Missing automation target.");
        }
    }

    public static void Save(Configuration conf)
    {
        lock (Gate)
        {
            Validate(conf);
            var json = JsonSerializer.Serialize(conf, new JsonSerializerOptions { WriteIndented = true });
            if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxConfigBytes)
                throw new InvalidDataException("Automation file exceeds quota.");
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath + ".bak");
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            AtomicFile.WriteAllText(ConfigPath, json);
        }
    }

    /// <summary>Pure scheduler; can be tested without Windows, I/O or side effects.</summary>
    public static IReadOnlyList<Rule> Plan(Configuration conf, DateTime nowLocal, bool startup)
    {
        Validate(conf);
        var weekday = nowLocal.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday;
        return conf.Rules.Where(r => r.Enabled && (
            r.Trigger == "Startup" && startup ||
            r.Trigger == "DailyAt" && !startup && r.Hour == nowLocal.Hour && r.Minute == nowLocal.Minute ||
            r.Trigger == "WeekdayAt" && !startup && weekday && r.Hour == nowLocal.Hour && r.Minute == nowLocal.Minute ||
            r.Trigger == "WeekendAt" && !startup && !weekday && r.Hour == nowLocal.Hour && r.Minute == nowLocal.Minute ||
            r.Trigger == "SelectedDaysAt" && !startup && (r.DaysMask & (1 << (((int)nowLocal.DayOfWeek + 6) % 7))) != 0 &&
                r.Hour == nowLocal.Hour && r.Minute == nowLocal.Minute
        )).ToArray();
    }

    /// <summary>Called only when enabled in Opsis. Each rule runs once per startup/day.</summary>
    public static int ExecuteDue(bool startup)
    {
        if (!RuntimeSessionPolicy.Allows(SessionBackgroundService.ScheduledAutomations,
            AppSettings.Peek().OpsisAutomationsEnabled, SafeModeService.IsSafeMode) ||
            WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold) return 0;
        return ExecuteDueCore(DateTime.Now, startup, Read, ExecuteAction,
            () => RuntimeSessionPolicy.Allows(SessionBackgroundService.ScheduledAutomations,
                AppSettings.Peek().OpsisAutomationsEnabled, SafeModeService.IsSafeMode) &&
                !WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold);
    }

    // Same scheduler for production and deterministic fixtures; callers cannot
    // invoke this internal path through external automation definitions.
    internal static int ExecuteDueCore(DateTime now, bool startup, Func<Configuration> read,
        Action<Rule> execute, Func<bool> admitted)
    {
        if (!admitted()) return 0;
        int count = 0;
        lock (Gate)
        {
            // Theme change notifications can reenter this scheduler on the UI
            // thread. Monitor locks alone do not prevent same-thread reentry.
            if (_executing) return 0;
            _executing = true;
            try
            {
                Configuration conf;
                try { conf = read(); Validate(conf); _lastReadFailure = null; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                {
                    string failure = ex.GetType().Name;
                    if (_lastReadFailure != failure)
                        RotatingLogger.Write("Opsis automation configuration refused: " + failure);
                    _lastReadFailure = failure;
                    return 0;
                }
                var today = DateOnly.FromDateTime(now);
                // Old date entries cannot influence a new day's admission.
                // Keep startup IDs for the session, even if a rule is removed.
                foreach (var key in FiredDates.Where(x => x.Value != today).Select(x => x.Key).ToArray())
                    FiredDates.Remove(key);
                foreach (var rule in Plan(conf, now, startup))
                {
                    if (rule.Trigger == "Startup" ? FiredStartup.Contains(rule.Id)
                        : FiredDates.TryGetValue(rule.Id, out var date) && date == DateOnly.FromDateTime(now)) continue;
                    // A previous action may have changed runtime admission.
                    if (!admitted()) break;
                    try
                    {
                        execute(rule);
                        if (rule.Trigger == "Startup") FiredStartup.Add(rule.Id);
                        else FiredDates[rule.Id] = DateOnly.FromDateTime(now);
                        count++;
                    }
                    catch (Exception e)
                    {
                        RotatingLogger.Write("Opsis automation " + rule.Id + ": " + e.Message);
                    }
                }
            }
            finally { _executing = false; }
        }
        return count;
    }

    // Reuse the live theme owner so scheduled changes update existing windows,
    // not just the saved preference. Do not rebuild an unchanged theme.
    internal static void ApplyThemeAction(string target)
    {
        if (target is not ("Light" or "Dark" or "Follow"))
            throw new InvalidDataException("Invalid theme action.");
        if (AppSettings.Load().ThemeMode == target) return;
        MotionDesk.UI.ThemeManager.SetMode(target);
    }

    private static void ExecuteAction(Rule r)
    {
        switch (r.Action)
        {
            case "Scene": WeatherSceneComposer.Apply(r.Target); return;
            case "AppearancePreset": AppearancePresets.Apply(r.Target); return;
            case "ThemeMode": ApplyThemeAction(r.Target); return;
            case "WorkspaceProfile":
                if (!WorkspaceProfileService.ListProfiles().Contains(r.Target, StringComparer.OrdinalIgnoreCase) ||
                    !WorkspaceProfileService.Load(r.Target))
                    throw new InvalidOperationException("Scheduled workspace profile could not be activated.");
                return;
            case "HotCorners":
                {
                    bool enabled = r.Target == "On";
                    if (AppSettings.Peek().HotCornersEnabled != enabled)
                        AppSettings.Update(settings => settings.HotCornersEnabled = enabled);
                    return;
                }
            default: throw new InvalidOperationException("Unknown automation action.");
        }
    }
}
