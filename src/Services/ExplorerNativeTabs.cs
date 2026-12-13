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
public static partial class ExplorerNativeTabs
{
    public sealed record Window(long Handle, uint Pid, uint Thread, long Started, string Title)
    {
        public override string ToString() => Title + " [0x" + Handle.ToString("X") + "]";
    }
    public sealed record Tab(string Id, string Name, bool Selected, bool Enabled, string? CloseButtonId = null)
    {
        public override string ToString() => (Selected ? "● " : "○ ") + Name;
    }
    public sealed record Snapshot(Window Owner, string GroupId, Tab[] Tabs, string? NewButtonId);
    public sealed record CommandMenu(string Id, string AutomationId, string Name, bool Expanded)
    {
        public override string ToString() => Name + (Expanded ? " [open]" : " [closed]");
    }
    public sealed record CommandSnapshot(Window Owner, string BarId, CommandMenu[] Menus);
    private sealed record CommandObservation(CommandSnapshot Snapshot, Dictionary<string, ExpandCollapsePattern> Patterns);
    private sealed record Observed(Snapshot Snapshot, Dictionary<string, SelectionItemPattern> Selection, InvokePattern? NewButton, Dictionary<string, InvokePattern> Close);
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

    internal static bool SameOwner(Window a, Window b) =>
        a.Handle == b.Handle && a.Pid == b.Pid && a.Thread == b.Thread && a.Started == b.Started;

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
                 (type == ControlType.Button && IsNewTabButton(current.AutomationId))))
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

    // Provider IDs of the strip's own add button: "AddButton" is the WinUI TabView
    // template part, "NewTabButton" the earlier probe. Still refused unless unique.
    internal static bool IsNewTabButton(string id) => id is "AddButton" or "NewTabButton";

    // Only an explicit, unique close button inside the exact observed tab is
    // admitted. Names are provider IDs, never translated captions or coordinates.
    private static (string? Id, InvokePattern? Pattern) FindClose(AutomationElement tab, uint pid, Stopwatch clock)
    {
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<(AutomationElement Element, int Depth)>();
        queue.Enqueue((tab, 0));
        AutomationElement? match = null;
        int seen = 0;
        while (queue.TryDequeue(out var entry))
        {
            CheckDeadline(clock);
            if (++seen > 32) return (null, null);
            var current = entry.Element.Current;
            if (current.ProcessId != (int)pid) continue;
            if (entry.Depth > 0 && current.ControlType == ControlType.Button &&
                current.AutomationId is "CloseButton" or "CloseTabButton")
            {
                if (match != null) return (null, null);
                match = entry.Element;
                continue;
            }
            if (entry.Depth >= 3 || (entry.Depth > 0 &&
                (current.ControlType == ControlType.TabItem || current.ControlType == ControlType.ListItem ||
                 current.ControlType == ControlType.Document || current.ControlType == ControlType.Tree))) continue;
            for (var child = walker.GetFirstChild(entry.Element); child != null; child = walker.GetNextSibling(child))
            {
                CheckDeadline(clock);
                if (seen + queue.Count >= 32) return (null, null);
                queue.Enqueue((child, entry.Depth + 1));
            }
        }
        if (match == null || !match.Current.IsEnabled || match.Current.IsOffscreen ||
            !match.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern)) return (null, null);
        return (Id(match), (InvokePattern)pattern);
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
        var closePatterns = new Dictionary<string, InvokePattern>(StringComparer.Ordinal);
        var closeIds = new HashSet<string>(StringComparer.Ordinal);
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
            var close = FindClose(e, owner.Pid, clock);
            if (close.Id != null && close.Pattern != null)
            {
                if (close.Id == id || !closeIds.Add(close.Id))
                    throw new InvalidOperationException("Ambiguous native tab close identity.");
                closePatterns.Add(id, close.Pattern);
            }
            tabs.Add(new Tab(id,name,selection.Current.IsSelected,current.IsEnabled && !current.IsOffscreen,close.Id));
        }
        if (tabs.Count == 0 || tabs.Count(t=>t.Selected) != 1)
            throw new NotSupportedException("Native tab selection cannot be verified.");
        if (multipleButtons || newButton == null) { newButton=null; buttonId=null; }
        CheckOwner(owner);
        if (tabs.Any(t => closeIds.Contains(t.Id)) || (buttonId != null && closeIds.Contains(buttonId)))
            throw new InvalidOperationException("Overlapping native control identities.");
        return new Observed(new Snapshot(owner,Id(group),tabs.ToArray(),buttonId),patterns,newButton,closePatterns);
    }

    // Exact ordered identity and active selection. Duplicate captions are
    // legal; IDs, not localized labels or screen coordinates, select a tab.
    internal static bool SameObservation(Snapshot before, Snapshot current) =>
        before.Owner.Handle == current.Owner.Handle && before.Owner.Pid == current.Owner.Pid &&
        before.Owner.Thread == current.Owner.Thread && before.Owner.Started == current.Owner.Started &&
        before.GroupId == current.GroupId && before.NewButtonId == current.NewButtonId &&
        before.Tabs.SequenceEqual(current.Tabs);

    internal static bool NewTabObserved(Snapshot before, Snapshot after) =>
        SameOwner(before.Owner,after.Owner) && before.GroupId == after.GroupId && after.Tabs.Length == before.Tabs.Length + 1 &&
        after.Tabs.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count() == after.Tabs.Length &&
        before.Tabs.Select(t=>t.Id).SequenceEqual(after.Tabs.Where(t=>before.Tabs.Any(b=>b.Id==t.Id)).Select(t=>t.Id)) &&
        after.Tabs.Count(t=>t.Selected) == 1 && after.Tabs.Any(t=>t.Selected && !before.Tabs.Any(b=>b.Id==t.Id));

    internal static bool CanClose(Snapshot snapshot, string tabId) =>
        snapshot.Tabs.Length > 1 && snapshot.Tabs.Count(t=>t.Selected) == 1 &&
        snapshot.Tabs.Count(t=>t.Id==tabId && t.Enabled && t.CloseButtonId!=null) == 1;

    internal static bool CloseObserved(Snapshot before, Snapshot after, string tabId)
    {
        if (before.Owner.Handle != after.Owner.Handle || before.Owner.Pid != after.Owner.Pid ||
            before.Owner.Thread != after.Owner.Thread || before.Owner.Started != after.Owner.Started ||
            before.GroupId != after.GroupId || !CanClose(before,tabId) ||
            after.Tabs.Length != before.Tabs.Length - 1 ||
            after.Tabs.Count(t=>t.Selected) != 1 ||
            !before.Tabs.Where(t=>t.Id!=tabId).Select(t=>t.Id).SequenceEqual(after.Tabs.Select(t=>t.Id)))
            return false;
        var original = before.Tabs.Single(t=>t.Selected);
        return original.Id == tabId || after.Tabs.Any(t=>t.Id==original.Id && t.Selected);
    }

    // The following provider IDs are capability probes, not a Windows contract.
    // Never invoke arbitrary toolbar commands (delete, rename, share, etc.).
    internal static bool AllowedCommandMenu(string id) =>
        // "SortAndGroupButton" is what build 26100 actually exposes; its View button
        // has no provider ID and stays refused rather than matched by caption.
        id is "ViewButton" or "ViewMenuButton" or "SortButton" or "SortMenuButton" or "SortAndGroupButton";

    // The menu kind comes from the provider ID only, never from the caption: the
    // caption is localized (Greek, ...) and is shown to the user, not trusted.
    internal static string MenuSemantic(string automationId) =>
        automationId.StartsWith("View",StringComparison.Ordinal)?"View":"Sort";

    private static List<AutomationElement> FindCommandElements(AutomationElement root, uint pid, Stopwatch clock, bool findBar)
    {
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<(AutomationElement Element, int Depth)>();
        queue.Enqueue((root,0));
        var result = new List<AutomationElement>();
        int seen=0;
        while(queue.TryDequeue(out var entry))
        {
            CheckDeadline(clock);
            if (++seen > Limit) throw new NotSupportedException("Command Bar tree exceeds review limit.");
            var p=entry.Element.Current;
            if (p.ProcessId != (int)pid) continue;
            if (entry.Depth>0 && findBar && p.AutomationId is "CommandBar" or "FileExplorerCommandBar")
            {
                result.Add(entry.Element); continue;
            }
            if (entry.Depth>0 && !findBar && AllowedCommandMenu(p.AutomationId) &&
                (p.ControlType==ControlType.Button || p.ControlType==ControlType.SplitButton || p.ControlType==ControlType.MenuItem))
            {
                result.Add(entry.Element); continue;
            }
            if (entry.Depth >= (findBar ? 9 : 5) || p.ControlType==ControlType.Document ||
                p.ControlType==ControlType.Tree || p.ControlType==ControlType.DataGrid || p.ControlType==ControlType.List ||
                p.ControlType==ControlType.Tab || p.ControlType==ControlType.TabItem) continue;
            for(var child=walker.GetFirstChild(entry.Element);child!=null;child=walker.GetNextSibling(child))
            {
                CheckDeadline(clock);
                if (seen+queue.Count>=Limit) throw new NotSupportedException("Command Bar tree exceeds review limit.");
                queue.Enqueue((child,entry.Depth+1));
            }
        }
        return result;
    }

    private static CommandObservation ObserveCommands(Window owner, Stopwatch clock)
    {
        CheckOwner(owner); CheckDeadline(clock);
        var root=AutomationElement.FromHandle(new IntPtr(owner.Handle));
        if(root==null || root.Current.ProcessId!=(int)owner.Pid || root.Current.NativeWindowHandle!=unchecked((int)owner.Handle))
            throw new InvalidOperationException("Native Explorer automation root not verified.");
        var bars=FindCommandElements(root,owner.Pid,clock,true);
        if(bars.Count!=1) throw new NotSupportedException("Exactly one known native Command Bar was not exposed.");
        var bar=bars[0]; var barId=Id(bar);
        var rows=new List<CommandMenu>();
        var patterns=new Dictionary<string,ExpandCollapsePattern>(StringComparer.Ordinal);
        var semantics=new HashSet<string>(StringComparer.Ordinal);
        foreach(var element in FindCommandElements(bar,owner.Pid,clock,false))
        {
            CheckDeadline(clock);
            var p=element.Current;
            if(!p.IsEnabled || p.IsOffscreen || !element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out object raw)) continue;
            var pattern=(ExpandCollapsePattern)raw;
            var state=pattern.Current.ExpandCollapseState;
            if(state!=ExpandCollapseState.Expanded && state!=ExpandCollapseState.Collapsed) continue;
            string id=Id(element), name=p.Name??"";
            string semantic=MenuSemantic(p.AutomationId);
            if(id==barId || !semantics.Add(semantic) || !patterns.TryAdd(id,pattern) ||
                name.Length>512 || name.Any(char.IsControl))
                throw new NotSupportedException("Ambiguous native Command Bar menu identity.");
            rows.Add(new CommandMenu(id,p.AutomationId,name.Length==0?semantic:name,state==ExpandCollapseState.Expanded));
        }
        CheckOwner(owner);
        return new CommandObservation(new CommandSnapshot(owner,barId,rows.ToArray()),patterns);
    }

    internal static bool SameCommands(CommandSnapshot a, CommandSnapshot b) =>
        SameOwner(a.Owner,b.Owner) && a.BarId==b.BarId && a.Menus.SequenceEqual(b.Menus);

    internal static bool CommandResult(CommandSnapshot before, CommandSnapshot after, string id, bool expanded)
    {
        if (!SameOwner(before.Owner,after.Owner) || before.BarId!=after.BarId ||
            before.Menus.Count(x=>x.Id==id)!=1 || after.Menus.Count(x=>x.Id==id)!=1) return false;
        return before.Menus.Select(x=>x with { Expanded=false }).SequenceEqual(after.Menus.Select(x=>x with { Expanded=false })) &&
            after.Menus.Single(x=>x.Id==id).Expanded==expanded &&
            // Expanding a menu may collapse another native menu; it must
            // never open an unrelated menu. Collapsing must preserve peers.
            after.Menus.Where(x=>x.Id!=id).All(x=>
                x.Expanded==before.Menus.Single(y=>y.Id==x.Id).Expanded ||
                (expanded && !x.Expanded));
    }

    public static CommandSnapshot ReadCommands(Window owner) => Run(clock=>ObserveCommands(owner,clock).Snapshot);

    public static CommandSnapshot SetCommandMenu(CommandSnapshot expected,string id,bool expand) => Run(clock=>
    {
        RequireWrite(clock,expected.Owner);
        var current=ObserveCommands(expected.Owner,clock);
        if(!SameCommands(expected,current.Snapshot) || !current.Patterns.TryGetValue(id,out var pattern))
            throw new InvalidOperationException("Command Bar changed; refresh before applying.");
        if(current.Snapshot.Menus.Single(x=>x.Id==id).Expanded==expand) return current.Snapshot;
        WindowsUpdateGuard.RequireNativeWrite(); CheckOwner(expected.Owner); CheckDeadline(clock);
        if(expand) pattern.Expand(); else pattern.Collapse();
        // One dispatch, with readback. A transient popup may disappear on focus
        // change; never repeat an uncertain operation or select a menu item.
        // Repeat observation only while the same provider state is settling.
        while(true)
        {
            CheckDeadline(clock);
            var after=ObserveCommands(expected.Owner,clock).Snapshot;
            if(CommandResult(expected,after,id,expand))return after;
            if(!SameCommands(expected,after))
                throw new InvalidOperationException("Native menu outcome uncertain; refresh (no automatic retry).");
            Thread.Sleep(150);
        }
    });

    public static Snapshot Read(Window owner) => Run(clock=>Observe(owner,clock).Snapshot);

    internal static bool SameTabLayout(Snapshot before, Snapshot after) =>
        SameOwner(before.Owner,after.Owner) && before.GroupId==after.GroupId &&
        before.Tabs.Select(t=>(t.Id,t.Name)).SequenceEqual(after.Tabs.Select(t=>(t.Id,t.Name))) &&
        after.Tabs.Count(t=>t.Selected)==1;

    public static string ReadSelectedFolder(Snapshot expected)
    {
        if(!SameObservation(expected,Read(expected.Owner)))
            throw new InvalidOperationException("Native tabs changed before reading the folder.");
        var folder=ExplorerSessionStore.ReadActiveNativeFolder(expected.Owner);
        if(!SameObservation(expected,Read(expected.Owner)))
            throw new InvalidOperationException("Native tabs changed during folder observation.");
        RequireCaption(expected,folder.Name);
        return folder.Path!;
    }

    // Independent cross-check of the Shell view against the accessibility strip:
    // the selected tab must be captioned with the folder that was read.
    internal static void RequireCaption(Snapshot snapshot, string? folderName)
    {
        if(!string.IsNullOrEmpty(folderName) &&
            !snapshot.Tabs.Single(t=>t.Selected).Name.Contains(folderName,StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("The folder view does not match the selected tab; refused.");
    }

    // Existing named/single folder session store has unique local paths.
    // Refuse duplicate paths rather than silently losing distinct native tabs.
    public static string[] CaptureOrderedFolders(Snapshot expected) =>
        CaptureOrderedFoldersCore(expected,()=>Read(expected.Owner),Activate,ReadSelectedFolder);

    internal static string[] CaptureOrderedFoldersCore(Snapshot expected,Func<Snapshot> read,
        Func<Snapshot,string,Snapshot> activate,Func<Snapshot,string> readFolder)
    {
        if(expected.Tabs.Length is <1 or >16 || expected.Tabs.Count(t=>t.Selected)!=1 ||
            expected.Tabs.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count()!=expected.Tabs.Length ||
            expected.Tabs.Any(t=>!t.Enabled))
            throw new NotSupportedException("Capture requires 1–16 distinct enabled native tabs.");
        var current=read();
        if(!SameObservation(expected,current))throw new InvalidOperationException("Tabs changed; refresh.");
        string original=expected.Tabs.Single(t=>t.Selected).Id;
        var folders=new List<string>();
        try
        {
            foreach(var tab in expected.Tabs)
            {
                if(!SameObservation(current,read()))
                    throw new InvalidOperationException("Tabs changed during capture; no session saved.");
                if(current.Tabs.Single(t=>t.Selected).Id!=tab.Id)
                    current=activate(current,tab.Id);
                if(!SameTabLayout(expected,current) || current.Tabs.Single(t=>t.Selected).Id!=tab.Id)
                    throw new InvalidOperationException("Tab selection or order changed; no session saved.");
                string folder=readFolder(current);
                if(!ExplorerSessionStore.IsLocalFolderSyntax(folder) ||
                    folders.Any(p=>ExplorerSessionStore.MatchesCapturedFolder(p,folder)))
                    throw new NotSupportedException("Virtual or duplicate folder tabs cannot be saved in the current folder-session format.");
                folders.Add(folder);
            }
            if(!SameObservation(current,read()))
                throw new InvalidOperationException("Tabs changed during capture; no session saved.");
        }
        finally
        {
            // Restore only a still-identical observation. Never overwrite an
            // independent selection or try to repair an uncertain dispatch.
            if(current.Tabs.Single(t=>t.Selected).Id!=original && SameTabLayout(expected,current))
            {
                if(!SameObservation(current,read()))
                    throw new InvalidOperationException("Tab state changed; original selection not automatically restored.");
                current=activate(current,original);
                if(!SameTabLayout(expected,current) || current.Tabs.Single(t=>t.Selected).Id!=original ||
                    !SameObservation(current,read()))
                    throw new InvalidOperationException("Original tab selection not verified; no session saved.");
            }
        }
        return folders.ToArray();
    }

    private static T Run<T>(Func<Stopwatch,T> work) =>
        ExplorerSessionStore.RunShellOperation(()=>work(Stopwatch.StartNew()),TimeoutMs,System.Threading.ApartmentState.MTA);

    private static void RequireWrite(Stopwatch clock, Window owner)
    {
        OpsisModCompatibility.RequireDirectNativeWrite("Explorer");
        CheckOwner(owner);
        CheckDeadline(clock);
    }

    // A tab strip may expose no single selection for an instant while it animates.
    // Retry the observation only, inside the same deadline; never the dispatch.
    private static Snapshot Readback(Stopwatch clock, Snapshot expected, Func<Snapshot,bool> done)
    {
        while (true)
        {
            CheckDeadline(clock);
            Snapshot? after = null;
            try { after = Observe(expected.Owner,clock).Snapshot; }
            catch (Exception ex) when (ex is NotSupportedException or ElementNotAvailableException) { }
            if (after != null && done(after)) return after;
            Thread.Sleep(150);
        }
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
        // One dispatch; only the readback is repeated while the strip settles.
        return Readback(clock,expected,after=>
        {
            if (after.GroupId != expected.GroupId || !after.Tabs.Select(t=>t.Id).SequenceEqual(expected.Tabs.Select(t=>t.Id)))
                throw new InvalidOperationException("Tab selection outcome uncertain; refresh (no automatic retry).");
            return after.Tabs.Any(t=>t.Id==tabId && t.Selected);
        });
    });

    public static Snapshot Close(Snapshot expected, string tabId) => Run(clock =>
    {
        if (!CanClose(expected,tabId))
            throw new InvalidOperationException("Close requires an exposed tab button; the last tab is protected.");
        RequireWrite(clock,expected.Owner);
        var current = Observe(expected.Owner,clock);
        if (!SameObservation(expected,current.Snapshot) || !CanClose(current.Snapshot,tabId) ||
            !current.Close.TryGetValue(tabId,out var close))
            throw new InvalidOperationException("Native close command unavailable or stale.");
        WindowsUpdateGuard.RequireNativeWrite();
        CheckOwner(expected.Owner); CheckDeadline(clock);
        close.Invoke();
        // One dispatch only. Never close a window, confirm a provider dialog,
        // simulate a shortcut or retry an uncertain operation.
        return Readback(clock,expected,after=>
        {
            if (CloseObserved(expected,after,tabId)) return true;
            if (after.GroupId != expected.GroupId ||
                !after.Tabs.Select(t=>t.Id).SequenceEqual(expected.Tabs.Select(t=>t.Id)))
                throw new InvalidOperationException("Native close result differs; refresh before retrying.");
            return false;
        });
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
        return Readback(clock,expected,after=>
        {
            if (NewTabObserved(expected,after)) return true;
            if (after.GroupId != expected.GroupId || !after.Tabs.Select(t=>t.Id).SequenceEqual(expected.Tabs.Select(t=>t.Id)))
                throw new InvalidOperationException("Native new-tab result differs; refresh before retrying.");
            return false;
        });
    });
}
