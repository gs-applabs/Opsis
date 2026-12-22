using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.Widgets;
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool restart = args.Length == 2 && args[1] == "--explorer-restart";
        if(args.Length!=1 && !restart) return 2;
        if (restart && (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted" ||
            Environment.GetEnvironmentVariable("OPSIS_E2E") != "1"))
            throw new InvalidOperationException("Explorer restart fixture is restricted to an explicitly enabled GitHub-hosted disposable VM.");
        var report=Path.GetFullPath(args[0]);
        var root=Path.Combine(Path.GetTempPath(),"opsis-taskbar-vm-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("OPSIS_APPDATA",root);
        var results=new List<string>();
        void Check(bool condition,string name)
        {
            if(!condition) throw new InvalidOperationException(name);
            results.Add(name); Console.WriteLine("PASS "+name);
        }
        try
        {
            Application.EnableVisualStyles();
            Check(!WindowsUpdateGuard.EvaluateStartup(),"fresh compatibility baseline");
            var profile=OpsisTaskbarDesigner.Default;
            Check(!profile.HoverPreview,"hover off by default");
            profile.ThumbnailStyle="Compact"; profile.HoverPreview=true;
            OpsisTaskbarDesigner.Save(profile);
            Check(OpsisTaskbarDesigner.Read().HoverPreview,"global profile round trip");
            OpsisTaskbarDesigner.SaveMonitorProfile("vm-test",profile);
            Check(OpsisTaskbarDesigner.ReadMonitorProfiles().TryGetValue("vm-test",out var saved) && saved.HoverPreview,"monitor profile round trip");
            using var source=new Form { Text="OPSIS Taskbar VM source",Size=new Size(400,220),StartPosition=FormStartPosition.CenterScreen };
            source.Show(); Application.DoEvents();
            var hwnd=source.Handle; var identity=TaskbarWindowPreview.Identity(hwnd);
            Check(TaskbarWindowPreview.MatchesWindow(hwnd,identity.Pid,identity.Thread),"real HWND identity");
            var work=Screen.FromControl(source).WorkingArea;
            var anchor=new Rectangle(work.Left+10,work.Bottom-44,140,40);
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Compact",expectedPid:identity.Pid,expectedThread:identity.Thread+1);
            Check(TaskbarWindowPreview.CurrentForTest==null,"stale identity rejected");
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Compact",hover:true,expectedPid:identity.Pid,expectedThread:identity.Thread);
            Application.DoEvents();
            var preview=TaskbarWindowPreview.CurrentForTest ?? throw new Exception("Hover preview missing");
            Check(preview.Visible && preview.HoverMode && preview.ThumbnailAttached,"real DWM hover thumbnail");
            TaskbarWindowPreview.CloseHoverOutside(anchor.Location);
            Check(ReferenceEquals(preview,TaskbarWindowPreview.CurrentForTest),"hover remains inside anchor");
            TaskbarWindowPreview.CloseHoverOutside(new Point(work.Left-100,work.Top-100));
            Check(TaskbarWindowPreview.CurrentForTest==null && !preview.ThumbnailAttached,"hover closes and releases DWM handle");
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Large");
            Application.DoEvents();
            var explicitPreview=TaskbarWindowPreview.CurrentForTest ?? throw new Exception("Explicit preview missing");
            Check(explicitPreview.Visible && !explicitPreview.HoverMode && explicitPreview.ThumbnailAttached,"explicit large DWM preview");
            TaskbarWindowPreview.Open(hwnd,source.Text,anchor,"Compact",hover:true);
            Check(ReferenceEquals(explicitPreview,TaskbarWindowPreview.CurrentForTest),"hover preserves explicit preview");
            source.Close(); Application.DoEvents(); TaskbarWindowPreview.ValidateCurrent();
            Check(TaskbarWindowPreview.CurrentForTest==null && !explicitPreview.ThumbnailAttached,"destroyed source closes explicit preview");
            using var memberA=new Form{Text="OPSIS group A",Size=new Size(300,180)};
            using var memberB=new Form{Text="OPSIS group B",Size=new Size(320,190)};
            memberA.Show();memberB.Show();Application.DoEvents();
            var aIdentity=TaskbarWindowPreview.Identity(memberA.Handle);
            var bIdentity=TaskbarWindowPreview.Identity(memberB.Handle);
            var targets=new[]{
                new HistoricalTaskGroups.Target(memberA.Handle,aIdentity.Pid,aIdentity.Thread,memberA.Text),
                new HistoricalTaskGroups.Target(memberB.Handle,bIdentity.Pid,bIdentity.Thread,memberB.Text)};
            var stale=new[]{targets[0],targets[1] with {Thread=targets[1].Thread+1}};
            Check(!TaskbarWindowPreview.OpenGroup(stale,anchor,"Compact","7")&&TaskbarWindowPreview.CurrentForTest==null,
                "group rejects stale member identity");
            Check(TaskbarWindowPreview.OpenGroup(targets,anchor,"Compact","7",hover:true),"group preview admitted");
            Application.DoEvents();
            var groupPreview=TaskbarWindowPreview.CurrentForTest??throw new InvalidOperationException("Group preview missing");
            Check(groupPreview.Visible&&groupPreview.HoverMode&&groupPreview.GroupCount==2&&groupPreview.AttachedCount==2,
                "two real compositor thumbnails attached to same popup");
            TaskbarWindowPreview.CloseHoverOutside(anchor.Location);
            Check(ReferenceEquals(groupPreview,TaskbarWindowPreview.CurrentForTest),"group hover retains anchor");
            memberB.Close();Application.DoEvents();TaskbarWindowPreview.ValidateCurrent();
            Check(TaskbarWindowPreview.CurrentForTest==null&&groupPreview.AttachedCount==0,
                "destroyed group member closes popup and releases every DWM handle");
            Check(!TaskbarWindowPreview.OpenGroup(targets,anchor,"Large","7"),"closed group member refused");
            memberA.Close();
            var captures=new List<object>();
            if (restart) RunExplorerRestart(Check,Path.Combine(Path.GetDirectoryName(report)!,"float-runtime-evidence"),captures);
            File.WriteAllText(report,JsonSerializer.Serialize(new{passed=true,results,captures,source=Environment.GetEnvironmentVariable("GITHUB_SHA")},new JsonSerializerOptions{WriteIndented=true}));
            return 0;
        }
        catch(Exception ex)
        {
            Console.Error.WriteLine(ex);
            File.WriteAllText(report,JsonSerializer.Serialize(new{passed=false,results,error=ex.ToString()}));
            return 1;
        }
        finally { ReplacementTaskbar.Stop(); DeskStripHostEngine.CloseForExitIfCreated(); TaskbarWindowPreview.CloseCurrent(); try { Directory.Delete(root,true); } catch {} }
    }

    private static void RunExplorerRestart(Action<bool,string> check,string captureDirectory,List<object> captures)
    {
        // The test alone restarts Explorer; production code only observes identity.
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var old = ReplacementTaskbar.ReadNativeShellIdentity();
        check(old.Handle != IntPtr.Zero && old.Pid != 0 && IsWindowVisible(old.Handle),
            "real visible Windows tray before restart");
        using var shell = Process.GetProcessById(checked((int)old.Pid));
        using var current = Process.GetCurrentProcess();
        check(shell.SessionId == current.SessionId &&
            string.Equals(shell.MainModule?.FileName, explorer, StringComparison.OrdinalIgnoreCase),
            "verified native shell image and same disposable interactive session");
        RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.ReplacementTaskbar | SessionBackgroundService.DeskStrip);
        var dock = DeskStripHostEngine.Instance;
        dock.UpdateSettings(s => { s.AutoHide = false; s.HideOnFullscreen = false; s.AllMonitors = false; s.Paths.Clear(); s.ShowRunning = false; });
        dock.OpenDock(persistStartup: false);
        ShellAuthorityManager.SetReplacementPreference(true);
        foreach (var side in new[] { DockPosition.Left, DockPosition.Right })
        foreach (bool floating in new[] { false, true })
        {
            var profile = OpsisTaskbarDesigner.Default;
            profile.Edge = side.ToString(); profile.Floating = floating;
            OpsisTaskbarDesigner.Save(profile);
            dock.UpdateSettings(s => s.Position = side);
            ReplacementTaskbar.RefreshSettings();
            // The swept reservation may temporarily suppress FLOAT while the
            // dock animates between edges. A previously visible bar on the
            // other edge is not evidence that the new configuration settled.
            var settle = Stopwatch.StartNew();
            bool separated = false;
            while (settle.Elapsed < TimeSpan.FromSeconds(8))
            {
                Application.DoEvents();
                var reservations = DeskStripHostEngine.TaskbarReservations();
                var visible = ReplacementTaskbar.OverlayWindowsForTest().Where(x => x.Visible).ToArray();
                var owner=dock.PrimaryOwner;
                bool dockSettled=false;
                if(owner is {Visible:true})
                {
                    var work=Screen.FromControl(owner).WorkingArea;
                    var expectedDock=DeskStripEdge.FitDock(work,side,owner.Height,owner.Width);
                    dockSettled=owner.Bounds==expectedDock;
                }
                var nativeBounds=ReplacementTaskbar.ReadNativeTaskbarBounds();
                bool exact=visible.Length>0&&visible.All(bar=>
                {
                    var screen=Screen.FromControl(bar);
                    var native=nativeBounds.FirstOrDefault(b=>Screen.FromRectangle(b).DeviceName==screen.DeviceName);
                    // DynamicSize is false for this fixture, so the actual
                    // item count does not affect the expected bounds.
                    var wanted=OpsisTaskbarDesigner.CalculateBounds(profile,screen.Bounds,screen.WorkingArea,native,0);
                    var expected=ShellAuthorityManager.ResolveOverlay(profile,wanted,screen.WorkingArea,reservations);
                    return !expected.IsEmpty&&bar.Bounds==expected&&screen.WorkingArea.Contains(bar.Bounds)&&
                        bar.Height>bar.Width;
                });
                separated = dock.IsEnabled && dockSettled && reservations.Count > 0 && exact &&
                    visible.All(bar => reservations.All(reservation => !bar.Bounds.IntersectsWith(reservation)));
                if (separated) break;
                Thread.Sleep(50);
            }
            string state=floating?"FLOAT":"attached";
            check(separated, "real "+state+" " + side + " shares edge without overlap");
            var settledDock=dock.PrimaryOwner!;
            var settledScreen=Screen.FromControl(settledDock);
            var bars=ReplacementTaskbar.OverlayWindowsForTest().Where(b=>b.Visible&&
                Screen.FromControl(b).DeviceName==settledScreen.DeviceName).ToArray();
            check(bars.Length==1,"real "+state+" "+side+" one overlay on dock monitor");
            var bar=bars[0];
            // Actual cropped display pixels, only inside this explicitly
            // isolated hosted-VM fixture. No screenshot of a user's desktop.
            var crop=Rectangle.Intersect(settledScreen.Bounds,Rectangle.Union(settledDock.Bounds,bar.Bounds));
            string name=$"{state.ToLowerInvariant()}-{side.ToString().ToLowerInvariant()}.png";
            try
            {
                if(crop.Width<=0||crop.Height<=0||crop.Width>4096||crop.Height>2160)
                    throw new InvalidOperationException("Capture outside bounded VM evidence region.");
                Directory.CreateDirectory(captureDirectory);
                using var bitmap=new Bitmap(crop.Width,crop.Height);
                using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(crop.Location,Point.Empty,crop.Size);
                bitmap.Save(Path.Combine(captureDirectory,name),System.Drawing.Imaging.ImageFormat.Png);
                captures.Add(new{state,edge=side.ToString(),captured=true,file=name,dock=settledDock.Bounds,bar=bar.Bounds,crop});
            }
            catch(Exception ex)
            {
                // Capture failure is distinct from geometry failure, never
                // fabricate a successful image or weaken the live assertions.
                captures.Add(new{state,edge=side.ToString(),captured=false,error=ex.GetType().Name,dock=settledDock.Bounds,bar=bar.Bounds,crop});
                Console.WriteLine("Visual capture unavailable: "+name+" "+ex.GetType().Name);
            }
        }
        var originalBars = ReplacementTaskbar.OverlayWindowsForTest();
        check(originalBars.Length > 0 && originalBars.Any(x => x.Visible) &&
            ReplacementTaskbar.ShellIdentityForTest == old, "actual companion overlay bound to original shell");
        // Exercise the real popup owned by the visible overlay, not a second launcher.
        var startBar = originalBars.First(x => x.Visible);
        var startScreen = Screen.FromControl(startBar);
        check(ReplacementTaskbar.OpenStartForScreen(startScreen), "actual Start invocation admitted on current shell");
        var startPopup = DesktopLauncher.StartWindowForTest;
        check(startPopup != null && startPopup.Visible && startScreen.WorkingArea.Contains(startPopup.Bounds), "real Start popup fits owner working area");
        DesktopLauncher.CloseStartForDisplay("nonexistent-fixture-display");
        check(ReferenceEquals(startPopup, DesktopLauncher.StartWindowForTest), "unrelated display cannot close real Start popup");
        DesktopLauncher.CloseStartForDisplay(startScreen.DeviceName);
        check(DesktopLauncher.StartWindowForTest == null, "owning display closes real Start popup");
        check(ReplacementTaskbar.OpenStartForScreen(startScreen), "Start reopens on same shell generation");
        bool killed = false;
        try
        {
            shell.Kill();
            killed = true;
            check(shell.WaitForExit(10000), "original Explorer process exited");
            var clock = Stopwatch.StartNew();
            bool launchAttempted = false;
            (IntPtr Handle, uint Pid) next = default;
            while(clock.Elapsed < TimeSpan.FromSeconds(45))
            {
                Application.DoEvents(); // existing owner timer, not a second runtime engine
                next = ReplacementTaskbar.ReadNativeShellIdentity();
                if (next.Handle != IntPtr.Zero && next.Pid != 0 && next.Pid != old.Pid &&
                    ReplacementTaskbar.ShellIdentityForTest == next &&
                    originalBars.All(x => x.IsDisposed) &&
                    ReplacementTaskbar.OverlayWindowsForTest().Any(x => x.Visible)) break;
                if (!launchAttempted && clock.Elapsed > TimeSpan.FromSeconds(8) && next.Handle == IntPtr.Zero)
                {
                    launchAttempted = true;
                    using var restarted = Process.Start(new ProcessStartInfo(explorer) { UseShellExecute = true });
                }
                Thread.Sleep(100);
            }
            check(next.Handle != IntPtr.Zero && next.Pid != 0 && next.Pid != old.Pid &&
                ReplacementTaskbar.ShellIdentityForTest == next, "real new Explorer generation adopted by existing timer");
            using var newShell = Process.GetProcessById(checked((int)next.Pid));
            check(newShell.SessionId == current.SessionId &&
                string.Equals(newShell.MainModule?.FileName, explorer, StringComparison.OrdinalIgnoreCase),
                "new shell verified");
            check(originalBars.All(x => x.IsDisposed) &&
                ReplacementTaskbar.OverlayWindowsForTest().Any(x => x.Visible), "old overlays disposed and new overlay visible");
            check(DesktopLauncher.StartWindowForTest == null, "old Start popup released on real Explorer generation change");
            check(dock.IsEnabled && ReplacementTaskbar.OverlayWindowsForTest().Where(x => x.Visible)
                .All(bar => DeskStripHostEngine.TaskbarReservations().All(reservation => !bar.Bounds.IntersectsWith(reservation))),
                "DeskStrip and FLOAT coexist after actual Explorer restart");
            ReplacementTaskbar.Stop();
            check(ReplacementTaskbar.OverlayWindowsForTest().Length == 0 &&
                ReplacementTaskbar.ReadNativeShellIdentity() == next && IsWindowVisible(next.Handle),
                "owner shutdown leaves native Windows tray visible");
        }
        finally
        {
            ReplacementTaskbar.Stop();
            if (killed && ReplacementTaskbar.ReadNativeShellIdentity().Handle == IntPtr.Zero)
            {
                using var restored = Process.Start(new ProcessStartInfo(explorer) { UseShellExecute = true });
            }
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
}