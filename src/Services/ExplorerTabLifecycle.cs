using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;

namespace MotionDesk.Services;

/// <summary>
/// Multi-step tab operations composed only from the verified single steps of this
/// owner (read, select, create, close, navigate). Windows exposes no supported
/// call to move a tab or to group tabs: reordering moves folder locations between
/// the existing tab positions, grouping only makes related folders adjacent.
/// Every step is checked against exact tab identities, order and selection. Any
/// change that this operation did not make stops it, and then nothing is undone.
/// </summary>
public static partial class ExplorerNativeTabs
{
    public const int MaximumLifecycleTabs = 16;
    private const int SettleMs = 4000;

    public sealed record TabFolder(string TabId, string Folder);
    public sealed record LifecycleResult(Snapshot Final, TabFolder[] Changed);

    public sealed class TabLifecycleException : InvalidOperationException
    {
        /// <summary>True only when the original tabs, folders and selection were verified again.</summary>
        public bool RolledBack { get; }
        public TabLifecycleException(string message, bool rolledBack, Exception inner) : base(message, inner) =>
            RolledBack = rolledBack;
    }

    internal sealed record TabDriver(Func<Snapshot,Snapshot> Read, Func<Snapshot,Snapshot> Create,
        Func<Snapshot,string,Snapshot> Activate, Func<Snapshot,string,Snapshot> Close,
        Func<Snapshot,string?> ReadLocation, Action<Snapshot,string?,string> Navigate,
        Action<string> RequireFolder);

    private static string SelectedId(Snapshot s) => s.Tabs.Single(t=>t.Selected).Id;

    // Captions follow the folder and settle late, so identity (not text) decides.
    internal static bool SameState(Snapshot a, Snapshot b) =>
        SameOwner(a.Owner,b.Owner) && a.GroupId==b.GroupId &&
        a.Tabs.Select(t=>t.Id).SequenceEqual(b.Tabs.Select(t=>t.Id)) &&
        a.Tabs.Count(t=>t.Selected)==1 && b.Tabs.Count(t=>t.Selected)==1 && SelectedId(a)==SelectedId(b);

    private static Snapshot Verify(TabDriver driver, Snapshot known)
    {
        var now=driver.Read(known);
        if(!SameState(known,now))
            throw new InvalidOperationException("Tabs or selection changed outside this operation.");
        return now;
    }

    private static Snapshot Select(TabDriver driver, Snapshot known, string id)
    {
        var current=Verify(driver,known);
        if(SelectedId(current)==id)return current;
        var after=driver.Activate(current,id);
        if(!SameOwner(known.Owner,after.Owner) || after.GroupId!=known.GroupId || SelectedId(after)!=id ||
            !after.Tabs.Select(t=>t.Id).SequenceEqual(known.Tabs.Select(t=>t.Id)))
            throw new InvalidOperationException("Tab selection or order not verified.");
        return after;
    }

    private static bool SameFolderLocation(string expected, string? actual) =>
        actual!=null && ExplorerSessionStore.MatchesCapturedFolder(expected,actual);

    private static bool SameOptionalFolder(string? expected,string? actual) =>
        expected==null ? actual==null : SameFolderLocation(expected,actual);

    internal static bool SameFolderOrder(IReadOnlyList<string> expected,IReadOnlyList<string> actual) =>
        expected.Count==actual.Count && Enumerable.Range(0,expected.Count).All(i=>SameFolderLocation(expected[i],actual[i]));

    private static void RequireStrip(Snapshot s)
    {
        if(s.Tabs.Length is <1 or >64 || s.Tabs.Count(t=>t.Selected)!=1 || s.Tabs.Any(t=>!t.Enabled) ||
            s.Tabs.Select(t=>t.Id).Distinct(StringComparer.Ordinal).Count()!=s.Tabs.Length)
            throw new NotSupportedException("Tab operations require distinct enabled native tabs.");
    }

    private static string[] RequireFolders(IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var list=folders.ToArray();
        if(list.Length is <1 or >MaximumLifecycleTabs || list.Any(p=>!ExplorerSessionStore.IsLocalFolderSyntax(p)))
            throw new ArgumentException("Choose 1–16 local folders.",nameof(folders));
        for(int i=0;i<list.Length;i++)
            for(int k=i+1;k<list.Length;k++)
                if(ExplorerSessionStore.MatchesCapturedFolder(list[i],list[k]))
                    throw new ArgumentException("Duplicate folders cannot be verified as distinct tabs.",nameof(folders));
        return list;
    }

    internal static string[] MissingFolders(IReadOnlyList<string> requested, IReadOnlyList<string> existing)
    {
        var wanted = RequireFolders(requested);
        if (existing.Count > 64 || existing.Any(p => !ExplorerSessionStore.IsLocalFolderSyntax(p)))
            throw new InvalidOperationException("Existing local folders could not be verified.");
        return wanted.Where(p => !existing.Any(open => SameFolderLocation(p, open))).ToArray();
    }

    /// <summary>Appends one new tab per folder, in order, to the observed window.</summary>
    internal static LifecycleResult RestoreTabsCore(Snapshot expected, IReadOnlyList<string> folders,
        TabDriver driver, CancellationToken token)
    {
        var wanted=RequireFolders(folders);
        RequireStrip(expected);
        if(expected.NewButtonId==null)throw new NotSupportedException("Native new-tab command is not exposed on this build.");
        if(expected.Tabs.Length+wanted.Length>64)throw new InvalidOperationException("Maximum reviewed tabs reached.");
        // Refuse the whole request before the first write, not half way through.
        foreach(var folder in wanted)driver.RequireFolder(folder);
        token.ThrowIfCancellationRequested();
        var current=Verify(driver,expected);
        string original=SelectedId(expected);
        var created=new List<TabFolder>();
        var rollbackLocations=new Dictionary<string,(string? Initial,string? Destination)>(StringComparer.Ordinal);
        try
        {
            foreach(var folder in wanted)
            {
                token.ThrowIfCancellationRequested();
                // Select the last tab to support append and insert-after-selected providers.
                current=Select(driver,current,current.Tabs[^1].Id);
                var after=driver.Create(current);
                if(!NewTabObserved(current,after))
                    throw new InvalidOperationException("New tab was not verified.");
                string id=SelectedId(after);
                created.Add(new TabFolder(id,folder));
                bool appended=after.Tabs[^1].Id==id;
                current=after;
                if(!appended)throw new NotSupportedException("This Explorer inserts new tabs elsewhere; exact order cannot be restored.");
                current=Verify(driver,current);
                string? initial=driver.ReadLocation(current);
                rollbackLocations[id]=(initial,folder);
                driver.Navigate(current,initial,folder);
                current=Verify(driver,current);
                if(!SameFolderLocation(folder,driver.ReadLocation(current)))
                    throw new InvalidOperationException("New tab folder was not verified.");
            }
            // Final independent pass: every created tab, in strip order.
            if(!current.Tabs.Select(t=>t.Id).SequenceEqual(expected.Tabs.Select(t=>t.Id).Concat(created.Select(c=>c.TabId))))
                throw new InvalidOperationException("Final tab order differs.");
            foreach(var tab in created)
            {
                token.ThrowIfCancellationRequested();
                current=Select(driver,current,tab.TabId);
                if(!SameFolderLocation(tab.Folder,driver.ReadLocation(current)))
                    throw new InvalidOperationException("Final tab folder differs.");
            }
            current=Select(driver,current,original);
            return new LifecycleResult(Verify(driver,current),created.ToArray());
        }
        catch(Exception failure) when(failure is not OutOfMemoryException)
        {
            bool restored=false;
            try
            {
                // Only an unchanged strip may be unwound: an unknown tab or a different
                // selection means the user (or an uncertain dispatch) owns the window now.
                current=Verify(driver,current);
                for(int i=created.Count-1;i>=0;i--)
                {
                    if(!rollbackLocations.TryGetValue(created[i].TabId,out var locations))
                        throw new InvalidOperationException("Created tab location was not observed; close refused.");
                    current=Select(driver,current,created[i].TabId);
                    var actual=driver.ReadLocation(current);
                    if(!SameOptionalFolder(locations.Initial,actual) && !SameOptionalFolder(locations.Destination,actual))
                        throw new InvalidOperationException("Created tab has an unrelated folder; close refused.");
                    var after=driver.Close(current,created[i].TabId);
                    if(!CloseObserved(current,after,created[i].TabId))
                        throw new InvalidOperationException("Rollback close not verified.");
                    current=after;
                }
                current=Select(driver,current,original);
                restored=SameState(expected,Verify(driver,current));
            }
            catch(Exception ex) when(ex is not OutOfMemoryException)
            { RotatingLogger.Write("Explorer tab restore rollback refused: "+ex.GetType().Name); }
            throw new TabLifecycleException(failure.Message+(restored ? " Original tabs restored." :
                " Rollback not verified; review the Explorer window, nothing is retried."),restored,failure);
        }
    }

    /// <summary>
    /// order[position] = index of the folder (in the current strip order) that this
    /// position must show. Tabs keep their identity and history; locations move.
    /// </summary>
    internal static LifecycleResult ReorderFoldersCore(Snapshot expected, IReadOnlyList<int> order,
        TabDriver driver, CancellationToken token, IReadOnlyList<string>? reviewedFolders=null)
    {
        ArgumentNullException.ThrowIfNull(order);
        RequireStrip(expected);
        if(expected.Tabs.Length is <2 or >MaximumLifecycleTabs || order.Count!=expected.Tabs.Length ||
            !order.OrderBy(x=>x).SequenceEqual(Enumerable.Range(0,expected.Tabs.Length)))
            throw new ArgumentException("Choose an exact permutation of 2–16 tabs.",nameof(order));
        token.ThrowIfCancellationRequested();
        var current=Verify(driver,expected);
        string original=SelectedId(expected);
        var before=ReadFoldersCore(ref current,driver,token,original);
        if(reviewedFolders!=null && !SameFolderOrder(reviewedFolders,before))
            throw new InvalidOperationException("Reviewed folder order changed; review again before applying.");
        var after=order.Select(i=>before[i]).ToArray();
        foreach(var folder in after)driver.RequireFolder(folder);
        var moved=Enumerable.Range(0,before.Length).Where(i=>order[i]!=i).ToArray();
        if(moved.Length==0)return new LifecycleResult(current,[]);
        var ids=expected.Tabs.Select(t=>t.Id).ToArray();
        var attempted=new List<int>();
        try
        {
            foreach(int i in moved)
            {
                token.ThrowIfCancellationRequested();
                current=Select(driver,current,ids[i]);
                if(!SameFolderLocation(before[i],driver.ReadLocation(current)))
                    throw new InvalidOperationException("Tab folder changed outside this operation.");
                attempted.Add(i);
                driver.Navigate(current,before[i],after[i]);
                current=Verify(driver,current);
                if(!SameFolderLocation(after[i],driver.ReadLocation(current)))
                    throw new InvalidOperationException("Moved folder was not verified.");
            }
            for(int i=0;i<ids.Length;i++)
            {
                token.ThrowIfCancellationRequested();
                current=Select(driver,current,ids[i]);
                if(!SameFolderLocation(after[i],driver.ReadLocation(current)))
                    throw new InvalidOperationException("Final folder order differs.");
            }
            // The selection follows the folder the user was looking at.
            int was=Array.IndexOf(ids,original);
            current=Select(driver,current,ids[Array.IndexOf(order.ToArray(),was)]);
            return new LifecycleResult(Verify(driver,current),
                moved.Select(i=>new TabFolder(ids[i],after[i])).ToArray());
        }
        catch(Exception failure) when(failure is not OutOfMemoryException)
        {
            bool restored=false;
            try
            {
                current=Verify(driver,current);
                for(int k=attempted.Count-1;k>=0;k--)
                {
                    int i=attempted[k];
                    current=Select(driver,current,ids[i]);
                    string? actual=driver.ReadLocation(current);
                    if(SameFolderLocation(before[i],actual))continue;
                    if(!SameFolderLocation(after[i],actual))
                        throw new InvalidOperationException("Tab shows an unrelated folder; not overwritten.");
                    driver.Navigate(current,after[i],before[i]);
                    current=Verify(driver,current);
                    if(!SameFolderLocation(before[i],driver.ReadLocation(current)))
                        throw new InvalidOperationException("Rollback folder not verified.");
                }
                var restoredFolders=ReadFoldersCore(ref current,driver,CancellationToken.None,original);
                restored=SameFolderOrder(before,restoredFolders) && SameState(expected,Verify(driver,current));
            }
            catch(Exception ex) when(ex is not OutOfMemoryException)
            { RotatingLogger.Write("Explorer tab reorder rollback refused: "+ex.GetType().Name); }
            throw new TabLifecycleException(failure.Message+(restored ? " Original folder order restored." :
                " Rollback not verified; review the Explorer window, nothing is retried."),restored,failure);
        }
    }

    // Exact strip-ordered folders; read-only apart from verified selection changes.
    private static string[] ReadFoldersCore(ref Snapshot current, TabDriver driver, CancellationToken token, string original)
    {
        var folders=new List<string>();
        try
        {
            foreach(var tab in current.Tabs.ToArray())
            {
                token.ThrowIfCancellationRequested();
                current=Select(driver,current,tab.Id);
                string? folder=driver.ReadLocation(current);
                if(folder==null || !ExplorerSessionStore.IsLocalFolderSyntax(folder) ||
                    folders.Any(p=>ExplorerSessionStore.MatchesCapturedFolder(p,folder)))
                    throw new NotSupportedException("Virtual or duplicate folder tabs cannot be reordered.");
                folders.Add(folder);
            }
            return folders.ToArray();
        }
        finally
        {
            // Restore selection only while this operation still owns the strip.
            current=Select(driver,current,original);
        }
    }

    /// <summary>Stable permutation placing folders of the same parent next to each other.</summary>
    public static int[] AdjacentByParentOrder(IReadOnlyList<string> folders)
    {
        var list=RequireFolders(folders);
        static string Parent(string path)
        {
            string full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return Path.GetDirectoryName(full) ?? full;
        }
        return Enumerable.Range(0,list.Length).GroupBy(i=>Parent(list[i]),StringComparer.OrdinalIgnoreCase)
            .SelectMany(g=>g).ToArray();
    }

    // Live captions and the selected view settle shortly after a write. Wait for
    // two identical observations; observation only, bounded.
    private static Snapshot ReadSettled(Window owner)
    {
        var clock=Stopwatch.StartNew();
        Snapshot? previous=null;
        Exception? last=null;
        while(clock.ElapsedMilliseconds<SettleMs)
        {
            try
            {
                var now=Read(owner);
                if(previous!=null && SameObservation(previous,now))return now;
                previous=now;
            }
            catch(Exception ex) when(ex is NotSupportedException or ElementNotAvailableException) { previous=null; last=ex; }
            Thread.Sleep(200);
        }
        throw new TimeoutException("Explorer tabs did not settle; nothing is retried.",last);
    }

    // The single-step writes demand an identical observation, so take it immediately
    // before the call and require the same tab identities and selection as expected.
    private static Snapshot Fresh(Snapshot known)
    {
        var now=ReadSettled(known.Owner);
        if(!SameState(known,now))throw new InvalidOperationException("Tabs or selection changed outside this operation.");
        return now;
    }

    internal static readonly TabDriver Live = new(
        known=>ReadSettled(known.Owner),
        known=>Create(Fresh(known)),
        (known,id)=>Activate(Fresh(known),id),
        (known,id)=>Close(Fresh(known),id),
        known=>
        {
            Fresh(known);
            var location=ExplorerSessionStore.ReadSelectedTabLocation(known.Owner);
            RequireCaption(Fresh(known),location.Name);
            return location.Path;
        },
        (known,source,destination)=>
        {
            Fresh(known);
            ExplorerSessionStore.NavigateSelectedTab(known.Owner,source,destination);
        },
        folder=>
        {
            if(!ExplorerSessionStore.IsLocalFolderPath(folder) || !Directory.Exists(folder) ||
                !PackagePaths.IsExistingUnlinkedPath(Path.GetPathRoot(folder)!,folder))
                throw new InvalidOperationException("Folder unavailable or linked: "+folder);
        });

    public static LifecycleResult RestoreTabs(Snapshot expected, IReadOnlyList<string> folders, CancellationToken token=default) =>
        Exclusive(()=>RestoreTabsCore(expected,folders,Live,token));

    public static LifecycleResult ReorderFolders(Snapshot expected, IReadOnlyList<int> order, CancellationToken token=default) =>
        Exclusive(()=>ReorderFoldersCore(expected,order,Live,token));

    // One reviewed navigation through the existing driver. No replay if the
    // provider times out or the user changes selection during the operation.
    internal static LifecycleResult NavigateReviewedTabCore(Snapshot expected, string source, string destination,
        TabDriver driver, CancellationToken token)
    {
        RequireStrip(expected);
        if(!ExplorerSessionStore.IsLocalFolderSyntax(source) || !ExplorerSessionStore.IsLocalFolderSyntax(destination))
            throw new ArgumentException("Choose local folders.");
        driver.RequireFolder(destination);
        token.ThrowIfCancellationRequested();
        var current=Verify(driver,expected);
        if(!SameFolderLocation(source,driver.ReadLocation(current)))
            throw new InvalidOperationException("Selected tab folder changed; review again.");
        if(SameFolderLocation(source,destination))return new LifecycleResult(current,[]);
        token.ThrowIfCancellationRequested();
        driver.Navigate(current,source,destination);
        current=Verify(driver,current);
        if(!SameFolderLocation(destination,driver.ReadLocation(current)))
            throw new InvalidOperationException("Native folder result uncertain; refresh without retry.");
        return new LifecycleResult(Verify(driver,current),[new TabFolder(SelectedId(current),destination)]);
    }

    public static LifecycleResult NavigateReviewedTab(Snapshot expected,string source,string destination,CancellationToken token=default) =>
        Exclusive(()=>NavigateReviewedTabCore(expected,source,destination,Live,token));

    public static LifecycleResult ReorderReviewedFolders(Snapshot expected, IReadOnlyList<int> order,
        IReadOnlyList<string> reviewedFolders, CancellationToken token=default)
    {
        var reviewed=RequireFolders(reviewedFolders);
        var permutation=order.ToArray();
        return Exclusive(()=>ReorderFoldersCore(expected,permutation,Live,token,reviewed));
    }

    private static int _lifecycleBusy;
    private static T Exclusive<T>(Func<T> work)
    {
        if(Interlocked.CompareExchange(ref _lifecycleBusy,1,0)!=0)
            throw new InvalidOperationException("An Explorer tab operation is already running.");
        try { return work(); }
        finally { Volatile.Write(ref _lifecycleBusy,0); }
    }
}
