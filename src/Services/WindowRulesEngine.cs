using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace MotionDesk.Services;

/// <summary>
/// P3 Window Rules: foreground-only, opt-in, without global hooks, DLL injection
/// or enumerating every application on every tick. Keeps in-memory window positions
/// for user-directed restore and restores on exit.
/// </summary>
public sealed class WindowRulesEngine : IDisposable
{
    public sealed class Rule
    {
        public string Process { get; set; } = "";
        public bool Enabled { get; set; }
        public bool MoveAndResize { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; } = 960;
        public int Height { get; set; } = 640;
        public bool AlwaysOnTop { get; set; }
    }
    private sealed record WindowState(IntPtr Handle, uint ProcessId, uint ThreadId, long ProcessStartTicks, NativeRect Bounds, bool WasTopMost,
        NativeRect AppliedBounds, bool AppliedTopMost, bool Moved, bool ChangedTopMost);
    private const int SwpNoActivate = 0x0010;
    private const int SwpNoSize = 0x0001;
    private const int SwpNoMove = 0x0002;
    private const int SwpNoZOrder = 0x0004;
    private const int GwlExStyle = -20;
    private const long WsExTopMost = 0x00000008;
    private static readonly IntPtr HwndTopMost = new(-1), HwndNotTopMost = new(-2);
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "Opsis","explorer","dwm","winlogon","consent","lsass","taskmgr",
        "sihost","ShellExperienceHost","StartMenuExperienceHost","System","SearchHost",
        "TextInputHost","LockApp","LogonUI","CredentialUIBroker","ApplicationFrameHost",
        "PowerToys.FancyZones","ClassicStartMenu","StartAllBackCfg","TranslucentTB","windhawk"
    };
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    private readonly Dictionary<IntPtr, WindowState> _applied = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1500 };
    private static readonly object Gate = new();
    private static List<Rule>? Cached;
    private const int MaxRulesBytes = 128 * 1024;
    private static string ConfigPath => Path.Combine(AppPaths.AppDataFolder, "window-rules.json");
    public static WindowRulesEngine Instance { get; } = new();

    private WindowRulesEngine() => _timer.Tick += (_, _) => Evaluate();
    internal static bool MayRun(bool saved, bool permitted, bool review, bool hold, bool autoTile) => saved && permitted && !review && !hold && !autoTile;
    private static bool Admission => MayRun(AppSettings.Peek().WindowRulesEnabled,
        RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.WindowRules), WindowsUpdateGuard.RequiresReview, WindowsUpdateGuard.RuntimeHold,
        AutoTileService.AutomaticAllowed);
    public void Start() { if (Admission) _timer.Start(); else Stop(); }
    public void Stop() => _timer.Stop();
    internal void ReconcileSession() { if (Admission) Start(); else Stop(); }

    // One saved-setting transition for the dedicated page and module adapter.
    internal void SetEnabled(bool enabled)
    {
        if (enabled && (SafeModeService.IsSafeMode || WindowsUpdateGuard.RequiresReview || WindowsUpdateGuard.RuntimeHold))
            throw new InvalidOperationException("Windows compatibility review is required.");
        if (enabled && AutoTileService.AutomaticAllowed)
            throw new InvalidOperationException("Suspend AutoTile first: it already owns automatic window placement.");
        AppSettings.Update(settings =>
        {
            if(enabled && settings.AutoTileEnabled)throw new InvalidOperationException("Disable automatic AutoTile first.");
            settings.WindowRulesEnabled=enabled;
        });
        if (enabled) ReconcileSession();
        else { Stop(); Restore(); }
    }

    internal static string NormalizeProcess(string name) =>
        name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private static void Validate(Rule? rule)
    {
        if (rule == null || string.IsNullOrWhiteSpace(rule.Process) || rule.Process.Length > 60 ||
            rule.Process.Any(x => !char.IsAsciiLetterOrDigit(x) && x is not ('-' or '_' or '.')) ||
            string.IsNullOrWhiteSpace(NormalizeProcess(rule.Process)) || Protected.Contains(NormalizeProcess(rule.Process)) ||
            rule.Width is < 300 or > 10000 || rule.Height is < 240 or > 10000 ||
            rule.X is < -20000 or > 20000 || rule.Y is < -20000 or > 20000)
            throw new InvalidDataException("Unsupported window target or geometry.");
    }
    public static IReadOnlyList<Rule> Read()
    {
        lock (Gate)
        {
            if (Cached != null) return Cached.Select(Copy).ToArray();
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            if (!File.Exists(ConfigPath)) { Cached = new List<Rule>(); return Array.Empty<Rule>(); }
            using var stream = new FileStream(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            if (stream.Length is <= 0 or > MaxRulesBytes) throw new InvalidDataException("Window rules exceed size limit.");
            var bytes = new byte[MaxRulesBytes + 1];
            int count = stream.ReadAtLeast(bytes, bytes.Length, false);
            if (count > MaxRulesBytes) throw new InvalidDataException("Window rules exceed size limit.");
            var rules = ParseRules(bytes.AsSpan(0, count).ToArray());
            Cached = rules;
            return rules.Select(Copy).ToArray();
        }
    }
    internal static List<Rule> ParseRules(byte[] bytes)
    {
        if (bytes.Length is <= 0 or > MaxRulesBytes)
            throw new InvalidDataException("Window rules exceed size limit.");
        using var buffer = new MemoryStream(bytes, writable: false);
        using var reader = new StreamReader(buffer, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        using var doc = JsonDocument.Parse(reader.ReadToEnd());
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() > 100)
            throw new InvalidDataException("Invalid Window Rules file.");
        foreach (var item in doc.RootElement.EnumerateArray())
            PluginCapabilityManifest.RequireUniqueFields(item);
        var rules = doc.RootElement.Deserialize<List<Rule>>() ?? throw new InvalidDataException("Invalid Window Rules file.");
        foreach (var rule in rules) Validate(rule);
        if (rules.GroupBy(x => NormalizeProcess(x.Process), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new InvalidDataException("Duplicate Window Rules.");
        return rules;
    }

    internal static Rule Copy(Rule r) => new()
    {
        Process = r.Process, Enabled = r.Enabled, MoveAndResize = r.MoveAndResize,
        X = r.X, Y = r.Y, Width = r.Width, Height = r.Height, AlwaysOnTop = r.AlwaysOnTop
    };

    internal sealed record RuleReview(string Token,IReadOnlyList<Rule> Rules);
    internal static string ReviewToken(IEnumerable<Rule> rules) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rules)));
    internal static RuleReview ReadReview()
    {
        lock(Gate)
        {
            // Explicit editor read: do not rely on the runtime's cached rule list.
            Cached=null;
            var rules=Read();
            return new(ReviewToken(rules),rules);
        }
    }
    internal static List<Rule> ValidateDraft(IReadOnlyList<Rule> rules) =>
        ParseRules(JsonSerializer.SerializeToUtf8Bytes(rules));

    internal static void SaveReviewed(RuleReview expected,IReadOnlyList<Rule> requested)
    {
        var next=ValidateDraft(requested);
        lock(Gate)
        {
            var current=ReadReview();
            if(!StringComparer.Ordinal.Equals(current.Token,expected.Token))
                throw new InvalidOperationException("Window rules changed; reload and review again.");
            if(StringComparer.Ordinal.Equals(current.Token,ReviewToken(next)))return;
            Save(next);
            // Restore only the fields this existing engine still owns. Invalid
            // or stale edits never reach either persistence or restoration.
            Instance.Restore();
        }
    }

    public static void Save(IReadOnlyList<Rule> rules)
    {
        if (rules.Count > 100) throw new InvalidDataException("Too many window rules.");
        foreach (var rule in rules) Validate(rule);
        if (rules.GroupBy(x => NormalizeProcess(x.Process), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new InvalidDataException("Duplicate window rules.");
        lock (Gate)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath);
            MotionDesk.Containers.NativeMigration.RejectReparsePath(ConfigPath + ".bak");
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            var json = JsonSerializer.Serialize(rules, new JsonSerializerOptions { WriteIndented = true });
            if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxRulesBytes ||
                (File.Exists(ConfigPath) && new FileInfo(ConfigPath).Length > MaxRulesBytes))
                throw new InvalidDataException("Window rules exceed size limit; preserve existing file for review.");
            if (Cached == null || JsonSerializer.Serialize(Cached) != JsonSerializer.Serialize(rules) || !File.Exists(ConfigPath))
                AtomicFile.WriteAllText(ConfigPath, json);
            Cached = rules.Select(Copy).ToList();
        }
        Instance.ReconcileSession();
    }

    // Inspired by the per-monitor work-area fitting used by FancyZones,
    // reusing the existing Opsis geometry helper rather than importing a
    // second window manager. Never teleport a rule for a missing monitor
    // to the primary display; wait until its saved origin is available.
    internal static Rectangle FitRulePlacement(Rectangle requested,
        IReadOnlyList<(Rectangle Bounds, Rectangle Work)> displays)
    {
        if (requested.Width < 300 || requested.Height < 240) return Rectangle.Empty;
        var matches = displays.Where(d => d.Bounds.Contains(requested.Location)).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Work.Width < 300 || matches[0].Work.Height < 240)
            return Rectangle.Empty;
        return DockWindowRestorer.FitPlacement(requested, matches[0].Work);
    }

    internal static bool CanRestoreGeometry(Rectangle original, IReadOnlyList<Rectangle> displayBounds) =>
        original.Width > 0 && original.Height > 0 && displayBounds.Any(d =>
        {
            var visible = Rectangle.Intersect(original, d);
            return visible.Width >= Math.Min(120, original.Width) &&
                visible.Height >= Math.Min(90, original.Height);
        });

    private void Evaluate()
    {
        if (!Admission) { Stop(); return; }
        // Retire closed/reused handles to bound the journal over long sessions.
        foreach (var state in _applied.Values.ToArray())
            if (!IsWindow(state.Handle) || GetWindowThreadProcessId(state.Handle, out var owner) != state.ThreadId || owner != state.ProcessId)
                _applied.Remove(state.Handle);
        if (_applied.Count >= 1024) return; // retain existing restoration records rather than losing them
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd)) return;
            uint thread = GetWindowThreadProcessId(hwnd, out var pid);
            if (thread == 0 || pid == 0 || pid == (uint)Environment.ProcessId) return;
            // A recorded placement is not reapplied each timer tick; avoid
            // opening the process and copying the rule list for that path.
            if (_applied.ContainsKey(hwnd)) return;
            var rules = Read();
            if (!rules.Any(x => x.Enabled && (x.MoveAndResize || x.AlwaysOnTop))) return;
            using var process = Process.GetProcessById((int)pid);
            string processName = process.ProcessName;
            if (Protected.Contains(processName)) return;
            var rule = rules.FirstOrDefault(x => x.Enabled &&
                string.Equals(NormalizeProcess(x.Process), processName, StringComparison.OrdinalIgnoreCase));
            if (rule == null || (!rule.MoveAndResize && !rule.AlwaysOnTop)) return;
            long started = process.StartTime.ToUniversalTime().Ticks;
            if (!GetWindowRect(hwnd, out var rect)) return;
            // Do not manipulate modal/owned windows or uncaptioned popups.
            if (GetWindow(hwnd, 4) != IntPtr.Zero) return; // GW_OWNER
            long style = GetWindowLongPtr(hwnd, -16).ToInt64();
            long extended = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
            if ((style & 0x40000000L) != 0 || (style & 0x00C00000L) == 0 ||
                (extended & (0x80L | 0x1L | 0x08000000L)) != 0) return;
            if (rule.MoveAndResize && (style & 0x00040000L) == 0) return;
            var placement = new Rectangle(rule.X, rule.Y, rule.Width, rule.Height);
            if (rule.MoveAndResize)
            {
                var displays = Screen.AllScreens.Select(s => (s.Bounds, s.WorkingArea)).ToArray();
                placement = FitRulePlacement(placement, displays);
                if (placement.IsEmpty) return;
            }
            var originalTopMost = (GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExTopMost) != 0;
            var flags = SwpNoActivate | (rule.MoveAndResize ? 0 : (SwpNoMove | SwpNoSize)) |
                (rule.AlwaysOnTop ? 0 : SwpNoZOrder);
            if (!MatchesOwner(hwnd, pid, thread, started)) return;
            if (!SetWindowPos(hwnd, rule.AlwaysOnTop ? HwndTopMost : IntPtr.Zero,
                placement.X, placement.Y, placement.Width, placement.Height, flags)) return;
            if (!MatchesOwner(hwnd, pid, thread, started)) return;
            if (!GetWindowRect(hwnd, out var appliedRect)) appliedRect = rect;
            bool appliedTopMost = (GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExTopMost) != 0;
            _applied[hwnd] = new WindowState(hwnd, pid, thread, started, rect, originalTopMost, appliedRect, appliedTopMost,
                rule.MoveAndResize && !SameBounds(rect, appliedRect), rule.AlwaysOnTop && originalTopMost != appliedTopMost);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException)
        {
            // Invalid configuration must not be reinterpreted as a rule or
            // escape the UI timer. Explicitly reconcile after correcting it.
            Stop();
            RotatingLogger.Write("Window rules suspended: " + e.GetType().Name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        { RotatingLogger.Write("Window rule skipped: " + e.Message); }
    }

    private static bool SameBounds(NativeRect a, NativeRect b) =>
        a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
    internal static bool RestoreOwnedField(bool changed, bool stillApplied) => changed && stillApplied;
    internal static bool SameProcessInstance(long expected, long observed) => expected > 0 && expected == observed;

    private static bool MatchesOwner(IntPtr hwnd, uint pid, uint thread, long startTicks)
    {
        if (!IsWindow(hwnd) || GetWindowThreadProcessId(hwnd, out var currentPid) != thread || currentPid != pid) return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return SameProcessInstance(startTicks, process.StartTime.ToUniversalTime().Ticks) &&
                GetWindowThreadProcessId(hwnd, out currentPid) == thread && currentPid == pid;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return false; }
    }

    public void Restore()
    {
        foreach (var state in _applied.Values.ToArray())
        {
            try
            {
                if (!MatchesOwner(state.Handle, state.ProcessId, state.ThreadId, state.ProcessStartTicks)) continue;
                var b = state.Bounds;
                var original = Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom);
                bool geometry = RestoreOwnedField(state.Moved, !IsZoomed(state.Handle) && !IsIconic(state.Handle) &&
                    GetWindowRect(state.Handle, out var current) && SameBounds(current,state.AppliedBounds) &&
                    CanRestoreGeometry(original, Screen.AllScreens.Select(s => s.Bounds).ToArray()));
                bool topMost = RestoreOwnedField(state.ChangedTopMost,
                    ((GetWindowLongPtr(state.Handle,GwlExStyle).ToInt64() & WsExTopMost) != 0) == state.AppliedTopMost);
                if (!geometry && !topMost) continue;
                int flags = SwpNoActivate | (geometry ? 0 : SwpNoMove | SwpNoSize) | (topMost ? 0 : SwpNoZOrder);
                if (!MatchesOwner(state.Handle, state.ProcessId, state.ThreadId, state.ProcessStartTicks)) continue;
                if (!SetWindowPos(state.Handle, state.WasTopMost ? HwndTopMost : HwndNotTopMost,
                    b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top, flags))
                    RotatingLogger.Write("Window restore request failed: " + Marshal.GetLastWin32Error());
            }
            catch (Exception e) { RotatingLogger.Write("Window restore: " + e.Message); }
        }
        _applied.Clear();
    }
    public void Dispose() { _timer.Stop(); Restore(); _timer.Dispose(); }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint command);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect bounds);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr order, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
}
