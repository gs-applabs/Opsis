using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace MotionDesk.Services;

/// <summary>
/// Explicit out-of-process UI Automation of a real Windows Explorer tab strip.
/// No input simulation, binary patching, hooks, private messages, or polling.
/// Unknown/multiple tab strips and stale observations are read-only/refused.
/// </summary>
public static class ExplorerNativeTabs
{
    public sealed record Window(long Handle, uint Pid, uint Thread, long Started, string Title)
    {
        public override string ToString() => Title + " [0x" + Handle.ToString("X") + "]";
    }
    public sealed record Tab(string Id, string Name, bool Selected, bool Enabled)
    {
        public override string ToString() => (Selected ? "● " : "○ ") + Name;
    }
    public sealed record Snapshot(Window Owner, string GroupId, Tab[] Tabs, string? NewButtonId);
    private sealed record Observed(Snapshot Snapshot, Dictionary<string, SelectionItemPattern> Selection, InvokePattern? NewButton);
    private const int TimeoutMs = ExplorerSessionStore.CaptureTimeoutMs;
    private const int Limit = 160;
    private static string ExplorerPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int capacity);

    private static Window ReadWindow(IntPtr hwnd)
    {
        var cls = new StringBuilder(80);
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || GetClassName(hwnd, cls, cls.Capacity) == 0 ||
            cls.ToString() != "CabinetWClass") throw new InvalidOperationException("Explorer window is unavailable.");
        uint thread = GetWindowThreadProcessId(hwnd, out uint pid);
        if (thread == 0 || pid == 0) throw new InvalidOperationException("Explorer window closed.");
        using var process = Process.GetProcessById((int)pid);
        if (!ExplorerSessionStore.IsExpectedExplorerImage(process.MainModule?.FileName, ExplorerPath))
            throw new InvalidOperationException("Unexpected Explorer image.");
        long started = process.StartTime.ToUniversalTime().Ticks;
        var title = new StringBuilder(512);
        GetWindowText(hwnd,title,title.Capacity);
        if (GetWindowThreadProcessId(hwnd,out uint after) != thread || after != pid)
            throw new InvalidOperationException("Explorer window changed.");
        return new Window(hwnd.ToInt64(),pid,thread,started,title.ToString());
    }

    private static void CheckOwner(Window expected)
    {
        var actual = ReadWindow(new IntPtr(expected.Handle));
        if (!ExplorerSessionStore.SameExplorerOwner(expected.Started,actual.Started,expected.Handle,actual.Handle,
            expected.Pid,actual.Pid,expected.Thread,actual.Thread))
            throw new InvalidOperationException("Explorer restarted; refresh the window list.");
    }

    public static Window[] ListWindows()
    {
        var result = new List<Window>();
        EnumWindows((hwnd,_) =>
        {
            try { result.Add(ReadWindow(hwnd)); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
            return result.Count < 32;
        },IntPtr.Zero);
        return result.ToArray();
    }

    private static void CheckDeadline(Stopwatch clock)
    {
        if (clock.ElapsedMilliseconds >= TimeoutMs - 250)
            throw new TimeoutException("Explorer UI Automation observation expired. Refresh before retrying.");
    }

    private static string Id(AutomationElement e)
    {
        var id = e.GetRuntimeId();
        if (id == null || id.Length is < 1 or > 32) throw new InvalidOperationException("Unusable UI Automation identity.");
        return string.Join(":",id.Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    // Only walk controls in the chosen native window; never search the
    // desktop or the file content/document/tree. Bound breadth and depth.
    private static List<AutomationElement> Find(AutomationElement root, uint pid, Stopwatch clock, bool findGroup)
    {
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<(AutomationElement Element,int Depth)>();
        queue.Enqueue((root,0));
        var result = new List<AutomationElement>();
        int seen = 0;
        while (queue.TryDequeue(out var entry))
        {
            CheckDeadline(clock);
            if (++seen > Limit) throw new InvalidOperationException("Explorer accessibility tree exceeds review limit.");
            var e = entry.Element;
            var current = e.Current;
            if (current.ProcessId != (int)pid) continue;
            var type = current.ControlType;
            if (entry.Depth > 0 && findGroup && current.AutomationId == "TabView")
            {
                result.Add(e); continue;
            }
            if (entry.Depth > 0 && !findGroup &&
                (type == ControlType.TabItem || (type == ControlType.ListItem && current.ClassName == "ListViewItem") ||
                 (type == ControlType.Button && current.AutomationId == "NewTabButton")))
            {
                result.Add(e); continue;
            }
            if (type == ControlType.Document || type == ControlType.Tree || type == ControlType.DataGrid ||
                (findGroup && type == ControlType.List)) continue;
            if (entry.Depth >= (findGroup ? 9 : 5)) continue;
            for (var child=walker.GetFirstChild(e); child!=null; child=walker.GetNextSibling(child))
            {
                CheckDeadline(clock);
                if (seen + queue.Count >= Limit) throw new InvalidOperationException("Explorer accessibility tree exceeds review limit.");
                queue.Enqueue((child,entry.Depth+1));
            }
        }
        return result;
    }

    private static Observed Observe(Window owner, Stopwatch clock)
    {
        CheckDeadline(clock);
        CheckOwner(owner);
        var root = AutomationElement.FromHandle(new IntPtr(owner.Handle));
        if (root == null || root.Current.ProcessId != (int)owner.Pid ||
            root.Current.NativeWindowHandle != unchecked((int)owner.Handle))
            throw new InvalidOperationException("Native Explorer automation root not verified.");
        var groups = Find(root,owner.Pid,clock,true);
        if (groups.Count != 1) throw new NotSupportedException("Exactly one known Explorer TabView was not exposed on this build.");
        var group = groups[0];
        var tabs = new List<Tab>();
        var patterns = new Dictionary<string, SelectionItemPattern>(StringComparer.Ordinal);
        InvokePattern? newButton = null;
        string? buttonId = null;
        bool multipleButtons = false;
        foreach (var e in Find(group,owner.Pid,clock,false))
        {
            CheckDeadline(clock);
            var current = e.Current;
            if (current.ControlType == ControlType.Button)
            {
                if (buttonId != null) multipleButtons = true;
                buttonId = Id(e);
                if (current.IsEnabled && !current.IsOffscreen && e.TryGetCurrentPattern(InvokePattern.Pattern,out object p))
                    newButton = (InvokePattern)p;
                continue;
            }
            if (!e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out object pattern))
                throw new NotSupportedException("Native tab selection pattern is unavailable.");
            var selection = (SelectionItemPattern)pattern;
            string id = Id(e);
            string name = current.Name ?? "";
            if (name.Length > 512 || name.Any(char.IsControl) || !patterns.TryAdd(id,selection) || tabs.Count >= 64)
                throw new InvalidOperationException("Ambiguous native tab identity.");
            tabs.Add(new Tab(id,name,selection.Current.IsSelected,current.IsEnabled && !current.IsOffscreen));
        }
        if (tabs.Count == 0 || tabs.Count(t=>t.Selected) != 1)
            throw new NotSupportedException("Native tab selection cannot be verified.");
        if (multipleButtons || newButton == null) { newButton=null; buttonId=null; }
        CheckOwner(owner);
        return new Observed(new Snapshot(owner,Id(group),tabs.ToArray(),buttonId),patterns,newButton);
    }

    // Exact ordered identity and active selection. Duplicate captions are
    // legal; IDs, not localized labels or screen coordinates, select a tab.
    internal static bool SameObservation(Snapshot before, Snapshot current) =>
        before.Owner.Handle == current.Owner.Handle && before.Owner.Pid == current.Owner.Pid &&
        before.Owner.Thread == current.Owner.Thread && before.Owner.Started == current.Owner.Started &&
        before.GroupId == current.GroupId && before.NewButtonId == current.NewButtonId &&
        before.Tabs.SequenceEqual(current.Tabs);

    internal static bool NewTabObserved(Snapshot before, Snapshot after) =>
        before.GroupId == after.GroupId && after.Tabs.Length == before.Tabs.Length + 1 &&
        after.Tabs.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count() == after.Tabs.Length &&
        before.Tabs.Select(t=>t.Id).SequenceEqual(after.Tabs.Where(t=>before.Tabs.Any(b=>b.Id==t.Id)).Select(t=>t.Id)) &&
        after.Tabs.Count(t=>t.Selected) == 1 && after.Tabs.Any(t=>t.Selected && !before.Tabs.Any(b=>b.Id==t.Id));

    public static Snapshot Read(Window owner) => Run(clock=>Observe(owner,clock).Snapshot);

    private static T Run<T>(Func<Stopwatch,T> work) =>
        ExplorerSessionStore.RunShellOperation(()=>work(Stopwatch.StartNew()),TimeoutMs,System.Threading.ApartmentState.MTA);

    private static void RequireWrite(Stopwatch clock, Window owner)
    {
        WindowsUpdateGuard.RequireNativeWrite();
        if (OpsisModCompatibility.Scan().Any(x=>OpsisModCompatibility.BlocksNativeTheme("windows-11-file-explorer-styler",x)))
            throw new InvalidOperationException("Competing Explorer modification detected.");
        CheckOwner(owner);
        CheckDeadline(clock);
    }

    public static Snapshot Activate(Snapshot expected, string tabId) => Run(clock =>
    {
        RequireWrite(clock,expected.Owner);
        var current = Observe(expected.Owner,clock);
        if (!SameObservation(expected,current.Snapshot)) throw new InvalidOperationException("Tabs changed; refresh before applying.");
        var row = current.Snapshot.Tabs.SingleOrDefault(t=>t.Id==tabId);
        if (row == null || !row.Enabled) throw new InvalidOperationException("Requested native tab unavailable.");
        if (row.Selected) return current.Snapshot;
        WindowsUpdateGuard.RequireNativeWrite();
        CheckOwner(expected.Owner); CheckDeadline(clock);
        current.Selection[tabId].Select();
        var after = Observe(expected.Owner,clock).Snapshot;
        if (after.GroupId != expected.GroupId || !after.Tabs.Select(t=>t.Id).SequenceEqual(expected.Tabs.Select(t=>t.Id)) ||
            !after.Tabs.Any(t=>t.Id==tabId && t.Selected))
            throw new InvalidOperationException("Tab selection outcome uncertain; refresh (no automatic retry).");
        return after;
    });

    public static Snapshot Create(Snapshot expected) => Run(clock =>
    {
        RequireWrite(clock,expected.Owner);
        var current = Observe(expected.Owner,clock);
        if (!SameObservation(expected,current.Snapshot) || current.NewButton == null)
            throw new InvalidOperationException("Native new-tab command unavailable or stale.");
        if (expected.Tabs.Length >= 64) throw new InvalidOperationException("Maximum reviewed tabs reached.");
        WindowsUpdateGuard.RequireNativeWrite();
        CheckOwner(expected.Owner); CheckDeadline(clock);
        current.NewButton.Invoke();
        // One invocation only. A late/unsupported provider result is not
        // retried and no existing tab is closed to force recovery.
        while (true)
        {
            CheckDeadline(clock);
            var after = Observe(expected.Owner,clock).Snapshot;
            if (NewTabObserved(expected,after)) return after;
            if (after.Tabs.Length != expected.Tabs.Length)
                throw new InvalidOperationException("Native new-tab result differs; refresh before retrying.");
            Thread.Sleep(150);
        }
    });
}
