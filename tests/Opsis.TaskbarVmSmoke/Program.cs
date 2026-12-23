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
            RunDetachedLayout(Check,Path.Combine(Path.GetDirectoryName(report)!,"compact-float-evidence"),captures);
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

    private static void RunDetachedLayout(Action<bool,string> check,string captureDirectory,List<object> captures)
    {
        // Actual native controls, isolated from the registered shell owner.
        // Reuse a single form to exercise compact-to-expanded transitions.
        using var bar=ReplacementTaskbar.CreateDetachedFixture();
        var work=Screen.PrimaryScreen!.WorkingArea;
        Directory.CreateDirectory(captureDirectory);
        bool originalDesktopButton=StartStudioPreferences.Read().WindowsAeroDesktopButton;
        try
        {
        // The entire smoke uses isolated OPSIS_APPDATA; no user preferences touched.
        StartStudioPreferences.SetAeroDesktopButton(true);
        foreach(bool vertical in new[]{false,true})
        {
            int compactOptional=-1;
            foreach(int extent in new[]{100,240,Math.Min(800,vertical?work.Height:work.Width)})
            {
                if(extent<100)throw new InvalidOperationException("Fixture work area too small.");
                var profile=OpsisTaskbarDesigner.CreatePreset("Floating Glass");
                profile.Edge=vertical?"Left":"Bottom";
                profile.Thickness=36;profile.ButtonGap=20;
                string before=JsonSerializer.Serialize(profile);
                var bounds=new Rectangle(work.Left,work.Top,vertical?36:extent,vertical?extent:36);
                bar.ApplyDetachedFixture(bounds,profile);
                Application.DoEvents();
                var observed=bar.DetachedFixtureObservation();
                string label=(vertical?"vertical":"horizontal")+" "+extent;
                check(observed.StartVisible&&observed.Items==4&&observed.Lane.Width>0&&observed.Lane.Height>0,
                    "actual compact FLOAT has Start and app viewport "+label);
                check(!observed.FirstItem.IsEmpty&&observed.Lane.Contains(observed.FirstItem),
                    "actual compact FLOAT first app fits both axes "+label);
                check(observed.IconsFit&&observed.CompactIconAccessible,
                    "actual FLOAT icons fit and compact items retain accessible names "+label);
                if(!SystemInformation.HighContrast)
                    check(observed.IconCount>0,"actual FLOAT fixture decoded local icon artwork "+label);
                check(observed.DesktopButtonVisible!=observed.DesktopOverflowAvailable,
                    "actual FLOAT requested desktop action has exactly one visible route "+label);
                if(extent==100)check(observed.DesktopOverflowAvailable,"actual compact FLOAT preserves displaced desktop action "+label);
                if(extent>=600)check(observed.DesktopButtonVisible&&!observed.DesktopOverflowAvailable,
                    "actual expanded FLOAT restores desktop button without duplicate "+label);
                check(before==JsonSerializer.Serialize(profile),"actual compact FLOAT does not mutate profile "+label);
                if(compactOptional<0)compactOptional=observed.OptionalVisible;
                if(extent>=600)check(observed.OptionalVisible>compactOptional,"actual FLOAT restores optional chrome "+label);
                string name=$"compact-float-{(vertical?"vertical":"horizontal")}-{extent}.png";
                using var image=new Bitmap(bar.Width,bar.Height);
                bar.DrawToBitmap(image,new Rectangle(Point.Empty,bar.Size));
                image.Save(Path.Combine(captureDirectory,name),System.Drawing.Imaging.ImageFormat.Png);
                captures.Add(new{kind="actual-control-render",file=name,vertical,extent,
                    lane=observed.Lane,item=observed.FirstItem,optional=observed.OptionalVisible,
                    iconsFit=observed.IconsFit,compactIconAccessible=observed.CompactIconAccessible,iconCount=observed.IconCount,
                    desktopButtonVisible=observed.DesktopButtonVisible,desktopOverflowAvailable=observed.DesktopOverflowAvailable});
            }
        }
        StartStudioPreferences.SetAeroDesktopButton(false);
        var disabled=OpsisTaskbarDesigner.CreatePreset("Floating Glass");
        bar.ApplyDetachedFixture(new Rectangle(work.Left,work.Top,100,36),disabled);
        Application.DoEvents();
        var off=bar.DetachedFixtureObservation();
        check(!off.DesktopButtonVisible&&!off.DesktopOverflowAvailable,"actual FLOAT disabled desktop action is not reintroduced");
        }
        finally { StartStudioPreferences.SetAeroDesktopButton(originalDesktopButton); }
        bar.Close();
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
            // Render actual live owners into a neutral fixture surface at
            // their measured positions. Never capture unrelated desktop or
            // terminal pixels. This is not a DWM/compositor screenshot.
            var crop=Rectangle.Intersect(settledScreen.Bounds,Rectangle.Union(settledDock.Bounds,bar.Bounds));
            const string captureKind="live-owner-rendered-neutral-surface";
            string name=$"owner-{state.ToLowerInvariant()}-{side.ToString().ToLowerInvariant()}.png";
            try
            {
                if(crop.Width<=0||crop.Height<=0||crop.Width>4096||crop.Height>2160)
                    throw new InvalidOperationException("Capture outside bounded VM evidence region.");
                Directory.CreateDirectory(captureDirectory);
                using var bitmap=new Bitmap(crop.Width,crop.Height);
                using var dockImage=new Bitmap(settledDock.Width,settledDock.Height);
                using var barImage=new Bitmap(bar.Width,bar.Height);
                var neutral=Color.FromArgb(38,45,57);
                using(var dockGraphics=Graphics.FromImage(dockImage))
                {
                    dockGraphics.Clear(neutral);
                    // Real existing fallback painter on the actual live dock.
                    // This does not certify the underlying glass compositor.
                    settledDock.PaintStrip(dockGraphics,glass:false);
                }
                bar.DrawToBitmap(barImage,new Rectangle(Point.Empty,bar.Size));
                using(var graphics=Graphics.FromImage(bitmap))
                {
                    graphics.Clear(neutral);
                    graphics.DrawImageUnscaled(dockImage,settledDock.Left-crop.Left,settledDock.Top-crop.Top);
                    graphics.DrawImageUnscaled(barImage,bar.Left-crop.Left,bar.Top-crop.Top);
                }
                bitmap.Save(Path.Combine(captureDirectory,name),System.Drawing.Imaging.ImageFormat.Png);
                captures.Add(new{state,edge=side.ToString(),captureKind,captured=true,file=name,dock=settledDock.Bounds,bar=bar.Bounds,crop});
            }
            catch(Exception ex)
            {
                // Capture failure is distinct from geometry failure, never
                // fabricate a successful image or weaken the live assertions.
                captures.Add(new{state,edge=side.ToString(),captureKind,captured=false,error=ex.GetType().Name,dock=settledDock.Bounds,bar=bar.Bounds,crop});
                Console.WriteLine("Visual capture unavailable: "+name+" "+ex.GetType().Name);
            }
        }
        // Exercise the existing native hide timer with the real cursor only
        // inside this disposable hosted VM; restore its position afterwards.
        var originalCursor=Cursor.Position;
        bool WaitFor(Func<bool> condition,int milliseconds)
        {
            var elapsed=Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                if(condition())return true;
                Thread.Sleep(30);
            }while(elapsed.ElapsedMilliseconds<milliseconds);
            return false;
        }
        try
        {
            foreach(var side in new[]{DockPosition.Left,DockPosition.Right})
            {
                var profile=OpsisTaskbarDesigner.Default;
                profile.Edge=side.ToString();profile.Floating=true;
                OpsisTaskbarDesigner.Save(profile);
                dock.UpdateSettings(s=>{s.Position=side;s.AutoHide=false;});
                ReplacementTaskbar.RefreshSettings();
                var owner=dock.PrimaryOwner!;
                var screen=Screen.FromControl(owner);var work=screen.WorkingArea;
                var away=new Point(work.Left+work.Width/2,work.Top+work.Height/2);
                Cursor.Position=away;
                check(WaitFor(()=>owner.Visible&&owner.Bounds==DeskStripEdge.FitDock(work,side,owner.Height,owner.Width),3000),
                    "real "+side+" dock settled before auto-hide");
                var target=owner.Bounds;
                dock.UpdateSettings(s=>s.AutoHide=true);
                check(WaitFor(()=>!owner.Visible,2500)&&DeskStripHostEngine.TaskbarReservations().Any(r=>r.Contains(target)),
                    "real "+side+" auto-hide retains target reservation");
                var reveal=DeskStripEdge.RevealArea(work,target,side);
                check(reveal.Width>0&&reveal.Height>0,"real "+side+" reveal strip available");
                Cursor.Position=new Point(reveal.Left+reveal.Width/2,reveal.Top+reveal.Height/2);
                check(WaitFor(()=>owner.Visible&&owner.Bounds==target,2500),"real "+side+" edge reveals existing dock");
                int corridorX=side==DockPosition.Left?target.Left-2:target.Right+1;
                Cursor.Position=new Point(corridorX,target.Top+target.Height/2);
                var keep=Stopwatch.StartNew();
                bool stayed=true;
                while(keep.ElapsedMilliseconds<900)
                {
                    Application.DoEvents();
                    if(!owner.Visible){stayed=false;break;}
                    Thread.Sleep(30);
                }
                check(stayed,"real "+side+" keep-alive corridor survives hide delay");
                Cursor.Position=away;
                check(WaitFor(()=>!owner.Visible,3000),"real "+side+" dock hides outside corridor");
                dock.UpdateSettings(s=>s.AutoHide=false);
                check(WaitFor(()=>owner.Visible,2500),"real "+side+" disabling auto-hide restores existing dock");
                check(WaitFor(()=>ReplacementTaskbar.OverlayWindowsForTest().Any(b=>b.Visible)&&
                    ReplacementTaskbar.OverlayWindowsForTest().Where(b=>b.Visible).All(b=>
                        DeskStripHostEngine.TaskbarReservations().All(r=>!b.Bounds.IntersectsWith(r))),3000),
                    "real "+side+" FLOAT still yields after auto-hide cycle");
            }
        }
        finally
        {
            dock.UpdateSettings(s=>s.AutoHide=false);
            Cursor.Position=originalCursor;
        }
        // Real running primary owner, persisted config and queued save.
        // Verify a reviewed restore cannot be overwritten by its old close
        // handler or by a pending 350 ms save callback.
        string config=Path.Combine(AppPaths.AppDataFolder,"deskstrip","config.json");
        DeskStripSettings? ReadDockSettings()
        {
            try{return JsonSerializer.Deserialize<DeskStripSettings>(File.ReadAllBytes(config));}
            catch(Exception ex) when(ex is IOException or JsonException){return null;}
        }
        int ReadIconSize()=>ReadDockSettings()?.IconSize??-1;
        // The default 44px may already exist in the file from before the
        // final auto-hide change. A distinct baseline and a complete
        // persisted-state predicate must wait for the real deferred save.
        const int restoredIconSize=46;
        dock.UpdateSettings(s=>{s.IconSize=restoredIconSize;s.AutoHide=false;s.Position=DockPosition.Right;});
        check(WaitFor(()=>ReadDockSettings() is {IconSize:restoredIconSize,AutoHide:false,Position:DockPosition.Right},3000),
            "real recovery captures persisted DeskStrip settings");
        var backup=OpsisRecoveryHub.SnapshotManualSettings();
        var originalConfig=File.ReadAllBytes(config);
        check(backup.Files.Any(x=>x.RelativePath=="deskstrip/config.json"),"real manual recovery includes live dock persisted file");
        var staleOwner=dock.PrimaryOwner!;
        dock.UpdateSettings(s=>s.IconSize=56);
        check(WaitFor(()=>ReadIconSize()==56,3000),"real recovery observes changed dock settings");
        var staleReview=OpsisRecoveryHub.ReviewOwnedSettings(backup.Id);
        dock.UpdateSettings(s=>s.IconSize=60);
        check(WaitFor(()=>ReadIconSize()==60,3000),"real recovery observes intervening dock save");
        bool rejected=false;
        try{OpsisRecoveryHub.RestoreReviewedSettings(backup.Id,staleReview.Token);}
        catch(IOException){rejected=true;}
        check(rejected&&ReferenceEquals(dock.PrimaryOwner,staleOwner)&&!staleOwner.IsDisposed&&ReadIconSize()==60,
            "real stale dock restore rejected without retiring owner");
        var reviewed=OpsisRecoveryHub.ReviewOwnedSettings(backup.Id);
        // This last edit is still in the live owner, with its normal
        // deferred save queued. No message pump before committing restore.
        dock.UpdateSettings(s=>s.IconSize=68);
        OpsisRecoveryHub.RestoreReviewedSettings(backup.Id,reviewed.Token);
        check(staleOwner.IsDisposed&&dock.OwnersReleased&&File.ReadAllBytes(config).SequenceEqual(originalConfig),
            "real reviewed dock restore retires stale owner without close-save overwrite");
        var quiet=Stopwatch.StartNew();
        while(quiet.ElapsedMilliseconds<800){Application.DoEvents();Thread.Sleep(30);}
        check(dock.OwnersReleased&&File.ReadAllBytes(config).SequenceEqual(originalConfig),
            "real restored dock bytes survive pending timer and no implicit activation");
        dock.OpenDock(persistStartup:false);
        bool dockReopened=WaitFor(()=>dock.PrimaryOwner is {Visible:true} fresh&&!ReferenceEquals(fresh,staleOwner)&&
            fresh.Settings.IconSize==restoredIconSize&&!fresh.Settings.AutoHide&&fresh.Settings.Position==DockPosition.Right&&
            ReplacementTaskbar.OverlayWindowsForTest().Any(b=>b.Visible)&&
            ReplacementTaskbar.OverlayWindowsForTest().Where(b=>b.Visible).All(b=>
                DeskStripHostEngine.TaskbarReservations().All(reservation=>!b.Bounds.IntersectsWith(reservation))),4000);
        if(!dockReopened)
        {
            var persisted=ReadDockSettings();var fresh=dock.PrimaryOwner;
            Console.WriteLine($"TRACE recovery reopen: persisted size={persisted?.IconSize}, autohide={persisted?.AutoHide}, edge={persisted?.Position}; owner={fresh!=null}, visible={fresh?.Visible}, size={fresh?.Settings.IconSize}, autohide={fresh?.Settings.AutoHide}, edge={fresh?.Settings.Position}; overlays={ReplacementTaskbar.OverlayWindowsForTest().Count(b=>b.Visible)}");
        }
        check(dockReopened,"real explicit reopen loads restored dock and preserves FLOAT coexistence");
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