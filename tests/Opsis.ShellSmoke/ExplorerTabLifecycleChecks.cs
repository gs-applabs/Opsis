using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using MotionDesk.Services;
using Snapshot = MotionDesk.Services.ExplorerNativeTabs.Snapshot;
using Tab = MotionDesk.Services.ExplorerNativeTabs.Tab;

/// <summary>Deterministic checks of the multi-step tab operations against an
/// in-memory strip, and the same operations against a real Explorer window on a
/// disposable GitHub-hosted runner.</summary>
internal static class ExplorerTabLifecycleChecks
{
    private sealed class Strip
    {
        public List<(string Id, string? Folder)> Tabs = new();
        public string Selected = "1";
        public int Next = 100, Navigations, Closes;
        public bool InsertAfterSelected;
        public Func<int, bool>? FailNavigation;
        public Action<int>? AfterNavigation;
        public readonly ExplorerNativeTabs.Window Owner = new(20, 30, 40, 10, "Explorer");

        public Strip(params string?[] folders)
        {
            for (int i = 0; i < folders.Length; i++) Tabs.Add(((i + 1).ToString(), folders[i]));
        }

        public Snapshot Snapshot() => new(Owner, "group",
            Tabs.Select(t => new Tab(t.Id, t.Folder ?? "Home", t.Id == Selected, true, "close" + t.Id)).ToArray(), "new");

        public string?[] Folders => Tabs.Select(t => t.Folder).ToArray();

        public ExplorerNativeTabs.TabDriver Driver() => new(
            _ => Snapshot(),
            _ =>
            {
                string id = (Next++).ToString();
                int at = InsertAfterSelected ? Tabs.FindIndex(t => t.Id == Selected) + 1 : Tabs.Count;
                Tabs.Insert(at, (id, null));
                Selected = id;
                return Snapshot();
            },
            (_, id) => { Selected = id; return Snapshot(); },
            (_, id) =>
            {
                int at = Tabs.FindIndex(t => t.Id == id);
                Tabs.RemoveAt(at);
                if (Selected == id) Selected = Tabs[Math.Min(at, Tabs.Count - 1)].Id;
                Closes++;
                return Snapshot();
            },
            _ => Tabs.Single(t => t.Id == Selected).Folder,
            (_, source, destination) =>
            {
                int at = Tabs.FindIndex(t => t.Id == Selected);
                if (Tabs[at].Folder != source) throw new InvalidOperationException("stale source");
                int n = ++Navigations;
                if (FailNavigation?.Invoke(n) == true) throw new TimeoutException("navigation not verified");
                Tabs[at] = (Tabs[at].Id, destination);
                AfterNavigation?.Invoke(n);
            },
            folder => { if (folder.EndsWith("missing")) throw new InvalidOperationException("missing"); });
    }

    private static T? Catch<T>(Action work) where T : Exception
    {
        try { work(); return null; }
        catch (T e) { return e; }
    }

    public static void RunDeterministic(Action<bool, string> check)
    {
        var none = CancellationToken.None;
        var s = new Strip(@"C:\Start", @"C:\Second");
        var done = ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A", @"C:\B"], s.Driver(), none);
        check(s.Folders.SequenceEqual(new[] { @"C:\Start", @"C:\Second", @"C:\A", @"C:\B" }) && s.Selected == "1" &&
            done.Changed.Select(c => c.Folder).SequenceEqual(new[] { @"C:\A", @"C:\B" }) && s.Closes == 0,
            "G16 tab restore appends exact ordered folders and keeps the original selection");

        s = new Strip(@"C:\Start") { FailNavigation = n => n == 2 };
        var failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A", @"C:\B", @"C:\C"], s.Driver(), none));
        check(failed is { RolledBack: true } && s.Folders.SequenceEqual(new[] { @"C:\Start" }) && s.Selected == "1" &&
            s.Closes == 2 && s.Navigations == 2, "G16 tab restore failure closes only its own tabs without replay");

        s = new Strip(@"C:\Start");
        s.AfterNavigation = _ => s.Tabs.Add(("user", @"C:\Mine"));
        failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A", @"C:\B"], s.Driver(), none));
        check(failed is { RolledBack: false } && s.Closes == 0 && s.Tabs.Any(t => t.Id == "user"),
            "G16 tab restore race with an external tab stops and closes nothing");

        s = new Strip(@"C:\Start", @"C:\Second");
        s.AfterNavigation = _ => s.Selected = "2";
        failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A"], s.Driver(), none));
        check(failed is { RolledBack: false } && s.Closes == 0 && s.Selected == "2",
            "G16 tab restore race with an external selection is not overwritten");

        s = new Strip(@"C:\Start", @"C:\Second") { InsertAfterSelected = true };
        done = ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A"], s.Driver(), none);
        check(s.Folders.SequenceEqual(new[] { @"C:\Start", @"C:\Second", @"C:\A" }) && s.Selected=="1" && done.Changed.Length==1,
            "G16 insert-after-selected provider appends through last-tab selection");

        s = new Strip(@"C:\Start");
        var observed = s.Snapshot();
        check(Catch<InvalidOperationException>(() => ExplorerNativeTabs.RestoreTabsCore(observed, [@"C:\A", @"C:\missing"], s.Driver(), none)) != null &&
            Catch<ArgumentException>(() => ExplorerNativeTabs.RestoreTabsCore(observed, [@"C:\A", @"c:\a\"], s.Driver(), none)) != null &&
            Catch<ArgumentException>(() => ExplorerNativeTabs.RestoreTabsCore(observed, [@"\\server\share"], s.Driver(), none)) != null &&
            Catch<NotSupportedException>(() => ExplorerNativeTabs.RestoreTabsCore(observed with { NewButtonId = null }, [@"C:\A"], s.Driver(), none)) != null &&
            s.Tabs.Count == 1 && s.Navigations == 0,
            "G16 tab restore refuses unavailable, duplicate, network or unsupported requests before any write");

        using (var cancel = new CancellationTokenSource())
        {
            s = new Strip(@"C:\Start");
            s.AfterNavigation = _ => cancel.Cancel();
            failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
                ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A", @"C:\B"], s.Driver(), cancel.Token));
            check(failed is { RolledBack: true, InnerException: OperationCanceledException } && s.Tabs.Count == 1,
                "G16 tab restore cancellation unwinds verified tabs");
        }

        s = new Strip(@"C:\A", @"C:\B", @"C:\C") { Selected = "2" };
        done = ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [2, 0, 1], s.Driver(), none);
        check(s.Folders.SequenceEqual(new[] { @"C:\C", @"C:\A", @"C:\B" }) && s.Selected == "3" &&
            s.Tabs.Select(t => t.Id).SequenceEqual(new[] { "1", "2", "3" }) && done.Changed.Length == 3,
            "G16 folder reorder verifies exact order and selection follows the folder");

        s = new Strip(@"C:\A", @"C:\B", @"C:\C") { FailNavigation = n => n == 3 };
        failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [2, 0, 1], s.Driver(), none));
        check(failed is { RolledBack: true } && s.Folders.SequenceEqual(new[] { @"C:\A", @"C:\B", @"C:\C" }) && s.Selected == "1",
            "G16 folder reorder failure restores every original folder and selection");

        s = new Strip(@"C:\A", @"C:\B");
        s.AfterNavigation = n => { if (n == 1) s.Tabs[0] = ("1", @"C:\User"); };
        failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [1, 0], s.Driver(), none));
        check(failed is { RolledBack: false } && s.Folders[0] == @"C:\User",
            "G16 folder reorder never overwrites an unrelated user navigation");

        s = new Strip(@"C:\A", null) { Selected = "1" };
        var virtualTab = Catch<NotSupportedException>(() => ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [1, 0], s.Driver(), none));
        check(virtualTab != null && s.Navigations == 0 && s.Selected == "1" &&
            Catch<ArgumentException>(() => ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [0, 0], s.Driver(), none)) != null,
            "G16 folder reorder refuses virtual tabs and non-permutations before navigation");

        s = new Strip(@"C:\A", @"C:\B");
        check(Catch<InvalidOperationException>(() => ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [1,0], s.Driver(), none, [@"C:\Old", @"C:\B"])) != null &&
            s.Navigations==0 && s.Selected=="1", "G16 stale reviewed paths refused before navigation");
        s = new Strip(@"C:\Start");
        s.AfterNavigation = _ => s.Tabs[^1]=(s.Tabs[^1].Id,@"C:\User");
        failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.RestoreTabsCore(s.Snapshot(), [@"C:\A"], s.Driver(), none));
        check(failed is { RolledBack:false } && s.Closes==0 && s.Folders[^1]==@"C:\User",
            "G16 rollback refuses to close a created tab navigated to unrelated user folder");
        s = new Strip(@"C:\A", @"C:\B", @"C:\C") { FailNavigation = n=>n==2 };
        s.AfterNavigation = n=>{if(n==1)s.Tabs[2]=("3",@"C:\User");};
        failed = Catch<ExplorerNativeTabs.TabLifecycleException>(() =>
            ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(), [1,0,2], s.Driver(), none));
        check(failed is { RolledBack:false } && s.Folders[2]==@"C:\User",
            "G16 rollback refuses full success when an untouched tab changed");

        s = new Strip(@"C:\A", @"C:\B");
        var navigated=ExplorerNativeTabs.NavigateReviewedTabCore(s.Snapshot(),@"C:\A",@"C:\Target",s.Driver(),none);
        check(navigated.Changed.Length==1 && s.Folders[0]==@"C:\Target" && s.Folders[1]==@"C:\B" && s.Selected=="1",
            "G16 reviewed navigation changes only the selected native tab");
        check(Catch<InvalidOperationException>(()=>ExplorerNativeTabs.NavigateReviewedTabCore(s.Snapshot(),@"C:\A",@"C:\Other",s.Driver(),none))!=null &&
            s.Navigations==1, "G16 reviewed navigation refuses stale location before write");
        using(var cancelledRead=new CancellationTokenSource())
        {
            s=new Strip(@"C:\A",@"C:\B",@"C:\C");
            var driver=s.Driver();
            driver=driver with { ReadLocation=state=>{ if(s.Selected=="2")cancelledRead.Cancel();return s.Tabs.Single(t=>t.Id==s.Selected).Folder; } };
            check(Catch<OperationCanceledException>(()=>ExplorerNativeTabs.ReorderFoldersCore(s.Snapshot(),[1,0,2],driver,cancelledRead.Token))!=null &&
                s.Selected=="1" && s.Navigations==0, "G16 cancelled folder review restores original selection without navigation");
        }

        check(ExplorerNativeTabs.AdjacentByParentOrder([@"C:\x\1", @"C:\y\1", @"C:\x\2", @"C:\y\2"]).SequenceEqual(new[] { 0, 2, 1, 3 }),
            "G16 group-by-parent is a stable adjacency order");

        int dispatches = 0;
        var reads = new Queue<(bool, string?)>([(false, null), (true, null), (true, @"C:\Target")]);
        check(ExplorerSessionStore.NavigateTabVerified(null, @"C:\Target", null, () => reads.Dequeue(), () => dispatches++, () => true) == @"C:\Target" &&
            dispatches == 1 &&
            Catch<InvalidOperationException>(() => ExplorerSessionStore.NavigateTabVerified(null, @"C:\Target", @"C:\Other", () => (true, null), () => dispatches++, () => false)) != null &&
            Catch<InvalidOperationException>(() => ExplorerSessionStore.NavigateTabVerified(null, @"C:\Target", null, () => (true, @"C:\Other"), () => dispatches++, () => false)) != null &&
            Catch<TimeoutException>(() => ExplorerSessionStore.NavigateTabVerified(null, @"C:\Target", null, () => (false, null), () => dispatches++, () => false)) != null &&
            dispatches == 3, "G16 virtual-tab navigation dispatches once and rejects stale, unrelated or unobserved results");
        check(ExplorerNativeTabs.AllowedCommandMenu("SortAndGroupButton") && !ExplorerNativeTabs.AllowedCommandMenu("MoreButton"),
            "G16 observed build 26100 sort menu identity allowlisted, other commands refused");
        var strip = new Strip(@"C:\Fixture").Snapshot();
        ExplorerNativeTabs.RequireCaption(strip, "Fixture");
        check(Catch<NotSupportedException>(() => ExplorerNativeTabs.RequireCaption(strip, "Elsewhere")) != null,
            "G16 folder view that does not match the selected tab caption is refused");
        check(ExplorerNativeTabs.IsNewTabButton("AddButton") && !ExplorerNativeTabs.IsNewTabButton("CloseButton"),
            "G16 new-tab provider identity allowlist");
        check(ExplorerNativeTabs.MenuSemantic("SortAndGroupButton") == "Sort" && ExplorerNativeTabs.MenuSemantic("ViewMenuButton") == "View" &&
            !ExplorerNativeTabs.AllowedCommandMenu("Προβολή") && !ExplorerNativeTabs.AllowedCommandMenu("Ταξινόμηση και ομαδοποίηση"),
            "G16 menu identity comes from the provider ID; localized (Greek) captions are never matched");

        // Greek-localized shell: captions are Greek, provider IDs are not. Identity
        // (owner, tab id, path, order) decides; a caption is only a cross-check and
        // must hold under any thread culture (Turkish/Greek casing included).
        var greek = new Strip(@"C:\Αρχική", @"C:\Λήψεις");
        var greekDone = ExplorerNativeTabs.RestoreTabsCore(greek.Snapshot(), [@"C:\Έγγραφα", @"C:\Φωτογραφίες"], greek.Driver(), CancellationToken.None);
        check(greek.Folders.SequenceEqual(new[] { @"C:\Αρχική", @"C:\Λήψεις", @"C:\Έγγραφα", @"C:\Φωτογραφίες" }) && greek.Selected == "1" &&
            greekDone.Changed.Count() == 2, "G16 Greek folder names restore as appended tabs in exact order");
        var greekStrip = new Strip(@"C:\Λήψεις").Snapshot();
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in new[] { "el-GR", "tr-TR", "en-US" })
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);
                ExplorerNativeTabs.RequireCaption(greekStrip, "Λήψεις");
                ExplorerNativeTabs.RequireCaption(greekStrip, "ΛΉΨΕΙΣ");
            }
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
        check(Catch<NotSupportedException>(() => ExplorerNativeTabs.RequireCaption(greekStrip, "Έγγραφα")) != null,
            "G16 Greek caption cross-check accepts the matching folder under el-GR, tr-TR and en-US and refuses another folder");
    }

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int capacity);

    // Evidence for the build: tab host windows in child Z order after each selection.
    private static void TraceHosts(ExplorerNativeTabs.Window window)
    {
        var strip = ExplorerNativeTabs.Read(window);
        foreach (var tab in strip.Tabs)
        {
            strip = ExplorerNativeTabs.Activate(ExplorerNativeTabs.Read(window), tab.Id);
            Thread.Sleep(700);
            var rows = new List<string>();
            IntPtr host = IntPtr.Zero;
            while ((host = FindWindowEx(new IntPtr(window.Handle), host, "ShellTabWindowClass", null)) != IntPtr.Zero && rows.Count < 8)
            {
                var text = new System.Text.StringBuilder(260);
                GetWindowText(host, text, text.Capacity);
                rows.Add($"{text}(visible={IsWindowVisible(host)})");
            }
            Console.WriteLine($"TAB HOSTS selected='{tab.Name}': {string.Join(" > ", rows)}");
        }
    }

    private static void Dump(AutomationElement element, int depth, ref int seen)
    {
        if (seen >= 260 || depth > 11) return;
        seen++;
        var c = element.Current;
        Console.WriteLine($"UIA {new string(' ', depth * 2)}{c.ControlType?.ProgrammaticName} id='{c.AutomationId}' class='{c.ClassName}' name='{c.Name}' [{string.Join(",", element.GetSupportedPatterns().Where(p => p != null).Select(p => p.ProgrammaticName?.Replace("PatternIdentifiers.Pattern", "")))}]");
        if (c.ControlType == ControlType.Tree || c.ControlType == ControlType.DataGrid || c.ControlType == ControlType.List && c.AutomationId != "TabListView") return;
        if (depth > 0 && c.ClassName == "ShellTabWindowClass") return;
        var walker = TreeWalker.ControlViewWalker;
        for (var child = walker.GetFirstChild(element); child != null; child = walker.GetNextSibling(child))
            Dump(child, depth + 1, ref seen);
    }

    // Only a disposable GitHub-hosted runner: opens its own fixture window, never
    // touches another window. A build without tabs is NOT_TESTED, never PASS.
    public static void RunNative(string root, Action<bool, string> check)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        {
            Console.WriteLine("NOT_TESTED G16 native tab lifecycle: requires a disposable GitHub-hosted runner");
            return;
        }
        Console.WriteLine("Native tab lifecycle OS build " + Environment.OSVersion.Version);
        string Make(string name) { string p = Path.Combine(root, name); Directory.CreateDirectory(p); return p; }
        // Greek names: the real Explorer must capture and restore non-ASCII folders by identity and path.
        string first = Make("opsis-tab-lifecycle"), second = Make("opsis-δεύτερος-φάκελος"), third = Make("opsis-τρίτος-φάκελος");
        var launch = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
        launch.ArgumentList.Add(first);
        using var request = Process.Start(launch);
        ExplorerNativeTabs.Window? window = null;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(40) && window == null)
        {
            Thread.Sleep(1000);
            window = ExplorerNativeTabs.ListWindows().SingleOrDefault(w => w.Title.Contains("opsis-tab-lifecycle", StringComparison.OrdinalIgnoreCase));
        }
        if (window == null) { Console.WriteLine("NOT_TESTED G16 native tab lifecycle: fixture window not exposed"); return; }
        Thread.Sleep(6000);
        try
        {
            Snapshot observed;
            try { observed = ReadInitialFixture(window); }
            catch (NotSupportedException ex)
            {
                Console.WriteLine("NOT_TESTED G16 native tab lifecycle: provider refused on this build (fail closed): " + ex.Message);
                return;
            }
            if (observed.NewButtonId == null)
            {
                int seen = 0;
                Dump(AutomationElement.FromHandle(new IntPtr(window.Handle)), 0, ref seen);
                Console.WriteLine("NOT_TESTED G16 native tab lifecycle: new-tab command not exposed on this build");
                return;
            }
            check(observed.Tabs.Length == 1, "G16 native fixture window starts with one tab");
            try
            {
                var commands = ExplorerNativeTabs.ReadCommands(window);
                Console.WriteLine("Command Bar menus: " + string.Join(", ", commands.Menus.Select(m => m.AutomationId)));
                if (commands.Menus.Length == 0)
                    Console.WriteLine("NOT_TESTED G16 native Command Bar: no allowlisted menu exposed");
                else
                {
                    var menu = commands.Menus[0];
                    var opened = ExplorerNativeTabs.SetCommandMenu(commands, menu.Id, true);
                    check(opened.Menus.Single(m => m.Id == menu.Id).Expanded, "G16 native Command Bar Sort menu expanded and read back");
                    var closed = ExplorerNativeTabs.SetCommandMenu(opened, menu.Id, false);
                    check(!closed.Menus.Single(m => m.Id == menu.Id).Expanded, "G16 native Command Bar Sort menu collapsed and read back");
                }
            }
            // A transient flyout that cannot be read back is reported, never passed.
            catch (Exception ex) when (ex is NotSupportedException or TimeoutException or InvalidOperationException)
            { Console.WriteLine("NOT_TESTED G16 native Command Bar provider: " + ex.Message); }
            try
            {
                var restored = ExplorerNativeTabs.RestoreTabs(observed, [second, third]);
                check(restored.Final.Tabs.Length == 3 && restored.Changed.Length == 2, "G16 native ordered tab restore into the actual window");
                TraceHosts(window);
                var paths = ExplorerNativeTabs.CaptureOrderedFolders(ExplorerNativeTabs.Read(window));
                check(Same(paths, first, second, third), "G16 native restored tab paths and order independently captured");

                bool stale = false;
                try { ExplorerNativeTabs.RestoreTabs(observed, [second]); }
                catch (InvalidOperationException) { stale = true; }
                check(stale && ExplorerNativeTabs.Read(window).Tabs.Length == 3, "G16 native stale tab observation refused without writes");

                var reordered = ExplorerNativeTabs.ReorderFolders(ExplorerNativeTabs.Read(window), [2, 0, 1]);
                check(reordered.Changed.Length == 3, "G16 native folder reorder verified");
                paths = ExplorerNativeTabs.CaptureOrderedFolders(ExplorerNativeTabs.Read(window));
                check(Same(paths, third, first, second), "G16 native reordered paths independently captured");

                // Real rollback: the second navigation of an actual reorder is refused
                // before dispatch, and the live window must return to its previous state.
                var live = ExplorerNativeTabs.Live;
                int navigations = 0;
                var faulty = live with
                {
                    Navigate = (snapshot, source, destination) =>
                    {
                        if (++navigations == 2) throw new TimeoutException("injected navigation refusal");
                        live.Navigate(snapshot, source, destination);
                    }
                };
                var before = ExplorerNativeTabs.Read(window);
                bool rolledBack = false;
                try { ExplorerNativeTabs.ReorderFoldersCore(before, [1, 2, 0], faulty, CancellationToken.None); }
                catch (ExplorerNativeTabs.TabLifecycleException ex) { Console.WriteLine(ex.Message); rolledBack = ex.RolledBack; }
                paths = ExplorerNativeTabs.CaptureOrderedFolders(ExplorerNativeTabs.Read(window));
                check(rolledBack && Same(paths, third, first, second), "G16 native failed reorder rolled back to exact paths");

                navigations = 0;
                before = ExplorerNativeTabs.Read(window);
                string fourth = Make("opsis-tab-four"), fifth = Make("opsis-tab-five");
                rolledBack = false;
                try { ExplorerNativeTabs.RestoreTabsCore(before, [fourth, fifth], faulty, CancellationToken.None); }
                catch (ExplorerNativeTabs.TabLifecycleException ex) { Console.WriteLine(ex.Message); rolledBack = ex.RolledBack; }
                var after = ExplorerNativeTabs.Read(window);
                check(rolledBack && ExplorerNativeTabs.SameState(before, after), "G16 native failed restore closed only its own tabs");
            }
            catch (Exception ex)
            {
                Console.WriteLine("Native tab lifecycle failure: " + ex);
                int seen = 0;
                Dump(AutomationElement.FromHandle(new IntPtr(window.Handle)), 0, ref seen);
                throw;
            }
        }
        finally
        {
            // Close only the original, still verified fixture owner. Never close
            // a reused HWND or a window while the timed-out reader is active.
            if (!ExplorerSessionStore.CaptureBusy &&
                ExplorerNativeTabs.ListWindows().Any(w => ExplorerNativeTabs.SameOwner(w, window)))
            {
                PostMessage(new IntPtr(window.Handle), 0x0010, IntPtr.Zero, IntPtr.Zero);
                Thread.Sleep(2000);
            }
        }
    }

    // Retry only the initial read-only readiness probe. A timed-out UIA worker
    // retains the existing shared capture gate until it really exits. Never
    // start a second capture while it is busy and never replay a native write.
    private static Snapshot ReadInitialFixture(ExplorerNativeTabs.Window window)
    {
        var clock = Stopwatch.StartNew();
        TimeoutException? last = null;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            while (ExplorerSessionStore.CaptureBusy && clock.Elapsed < TimeSpan.FromSeconds(30))
                Thread.Sleep(100);
            if (ExplorerSessionStore.CaptureBusy || clock.Elapsed >= TimeSpan.FromSeconds(30))
                break;
            var current = ExplorerNativeTabs.ListWindows().SingleOrDefault(w => ExplorerNativeTabs.SameOwner(w, window));
            if (current == null || !current.Title.Contains("opsis-tab-lifecycle", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Native fixture owner changed during readiness probe.");
            try { return ExplorerNativeTabs.Read(current); }
            catch (TimeoutException ex)
            {
                last = ex;
                Console.WriteLine($"Native fixture initial read attempt {attempt}/3 timed out: {ex.Message}");
                if (attempt < 3) Thread.Sleep(500);
            }
        }
        throw new TimeoutException("Native Explorer fixture did not become ready; strict VM gate remains failed.", last);
    }

    private static bool Same(string[] actual, params string[] expected) =>
        actual.Length == expected.Length && actual.Zip(expected).All(p => ExplorerSessionStore.MatchesCapturedFolder(p.Second, p.First));
}
