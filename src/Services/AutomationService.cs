using System.Diagnostics;
using System.Text.Json;

namespace MotionDesk.Services;

public sealed class AutomationRule
{
    public string Name { get; set; } = "Gaming Mode";
    public string TriggerProcess { get; set; } = string.Empty;
    public string Profile { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public string PowerCondition { get; set; } = "Any"; // Any | Battery | AC
    public int BatteryBelowPercent { get; set; } // 0: no battery threshold
    // 0: any display setup. Omitted when unused so existing rule files keep their bytes.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int MonitorCount { get; set; }
}

public sealed class AutomationService : IDisposable
{
    internal const int MaximumRules = 200;
    internal static AutomationRule ParseTemplate(byte[] data)
    {
        if (data.Length is <= 0 or > 16384) throw new InvalidDataException("Automation template exceeds quota.");
        using var doc = JsonDocument.Parse(data);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        var allowed = new HashSet<string>(StringComparer.Ordinal) { "Name", "TriggerProcess", "Profile", "Enabled", "PowerCondition", "BatteryBelowPercent", "MonitorCount" };
        if (doc.RootElement.EnumerateObject().Any(x => !allowed.Contains(x.Name)))
            throw new InvalidDataException("Unsupported automation template field.");
        var rule = doc.RootElement.Deserialize<AutomationRule>() ?? throw new InvalidDataException("Invalid automation template.");
        ValidateTemplate(rule);
        rule.Enabled = false;
        return rule;
    }

    internal static void ValidateTemplate(AutomationRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Name) || rule.Name.Length > 80 || rule.Name.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(rule.Profile) || rule.Profile.Length > 60 || rule.Profile != rule.Profile.Trim() ||
            rule.Profile.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '_' or '-')) ||
            NormalizeProcessTrigger(rule.TriggerProcess) == null ||
            rule.TriggerProcess.Any(c => !char.IsLetterOrDigit(c) && c is not ('.' or '_' or '-' or ' ')) ||
            rule.PowerCondition is not ("Any" or "Battery" or "AC") ||
            rule.BatteryBelowPercent is < 0 or > 100 || rule.MonitorCount is < 0 or > 16 ||
            (string.IsNullOrWhiteSpace(rule.TriggerProcess) && rule.PowerCondition == "Any" && rule.BatteryBelowPercent == 0 &&
                rule.MonitorCount == 0))
            throw new InvalidDataException("Invalid automation rule; choose a process or power trigger and a local profile name.");
    }

    internal void ImportDisabled(AutomationRule rule)
    {
        ValidateTemplate(rule);
        if (Rules.Count >= MaximumRules || Rules.Any(x => string.Equals(x.Name,rule.Name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Rule limit reached or rule name already exists.");
        var copy = new AutomationRule { Name=rule.Name, TriggerProcess=rule.TriggerProcess, Profile=rule.Profile,
            PowerCondition=rule.PowerCondition, BatteryBelowPercent=rule.BatteryBelowPercent,
            MonitorCount=rule.MonitorCount, Enabled=false };
        OpsisRecoveryHub.Snapshot("Before importing automation template");
        Rules.Add(copy);
        try { Save(); } catch { Rules.Remove(copy); Reconcile(); throw; }
    }

    private static AutomationService? _instance;
    public static AutomationService Instance => _instance ??= new AutomationService();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 10000 };
    private static bool _hostReady;
    private bool _disposed, _evaluating, _configurationValid;
    private const int MaxRulesBytes = 1024 * 1024;
    // Editor objects are mutable. Only a successfully persisted snapshot
    // may participate in timer admission or trigger evaluation.
    private readonly List<AutomationRule> _committed = new();
    private readonly HashSet<AutomationRule> _wasRunning = new();
    private readonly string _path = Path.Combine(AppPaths.AppDataFolder, "automation.json");
    public event EventHandler<string>? StatusChanged;
    public List<AutomationRule> Rules { get; } = new();

    private AutomationService() { Load(); _timer.Tick += (_, _) => Evaluate(); }

    // Legacy profiles may have Unicode and spaces, but a scheduled action
    // must not silently sanitize a malformed name into a different profile.
    internal static bool IsExactProfileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name == name.Trim() && name is not ("." or "..") &&
        !name.EndsWith('.') && !name.Contains('/') && OpsisEcosystemGallery.SafeRelative(name + ".json");

    // Process.ProcessName omits the executable suffix, not every dotted
    // suffix. Never turn a path, whitespace-only value or ".exe" into a
    // different (or power-only) trigger.
    internal static string? NormalizeProcessTrigger(string? name)
    {
        if (name == null || name.Length > 128 || name != name.Trim() ||
            name.Any(c => char.IsControl(c) || Path.GetInvalidFileNameChars().Contains(c))) return null;
        if (name.Length == 0) return "";
        string normalized = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        return normalized.Length == 0 || normalized.EndsWith('.') || normalized.EndsWith(' ') ? null : normalized;
    }

    internal static bool HasTrigger(AutomationRule rule) => rule.Enabled &&
        rule.PowerCondition is ("Any" or "Battery" or "AC") && rule.BatteryBelowPercent is >= 0 and <= 100 &&
        rule.MonitorCount is >= 0 and <= 16 &&
        NormalizeProcessTrigger(rule.TriggerProcess) is string process && IsExactProfileName(rule.Profile) &&
        (process.Length > 0 || rule.PowerCondition is "Battery" or "AC" || rule.BatteryBelowPercent > 0 || rule.MonitorCount > 0);

    internal sealed record RuleContext(bool OnBattery, bool OnAc, float BatteryFraction, int Monitors,
        IReadOnlySet<string>? Processes);
    internal enum RuleState { Disabled, Incomplete, PowerMismatch, BatteryMismatch, MonitorMismatch, ProcessUnknown, ProcessNotRunning, Matches }
    internal sealed record RuleExplanation(AutomationRule Rule, RuleState State, bool Wins);

    internal static RuleContext CurrentContext(IReadOnlySet<string>? processes)
    {
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        return new RuleContext(power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline,
            power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online, power.BatteryLifePercent,
            System.Windows.Forms.Screen.AllScreens.Length, processes);
    }

    // The single condition check used by both the timer and the preview.
    internal static RuleState Match(AutomationRule rule, RuleContext context)
    {
        if (!rule.Enabled) return RuleState.Disabled;
        if (!HasTrigger(rule)) return RuleState.Incomplete;
        if ((rule.PowerCondition == "Battery" && !context.OnBattery) || (rule.PowerCondition == "AC" && !context.OnAc))
            return RuleState.PowerMismatch;
        if (rule.BatteryBelowPercent > 0 && !(context.BatteryFraction is >= 0 and <= 1 &&
            context.BatteryFraction * 100 <= rule.BatteryBelowPercent))
            return RuleState.BatteryMismatch;
        if (rule.MonitorCount > 0 && context.Monitors != rule.MonitorCount) return RuleState.MonitorMismatch;
        string process = NormalizeProcessTrigger(rule.TriggerProcess)!;
        if (process.Length == 0) return RuleState.Matches;
        if (context.Processes == null) return RuleState.ProcessUnknown;
        return context.Processes.Contains(process) ? RuleState.Matches : RuleState.ProcessNotRunning;
    }

    /// <summary>Dry run: why each rule would or would not apply now. Loads and changes nothing.</summary>
    internal static IReadOnlyList<RuleExplanation> Explain(IEnumerable<AutomationRule> rules, RuleContext context)
    {
        bool taken = false;
        return rules.Select(rule =>
        {
            var state = Match(rule, context);
            bool wins = state == RuleState.Matches && !taken;
            taken |= wins;
            return new RuleExplanation(rule, state, wins);
        }).ToArray();
    }
    internal static bool MayRun(bool ready, bool demand, bool permitted, bool review, bool hold) =>
        ready && demand && permitted && !review && !hold;
    internal static bool HasEnabledRules => _instance is { _configurationValid: true } service && service._committed.Any(HasTrigger);
    internal static void StartForHost()
    {
        _hostReady = true;
        ReconcileIfCreated();
    }
    internal static void ReconcileIfCreated()
    {
        // Preserve the saved rules without loading them or allocating the timer
        // in a reduced session. A later permitted session transition uses the
        // same owner and loads the rules on demand.
        if (_instance == null && MayRun(_hostReady, true,
            RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ScheduledAutomations),
            WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold))
            _ = Instance;
        _instance?.Reconcile();
    }
    internal static bool TimerActiveIfCreated => _instance?._timer.Enabled == true;
    internal static void SuspendIfCreated() => _instance?._timer.Stop();
    internal static void StopForHost() { _hostReady = false; _instance?.Dispose(); _instance = null; }
    private bool Admission => !_disposed && _configurationValid && MayRun(_hostReady, _committed.Any(HasTrigger),
        RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ScheduledAutomations),
        WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold);
    private void Reconcile()
    {
        if (_disposed) return;
        _wasRunning.RemoveWhere(rule => !_committed.Contains(rule) || !HasTrigger(rule));
        if (Admission) _timer.Start(); else _timer.Stop();
    }
    // Bounded reader for the existing legacy profile-rules schema.
    internal static List<AutomationRule> ParseRules(byte[] bytes)
    {
        if (bytes.Length is <= 0 or > MaxRulesBytes) throw new InvalidDataException("Profile rules exceed quota.");
        // Accept an existing UTF-8 BOM, as File.ReadAllText did.
        ReadOnlyMemory<byte> json = bytes;
        if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
            json = json.Slice(3);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() > MaximumRules)
            throw new InvalidDataException("Invalid profile rules.");
        foreach (var item in doc.RootElement.EnumerateArray())
            PluginCapabilityManifest.RequireUniqueFields(item);
        var next = doc.RootElement.Deserialize<List<AutomationRule>>() ?? throw new InvalidDataException("Invalid profile rules.");
        ValidateSavedRules(next);
        return next;
    }

    private static void ValidateSavedRules(List<AutomationRule> rules)
    {
        if (rules.Count > MaximumRules || rules.Any(rule => rule == null))
            throw new InvalidDataException("Invalid profile rule.");
        // Disabled drafts retain their legacy incomplete values. Enabled rules
        // must never interpret malformed power fields as an unrestricted trigger.
        foreach (var rule in rules.Where(r => r.Enabled))
            if (!HasTrigger(rule))
                throw new InvalidDataException("Invalid enabled profile rule.");
    }

    // Retain the identity of unchanged committed rules so a successful
    // no-op save or reorder cannot re-fire a rising edge. Match each prior
    // object once, and clone changed/new rows rather than sharing UI objects.
    internal static List<AutomationRule> SnapshotRules(IEnumerable<AutomationRule> edited,
        IEnumerable<AutomationRule> previous)
    {
        var unused = previous.ToList();
        var result = new List<AutomationRule>();
        foreach (var row in edited)
        {
            int index = unused.FindIndex(old => old.Name == row.Name && old.TriggerProcess == row.TriggerProcess &&
                old.Profile == row.Profile && old.Enabled == row.Enabled && old.PowerCondition == row.PowerCondition &&
                old.BatteryBelowPercent == row.BatteryBelowPercent && old.MonitorCount == row.MonitorCount);
            if (index >= 0)
            {
                result.Add(unused[index]);
                unused.RemoveAt(index);
            }
            else result.Add(new AutomationRule { Name = row.Name, TriggerProcess = row.TriggerProcess,
                Profile = row.Profile, Enabled = row.Enabled, PowerCondition = row.PowerCondition,
                BatteryBelowPercent = row.BatteryBelowPercent, MonitorCount = row.MonitorCount });
        }
        return result;
    }

    private void CommitRules(IEnumerable<AutomationRule> rows)
    {
        var next = SnapshotRules(rows, _committed);
        _committed.Clear();
        _committed.AddRange(next);
    }

    private static byte[] ReadRulesBytes(string path)
    {
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if (stream.Length > MaxRulesBytes) throw new InvalidDataException("Profile rules exceed quota.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Profile rules changed during read.");
        return bytes;
    }

    public void Load()
    {
        List<AutomationRule> next;
        try
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(_path);
            next = File.Exists(_path) ? ParseRules(ReadRulesBytes(_path)) : new();
        }
        catch (Exception ex)
        {
            // Keep the last editable in-memory rules and disk bytes, but suspend
            // execution until a valid load or explicit successful save.
            _configurationValid = false;
            _timer.Stop();
            RotatingLogger.Write("Profile rules load: " + ex.GetType().Name);
            return;
        }
        if (next.Count == 0) next.Add(new AutomationRule { Name = "Gaming Mode", TriggerProcess = "steamwebhelper", Profile = "Gaming", Enabled = false });
        Rules.Clear(); Rules.AddRange(next);
        CommitRules(next);
        _configurationValid = true;
        Reconcile();
    }

    public void Save()
    {
        // The editor holds mutable rule objects. A failed save must not leave
        // edited, uncommitted actions admitted by the old valid-state flag.
        _configurationValid = false;
        _timer.Stop();
        ValidateSavedRules(Rules);
        var json = JsonSerializer.Serialize(Rules, new JsonSerializerOptions { WriteIndented = true });
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        if (bytes.Length > MaxRulesBytes) throw new InvalidDataException("Automation rules exceed quota.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(_path);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(_path + ".bak");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Do not read an unbounded old file or overwrite it implicitly on load.
        if (!File.Exists(_path) || !ReadRulesBytes(_path).AsSpan().SequenceEqual(bytes))
            AtomicFile.WriteAllText(_path, json);
        // Parse the exact bytes that passed validation and were committed;
        // never admit a later mutation of a row held by an editor.
        if (!ReadRulesBytes(_path).AsSpan().SequenceEqual(bytes))
            throw new IOException("Automation rule readback differs.");
        CommitRules(ParseRules(bytes));
        _configurationValid = true;
        Reconcile();
    }

    // Εφαρμόζει το προφίλ ΜΟΝΟ τη στιγμή που ξεκινά η διεργασία (μετάβαση "δεν τρέχει" → "τρέχει"). Πριν,
    // όσο έτρεχε π.χ. ένα παιχνίδι το προφίλ ξαναφορτωνόταν κάθε 30s — κάθε φορά έκλεινε και ξανάνοιγε ΟΛΑ
    // τα widgets/containers (flicker) και έσβηνε τις χειροκίνητες αλλαγές του χρήστη.
    private void Evaluate()
    {
        if (_evaluating) return;
        if (!Admission) { _timer.Stop(); return; }
        _evaluating = true;
        try { EvaluateCore(); }
        finally { _evaluating = false; }
    }

    private void EvaluateCore()
    {
        _wasRunning.RemoveWhere(rule => !_committed.Contains(rule) || !HasTrigger(rule));
        var active = _committed.Where(HasTrigger).ToList();
        IReadOnlySet<string>? processNames = null;
        if (active.Any(r => r.TriggerProcess.Length != 0))
        {
            // An unavailable snapshot is not a process-exit event. Preserve
            // rising-edge latches and the saved rule order until a valid sample.
            if (!RunningProcessCache.TryReadNames(out var names)) return;
            processNames = names;
        }
        var context = CurrentContext(processNames);
        AutomationRule? winner = null;
        foreach (var r in active)
        {
            if (Match(r, context) != RuleState.Matches) { _wasRunning.Remove(r); continue; }
            if (!_wasRunning.Add(r)) continue;
            // One workspace owner per polling cycle: first newly matching
            // rule in the saved list wins, rather than reloading several profiles.
            winner ??= r;
        }
        if (winner != null && Admission)
        {
            try
            {
                if (WorkspaceProfileService.Load(winner.Profile))
                    StatusChanged?.Invoke(this, $"Automation: loaded {winner.Profile}");
                else
                {
                    RotatingLogger.Write("Profile automation: workspace load failed.");
                    StatusChanged?.Invoke(this, $"Automation: failed to load {winner.Profile}");
                }
            }
            catch (Exception ex) { RotatingLogger.Write("Profile automation: " + ex.GetType().Name); }
        }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _timer.Stop(); _timer.Dispose(); _wasRunning.Clear(); _committed.Clear();
    }
}
