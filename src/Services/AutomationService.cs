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
}

public sealed class AutomationService : IDisposable
{
    internal const int MaximumRules = 200;
    internal static AutomationRule ParseTemplate(byte[] data)
    {
        if (data.Length is <= 0 or > 16384) throw new InvalidDataException("Automation template exceeds quota.");
        using var doc = JsonDocument.Parse(data);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        var allowed = new HashSet<string>(StringComparer.Ordinal) { "Name", "TriggerProcess", "Profile", "Enabled", "PowerCondition", "BatteryBelowPercent" };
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
            rule.TriggerProcess == null || rule.TriggerProcess.Length > 128 ||
            rule.TriggerProcess.Any(c => !char.IsLetterOrDigit(c) && c is not ('.' or '_' or '-' or ' ')) ||
            rule.TriggerProcess is "." or ".." || rule.PowerCondition is not ("Any" or "Battery" or "AC") ||
            rule.BatteryBelowPercent is < 0 or > 100 ||
            (string.IsNullOrWhiteSpace(rule.TriggerProcess) && rule.PowerCondition == "Any" && rule.BatteryBelowPercent == 0))
            throw new InvalidDataException("Invalid automation rule; choose a process or power trigger and a local profile name.");
    }

    internal void ImportDisabled(AutomationRule rule)
    {
        ValidateTemplate(rule);
        if (Rules.Count >= MaximumRules || Rules.Any(x => string.Equals(x.Name,rule.Name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Rule limit reached or rule name already exists.");
        var copy = new AutomationRule { Name=rule.Name, TriggerProcess=rule.TriggerProcess, Profile=rule.Profile,
            PowerCondition=rule.PowerCondition, BatteryBelowPercent=rule.BatteryBelowPercent, Enabled=false };
        OpsisRecoveryHub.Snapshot("Before importing automation template");
        Rules.Add(copy);
        try { Save(); } catch { Rules.Remove(copy); Reconcile(); throw; }
    }

    private static AutomationService? _instance;
    public static AutomationService Instance => _instance ??= new AutomationService();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 10000 };
    private static bool _hostReady;
    private bool _disposed;
    private readonly HashSet<AutomationRule> _wasRunning = new();
    private readonly string _path = Path.Combine(AppPaths.AppDataFolder, "automation.json");
    public event EventHandler<string>? StatusChanged;
    public List<AutomationRule> Rules { get; } = new();

    private AutomationService() { Load(); _timer.Tick += (_, _) => Evaluate(); }

    internal static bool HasTrigger(AutomationRule rule) => rule.Enabled &&
        !string.IsNullOrWhiteSpace(rule.Profile) &&
        (!string.IsNullOrWhiteSpace(rule.TriggerProcess) || rule.PowerCondition is "Battery" or "AC" || rule.BatteryBelowPercent > 0);
    internal static bool MayRun(bool ready, bool demand, bool permitted, bool review, bool hold) =>
        ready && demand && permitted && !review && !hold;
    internal static bool HasEnabledRules => _instance?.Rules.Any(HasTrigger) == true;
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
    internal static void SuspendIfCreated() => _instance?._timer.Stop();
    internal static void StopForHost() { _hostReady = false; _instance?.Dispose(); _instance = null; }
    private bool Admission => !_disposed && MayRun(_hostReady, Rules.Any(HasTrigger),
        RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.ScheduledAutomations),
        WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold);
    private void Reconcile()
    {
        if (_disposed) return;
        _wasRunning.RemoveWhere(rule => !Rules.Contains(rule) || !HasTrigger(rule));
        if (Admission) _timer.Start(); else _timer.Stop();
    }
    public void Load()
    {
        List<AutomationRule> next;
        try
        {
            if (File.Exists(_path))
            {
                if (new FileInfo(_path).Length > 1024 * 1024) throw new InvalidDataException("Profile rules exceed quota.");
                next = JsonSerializer.Deserialize<List<AutomationRule>>(File.ReadAllText(_path)) ?? new();
                if (next.Count > MaximumRules || next.Any(rule => rule == null)) throw new InvalidDataException("Invalid profile rule.");
            }
            else next = new();
        }
        catch (Exception ex) { RotatingLogger.Write("Profile rules load: " + ex.GetType().Name); return; }
        if (next.Count == 0) next.Add(new AutomationRule { Name = "Gaming Mode", TriggerProcess = "steamwebhelper", Profile = "Gaming", Enabled = false });
        // Replace rather than append on repeated Load; preserve the on-disk schema.
        Rules.Clear(); Rules.AddRange(next);
        Reconcile();
    }
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        if (Rules.Count > MaximumRules) throw new InvalidDataException("Automation rule quota reached.");
        var json = JsonSerializer.Serialize(Rules, new JsonSerializerOptions { WriteIndented = true });
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 1024 * 1024) throw new InvalidDataException("Automation rules exceed quota.");
        if (!File.Exists(_path) || File.ReadAllText(_path) != json) AtomicFile.WriteAllText(_path, json);
        Reconcile();
    }

    // Εφαρμόζει το προφίλ ΜΟΝΟ τη στιγμή που ξεκινά η διεργασία (μετάβαση "δεν τρέχει" → "τρέχει"). Πριν,
    // όσο έτρεχε π.χ. ένα παιχνίδι το προφίλ ξαναφορτωνόταν κάθε 30s — κάθε φορά έκλεινε και ξανάνοιγε ΟΛΑ
    // τα widgets/containers (flicker) και έσβηνε τις χειροκίνητες αλλαγές του χρήστη.
    private void Evaluate()
    {
        if (!Admission) { _timer.Stop(); return; }
        _wasRunning.RemoveWhere(rule => !Rules.Contains(rule) || !HasTrigger(rule));
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        AutomationRule? winner = null;
        foreach (var r in Rules.Where(HasTrigger).ToList())
        {
            bool powerMatches = r.PowerCondition switch
            {
                "Battery" => power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline,
                "AC" => power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online,
                _ => true
            };
            if (r.BatteryBelowPercent > 0)
                powerMatches &= power.BatteryLifePercent is >= 0 and <= 1 &&
                    power.BatteryLifePercent * 100 <= Math.Clamp(r.BatteryBelowPercent, 1, 100);
            bool running = powerMatches && (string.IsNullOrWhiteSpace(r.TriggerProcess) ||
                RunningProcessCache.IsRunningByName(Path.GetFileNameWithoutExtension(r.TriggerProcess)));
            if (!running) { _wasRunning.Remove(r); continue; }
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
            }
            catch (Exception ex) { RotatingLogger.Write("Profile automation: " + ex.GetType().Name); }
        }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _timer.Stop(); _timer.Dispose(); _wasRunning.Clear();
    }
}
