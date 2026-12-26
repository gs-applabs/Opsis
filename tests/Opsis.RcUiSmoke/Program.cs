using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using MotionDesk.Services;
using MotionDesk.UI;

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsChild(IntPtr parent,IntPtr child);

    [STAThread]
    private static int Main(string[] args)
    {
        var output = args.Length > 0 ? args[0] : "opsis-ui-evidence";
        Directory.CreateDirectory(output);
        Environment.SetEnvironmentVariable("OPSIS_APPDATA", Path.Combine(Path.GetFullPath(output), "appdata"));
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        // Use the same non-interactive weather consent fixture as UiAudit, never a real location lookup.
        Environment.SetEnvironmentVariable("OPSIS_E2E", "1");
        var weatherFixture = MotionDesk.Widgets.WallpaperSettings.Load();
        weatherFixture.WeatherLocationPrompted = true;
        weatherFixture.Save();
        var checks = new System.Collections.Generic.List<object>();
        void Verify(bool ok, string label)
        {
            checks.Add(new { check = label, passed = ok });
            if (!ok) throw new InvalidOperationException(label);
            Console.WriteLine("PASS " + label);
        }
        var watch = Stopwatch.StartNew();
        try
        {
            if(args.Length==2&&args[1]=="--dependency-review")
            {
                var detected=new DependencyInfo{Id="fixture-detected",Name="Fixture runtime",DescriptionKey="Dependency.WebView2Desc",IsInstalled=()=>true};
                var missing=new DependencyInfo{Id="fixture-missing",Name="Fixture runtime",DescriptionKey="Dependency.WebView2Desc",IsInstalled=()=>false};
                var unknown=new DependencyInfo{Id="fixture-unknown",Name="Fixture runtime",DescriptionKey="Dependency.WebView2Desc",IsInstalled=()=>throw new IOException("fixture")};
                Verify(detected.CheckStatusAsync().GetAwaiter().GetResult()==DependencyStatus.Installed,"dependency positive probe detected");
                Verify(missing.CheckStatusAsync().GetAwaiter().GetResult()==DependencyStatus.Missing,"dependency negative probe not detected");
                Verify(unknown.CheckStatusAsync().GetAwaiter().GetResult()==DependencyStatus.Unknown&&!unknown.CheckInstalledAsync().GetAwaiter().GetResult(),"dependency probe exception distinct from negative result");
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    using var form=new Form{ClientSize=new Size(740,300),StartPosition=FormStartPosition.CenterScreen,BackColor=UiTheme.PageBackground};
                    var fixture=new DependencyInfo{Id="fixture",Name="Microsoft Edge WebView2 Runtime",DescriptionKey="Dependency.WebView2Desc",WingetId="fixture-only"};
                    DependencyStatus state=DependencyStatus.Unknown;
                    var done=new System.Threading.Tasks.TaskCompletionSource<(bool Success,string Output)>();
                    using var row=MainWindow.SettingsView.BuildDependencyRow(fixture,()=>System.Threading.Tasks.Task.FromResult(state),
                        async ct=>{using var cancel=ct.Register(()=>done.TrySetCanceled(ct));return await done.Task;});
                    row.Location=new Point(8,8);form.Controls.Add(row);
                    form.Show();Application.DoEvents();row.LayoutFor(700);
                    var status=AllControls(row).OfType<Label>().Single(x=>x.Name=="dependency-status-fixture");
                    var check=AllControls(row).OfType<Button>().Single(x=>x.Name=="dependency-check-fixture");
                    var install=AllControls(row).OfType<Button>().Single(x=>x.Name=="dependency-install-fixture");
                    Verify(check.Enabled&&install.Enabled&&status.Text.Contains(language=="el"?"Μη διαθέσιμη":"unavailable"),"actual "+language+" dependency unknown state");
                    int stableWidth=install.Width;
                    int RequiredCaption(string caption)=>TextRenderer.MeasureText(caption,install.Font,Size.Empty,TextFormatFlags.NoPadding).Width+32;
                    Verify(install.Width>=RequiredCaption(LocalizationManager.T("Settings.DependencyReinstall"))&&
                        install.Width>=RequiredCaption(language=="el"?"Ακύρωση":"Cancel"),
                        "actual "+language+" dependency action reserves longest localized caption");
                    state=DependencyStatus.Missing;check.PerformClick();Application.DoEvents();
                    Verify(status.Text.Contains(language=="el"?"Δεν εντοπίστηκε":"Not detected"),"actual "+language+" dependency manual negative readback");
                    row.LayoutFor(400);form.ClientSize=new Size(420,300);Application.DoEvents();
                    Verify(row.ClientRectangle.Contains(row.Editor!.Bounds)&&row.Editor.Controls.Cast<Control>().All(x=>row.Editor.ClientRectangle.Contains(x.Bounds)),
                        "actual "+language+" dependency shared narrow row contains editor and actions");
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,$"dependency-narrow-{language}.png"));}
                    install.PerformClick();Application.DoEvents();
                    Verify(!check.Enabled&&install.Enabled&&install.Text==(language=="el"?"Ακύρωση":"Cancel"),"actual "+language+" dependency request cancellable");
                    state=DependencyStatus.Installed;install.PerformClick();
                    var wait=Stopwatch.StartNew();while(wait.ElapsedMilliseconds<2500&&!check.Enabled){Application.DoEvents();Thread.Sleep(10);}
                    Console.WriteLine($"TRACE dependency {language}: check={check.Enabled}; install={install.Enabled}; status={status.Text}");
                    Verify(check.Enabled&&install.Enabled&&status.Text.Contains(language=="el"?"Ακυρώθηκε":"cancelled")&&status.Text.Contains(language=="el"?"Εντοπίστηκε":"Detected"),
                        "actual "+language+" dependency cancellation retains measured resulting state");
                    Verify(status.AccessibleDescription==status.Text&&row.AccessibleDescription==status.Text,
                        "actual "+language+" dependency final readback is accessible");
                    Verify(install.Text==LocalizationManager.T("Settings.DependencyReinstall")&&install.AccessibleName==install.Text&&
                        install.Width==stableWidth&&install.Width>=RequiredCaption(install.Text),
                        "actual "+language+" dependency reinstall caption fits without layout jump");
                    Verify(row.ClientRectangle.Contains(row.Editor!.Bounds)&&row.Editor.ClientRectangle.Contains(install.Bounds),
                        "actual "+language+" dependency final long caption stays inside shared narrow row");
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,$"dependency-cancel-{language}.png"));}
                    form.Close();
                }
                File.WriteAllText(Path.Combine(output,"dependency-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual shared SettingsRow, isolated probe and cancellation fixture; no real install",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--update-review")
            {
                string tag="v9.0.0.1";
                var offer=new UpdateCheckService.UpdateInfo(new Version(9,0,0,1),
                    "https://github.com/gs-applabs/Opsis/releases/tag/"+tag,
                    "https://github.com/gs-applabs/Opsis/releases/download/"+tag+"/OpsisSetup.exe",
                    null,new string('a',64),tag){SetupBytes=12345};
                Verify(UpdateCheckService.SameReviewedOffer(offer,new(true,offer)),"update exact reviewed release matches");
                Verify(!UpdateCheckService.SameReviewedOffer(offer,new(false,null))&&!UpdateCheckService.SameReviewedOffer(offer,new(true,null)),"update failed or absent recheck rejected");
                Verify(!UpdateCheckService.SameReviewedOffer(offer,new(true,offer with{Sha256=new string('b',64)})),"update changed payload hash rejected");
                Verify(!UpdateCheckService.SameReviewedOffer(offer,new(true,offer with{SetupBytes=12346})),"update changed payload length rejected");
                Verify(!UpdateCheckService.SameReviewedOffer(offer,new(true,offer with{Tag="v9.0.0.2"})),"update changed tag rejected");
                Verify(MainWindow.ValidUpdatePercent(.42,0)==42&&MainWindow.ValidUpdatePercent(1,42)==100,"update valid progress accepted");
                Verify(MainWindow.ValidUpdatePercent(double.NaN,0)==null&&MainWindow.ValidUpdatePercent(1.1,0)==null&&MainWindow.ValidUpdatePercent(.2,42)==null,"update malformed and regressing progress ignored");
                LocalizationManager.SetLanguage("en");
                using(var shell=new MainWindow())
                using(var form=new Form{ClientSize=new Size(740,250),StartPosition=FormStartPosition.CenterScreen,BackColor=UiTheme.PageBackground})
                {
                    var card=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(8)};
                    form.Controls.Add(card);
                    IProgress<double>? report=null;
                    var done=new System.Threading.Tasks.TaskCompletionSource<string>();
                    shell.AddAboutUpdateActions(card,"fixture","1.0",_=>System.Threading.Tasks.Task.FromResult(
                        new MainWindow.AboutUpdateOffer("New verified offer",null,async (ct,p)=>
                        { report=p;using var registration=ct.Register(()=>done.TrySetCanceled(ct));return await done.Task; })));
                    form.Show();Application.DoEvents();
                    Button B(string id)=>AllControls(form).OfType<Button>().Single(x=>x.Name==id+"-fixture-update");
                    var bar=AllControls(form).OfType<ProgressBar>().Single(x=>x.Name=="progress-fixture-update");
                    var status=AllControls(form).OfType<Label>().Single(x=>x.Name=="status-fixture-update");
                    Verify(!B("install").Visible&&!bar.Visible,"actual updater starts without install authority or progress");
                    B("check").PerformClick();Application.DoEvents();
                    Verify(B("install").Visible&&B("install").Enabled,"actual updater explicit check exposes reviewed offer");
                    B("install").PerformClick();Application.DoEvents();
                    Verify(bar.Visible&&bar.Style==ProgressBarStyle.Marquee&&B("cancel").Visible&&!B("install").Enabled,"actual updater unknown progress and cancel shown");
                    // Native transfer callbacks can arrive on worker threads.
                    // Preserve the original full assertion, with a bounded
                    // message pump and diagnostic state rather than a race.
                    System.Threading.Tasks.Task.Run(()=>report!.Report(.42)).GetAwaiter().GetResult();
                    var progressWait=Stopwatch.StartNew();
                    while(progressWait.ElapsedMilliseconds<2500&&(bar.Value!=42||bar.Style!=ProgressBarStyle.Blocks))
                    {Application.DoEvents();Thread.Sleep(10);}
                    Application.DoEvents();
                    Console.WriteLine($"TRACE update style={bar.Style}; value={bar.Value}; accessible={bar.AccessibleDescription}; status={status.Text}");
                    Verify(bar.Style==ProgressBarStyle.Blocks&&bar.Value==42&&bar.AccessibleDescription==status.Text,"actual updater measured progress accessible");
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,"update-progress-actual.png"));}
                    report!.Report(double.NaN);report.Report(.1);Application.DoEvents();
                    Verify(bar.Value==42,"actual updater ignores malformed and regressing reports");
                    report.Report(1);Application.DoEvents();
                    Verify(bar.Value==100&&status.Text.Contains("verifying"),"actual updater transfer complete not install complete");
                    B("cancel").PerformClick();
                    var wait=Stopwatch.StartNew();while(wait.ElapsedMilliseconds<2500&&bar.Visible){Application.DoEvents();Thread.Sleep(10);}
                    Verify(!bar.Visible&&!B("install").Visible&&B("check").Enabled&&status.Text.Contains("Check again"),"actual updater cancel invalidates stale offer");
                    string cancelled=status.Text;
                    report.Report(.88);Application.DoEvents();
                    Verify(!bar.Visible&&bar.Value==0&&status.Text==cancelled,"actual updater ignores late progress after cancelled offer");
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,"update-cancel-actual.png"));}
                    form.Close();
                }
                File.WriteAllText(Path.Combine(output,"update-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual existing updater controls with isolated asynchronous offer fixture; no download or installation",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--recovery-review")
            {
                var compact=RecoverySnapshotReviewDialog.AllocateColumns(557,new[]{36,49,15,0});
                Verify(compact[3]==0&&compact.Sum()==557&&compact.Take(3).All(x=>x>0),"recovery compact rounding remainder never reopens hidden column");
                var tiny=RecoverySnapshotReviewDialog.AllocateColumns(1,new[]{36,49,15,0});
                Verify(tiny.SequenceEqual(new[]{1,1,1,0}),"recovery column allocation retains minimum visible widths");
                var expanded=RecoverySnapshotReviewDialog.AllocateColumns(793,new[]{23,35,10,32});
                Verify(expanded.Sum()==793&&expanded.All(x=>x>0),"recovery wide allocation restores all columns");
                var appdata=Environment.GetEnvironmentVariable("OPSIS_APPDATA")!;
                Directory.CreateDirectory(appdata);
                var rules=Path.Combine(appdata,"window-rules.json");
                var starts=Path.Combine(appdata,"start-studio.json");
                File.WriteAllText(rules,"{\"fixture\":1}");
                File.WriteAllText(starts,"{\"fixture\":2}");
                var snapshot=OpsisRecoveryHub.Snapshot("Recovery UI fixture");
                File.WriteAllText(rules,"{\"fixture\":3}");
                File.Delete(starts);
                var review=OpsisRecoveryHub.ReviewOwnedSettings(snapshot.Id);
                Verify(review.Rows.Any(x=>x.RelativePath=="window-rules.json"&&x.State=="Replace"),"recovery preview identifies changed file");
                Verify(review.Rows.Any(x=>x.RelativePath=="start-studio.json"&&x.State=="Create"),"recovery preview identifies missing file");
                Verify(File.ReadAllText(rules)=="{\"fixture\":3}"&&!File.Exists(starts),"recovery preview performs no live writes");
                Verify(review.Token==OpsisRecoveryHub.ReviewOwnedSettings(snapshot.Id).Token,"recovery review token stable");
                File.WriteAllText(rules,"{\"fixture\":4}");
                bool stale=false;try{OpsisRecoveryHub.RestoreReviewedSettings(snapshot.Id,review.Token);}catch(IOException){stale=true;}
                Verify(stale&&File.ReadAllText(rules)=="{\"fixture\":4}"&&!File.Exists(starts),"recovery stale live before image rejected");
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    using var dialog=new RecoverySnapshotReviewDialog(new[]{snapshot});
                    dialog.Show();Application.DoEvents();
                    var list=AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="recovery-snapshots");
                    var rows=AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="recovery-files");
                    var verify=AllControls(dialog).OfType<Button>().Single(x=>x.Name=="recovery-verify");
                    var restore=AllControls(dialog).OfType<Button>().Single(x=>x.Name=="recovery-restore");
                    Verify(!restore.Enabled&&!verify.Enabled,"actual "+language+" recovery requires explicit selection");
                    list.Items[0].Selected=true;Application.DoEvents();verify.PerformClick();Application.DoEvents();
                    Verify(restore.Enabled&&rows.Items.Count==review.Rows.Length&&dialog.SelectedReview==null,"actual "+language+" recovery shows verified effects without applying");
                    var identity=AllControls(dialog).OfType<Label>().Single(x=>x.Name=="recovery-identity");
                    var status=AllControls(dialog).OfType<Label>().Single(x=>x.Name=="recovery-status");
                    Verify(identity.Text.Contains(snapshot.Id)&&identity.Text.Contains("Build=")&&
                        identity.AccessibleDescription.Contains(snapshot.WindowsBuild),"actual "+language+" recovery selected ID and recorded build visible");
                    Verify(status.Text.Contains(language=="el"?"Δημιουργία: 1":"Create: 1")&&
                        status.Text.Contains(language=="el"?"Αντικατάσταση: 1":"Replace: 1"),"actual "+language+" recovery separate effects counts");
                    using(var frame=new Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(frame,new Rectangle(Point.Empty,dialog.Size));frame.Save(Path.Combine(output,$"recovery-review-{language}.png"));}
                    dialog.Size=new Size(640,520);Application.DoEvents();
                    Verify(list.Columns.Cast<ColumnHeader>().Sum(x=>x.Width)<=list.ClientSize.Width&&
                        rows.Columns.Cast<ColumnHeader>().Sum(x=>x.Width)<=rows.ClientSize.Width,"actual "+language+" recovery columns fit narrow viewport");
                    Verify(restore.Visible&&restore.Enabled&&restore.Bottom<=restore.Parent!.ClientSize.Height,"actual "+language+" recovery action remains visible at narrow size");
                    Console.WriteLine($"TRACE recovery compact {language}: viewport={list.ClientSize}; columns={string.Join(",",list.Columns.Cast<ColumnHeader>().Select(c=>c.Width))}; selected={list.SelectedItems.Count}; identity={identity.Text}");
                    Verify(list.Columns[3].Width==0&&identity.Text.Contains(snapshot.Id),"actual "+language+" compact catalogue retains selected ID outside hidden redundant column");
                    Verify(list.Items[0].Bounds.Bottom<=list.ClientSize.Height-SystemInformation.HorizontalScrollBarHeight&&
                        rows.Items[rows.Items.Count-1].Bounds.Bottom<=rows.ClientSize.Height-SystemInformation.HorizontalScrollBarHeight,
                        "actual "+language+" narrow recovery displays complete fixture rows");
                    using(var frame=new Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(frame,new Rectangle(Point.Empty,dialog.Size));frame.Save(Path.Combine(output,$"recovery-review-narrow-{language}.png"));}
                    dialog.Size=new Size(900,660);Application.DoEvents();
                    Verify(list.Columns[3].Width>0&&restore.Enabled&&identity.Text.Contains(snapshot.Id),"actual "+language+" recovery widening restores column without losing verified selection");
                    list.Items[0].Selected=false;Application.DoEvents();
                    Verify(!restore.Enabled&&rows.Items.Count==0,"actual "+language+" recovery changing selection invalidates preview");
                    dialog.Close();
                }
                var refreshed=OpsisRecoveryHub.ReviewOwnedSettings(snapshot.Id);
                OpsisRecoveryHub.RestoreReviewedSettings(snapshot.Id,refreshed.Token);
                Verify(File.ReadAllText(rules)=="{\"fixture\":1}"&&File.ReadAllText(starts)=="{\"fixture\":2}","recovery exact reviewed isolated settings restored");
                Verify(OpsisRecoveryHub.ReviewOwnedSettings(snapshot.Id).Changes==0,"recovery identical files remain no-op");
                var savedPath=Path.Combine(OpsisRecoveryHub.Root,"snapshots",snapshot.Id,"files","window-rules.json");
                File.WriteAllText(savedPath,"tampered");
                bool tampered=false;try{OpsisRecoveryHub.ReviewOwnedSettings(snapshot.Id);}catch(InvalidDataException){tampered=true;}
                Verify(tampered&&File.ReadAllText(rules)=="{\"fixture\":1}","recovery rejects tampered snapshot without changing live files");
                using(var dialog=new RecoverySnapshotReviewDialog(new[]{snapshot}))
                {
                    dialog.Show();Application.DoEvents();
                    var list=AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="recovery-snapshots");
                    list.Items[0].Selected=true;Application.DoEvents();
                    AllControls(dialog).OfType<Button>().Single(x=>x.Name=="recovery-verify").PerformClick();Application.DoEvents();
                    Verify(!AllControls(dialog).OfType<Button>().Single(x=>x.Name=="recovery-restore").Enabled&&dialog.SelectedReview==null,
                        "actual recovery tampered snapshot cannot authorize restore");
                    Verify(AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="recovery-files").Items.Count==0,
                        "actual recovery failed verification clears effects list");
                    using(var frame=new Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(frame,new Rectangle(Point.Empty,dialog.Size));frame.Save(Path.Combine(output,"recovery-review-invalid.png"));}
                    dialog.Close();
                }
                // Scope manual backup separately from frequent automatic
                // safety snapshots. Use actual persisted files and restore
                // through the existing verified owner, not a second engine.
                var profileDir=Path.Combine(appdata,"profiles");Directory.CreateDirectory(profileDir);
                var dockDir=Path.Combine(appdata,"deskstrip");Directory.CreateDirectory(dockDir);
                var named=Path.Combine(profileDir,"Review fixture.json");
                var lastSession=Path.Combine(profileDir,"Last Session.json");
                var internalProfile=Path.Combine(profileDir,"__opsis-hidden.json");
                var dockConfig=Path.Combine(dockDir,"config.json");
                File.WriteAllText(named,"{\"workspace\":1}");File.WriteAllText(named+".bak","{\"workspace\":0}");
                File.WriteAllText(lastSession,"{\"session\":1}");File.WriteAllText(internalProfile,"{\"internal\":1}");
                File.WriteAllText(dockConfig,"{\"IconSize\":44}");File.WriteAllText(dockConfig+".bak","{\"IconSize\":32}");
                File.WriteAllText(Path.Combine(dockDir,"unrelated.json"),"{}");
                var automatic=OpsisRecoveryHub.Snapshot("Automatic scope fixture");
                Verify(automatic.Files.All(x=>!x.RelativePath.StartsWith("profiles/")&&!x.RelativePath.StartsWith("deskstrip/")),
                    "automatic safety snapshot retains previous scope");
                var manual=OpsisRecoveryHub.SnapshotManualSettings();
                var manualPaths=manual.Files.Select(x=>x.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                Verify(new[]{"profiles/Review fixture.json","profiles/Review fixture.json.bak","deskstrip/config.json","deskstrip/config.json.bak"}.All(manualPaths.Contains),
                    "manual snapshot includes named workspace and DeskStrip recovery copies");
                Verify(!manualPaths.Contains("profiles/Last Session.json")&&!manualPaths.Contains("profiles/__opsis-hidden.json")&&!manualPaths.Contains("deskstrip/unrelated.json"),
                    "manual snapshot excludes transient workspace and unrelated dock files");
                File.WriteAllText(named,"{\"workspace\":2}");File.Delete(dockConfig);
                File.WriteAllText(lastSession,"{\"session\":2}");
                var manualReview=OpsisRecoveryHub.ReviewOwnedSettings(manual.Id);
                Verify(manual.SourceAppVersion==AppVersion.Number.ToString()&&manualReview.AppVersionRelation=="Same"&&
                    manualReview.CurrentAppVersion==AppVersion.Number.ToString(),
                    "recovery records actual compiled application version and compares same source");
                var manualManifest=Path.Combine(OpsisRecoveryHub.Root,"snapshots",manual.Id,"manifest.json");
                var manualManifestBytes=File.ReadAllBytes(manualManifest);
                var older=JsonSerializer.Deserialize<OpsisRecoveryHub.SnapshotManifest>(manualManifestBytes)!;
                older.SourceAppVersion="3.6.0.3750";
                older.WindowsBuild="Build=19045;UBR=1;Display=22H2;Lab=fixture";
                File.WriteAllText(manualManifest,JsonSerializer.Serialize(older));
                var migrationReview=OpsisRecoveryHub.ReviewOwnedSettings(manual.Id);
                Verify(migrationReview.AppVersionRelation=="Different"&&migrationReview.WindowsBuildRelation=="Different"&&
                    migrationReview.Token!=manualReview.Token,"recovery compares recorded older app and Windows build without certifying migration");
                bool oldTokenRejected=false;
                try{OpsisRecoveryHub.RestoreReviewedSettings(manual.Id,manualReview.Token);}catch(IOException){oldTokenRejected=true;}
                Verify(oldTokenRejected&&File.ReadAllText(named)=="{\"workspace\":2}"&&!File.Exists(dockConfig),
                    "recovery version metadata change invalidates previous restore consent");
                using(var migrationDialog=new RecoverySnapshotReviewDialog(new[]{older}))
                {
                    migrationDialog.Show();Application.DoEvents();
                    var list=AllControls(migrationDialog).OfType<ListView>().Single(x=>x.Name=="recovery-snapshots");
                    list.Items[0].Selected=true;Application.DoEvents();
                    AllControls(migrationDialog).OfType<Button>().Single(x=>x.Name=="recovery-verify").PerformClick();Application.DoEvents();
                    var status=AllControls(migrationDialog).Single(x=>x.Name=="recovery-status");
                    var identity=AllControls(migrationDialog).Single(x=>x.Name=="recovery-identity");
                    Verify(status.Text.Contains(LocalizationManager.CurrentLanguage=="el"?"δεν έχει επαληθευτεί":"not verified")&&
                        identity.AccessibleDescription.Contains("3.6.0.3750")&&identity.AccessibleDescription.Contains(AppVersion.Number.ToString()),
                        "actual recovery migration review exposes unknown compatibility and both versions");
                    using(var frame=new Bitmap(migrationDialog.Width,migrationDialog.Height)){migrationDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,migrationDialog.Size));frame.Save(Path.Combine(output,"recovery-migration-review.png"));}
                    migrationDialog.Close();
                }
                older.SourceAppVersion=null;
                File.WriteAllText(manualManifest,JsonSerializer.Serialize(older));
                Verify(OpsisRecoveryHub.ReviewOwnedSettings(manual.Id).AppVersionRelation=="Unknown",
                    "legacy backup without app version stays readable with unknown version");
                File.WriteAllBytes(manualManifest,manualManifestBytes);
                Verify(OpsisRecoveryHub.ReviewOwnedSettings(manual.Id).Token==manualReview.Token,
                    "restoring original metadata restores exact dry-run token");
                Verify(manualReview.Rows.Any(x=>x.RelativePath=="profiles/Review fixture.json"&&x.State=="Replace")&&
                    manualReview.Rows.Any(x=>x.RelativePath=="deskstrip/config.json"&&x.State=="Create"),
                    "manual snapshot uses existing exact restore preview");
                using(var dialog=new RecoverySnapshotReviewDialog(new[]{manual}))
                {
                    dialog.Show();Application.DoEvents();
                    var list=AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="recovery-snapshots");
                    list.Items[0].Selected=true;Application.DoEvents();
                    AllControls(dialog).OfType<Button>().Single(x=>x.Name=="recovery-verify").PerformClick();Application.DoEvents();
                    var rows=AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="recovery-files");
                    Verify(rows.Items.Cast<ListViewItem>().Any(x=>x.Text=="deskstrip/config.json")&&
                        rows.Items.Cast<ListViewItem>().Any(x=>x.Text=="profiles/Review fixture.json"),
                        "actual manual backup review lists expanded scope");
                    using(var frame=new Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(frame,new Rectangle(Point.Empty,dialog.Size));frame.Save(Path.Combine(output,"recovery-manual-scope.png"));}
                    dialog.Close();
                }
                OpsisRecoveryHub.RestoreReviewedSettings(manual.Id,manualReview.Token);
                Verify(File.ReadAllText(named)=="{\"workspace\":1}"&&File.ReadAllText(dockConfig)=="{\"IconSize\":44}"&&
                    File.ReadAllText(lastSession)=="{\"session\":2}","manual restore recovers named workspace and dock without overwriting transient session");
                // Authenticated portable snapshot through the same bounded
                // manifest/restore owner. Every failure precedes live writes.
                const string backupPassword="Fixture only — strong portable passphrase 2026";
                var archive=Path.Combine(appdata,"fixture.opsisbackup");
                var archive2=Path.Combine(appdata,"fixture-repeat.opsisbackup");
                OpsisRecoveryHub.ExportEncryptedSnapshot(manual.Id,archive,backupPassword);
                var archiveBytes=File.ReadAllBytes(archive);
                Verify(archiveBytes.Length>0&&archiveBytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes("Review fixture.json"))<0,
                    "portable backup encrypts manifest and file names");
                OpsisRecoveryHub.ExportEncryptedSnapshot(manual.Id,archive2,backupPassword);
                Verify(!archiveBytes.SequenceEqual(File.ReadAllBytes(archive2)),"portable backup uses fresh salt and nonce per export");
                bool overwrite=false;try{OpsisRecoveryHub.ExportEncryptedSnapshot(manual.Id,archive,backupPassword);}catch(IOException){overwrite=true;}
                Verify(overwrite&&archiveBytes.SequenceEqual(File.ReadAllBytes(archive)),"portable export refuses to overwrite an existing archive");
                Verify(!OpsisRecoveryHub.ValidPortablePassword("too short")&&OpsisRecoveryHub.ValidPortablePassword(backupPassword),
                    "portable backup enforces passphrase bounds");
                int countBefore=OpsisRecoveryHub.List().Count;
                var namedBefore=File.ReadAllBytes(named);
                bool RejectedPortable(string path,string password)
                {
                    try{OpsisRecoveryHub.ImportEncryptedSnapshot(path,password);return false;}
                    catch(InvalidDataException){return true;}
                }
                Verify(RejectedPortable(archive,"Incorrect fixture passphrase"),"portable backup rejects wrong passphrase");
                var altered=(byte[])archiveBytes.Clone();altered[altered.Length/2]^=1;
                var corrupted=Path.Combine(appdata,"altered.opsisbackup");File.WriteAllBytes(corrupted,altered);
                Verify(RejectedPortable(corrupted,backupPassword),"portable backup rejects authenticated ciphertext tampering");
                var truncated=Path.Combine(appdata,"truncated.opsisbackup");File.WriteAllBytes(truncated,archiveBytes[..^1]);
                Verify(RejectedPortable(truncated,backupPassword),"portable backup rejects truncated authentication tag");
                var badHeader=(byte[])archiveBytes.Clone();badHeader[0]^=1;
                var unknownVersion=Path.Combine(appdata,"unknown-version.opsisbackup");File.WriteAllBytes(unknownVersion,badHeader);
                Verify(RejectedPortable(unknownVersion,backupPassword),"portable backup rejects unknown envelope version");
                // Even a holder of the password cannot expand the restore
                // allowlist by crafting a valid authenticated archive.
                var badManifest=new OpsisRecoveryHub.SnapshotManifest{Id="fixture-unsafe",Reason="unsafe fixture",CreatedUtc=DateTime.UtcNow,
                    WindowsBuild="Build=fixture",Files=new(){new("widget-designs/CON.json",new string('A',64))}};
                var badManifestBytes=JsonSerializer.SerializeToUtf8Bytes(badManifest);
                var badPayload=new byte[4+badManifestBytes.Length];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(badPayload,badManifestBytes.Length);
                badManifestBytes.CopyTo(badPayload,4);
                var unsafeArchive=Path.Combine(appdata,"unsafe.opsisbackup");
                File.WriteAllBytes(unsafeArchive,OpsisRecoveryHub.EncryptPortablePayload(badPayload,backupPassword));
                Verify(RejectedPortable(unsafeArchive,backupPassword),"portable authenticated manifest rejects Windows device aliases");
                Verify(OpsisRecoveryHub.List().Count==countBefore&&File.ReadAllBytes(named).SequenceEqual(namedBefore),
                    "portable failures publish no snapshot and mutate no live settings");
                File.WriteAllText(named,"{\"workspace\":9}");
                var imported=OpsisRecoveryHub.ImportEncryptedSnapshot(archive,backupPassword);
                Verify(imported.Id!=manual.Id&&imported.WindowsBuild==manual.WindowsBuild&&imported.CreatedUtc==manual.CreatedUtc&&
                    imported.SourceAppVersion==manual.SourceAppVersion&&imported.Files.SequenceEqual(manual.Files),"portable import retains exact manifest metadata and file digests with fresh local identity");
                var importedReview=OpsisRecoveryHub.ReviewOwnedSettings(imported.Id);
                Verify(importedReview.Rows.Any(x=>x.RelativePath=="profiles/Review fixture.json"&&x.State=="Replace")&&
                    File.ReadAllText(named)=="{\"workspace\":9}","portable import is a local staged snapshot, not an automatic restore");
                OpsisRecoveryHub.RestoreReviewedSettings(imported.Id,importedReview.Token);
                Verify(File.ReadAllBytes(named).SequenceEqual(namedBefore)&&File.ReadAllText(lastSession)=="{\"session\":2}",
                    "portable staged snapshot uses existing verified restore and preserves unrelated session");
                // Differential portable backups depend on one exact full
                // encrypted base, preserve all original v1 reader tests.
                File.WriteAllText(named,"{\"workspace\":144}");
                File.Delete(dockConfig+".bak");
                var newProfile=Path.Combine(profileDir,"Differential fixture.json");
                File.WriteAllText(newProfile,"{\"new\":true}");
                var deltaTarget=OpsisRecoveryHub.SnapshotManualSettings();
                var deltaFile=Path.Combine(appdata,"fixture.opsisdelta");
                var deltaResult=OpsisRecoveryHub.ExportDifferentialSnapshot(deltaTarget.Id,archive,deltaFile,backupPassword);
                Verify(deltaResult.ChangedFiles==2&&deltaResult.ReusedFiles>0&&deltaResult.OmittedBaseFiles==1&&
                    deltaResult.ChangedFiles+deltaResult.ReusedFiles==deltaTarget.Files.Count,
                    "differential backup counts changed reused and omitted base files");
                var deltaBytes=File.ReadAllBytes(deltaFile);
                var fullTarget=Path.Combine(appdata,"target-full.opsisbackup");
                OpsisRecoveryHub.ExportEncryptedSnapshot(deltaTarget.Id,fullTarget,backupPassword);
                Verify(deltaBytes.Length<File.ReadAllBytes(fullTarget).Length&&deltaResult.Bytes==deltaBytes.LongLength,
                    "differential backup omits unchanged payload bytes");
                bool deltaOverwrite=false;try{OpsisRecoveryHub.ExportDifferentialSnapshot(deltaTarget.Id,archive,deltaFile,backupPassword);}catch(IOException){deltaOverwrite=true;}
                Verify(deltaOverwrite&&File.ReadAllBytes(deltaFile).SequenceEqual(deltaBytes),"differential export refuses overwrite");
                int deltaCount=OpsisRecoveryHub.List().Count;
                bool RejectDelta(string basePath,string changePath,string password)
                {
                    try{OpsisRecoveryHub.ImportDifferentialSnapshot(basePath,changePath,password);return false;}
                    catch(InvalidDataException){return true;}
                }
                Verify(RejectDelta(archive2,deltaFile,backupPassword),"differential rejects re-encrypted equivalent but different exact base");
                Verify(RejectDelta(archive,deltaFile,"Incorrect fixture passphrase"),"differential rejects wrong passphrase");
                var tamperedDelta=(byte[])deltaBytes.Clone();tamperedDelta[tamperedDelta.Length/2]^=1;
                var tamperedDeltaPath=Path.Combine(appdata,"tampered.opsisdelta");File.WriteAllBytes(tamperedDeltaPath,tamperedDelta);
                Verify(RejectDelta(archive,tamperedDeltaPath,backupPassword),"differential rejects altered authenticated payload");
                Verify(OpsisRecoveryHub.List().Count==deltaCount,"differential invalid pairs publish no local snapshot");
                File.WriteAllBytes(named,namedBefore);
                File.WriteAllText(dockConfig+".bak","{\"IconSize\":29}");
                File.Delete(newProfile);
                var deltaImported=OpsisRecoveryHub.ImportDifferentialSnapshot(archive,deltaFile,backupPassword);
                Verify(deltaImported.Files.SequenceEqual(deltaTarget.Files)&&deltaImported.Id!=deltaTarget.Id&&
                    File.ReadAllBytes(named).SequenceEqual(namedBefore)&&!File.Exists(newProfile),
                    "differential reconstruction exactly matches target manifest without live mutation");
                var deltaReview=OpsisRecoveryHub.ReviewOwnedSettings(deltaImported.Id);
                Verify(deltaReview.Rows.Any(x=>x.RelativePath=="profiles/Differential fixture.json"&&x.State=="Create")&&
                    deltaReview.Rows.All(x=>x.RelativePath!="deskstrip/config.json.bak"),
                    "differential review shows target files and never converts omission into deletion");
                OpsisRecoveryHub.RestoreReviewedSettings(deltaImported.Id,deltaReview.Token);
                Verify(File.ReadAllText(named)=="{\"workspace\":144}"&&File.ReadAllText(newProfile)=="{\"new\":true}"&&
                    File.ReadAllText(dockConfig+".bak")=="{\"IconSize\":29}"&&File.ReadAllText(lastSession)=="{\"session\":2}",
                    "differential restore uses existing journal and preserves omitted unrelated files");
                File.WriteAllBytes(named,namedBefore);
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    string uiArchive=Path.Combine(appdata,"portable-ui-"+language+".opsisbackup");
                    bool PumpUntil(Func<bool> done)
                    {
                        var wait=Stopwatch.StartNew();
                        while(wait.ElapsedMilliseconds<12000&&!done()){Application.DoEvents();Thread.Sleep(10);}
                        Application.DoEvents();return done();
                    }
                    using(var export=new PortableSettingsBackupDialog(false,new[]{manual}))
                    {
                        export.Show();Application.DoEvents();
                        export.Size=new Size(620,520);Application.DoEvents();
                        var action=AllControls(export).OfType<Button>().Single(x=>x.Name=="portable-action");
                        var status=AllControls(export).Single(x=>x.Name=="portable-status");
                        var pass=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-password");
                        var confirm=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-confirm");
                        var pathBox=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-path");
                        var source=AllControls(export).OfType<ComboBox>().Single(x=>x.Name=="portable-source");
                        Verify(!action.Enabled&&pass.UseSystemPasswordChar&&confirm.UseSystemPasswordChar,"actual "+language+" portable export masks both passphrases and requires input");
                        pathBox.Text=uiArchive;source.SelectedIndex=1;pass.Text=backupPassword;confirm.Text="not the fixture passphrase";
                        Verify(!action.Enabled&&status.Text.Contains(language=="el"?"δεν συμφωνούν":"do not match"),
                            "actual "+language+" portable export rejects mismatched confirmation");
                        confirm.Text=backupPassword;Application.DoEvents();
                        Verify(action.Enabled,"actual "+language+" portable export enables valid explicit input");
                        action.PerformClick();
                        Verify(!action.Enabled&&pass.TextLength==0&&confirm.TextLength==0,
                            "actual "+language+" portable export clears password controls and prevents duplicate request");
                        Verify(PumpUntil(()=>status.Text.Contains(language=="el"?"αρχείο εξήχθη":"file exported"))&&File.Exists(uiArchive),
                            "actual "+language+" portable export completes real authenticated file");
                        var footer=AllControls(export).Single(x=>x.Name=="portable-footer");
                        Verify(footer.ClientRectangle.Contains(action.Bounds),"actual "+language+" portable export narrow footer contains action");
                        Verify(status.Parent!=AllControls(export).Single(x=>x.Name=="portable-content")&&
                            status.Parent!.ClientRectangle.Contains(status.Bounds)&&status.Bottom<=footer.Top,
                            "actual "+language+" portable result stays outside editor scroll above footer");
                        int requiredStatusHeight=TextRenderer.MeasureText(status.Text,status.Font,new Size(status.Width,32767),
                            TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height;
                        Console.WriteLine($"TRACE portable layout {language}: width={status.Width}, height={status.Height}, requiredHeight={requiredStatusHeight}, parentWidth={status.Parent.ClientSize.Width}, padding={status.Parent.Padding.Horizontal}, margin={status.Margin.Horizontal}, dpi={status.DeviceDpi}");
                        Verify(status.Width>=status.Parent.ClientSize.Width-status.Parent.Padding.Horizontal-status.Margin.Horizontal-4&&
                            status.Height>=requiredStatusHeight,
                            "actual "+language+" portable result reserves measured full caption height");
                        // Re-layout completed outcomes across wide and narrow
                        // client widths; do not let an intermediate zero-height
                        // row poison subsequent measurements.
                        foreach(int width in new[]{800,620,740,620})
                        {
                            export.Size=new Size(width,520);Application.DoEvents();
                            int needed=TextRenderer.MeasureText(status.Text,status.Font,new Size(Math.Max(1,status.Width-status.Padding.Horizontal),32767),
                                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height+status.Padding.Vertical;
                            Console.WriteLine($"TRACE portable resize {language} {width}: status={status.Bounds}, required={needed}, footer={footer.Bounds}, action={action.Bounds}, parent={status.Parent!.ClientSize}");
                            var editor=AllControls(export).Single(x=>x.Name=="portable-content");
                            int innerWidth=status.Parent!.ClientSize.Width-status.Parent.Padding.Horizontal;
                            Verify(status.Parent is TableLayoutPanel&&status.Width==innerWidth&&footer.Width==innerWidth&&editor.Width==innerWidth&&
                                editor.Bottom<=status.Top&&status.Height>=needed&&status.Bottom<=footer.Top&&footer.ClientRectangle.Contains(action.Bounds),
                                "actual "+language+" portable completed result survives resize "+width);
                        }
                        using(var frame=new Bitmap(export.Width,export.Height)){export.DrawToBitmap(frame,new Rectangle(Point.Empty,export.Size));frame.Save(Path.Combine(output,"portable-export-"+language+".png"));}
                        export.Close();
                    }
                    using(var importDialog=new PortableSettingsBackupDialog(true))
                    {
                        importDialog.Show();Application.DoEvents();
                        importDialog.Size=new Size(620,520);Application.DoEvents();
                        var action=AllControls(importDialog).OfType<Button>().Single(x=>x.Name=="portable-action");
                        var status=AllControls(importDialog).Single(x=>x.Name=="portable-status");
                        var pass=AllControls(importDialog).OfType<TextBox>().Single(x=>x.Name=="portable-password");
                        var pathBox=AllControls(importDialog).OfType<TextBox>().Single(x=>x.Name=="portable-path");
                        Verify(pass.UseSystemPasswordChar&&!action.Enabled&&AllControls(importDialog).All(x=>x.Name!="portable-confirm"),
                            "actual "+language+" portable import uses one masked passphrase and explicit action");
                        pathBox.Text=uiArchive;pass.Text="Wrong fixture passphrase";action.PerformClick();
                        Verify(PumpUntil(()=>status.Text.Contains(language=="el"?"Αποτυχία ελέγχου":"Could not authenticate"))&&importDialog.ImportedSnapshot==null&&!action.Enabled&&pass.TextLength==0&&pass.Enabled,
                            "actual "+language+" portable import wrong passphrase leaves retryable state");
                        Verify(AllControls(importDialog).OfType<Button>().Single(x=>x.Name=="portable-close").Enabled&&
                            AllControls(importDialog).OfType<Button>().Single(x=>x.Name=="portable-browse").Enabled,
                            "actual "+language+" portable terminal error publishes only with editor and cancel ready");
                        pass.Text=backupPassword;Application.DoEvents();
                        Console.WriteLine($"TRACE portable retry {language}: action={action.Enabled}, visible={action.Visible}, passEnabled={pass.Enabled}, pathPresent={pathBox.TextLength>0}, dialog={importDialog.DialogResult}");
                        Verify(action.Enabled&&pass.Enabled&&action.Visible,"actual "+language+" portable import re-enables explicit retry after new input");
                        action.PerformClick();
                        bool staged=PumpUntil(()=>importDialog.ImportedSnapshot!=null&&action.Enabled&&
                            status.Text.Contains(language=="el"?"Δεν εφαρμόστηκαν":"No settings have been applied"));
                        Console.WriteLine($"TRACE portable staged {language}: staged={staged}, snapshot={importDialog.ImportedSnapshot!=null}, action={action.Enabled}, status={status.Text}, dialog={importDialog.DialogResult}");
                        Verify(staged&&
                            importDialog.DialogResult!=DialogResult.OK&&File.ReadAllBytes(named).SequenceEqual(namedBefore)&&
                            status.Text.Contains(language=="el"?"Δεν εφαρμόστηκαν":"No settings have been applied"),
                            "actual "+language+" portable import stages without automatic restore or review consent");
                        Verify(status.Parent!.ClientRectangle.Contains(status.Bounds)&&
                            status.Height>=TextRenderer.MeasureText(status.Text,status.Font,new Size(status.Width,32767),
                                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height,
                            "actual "+language+" portable import result fits all wrapped lines");
                        foreach(int width in new[]{800,620})
                        {
                            importDialog.Size=new Size(width,520);Application.DoEvents();
                            var footer=AllControls(importDialog).Single(x=>x.Name=="portable-footer");
                            var editor=AllControls(importDialog).Single(x=>x.Name=="portable-content");
                            // The dialog queues a second fit after a resize, so allow it a bounded
                            // time to settle; a layout that stays wrong still fails.
                            var close=AllControls(importDialog).Single(x=>x.Name=="portable-close");
                            bool Settled()
                            {
                                int innerWidth=status.Parent!.ClientSize.Width-status.Parent.Padding.Horizontal;
                                return footer is TableLayoutPanel&&status.Width==innerWidth&&footer.Width==innerWidth&&editor.Width==innerWidth&&
                                    editor.Bottom<=status.Top&&status.Bottom<=footer.Top&&footer.ClientRectangle.Contains(action.Bounds)&&
                                    footer.ClientRectangle.Contains(close.Bounds)&&!action.Bounds.IntersectsWith(close.Bounds);
                            }
                            bool settled=PumpUntil(Settled);
                            Console.WriteLine($"TRACE portable staged resize {language} {width}: settled={settled}, status={status.Bounds}, editor={editor.Bounds}, footer={footer.Bounds}, action={action.Bounds}, parent={status.Parent!.ClientSize}, padding={status.Parent.Padding.Horizontal}, enabled={action.Enabled}, snapshot={importDialog.ImportedSnapshot!=null}");
                            Verify(settled&&importDialog.ImportedSnapshot!=null&&action.Enabled&&importDialog.DialogResult!=DialogResult.OK,
                                "actual "+language+" staged portable import survives resize "+width);
                        }
                        using(var frame=new Bitmap(importDialog.Width,importDialog.Height)){importDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,importDialog.Size));frame.Save(Path.Combine(output,"portable-import-"+language+".png"));}
                        action.PerformClick();Application.DoEvents();
                        Verify(importDialog.DialogResult==DialogResult.OK,"actual "+language+" portable import requires separate explicit review action");
                    }
                }
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    var outputDelta=Path.Combine(appdata,"ui-"+language+".opsisdelta");
                    bool WaitUi(Func<bool> done)
                    {
                        var timer=Stopwatch.StartNew();
                        while(timer.ElapsedMilliseconds<12000&&!done()){Application.DoEvents();Thread.Sleep(10);}
                        Application.DoEvents();return done();
                    }
                    using(var export=new PortableSettingsBackupDialog(false,new[]{deltaTarget},differential:true))
                    {
                        export.Show();Application.DoEvents();
                        export.Size=new Size(660,560);Application.DoEvents();
                        var action=AllControls(export).OfType<Button>().Single(x=>x.Name=="portable-action");
                        var source=AllControls(export).OfType<ComboBox>().Single(x=>x.Name=="portable-source");
                        var baseBox=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-base-path");
                        var pathBox=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-path");
                        var pass=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-password");
                        var confirm=AllControls(export).OfType<TextBox>().Single(x=>x.Name=="portable-confirm");
                        var status=AllControls(export).Single(x=>x.Name=="portable-status");
                        source.SelectedIndex=1;pathBox.Text=outputDelta;pass.Text=confirm.Text=backupPassword;
                        Verify(!action.Enabled,"actual "+language+" differential export requires full base");
                        baseBox.Text=archive;Application.DoEvents();
                        Verify(action.Enabled,"actual "+language+" differential export accepts explicit complete pair");
                        action.PerformClick();
                        Verify(WaitUi(()=>status.Text.Contains(language=="el"?"Εξήχθη διαφορικό":"Differential exported"))&&File.Exists(outputDelta)&&
                            status.Text.Contains(language=="el"?"Αλλαγμένα: 2":"Changed: 2"),
                            "actual "+language+" differential export reports measured changed count");
                        using(var frame=new Bitmap(export.Width,export.Height)){export.DrawToBitmap(frame,new Rectangle(Point.Empty,export.Size));frame.Save(Path.Combine(output,"portable-differential-export-"+language+".png"));}
                        export.Close();
                    }
                    using(var importDialog=new PortableSettingsBackupDialog(true,differential:true))
                    {
                        importDialog.Show();Application.DoEvents();importDialog.Size=new Size(660,560);Application.DoEvents();
                        var action=AllControls(importDialog).OfType<Button>().Single(x=>x.Name=="portable-action");
                        var baseBox=AllControls(importDialog).OfType<TextBox>().Single(x=>x.Name=="portable-base-path");
                        var pathBox=AllControls(importDialog).OfType<TextBox>().Single(x=>x.Name=="portable-path");
                        var pass=AllControls(importDialog).OfType<TextBox>().Single(x=>x.Name=="portable-password");
                        var status=AllControls(importDialog).Single(x=>x.Name=="portable-status");
                        pathBox.Text=outputDelta;baseBox.Text=archive2;pass.Text=backupPassword;action.PerformClick();
                        Verify(WaitUi(()=>status.Text.Contains(language=="el"?"Αποτυχία ελέγχου":"Could not validate"))&&pass.Enabled&&importDialog.ImportedSnapshot==null,
                            "actual "+language+" differential wrong exact base fails safely and allows retry");
                        baseBox.Text=archive;pass.Text=backupPassword;Application.DoEvents();action.PerformClick();
                        Verify(WaitUi(()=>importDialog.ImportedSnapshot!=null&&action.Enabled&&
                            status.Text.Contains(language=="el"?"Δεν εφαρμόστηκαν":"No settings have been applied"))&&
                            importDialog.ImportedSnapshot!.Files.SequenceEqual(deltaTarget.Files)&&File.ReadAllBytes(named).SequenceEqual(namedBefore)&&
                            importDialog.DialogResult!=DialogResult.OK,
                            "actual "+language+" differential reconstructs verified snapshot without live apply");
                        using(var frame=new Bitmap(importDialog.Width,importDialog.Height)){importDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,importDialog.Size));frame.Save(Path.Combine(output,"portable-differential-import-"+language+".png"));}
                        action.PerformClick();Application.DoEvents();
                        Verify(importDialog.DialogResult==DialogResult.OK,"actual "+language+" differential requires separate explicit restore review");
                    }
                }
                File.WriteAllText(Path.Combine(output,"recovery-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual recovery, full and differential portable export/import dialogs; authenticated isolated snapshots; no automatic restore or Windows system writes",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--performance-review")
            {
                var metric = new AdvancedMetrics(0, 4096, 8192, 0, 0, 1, "fixture");
                Verify(metric.CpuReading==null,"performance missing CPU sample is not zero");
                Verify((metric with{CpuValid=true}).CpuReading==0,"performance actual zero CPU is valid");
                Verify((metric with{CpuValid=true,CpuPercent=double.NaN}).CpuReading==null,"performance invalid CPU sample rejected");
                Verify(metric.RamReading==50,"performance real memory percentage");
                Verify((metric with{TotalMemoryMb=0}).RamReading==null&&(metric with{AvailableMemoryMb=9000}).RamReading==null,"performance invalid memory counters not zero");
                Verify(HardwareProfileService.ParseTier("High")==HardwareTier.High&&HardwareProfileService.ParseTier("balanced")==HardwareTier.Balanced,"performance valid hardware tier parsed");
                Verify(HardwareProfileService.ParseTier("999")==null&&HardwareProfileService.ParseTier("bad")==null,"performance undefined tier rejected");
                Verify(PerformanceGovernor.DescribeState(true,false,HardwareTier.High,false,true,true)==PerformanceGovernor.AdaptiveState.Scheduled,"performance scheduled policy distinguished");
                Verify(PerformanceGovernor.DescribeState(true,false,HardwareTier.High,false,false,false)==PerformanceGovernor.AdaptiveState.SessionPaused,"performance paused policy distinguished");
                Verify(PerformanceGovernor.DescribeState(true,true,HardwareTier.High,false,true,false)==PerformanceGovernor.AdaptiveState.Forced,"performance manual profile distinguished");
                Verify(PerformanceGovernor.DescribeState(false,false,HardwareTier.High,false,true,false)==PerformanceGovernor.AdaptiveState.Disabled,"performance disabled policy distinguished");
                Verify(PerformanceGovernor.DescribeState(true,false,HardwareTier.Low,false,true,false)==PerformanceGovernor.AdaptiveState.LowTier,"performance low tier distinguished");
                Verify(PerformanceGovernor.DescribeState(true,false,HardwareTier.High,true,true,false)==PerformanceGovernor.AdaptiveState.SafeMode,"performance safe mode distinguished");
                Verify(PerformanceGovernor.DescribeState(true,false,HardwareTier.High,false,true,false)==PerformanceGovernor.AdaptiveState.NotScheduled,"performance unscheduled policy distinguished");
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    using var form=new Form{ClientSize=new Size(650,270),StartPosition=FormStartPosition.CenterScreen,BackColor=UiTheme.PageBackground};
                    using var policy=new MainWindow.PerformancePolicyCard{Dock=DockStyle.Fill};
                    form.Controls.Add(policy);
                    var sample=new PerformanceGovernor.PolicySnapshot(HardwareTier.High,HardwareTier.Balanced,
                        PerformanceGovernor.AdaptiveState.SessionPaused,HardwareTier.Low,HardwareTier.High,HardwareTier.Low,HardwareTier.Balanced);
                    policy.ShowPolicy(sample);form.Show();Application.DoEvents();
                    var labels=AllControls(policy).OfType<Label>().ToDictionary(x=>string.IsNullOrEmpty(x.Name)?Guid.NewGuid().ToString():x.Name);
                    Verify(labels["policy-base"].Text!=labels["policy-effective"].Text,"actual "+language+" policy base and effective differ");
                    Verify(labels["policy-widgets"].Text.Contains("×")&&labels["policy-deskstrip"].Text.Contains("1500 ms"),"actual "+language+" policy displays configured feature limits");
                    Verify(labels["policy-state"].AccessibleDescription==labels["policy-state"].Text,"actual "+language+" policy accessible session status");
                    string paused=labels["policy-state"].Text;
                    policy.ShowPolicy(sample with{State=PerformanceGovernor.AdaptiveState.Scheduled});
                    Verify(labels["policy-state"].Text!=paused,"actual "+language+" policy updates state without new timer");
                    policy.ShowPolicy(sample);
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,$"performance-policy-fixture-{language}.png"));}
                    form.Close();
                }
                var before = new Dictionary<string,(long Down,long Up)>{{"adapter",(1024,2048)}};
                var after = new Dictionary<string,(long Down,long Up)>{{"adapter",(3072,3072)}};
                var rate=AdvancedSystemMonitorService.CalculateNetworkRate(before,after,2);
                Verify(rate is {Down:1,Up:.5},"performance network rate uses bytes and elapsed seconds");
                Verify(AdvancedSystemMonitorService.CalculateNetworkRate(before,before,2) is {Down:0,Up:0},"performance measured idle network is zero");
                Verify(AdvancedSystemMonitorService.CalculateNetworkRate(before,after,0)==null&&AdvancedSystemMonitorService.CalculateNetworkRate(before,after,31)==null,"performance network rejects invalid interval and resume gap");
                Verify(AdvancedSystemMonitorService.CalculateNetworkRate(after,before,2)==null,"performance reset counter creates unknown gap");
                Verify(AdvancedSystemMonitorService.CalculateNetworkRate(before,new Dictionary<string,(long Down,long Up)>{{"replacement",(3072,3072)}},2)==null,"performance adapter change creates unknown gap");
                Verify(metric.DownloadReading==null&&metric.UploadReading==null&&metric.ProcessReading==null,"performance unobserved network and process count are unknown");
                Verify((metric with{NetworkValid=true,ProcessCountValid=true}).DownloadReading==0&&(metric with{ProcessCountValid=true}).ProcessReading==1,"performance observed idle network and count remain valid");
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    using var form=new Form{ClientSize=new Size(520,260),StartPosition=FormStartPosition.CenterScreen,BackColor=UiTheme.PageBackground};
                    var stack=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8)};
                    for(int i=0;i<3;i++)stack.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
                    using var cpu=new MainWindow.MeterCard("CPU",0){Dock=DockStyle.Fill};
                    using var ram=new MainWindow.MeterCard(language=="el"?"Μνήμη":"Memory",0){Dock=DockStyle.Fill};
                    using var gpu=new MainWindow.MeterCard("GPU",0){Dock=DockStyle.Fill};
                    stack.Controls.Add(cpu,0,0);stack.Controls.Add(ram,0,1);stack.Controls.Add(gpu,0,2);form.Controls.Add(stack);
                    string unavailable=language=="el"?"Μη διαθέσιμο":"Unavailable";
                    cpu.SetValue(0,"0.0%");ram.SetValue(50,"4096 / 8192 MB · 50%");gpu.SetValue(null,unavailable+" · 42°C");
                    form.Show();Application.DoEvents();
                    Verify(cpu.HasReading&&ram.HasReading&&!gpu.HasReading,"actual "+language+" meter distinguishes zero and unavailable");
                    Verify(gpu.AccessibleDescription.Contains(unavailable),"actual "+language+" accessible unavailable status");
                    gpu.SetValue(77,"77%");Verify(gpu.HasReading,"actual "+language+" sensor recovery restores measured bar");
                    gpu.SetValue(double.NaN,unavailable);Verify(!gpu.HasReading,"actual "+language+" malformed value removes prior reading");
                    gpu.SetValue(null,unavailable+" · 42°C");
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,$"performance-meter-fixture-{language}.png"));}
                    form.Close();
                }
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    using var form=new Form{ClientSize=new Size(600,180),StartPosition=FormStartPosition.CenterScreen,BackColor=UiTheme.PageBackground};
                    using var graph=new MainWindow.SparklineCard(language=="el"?"Δίκτυο":"Network",2,100,8){Dock=DockStyle.Fill};
                    form.Controls.Add(graph);
                    graph.Push(20,10,"20 / 10");graph.Push(50,30,"50 / 30");graph.Push(null,null,"Unavailable");
                    graph.Push(0,0,"0 / 0");graph.Push(80,40,"80 / 40");graph.Push(60,null,"60 / —");
                    Verify(graph.PrimaryHistory.Length==6&&graph.SecondaryHistory.Length==6&&graph.PrimaryHistory[2]==null&&graph.SecondaryHistory[5]==null,"actual "+language+" graph preserves aligned missing samples");
                    Verify(graph.PrimaryHistory[3]==0&&graph.PrimaryHistory[2]==null,"actual "+language+" graph distinguishes measured zero");
                    graph.Push(double.NaN,-1,"—");Verify(graph.PrimaryHistory[^1]==null&&graph.SecondaryHistory[^1]==null,"actual "+language+" graph rejects invalid values");
                    graph.Push(40,20,language=="el"?"Λήψη 40 · Αποστολή 20":"Down 40 · Up 20");
                    form.Show();Application.DoEvents();
                    Verify(graph.PrimaryHistory.Length==8&&graph.AccessibleDescription.Contains("40"),"actual "+language+" graph bounded accessible readout");
                    using(var frame=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(frame,new Rectangle(Point.Empty,form.Size));frame.Save(Path.Combine(output,$"performance-network-fixture-{language}.png"));}
                    graph.Push(10,5,"10 / 5");Verify(graph.PrimaryHistory.Length==8&&graph.PrimaryHistory[0]==50,"actual "+language+" graph rolling history bounded");
                    form.Close();
                }
                LocalizationManager.SetLanguage("en");
                using(var shell=new MainWindow())
                {
                    shell.Size=new Size(1280,800);shell.Show();Application.DoEvents();
                    shell.NavigateTo("Performance");Application.DoEvents();
                    var meters=AllControls(shell).OfType<MainWindow.MeterCard>().Where(c=>c.Name.StartsWith("performance-")).ToArray();
                    Verify(meters.Length==3&&meters.All(c=>c.Visible&&c.Width>240),"actual Performance page mounts existing three meters");
                    var charts=AllControls(shell).OfType<MainWindow.SparklineCard>().Where(c=>c.Name.StartsWith("performance-")).ToArray();
                    Verify(charts.Length==2&&charts.All(c=>!string.IsNullOrWhiteSpace(c.AccessibleDescription)),"actual Performance page initializes chart status");
                    // Wait for existing page-visible timer only; no fabricated live metrics.
                    var deadline=Stopwatch.StartNew();
                    while(deadline.ElapsedMilliseconds<6500&&charts.Any(c=>c.PrimaryHistory.Length<2)){Application.DoEvents();Thread.Sleep(30);}
                    Verify(charts.All(c=>c.PrimaryHistory.Length>=2),"actual Performance page existing timer feeds chart samples");
                    var policy=AllControls(shell).OfType<MainWindow.PerformancePolicyCard>().Single();
                    Verify(policy.Visible&&policy.Width==meters[0].Width&&policy.Width==charts[0].Width,"actual Performance page mounts same-width policy card");
                    Verify(AllControls(policy).OfType<Label>().Any(c=>c.Name=="policy-state"&&!string.IsNullOrWhiteSpace(c.AccessibleDescription)),"actual Performance page policy reads existing governor");
                    using(var policyFrame=new Bitmap(policy.Width,policy.Height)){policy.DrawToBitmap(policyFrame,new Rectangle(Point.Empty,policy.Size));policyFrame.Save(Path.Combine(output,"performance-policy-actual.png"));}
                    using(var frame=new Bitmap(shell.Width,shell.Height)){shell.DrawToBitmap(frame,new Rectangle(Point.Empty,shell.Size));frame.Save(Path.Combine(output,"performance-actual.png"));}
                    shell.Close();
                }
                File.WriteAllText(Path.Combine(output,"performance-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual meter controls with isolated samples and mounted live page; not physical sensor validation",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--audio-review")
            {
                Verify(VirtualWorkspaces.IsNativePanelKey(0x41)&&VirtualWorkspaces.IsNativePanelKey(0x42)&&VirtualWorkspaces.IsNativePanelKey(0x4E)&&!VirtualWorkspaces.IsNativePanelKey(0x44),"native panel routing restricted to existing three shortcuts");
                Verify(VirtualWorkspaces.NativePanelAllowed(true,false,false,false,false,false,false,false),"native panel explicit local admission");
                Verify(!VirtualWorkspaces.NativePanelAllowed(false,false,false,false,false,false,false,false)&&!VirtualWorkspaces.NativePanelAllowed(true,true,false,false,false,false,false,false),"native panel unsupported and fixture denied");
                Verify(!VirtualWorkspaces.NativePanelAllowed(true,false,true,false,false,false,false,false)&&!VirtualWorkspaces.NativePanelAllowed(true,false,false,true,false,false,false,false)&&!VirtualWorkspaces.NativePanelAllowed(true,false,false,false,true,false,false,false),"native panel shutdown safe mode and compatibility hold denied");
                Verify(!VirtualWorkspaces.NativePanelAllowed(true,false,false,false,false,true,false,false)&&!VirtualWorkspaces.NativePanelAllowed(true,false,false,false,false,false,true,false)&&!VirtualWorkspaces.NativePanelAllowed(true,false,false,false,false,false,false,true),"native panel lock remote and held keys denied");
                var chord=VirtualWorkspaces.PanelChord(0x4E);
                Verify(chord.Length==4&&chord[0]==((ushort)0x5B,false)&&chord[1]==((ushort)0x4E,false)&&chord[2]==((ushort)0x4E,true)&&chord[3]==((ushort)0x5B,true),"notification chord balanced native events");
                Verify(VirtualWorkspaces.PanelChord(0x44).Length==0&&VirtualWorkspaces.ReleasePanelPrefix(0x44,2).Length==0,"native panel unknown command not synthesized");
                Verify(VirtualWorkspaces.ReleasePanelPrefix(0x4E,0).Length==0&&VirtualWorkspaces.ReleasePanelPrefix(0x4E,4).Length==0&&VirtualWorkspaces.ReleasePanelPrefix(0x4E,2).SequenceEqual(chord.Skip(2)),"native panel partial cleanup only accepted prefix");
                Verify(SystemControlService.ValidVolume(0)&&SystemControlService.ValidVolume(1)&&SystemControlService.ValidVolume(.42f),"audio snapshot accepts finite endpoint boundaries");
                Verify(!SystemControlService.ValidVolume(float.NaN)&&!SystemControlService.ValidVolume(float.PositiveInfinity)&&!SystemControlService.ValidVolume(-.01f)&&!SystemControlService.ValidVolume(1.01f),"audio snapshot rejects invalid device values");
                var audioReading = new SystemControlService.AudioReading("fixture-audio",.42f,false);
                Verify(SystemControlService.SameAudioReading(audioReading,audioReading with{Volume=.421f},true,true),"audio target accepts small readback tolerance");
                Verify(!SystemControlService.SameAudioReading(audioReading,audioReading with{Id="other"},true,true),"audio target rejects switched output");
                Verify(!SystemControlService.SameAudioReading(audioReading,audioReading with{Volume=.5f},true,true),"audio slider rejects stale displayed volume");
                Verify(!SystemControlService.SameAudioReading(audioReading,audioReading with{Muted=true},true,true),"audio slider rejects stale mute");
                Verify(SystemControlService.SameAudioReading(audioReading,audioReading with{Volume=.5f},false,true),"mute-only action preserves unrelated volume change");
                Verify(!SystemControlService.SameAudioReading(audioReading,audioReading with{Volume=float.NaN},false,true)&&!SystemControlService.SameAudioReading(audioReading,null,true,true),"audio target rejects invalid and unavailable readings");
                var bright = new SystemControlService.BrightnessReading("fixture-display",40);
                Verify(SystemControlService.SelectBrightnessTarget(new[]{bright})==bright,"single active brightness identity admitted");
                Verify(SystemControlService.SelectBrightnessTarget(Array.Empty<SystemControlService.BrightnessReading>())==null,"no brightness identity stays unknown");
                Verify(SystemControlService.SelectBrightnessTarget(new[]{bright,bright with{Instance="second"}})==null,"multiple active brightness owners rejected");
                Verify(SystemControlService.SelectBrightnessTarget(new[]{bright,bright})==null,"duplicate active brightness owner rejected");
                Verify(SystemControlService.SelectBrightnessTarget(new[]{bright with{Percent=101}})==null&&SystemControlService.SelectBrightnessTarget(new[]{bright with{Instance=""}})==null,"invalid brightness identity or reading rejected");
                Verify(SystemControlService.SameBrightnessReading(bright,bright with{Instance="FIXTURE-DISPLAY"}),"brightness identity comparison tolerates case");
                Verify(!SystemControlService.SameBrightnessReading(bright,bright with{Instance="new-display"})&&!SystemControlService.SameBrightnessReading(bright,bright with{Percent=41})&&!SystemControlService.SameBrightnessReading(bright,null),"brightness stale identity or external change rejected");
                var planA=new Guid("11111111-1111-1111-1111-111111111111");
                var planB=new Guid("22222222-2222-2222-2222-222222222222");
                var plans=new[]{new PowerPlanInfo{Guid=planA,Name="Fixture A",IsActive=true},new PowerPlanInfo{Guid=planB,Name="Fixture B"}};
                Verify(SystemControlService.CanSelectPowerPlan(planA,planA,planB,plans),"power plan admits exact displayed and current identities");
                Verify(!SystemControlService.CanSelectPowerPlan(planA,planB,planB,plans)&&!SystemControlService.CanSelectPowerPlan(null,planA,planB,plans),"power plan rejects external change or unknown baseline");
                Verify(!SystemControlService.CanSelectPowerPlan(planA,planA,Guid.Empty,plans)&&!SystemControlService.CanSelectPowerPlan(planA,planA,planB,new[]{plans[0]})&&!SystemControlService.CanSelectPowerPlan(planA,planA,planB,new[]{plans[0],plans[1],plans[1]}),"power plan rejects missing or duplicate target");
                foreach(bool quick in new[]{false,true})
                {
                    bool fail=false;
                    var state=new MotionDesk.Widgets.OpsisVolumeFlyout.AudioSnapshot("fixture","Isolated audio fixture",.42f,false);
                    using var audio=new MotionDesk.Widgets.OpsisVolumeFlyout("Compact",quick,()=>fail?throw new InvalidOperationException("fixture unavailable"):state);
                    audio.Show();Application.DoEvents();
                    string key=quick?"quick-settings":"volume";
                    Control Find(string name)=>AllControls(audio).Single(x=>x.Name==name);
                    var slider=(TrackBar)Find("audio-volume");
                    var mute=(CheckBox)Find("audio-mute");
                    var apply=(Button)Find("audio-apply");
                    var refresh=(Button)Find("audio-refresh");
                    var percent=Find("audio-percent");
                    var feedback=Find("audio-feedback");
                    var device=Find("audio-device");
                    Verify(slider.Value==42&&percent.Text=="42%"&&!apply.Enabled&&feedback.Text.Contains("Current"),key+" initial readback is not an applied change");
                    slider.Value=65;mute.Checked=true;Application.DoEvents();
                    Verify(apply.Enabled&&percent.Text=="65%"&&feedback.Text.Contains("Not applied"),key+" draft explicitly pending");
                    Verify(refresh.Text.Contains("Discard")&&refresh.AccessibleName.Contains("refresh"),key+" explicit discard label for pending changes");
                    apply.PerformClick();Application.DoEvents();
                    Verify(apply.Enabled&&feedback.Text.Contains("Not applied"),key+" fixture Apply cannot change native audio");
                    if(quick)
                    {
                        var notice=(Button)Find("quick-settings-notifications");
                        var nativeActions=Find("quick-settings-native-actions");
                        var nativeStatus=Find("quick-settings-native-status");
                        var shortcutScroll=Find("quick-settings-shortcuts");
                        Verify(notice.Parent==nativeActions&&nativeActions.Parent==shortcutScroll.Parent&&nativeStatus.Parent==shortcutScroll.Parent,
                            "quick settings native actions and status outside scrolling links");
                        Verify(shortcutScroll.Bottom<=nativeStatus.Top&&nativeStatus.Bottom<=nativeActions.Top&&nativeActions.Bottom<=Find("audio-actions").Top,
                            "quick settings fixed native status and both action rows do not overlap");
                        var nativeBounds=nativeActions.Bounds;
                        ((ScrollableControl)shortcutScroll).AutoScrollPosition=new Point(0,500);Application.DoEvents();
                        Verify(nativeActions.Bounds==nativeBounds&&notice.Visible,"quick settings native buttons remain visible after scrolling links");
                        notice.PerformClick();Application.DoEvents();
                        Verify(!audio.IsDisposed&&apply.Enabled&&Find("quick-settings-native-status").Text.Contains("discard")&&feedback.Text.Contains("Not applied"),"quick settings notification request preserves pending audio draft");
                        using var frame=new Bitmap(audio.Width,audio.Height);
                        audio.DrawToBitmap(frame,new Rectangle(Point.Empty,audio.Size));frame.Save(Path.Combine(output,"quick-settings-notification-draft.png"));
                    }
                    using(var frame=new Bitmap(audio.Width,audio.Height)){audio.DrawToBitmap(frame,new Rectangle(Point.Empty,audio.Size));frame.Save(Path.Combine(output,key+"-pending.png"));}
                    state=state with{Id="fixture-replaced",Volume=.31f,Muted=false};
                    refresh.PerformClick();Application.DoEvents();
                    Verify(slider.Value==31&&!mute.Checked&&!apply.Enabled&&percent.Text=="31%",key+" explicit refresh discards stale draft");
                    Verify(refresh.Text.Contains("Refresh"),key+" refresh label restored after draft");
                    if(quick)
                    {
                        Verify(Find("quick-settings-native-status").Text.Contains("Windows shortcuts")&&!Find("quick-settings-native-status").Text.Contains("discard"),
                            "quick settings explicit discard clears previous native draft status");
                        ((Button)Find("quick-settings-native-panel")).PerformClick();Application.DoEvents();
                        Verify(!audio.IsDisposed&&!apply.Enabled&&Find("quick-settings-native-status").Text.Contains("fixture"),"quick settings fixture cannot send native input");
                        Verify(feedback.Text.Contains("Current"),"quick settings separate native status does not overwrite audio readback");
                        using var frame=new Bitmap(audio.Width,audio.Height);
                        audio.DrawToBitmap(frame,new Rectangle(Point.Empty,audio.Size));frame.Save(Path.Combine(output,"quick-settings-native-unavailable.png"));
                    }
                    Verify(!device.Bounds.IntersectsWith(feedback.Bounds)&&!Find("audio-actions").Bounds.IntersectsWith(feedback.Bounds),key+" distinct status and footer layout");
                    if(quick)
                    {
                        var shortcuts=Find("quick-settings-shortcuts");
                        Verify(shortcuts.Height>100&&shortcuts.Bottom<=Find("audio-actions").Top, key+" scrolling shortcuts do not cover footer");
                        if(!SystemInformation.HighContrast)Verify(apply.BackColor==SpectrumShellStyle.Current.Base&&apply.FlatAppearance.BorderColor==SpectrumShellStyle.Current.Base,key+" disabled action has distinct Spectrum surface");
                    }
                    fail=true;refresh.PerformClick();Application.DoEvents();
                    Verify(!slider.Enabled&&!mute.Enabled&&!apply.Enabled&&percent.Text=="—"&&device.Text.Contains("unavailable"),key+" unavailable device never reported as zero or applied");
                    using(var frame=new Bitmap(audio.Width,audio.Height)){audio.DrawToBitmap(frame,new Rectangle(Point.Empty,audio.Size));frame.Save(Path.Combine(output,key+"-unavailable.png"));}
                    fail=false;refresh.PerformClick();Application.DoEvents();
                    Verify(slider.Enabled&&mute.Enabled&&!apply.Enabled&&percent.Text=="31%",key+" recovery restores actual fixture values");
                    audio.Close();
                }
                File.WriteAllText(Path.Combine(output,"audio-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual flyout controls with isolated read fixtures; no native audio writes or native shortcut invocation",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--dashboard-context")
            {
                var ctxDisplays=new[]{new MonitorTopologyService.Display("left","DISPLAY2",new Rectangle(-1920,0,1920,1080),new Rectangle(-1920,0,1920,1040),144,false),
                    new MonitorTopologyService.Display("primary","DISPLAY1",new Rectangle(0,0,2560,1440),new Rectangle(0,0,2560,1400),96,true)};
                var ctxLayout=MotionDesk.Widgets.ZoneLayoutStore.BuildTemplate("Columns",3,2);
                var ctxZones=new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData?>(StringComparer.OrdinalIgnoreCase){{"DISPLAY1",ctxLayout},{"DISPLAY2",null}};
                var ctxWidgets=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){{"DISPLAY1",2}};
                var ctxSnapshot=WorkspaceContextPanel.BuildSnapshot(ctxDisplays,ctxZones,ctxWidgets,new[]{"Work","Focus","__opsis-preview-hidden","work"},DateTimeOffset.Now);
                Verify(ctxSnapshot.Monitors[0].Display.Primary&&ctxSnapshot.Monitors[0].VisibleWidgets==2,"dashboard snapshot primary and visible widget count");
                Verify(ctxSnapshot.Monitors[1].ZoneKnown&&ctxSnapshot.Monitors[1].ExplicitLayout==null&&ctxSnapshot.Monitors[1].VisibleWidgets==0,"dashboard absent explicit zone not fabricated");
                Verify(ctxSnapshot.ProfileNames!.Count==2&&!ctxSnapshot.ProfileNames.Any(x=>x.StartsWith("__opsis")),"dashboard lists actual distinct public profile names");
                ctxLayout.Template="Changed source";
                Verify(ctxSnapshot.Monitors[0].ExplicitLayout!.Template!="Changed source","dashboard snapshot copies zone geometry");
                var ctxUnavailable=WorkspaceContextPanel.BuildSnapshot(ctxDisplays,null,null,null,DateTimeOffset.Now);
                Verify(ctxUnavailable.Monitors.All(x=>!x.ZoneKnown&&x.VisibleWidgets==null)&&ctxUnavailable.ProfileNames==null,"dashboard unavailable is not zero");
                var ctxUnplugged=WorkspaceContextPanel.BuildSnapshot(new[]{ctxDisplays[1]},ctxZones,ctxWidgets,new[]{"Focus"},DateTimeOffset.Now);
                Verify(WorkspaceContextPanel.RetainMonitor(ctxUnplugged.Monitors,ctxDisplays[0],false)==-1,"dashboard unplug does not substitute primary");
                foreach(var ctxLanguage in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(ctxLanguage);
                    var ctxCurrent=ctxSnapshot;string? ctxLoaded=null;string? ctxPreviewed=null;
                    using var ctxForm=new Form{ClientSize=new Size(740,420),StartPosition=FormStartPosition.CenterScreen};
                    using var ctxPanel=new WorkspaceContextPanel(()=>ctxCurrent,n=>ctxLoaded=n,n=>ctxPreviewed=n,()=>{},()=>{}){Dock=DockStyle.Fill};
                    ctxForm.Controls.Add(ctxPanel);ctxForm.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var ctxMonitor=AllControls(ctxPanel).OfType<ComboBox>().Single(x=>x.Name=="dashboard-context-monitor");
                    var ctxProfile=AllControls(ctxPanel).OfType<ComboBox>().Single(x=>x.Name=="dashboard-context-profile");
                    var ctxDetails=AllControls(ctxPanel).OfType<TextBox>().Single(x=>x.Name=="dashboard-context-details");
                    Button CtxButton(string id)=>AllControls(ctxPanel).OfType<Button>().Single(x=>x.Name==id);
                    Verify(ctxMonitor.Items.Count==2&&ctxMonitor.SelectedIndex==0&&ctxDetails.Text.Contains("2560")&&ctxDetails.Text.Contains("96 DPI"),"actual "+ctxLanguage+" dashboard selected monitor details");
                    Verify(!CtxButton("dashboard-context-load").Enabled&&!CtxButton("dashboard-context-preview").Enabled,"actual "+ctxLanguage+" no implicit profile selection");
                    ctxProfile.SelectedItem="Work";Application.DoEvents();
                    CtxButton("dashboard-context-preview").PerformClick();Application.DoEvents();
                    Verify(ctxPreviewed=="Work"&&ctxLoaded==null,"actual "+ctxLanguage+" explicit preview routes selected saved identity");
                    CtxButton("dashboard-context-load").PerformClick();Application.DoEvents();
                    Verify(ctxLoaded=="Work","actual "+ctxLanguage+" load route receives selected identity");
                    using(var ctxFrame=new Bitmap(ctxForm.Width,ctxForm.Height)){ctxForm.DrawToBitmap(ctxFrame,new Rectangle(Point.Empty,ctxForm.Size));ctxFrame.Save(Path.Combine(output,$"dashboard-context-fixture-{ctxLanguage}.png"));}
                    ctxMonitor.SelectedIndex=1;ctxCurrent=ctxUnplugged;CtxButton("dashboard-context-refresh").PerformClick();Application.DoEvents();
                    Verify(ctxMonitor.SelectedIndex==-1&&ctxProfile.SelectedIndex==-1&&!CtxButton("dashboard-context-load").Enabled,
                        "actual "+ctxLanguage+" refresh clears disconnected and removed identities");
                    ctxForm.Close();
                }
                LocalizationManager.SetLanguage("en");
                var ctxSkin=AppSettings.Load();ctxSkin.MainWindowSkin="Studio";ctxSkin.WindowSkinRevision=1;ctxSkin.Save();
                using(var ctxShell=new MainWindow())
                {
                    ctxShell.Size=new Size(1280,800);ctxShell.Show();for(int n=0;n<15;n++){Application.DoEvents();Thread.Sleep(20);}
                    ctxShell.NavigateTo("Dashboard");Application.DoEvents();
                    var actualContext=AllControls(ctxShell).OfType<WorkspaceContextPanel>().Single();
                    Verify(AllControls(ctxShell).OfType<Label>().Any(x=>x.Text.StartsWith("OPSIS Spectrum",StringComparison.Ordinal)),
                        "R5 Studio Dashboard uses approved Spectrum product identity");
                    Verify(actualContext.Visible&&actualContext.Width>240&&actualContext.Height>=300,"actual Studio Dashboard mounts existing context panel");
                    using(var ctxFrame=new Bitmap(ctxShell.Width,ctxShell.Height)){ctxShell.DrawToBitmap(ctxFrame,new Rectangle(Point.Empty,ctxShell.Size));ctxFrame.Save(Path.Combine(output,"dashboard-context-actual.png"));}
                    ctxShell.Close();
                }
                File.WriteAllText(Path.Combine(output,"dashboard-context-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual dashboard card, isolated UI fixtures; no real profile activation",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--universal-search-review")
            {
                Verify(MainWindow.SearchDestinationRank("Explorer","Explorer folders","Explorer")>
                    MainWindow.SearchDestinationRank("Settings","Settings Explorer","Explorer"),"exact title outranks broad keyword");
                Verify(MainWindow.SearchDestinationRank("Explorer Studio","Explorer Studio","Explorer")>
                    MainWindow.SearchDestinationRank("Other Explorer","Other Explorer","Explorer"),"title prefix outranks substring");
                Verify(MainWindow.SearchDestinationRank("Εμφάνιση","Εμφάνιση χρώματα","emfanisi")>0,"Greeklish title uses existing matcher");
                Verify(MainWindow.SearchDestinationRank("Settings","Settings","zzq-no-result-7391")==0,"unmatched feature has zero rank");
                var searchSkin=AppSettings.Load();searchSkin.MainWindowSkin="Studio";searchSkin.WindowSkinRevision=1;searchSkin.Save();
                var searchEvidence=new List<object>();
                void CaptureSuggestions(Form form,ListBox list,string key)
                {
                    // DrawToBitmap can render siblings in reverse order. Save the
                    // actual list independently, plus a native hit-test and real
                    // screen pixels only when the test window owns the foreground.
                    using(var isolated=new Bitmap(list.Width,list.Height))
                    {
                        list.DrawToBitmap(isolated,new Rectangle(Point.Empty,list.Size));
                        isolated.Save(Path.Combine(output,key+"-control.png"));
                    }
                    var screenRect=list.RectangleToScreen(list.ClientRectangle);
                    bool canObserve=Environment.UserInteractive&&GetForegroundWindow()==form.Handle&&
                        SystemInformation.VirtualScreen.Contains(screenRect)&&screenRect.Width>0&&screenRect.Height>0;
                    string native="not-observed",capture="not-observed";
                    if(canObserve)
                    {
                        var point=new Point(screenRect.Left+screenRect.Width/2,
                            screenRect.Top+Math.Min(Math.Max(2,list.ItemHeight/2),Math.Max(2,screenRect.Height-2)));
                        var hit=WindowFromPoint(point);
                        bool owns=hit==list.Handle||IsChild(list.Handle,hit);
                        native=owns?"visible-list-window":"obscured-or-unexpected-window";
                        if(owns)
                        {
                            try
                            {
                                using var screenFrame=new Bitmap(screenRect.Width,screenRect.Height);
                                using(var graphics=Graphics.FromImage(screenFrame))
                                    graphics.CopyFromScreen(screenRect.Location,Point.Empty,screenRect.Size);
                                screenFrame.Save(Path.Combine(output,key+"-screen.png"));
                                capture="captured";
                            }
                            catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.ExternalException)
                            {capture="unavailable: "+ex.GetType().Name;}
                        }
                    }
                    searchEvidence.Add(new{key,native,capture,screenRect,foreground=GetForegroundWindow()==form.Handle});
                    File.WriteAllText(Path.Combine(output,"search-overlay-evidence-report.json"),JsonSerializer.Serialize(searchEvidence));
                    if(canObserve)Verify(native=="visible-list-window",key+" native topmost hit is actual suggestions list");
                    else Console.WriteLine("OBSERVATION "+key+" native screen unavailable; no visual acceptance");
                }
                foreach(var searchLocale in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(searchLocale);
                    using var searchShell=new MainWindow();
                    searchShell.Size=new Size(1100,760);searchShell.Show();
                    for(int i=0;i<15;i++){Application.DoEvents();Thread.Sleep(20);}
                    var searchInput=AllControls(searchShell).OfType<TextBox>().Single(c=>c.Name=="universal-feature-search");
                    searchInput.Focus();searchInput.Text=searchLocale=="el"?"ομάδες εκκίνησης":"launch groups";
                    Application.DoEvents();
                    var searchResults=AllControls(searchShell).OfType<ListBox>().Single(c=>c.Name=="universal-feature-results");
                    Verify(searchResults.Visible&&searchResults.Items.Count>1&&searchResults.SelectedIndex==0,"actual "+searchLocale+" launch groups searchable");
                    Verify(searchShell.ClientRectangle.Contains(searchResults.Bounds),"actual "+searchLocale+" suggestions within client area");
                    var searchClear=AllControls(searchShell).OfType<Button>().Single(c=>c.Name=="universal-feature-clear");
                    Verify(searchClear.Visible&&!string.IsNullOrWhiteSpace(searchClear.AccessibleName)&&
                        searchInput.Parent==searchClear.Parent&&!searchInput.Bounds.IntersectsWith(searchClear.Bounds),
                        "actual "+searchLocale+" clear control accessible and separate from input");
                    Verify(searchResults.Parent==searchShell&&searchShell.Controls.GetChildIndex(searchResults)==0,
                        "actual "+searchLocale+" suggestions top of managed z-order");
                    CaptureSuggestions(searchShell,searchResults,"universal-search-"+searchLocale);
                    using(var searchFrame=new Bitmap(searchShell.Width,searchShell.Height))
                    {searchShell.DrawToBitmap(searchFrame,new Rectangle(Point.Empty,searchShell.Size));searchFrame.Save(Path.Combine(output,$"universal-search-{searchLocale}.png"));}
                    searchInput.Text="zzq-no-result-7391";Application.DoEvents();
                    Verify(searchResults.Items.Count==2&&searchResults.Items[0]!.ToString()!.Contains(searchLocale=="el"?"Δεν βρέθηκαν":"No matching"),"actual "+searchLocale+" empty search explicitly distinguished from advanced action");
                    int beforeForms=Application.OpenForms.Count;
                    typeof(Control).GetMethod("OnKeyDown",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
                        .Invoke(searchInput,new object[]{new KeyEventArgs(Keys.Enter)});
                    Application.DoEvents();
                    Verify(Application.OpenForms.Count==beforeForms&&searchResults.Visible&&searchInput.Text=="zzq-no-result-7391","actual "+searchLocale+" Enter on no-result row cannot invoke advanced command");
                    CaptureSuggestions(searchShell,searchResults,"universal-search-empty-"+searchLocale);
                    using(var searchFrame=new Bitmap(searchShell.Width,searchShell.Height))
                    {searchShell.DrawToBitmap(searchFrame,new Rectangle(Point.Empty,searchShell.Size));searchFrame.Save(Path.Combine(output,$"universal-search-empty-{searchLocale}.png"));}
                    searchClear.PerformClick();Application.DoEvents();
                    Verify(searchInput.TextLength==0&&!searchResults.Visible&&searchResults.Items.Count==0&&!searchClear.Visible&&searchInput.Focused,
                        "actual "+searchLocale+" explicit clear closes suggestions and returns focus");
                    searchInput.Text="launch groups";Application.DoEvents();
                    searchInput.Text="";Application.DoEvents();
                    Verify(!searchResults.Visible&&searchResults.Items.Count==0,"actual "+searchLocale+" clear removes all stale rows");
                    searchShell.Close();
                }
                File.WriteAllText(Path.Combine(output,"universal-search-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="existing header navigation search; no advanced command execution",checks}));
                return 0;
            }
            if(args.Length==2&&args[1]=="--desktop-material-review")
            {
                var materialBefore=DesktopMaterial.Preset("Frosted");
                var materialAfter=materialBefore with {Mode="Custom",Tint="#336699",Opacity=50,Radius=30,ItemFontSize=18};
                var materialDiff=DesktopMaterialReviewDialog.Differences(materialBefore,materialAfter);
                Verify(materialDiff.Select(x=>x.Key).SequenceEqual(new[]{"Mode","Tint","Opacity","Radius","Item font size"}),"material review lists exact normalized changes");
                Verify(DesktopMaterialReviewDialog.TintComposite(materialAfter,Color.White).ToArgb()==Color.FromArgb(153,179,204).ToArgb(),"material swatch uses exact alpha composite");
                var materialSnapshot=DesktopMaterials.ReadReview(DesktopSurface.Containers);
                DesktopMaterials.SetReviewed(DesktopSurface.Containers,materialSnapshot,materialAfter);
                Verify(DesktopMaterials.ReadReview(DesktopSurface.Containers).Material==materialAfter,"reviewed material writes only selected surface");
                bool materialStale=false;
                try{DesktopMaterials.SetReviewed(DesktopSurface.Containers,materialSnapshot,materialBefore);}catch(InvalidOperationException){materialStale=true;}
                Verify(materialStale&&DesktopMaterials.ReadReview(DesktopSurface.Containers).Material==materialAfter,"stale material import rejected");
                var materialWidgetSnapshot=DesktopMaterials.ReadReview(DesktopSurface.Widgets);
                DesktopMaterials.SetReviewed(DesktopSurface.Widgets,materialWidgetSnapshot,DesktopMaterial.Preset("Solid"));
                var materialWidgetActual=DesktopMaterials.ReadReview(DesktopSurface.Widgets);
                Verify(materialWidgetActual.WidgetMode=="Transparent"&&materialWidgetActual.WidgetTintPercent==100&&materialWidgetActual.WidgetTintColor=="Material","reviewed widget import retains existing side effect contract");
                foreach(var materialLanguage in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(materialLanguage);
                    using var materialDialog=new DesktopMaterialReviewDialog(DesktopSurface.Containers,materialBefore,materialAfter);
                    materialDialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var materialTable=AllControls(materialDialog).OfType<ListView>().Single(x=>x.Name=="desktop-material-differences");
                    Verify(materialTable.Items.Count==5&&materialDialog.CancelButton!=null,"actual "+materialLanguage+" material review has exact changed rows and cancellation");
                    using(var frame=new Bitmap(materialDialog.Width,materialDialog.Height)){materialDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,materialDialog.Size));frame.Save(Path.Combine(output,$"desktop-material-{materialLanguage}.png"));}
                    materialDialog.Close();
                }
                File.WriteAllText(Path.Combine(output,"desktop-material-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual import review, isolated settings writes, swatch only, no GPU rendering",checks}));
                return 0;
            }
            if(args.Length==2&&(args[1] is "--window-dock-review" or "--window-rule-review" or "--deskstrip-group-review"))
            {
                bool runRules=args[1]!="--deskstrip-group-review";
                bool runGroups=args[1]!="--window-rule-review";
                var ruleDisplays=new[]{new MonitorTopologyService.Display("left","DISPLAY2",new Rectangle(-1920,0,1920,1080),new Rectangle(-1920,0,1920,1040),144,false),
                    new MonitorTopologyService.Display("main","DISPLAY1",new Rectangle(0,0,1920,1080),new Rectangle(0,0,1920,1040),96,true)};
                var ruleDraft=new WindowRulesEngine.Rule{Process="notepad",MoveAndResize=true,X=-600,Y=40,Width=900,Height=600};
                if(runRules)
                {
                var ruleFitted=WindowRulePlacementDiagram.Resolve(ruleDraft,ruleDisplays);
                Verify(ruleDisplays[0].WorkingArea.Contains(ruleFitted)&&ruleFitted.X<0,"rule diagram uses actual negative-monitor fit");
                var ruleMissing=WindowRulesEngine.Copy(ruleDraft);ruleMissing.X=5000;
                Verify(WindowRulePlacementDiagram.Resolve(ruleMissing,ruleDisplays).IsEmpty,"missing monitor does not redirect rule");
                var ruleNoMove=WindowRulesEngine.Copy(ruleDraft);ruleNoMove.MoveAndResize=false;
                Verify(WindowRulePlacementDiagram.Resolve(ruleNoMove,ruleDisplays).IsEmpty,"no-move rule does not invent geometry");
                var ruleSnapshot=WindowRulesEngine.ReadReview();
                WindowRulesEngine.SaveReviewed(ruleSnapshot,new[]{ruleDraft});
                Verify(WindowRulesEngine.ReadReview().Rules.Count==1,"actual disabled rule stored in isolated fixture");
                bool ruleStale=false;try{WindowRulesEngine.SaveReviewed(ruleSnapshot,Array.Empty<WindowRulesEngine.Rule>());}catch(InvalidOperationException){ruleStale=true;}
                Verify(ruleStale&&WindowRulesEngine.ReadReview().Rules.Count==1,"stale rule editor cannot replace newer rule");
                bool ruleDuplicate=false;try{WindowRulesEngine.ValidateDraft(new[]{ruleDraft,new WindowRulesEngine.Rule{Process="NOTEPAD.exe"}});}catch(InvalidDataException){ruleDuplicate=true;}
                Verify(ruleDuplicate,"duplicate normalized process blocked");
                bool ruleProtected=false;try{WindowRulesEngine.ValidateDraft(new[]{new WindowRulesEngine.Rule{Process="explorer"}});}catch(InvalidDataException){ruleProtected=true;}
                Verify(ruleProtected,"protected shell process blocked");
                }
                if(runGroups)
                {
                var work=new Rectangle(-1920,0,1920,1040);
                var bottom=new Rectangle(-1200,982,480,50);
                var reveal=MotionDesk.Widgets.DeskStripEdge.RevealArea(work,bottom,MotionDesk.Widgets.DockPosition.Bottom);
                var corridor=MotionDesk.Widgets.DeskStripEdge.KeepAliveArea(work,bottom,MotionDesk.Widgets.DockPosition.Bottom);
                Verify(reveal==new Rectangle(-1200,1036,480,4),"deskstrip negative monitor work-area reveal geometry");
                Verify(corridor.Contains(new Point(-1000,1034))&&!reveal.Contains(new Point(-1000,1034)),"deskstrip visible corridor bridges margin without widening hidden trigger");
                Verify(!corridor.Contains(new Point(-700,1034))&&work.Contains(corridor),"deskstrip corridor restricted to actual monitor and dock span");
                var top=new Rectangle(-1200,8,480,50);
                var left=new Rectangle(-1912,200,50,400);
                var right=new Rectangle(-58,200,50,400);
                Verify(MotionDesk.Widgets.DeskStripEdge.RevealArea(work,top,MotionDesk.Widgets.DockPosition.Top)==new Rectangle(-1200,0,480,4),"deskstrip top reveal geometry");
                Verify(MotionDesk.Widgets.DeskStripEdge.RevealArea(work,left,MotionDesk.Widgets.DockPosition.Left)==new Rectangle(-1920,200,4,400),"deskstrip left reveal geometry");
                Verify(MotionDesk.Widgets.DeskStripEdge.RevealArea(work,right,MotionDesk.Widgets.DockPosition.Right)==new Rectangle(-4,200,4,400),"deskstrip right reveal geometry");
                Verify(MotionDesk.Widgets.DeskStripEdge.RevealArea(Rectangle.Empty,bottom,MotionDesk.Widgets.DockPosition.Bottom).IsEmpty,"deskstrip missing work area cannot reveal");
                Verify(!MotionDesk.Widgets.DeskStripEdge.ShouldHide(false,false,false,false,1649,1000)&&MotionDesk.Widgets.DeskStripEdge.ShouldHide(false,false,false,false,1650,1000),"deskstrip monotonic hide delay boundary");
                Verify(!MotionDesk.Widgets.DeskStripEdge.ShouldHide(true,false,false,false,2000,1000)&&!MotionDesk.Widgets.DeskStripEdge.ShouldHide(false,true,false,false,2000,1000)&&!MotionDesk.Widgets.DeskStripEdge.ShouldHide(false,false,true,false,2000,1000)&&!MotionDesk.Widgets.DeskStripEdge.ShouldHide(false,false,false,true,2000,1000),"deskstrip corridor popup context and drag keep dock visible");
                Verify(!MotionDesk.Widgets.DeskStripEdge.MirrorPresent("DISPLAY2",new[]{"DISPLAY1"})&&MotionDesk.Widgets.DeskStripEdge.MirrorPresent("DISPLAY2",new[]{"display2"})&&MotionDesk.Widgets.DeskStripEdge.MirrorPresent(null,new[]{"DISPLAY1"}),"deskstrip missing mirror never adopts primary fallback");
                var fit=MotionDesk.Widgets.DeskStripEdge.FitDock(work,MotionDesk.Widgets.DockPosition.Bottom,5000,90);
                Verify(work.Contains(fit)&&fit.Width==work.Width-16,"deskstrip long horizontal dock remains within work area");
                var vfit=MotionDesk.Widgets.DeskStripEdge.FitDock(work,MotionDesk.Widgets.DockPosition.Left,5000,90);
                Verify(work.Contains(vfit)&&vfit.Height==work.Height-16,"deskstrip long vertical dock remains within work area");
                var simple=MotionDesk.Widgets.DeskStripEdge.Viewport(400,500,900);
                Verify(!simple.Overflow&&simple.Offset==0&&simple.Position(50)==50,"deskstrip fitting dock preserves original content coordinates");
                var overflow=MotionDesk.Widgets.DeskStripEdge.Viewport(1000,400,2000);
                Verify(overflow.Overflow&&overflow.Offset==overflow.MaxOffset&&overflow.Position(1000)==overflow.End,"deskstrip overflow end reachable without moving owner");
                Verify(overflow.Direction(0)==-1&&overflow.Direction(399)==1&&!overflow.Contains(0)&&!overflow.Contains(399),"deskstrip overflow gutters are not item targets");
                Verify(MotionDesk.Widgets.DeskStripEdge.Viewport(1000,400,-100).Offset==0,"deskstrip negative scroll clamped");
                Verify(MotionDesk.Widgets.DeskStripEdge.MayDragScroll(1,1000,null)&&
                    !MotionDesk.Widgets.DeskStripEdge.MayDragScroll(1,1249,1000)&&
                    MotionDesk.Widgets.DeskStripEdge.MayDragScroll(1,1250,1000),
                    "deskstrip drag edge scroll rate limited");
                Verify(!MotionDesk.Widgets.DeskStripEdge.MayDragScroll(0,1250,1000)&&
                    !MotionDesk.Widgets.DeskStripEdge.MayDragScroll(1,900,1000),"deskstrip drag edge invalid direction and clock rejected");
                foreach(var orientation in new[]{MotionDesk.Widgets.DockPosition.Bottom,MotionDesk.Widgets.DockPosition.Left})
                {
                    var config=new MotionDesk.Widgets.DeskStripSettings{Position=orientation,ShowRunning=false,Magnify=false,IconSize=64,
                        Paths=Enumerable.Range(1,80).Select(n=>@"C:\fixture\dock-item-"+n+".exe").ToList()};
                    using var dockWindow=new MotionDesk.Widgets.DeskStripWindow(config,null);
                    bool vertical=orientation==MotionDesk.Widgets.DockPosition.Left;
                    var screen=Screen.FromRectangle(dockWindow.Bounds).WorkingArea;
                    var view=dockWindow.ScrollViewport;
                    Verify(view.Overflow&&screen.Contains(dockWindow.Bounds),"actual "+orientation+" dock clipped to monitor work area");
                    var edgePoint=vertical?new Point(dockWindow.Width/2,1):new Point(1,dockWindow.Height/2);
                    Verify(dockWindow.HitTest(edgePoint)==-1&&dockWindow.InsertionIndex(edgePoint)==-1,"actual "+orientation+" arrow gutter cannot activate or drop item");
                    Point At(double axis)=>vertical?new Point(dockWindow.Width/2,(int)axis):new Point((int)axis,dockWindow.Height/2);
                    var first=At(view.Position(10+64*1.32/2));
                    var second=At(view.Position(10+64*1.32*1.5));
                    dockWindow.BeginPointerGesture(first,MouseButtons.Left);
                    Verify(dockWindow.CompletePointerGesture(second,MouseButtons.Left)==null,"actual "+orientation+" different release item rejected");
                    dockWindow.BeginPointerGesture(first,MouseButtons.Left);
                    Verify(dockWindow.CompletePointerGesture(first,MouseButtons.Left)?.Key==config.Paths[0],"actual "+orientation+" exact pressed item retained");
                    Verify(dockWindow.CompletePointerGesture(first,MouseButtons.Left)==null,"actual "+orientation+" release token consumed once");
                    dockWindow.BeginPointerGesture(edgePoint,MouseButtons.Left);
                    Verify(dockWindow.CompletePointerGesture(first,MouseButtons.Left)==null,"actual "+orientation+" gutter press cannot activate item");
                    dockWindow.BeginPointerGesture(first,MouseButtons.Left);
                    Verify(dockWindow.ScrollItems(1)&&dockWindow.ScrollViewport.Offset>0,"actual "+orientation+" scrolling reaches later items");
                    Verify(dockWindow.CompletePointerGesture(first,MouseButtons.Left)==null,"actual "+orientation+" scroll invalidates prior press");
                    var beforeDrag=dockWindow.ScrollViewport.Offset;
                    Verify(!dockWindow.DragScrollAt(At(view.End+1),1000)&&dockWindow.ScrollViewport.Offset==beforeDrag,"actual "+orientation+" edge scrolling requires admitted drag");
                    int moves=0;while(moves++<150&&dockWindow.ScrollItems(1)){}
                    Verify(Math.Abs(dockWindow.ScrollViewport.Offset-dockWindow.ScrollViewport.MaxOffset)<.01&&!dockWindow.ScrollItems(1),
                        "actual "+orientation+" scroll stops at real extent");
                    var endView=dockWindow.ScrollViewport;
                    using(var frame=new Bitmap(dockWindow.Width,dockWindow.Height))
                    {
                        using(var g=Graphics.FromImage(frame)){g.Clear(Color.FromArgb(24,26,34));dockWindow.PaintStrip(g,false);}
                        frame.Save(Path.Combine(output,$"deskstrip-overflow-{orientation}.png"));
                    }
                    Verify(dockWindow.ScrollItems(-1)&&dockWindow.ScrollViewport.Offset<endView.Offset,"actual "+orientation+" previous items remain reachable");
                }
                var groupCatalog=new Dictionary<string,List<string>>{{"Office",new(){@"C:\fixture\one.exe",@"C:\fixture\two.exe"}}};
                var groupToken=MotionDesk.Widgets.DeskStripWindow.LaunchGroupReviewToken(groupCatalog);
                groupCatalog["Office"].Reverse();
                Verify(groupToken!=MotionDesk.Widgets.DeskStripWindow.LaunchGroupReviewToken(groupCatalog),"launch review detects ordered source changes");
                Verify(DeskStripLaunchGroupDialog.ValidSelection("Office","Office",50,groupCatalog.Keys)&&
                    !DeskStripLaunchGroupDialog.ValidSelection(null,"office",1,groupCatalog.Keys),"launch group name admission distinguishes edit and collision");
                Verify(!DeskStripLaunchGroupDialog.ValidSelection("Office","Office",51,groupCatalog.Keys),"launch group overflow not silently truncated");
                Verify(!DeskStripLaunchGroupDialog.ValidSelection(null,"New",1,Enumerable.Range(0,60).Select(i=>i.ToString())),"launch group catalogue capacity enforced");
                }
                foreach(var reviewLanguage in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(reviewLanguage);
                    if(runRules)
                    {
                    Console.WriteLine("TRACE window rule construct "+reviewLanguage);
                    using var ruleDialog=new WindowRuleReviewDialog(ruleDraft,Array.Empty<WindowRulesEngine.Rule>(),ruleDisplays);
                    ruleDialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var ruleProcess=AllControls(ruleDialog).OfType<TextBox>().Single(x=>x.Name=="window-rule-process");
                    var ruleSave=AllControls(ruleDialog).OfType<Button>().Single(x=>x.Name=="window-rule-save");
                    Verify(ruleSave.Enabled&&AllControls(ruleDialog).OfType<WindowRulePlacementDiagram>().Single().AccessibleDescription.Contains("900"),"actual "+reviewLanguage+" rule editor shows fitted geometry");
                    ruleProcess.Text="explorer";Application.DoEvents();Verify(!ruleSave.Enabled,"actual "+reviewLanguage+" invalid rule blocks save");
                    ruleProcess.Text="notepad";Application.DoEvents();
                    using(var frame=new Bitmap(ruleDialog.Width,ruleDialog.Height)){ruleDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,ruleDialog.Size));frame.Save(Path.Combine(output,$"window-rule-{reviewLanguage}.png"));}
                    Console.WriteLine("TRACE window rule close "+reviewLanguage);
                    ruleDialog.Close();
                    Console.WriteLine("TRACE window rule closed "+reviewLanguage);
                    }
                    if(runGroups)
                    {
                    using(var previewForm=new Form{ClientSize=new Size(380,190),StartPosition=FormStartPosition.CenterScreen})
                    using(var preview=new MainWindow.DeskStripEdgePreview{Dock=DockStyle.Fill})
                    {
                        previewForm.Controls.Add(preview);
                        preview.ShowState(MotionDesk.Widgets.DockPosition.Left,true);
                        previewForm.Show();Application.DoEvents();
                        Verify(preview.AccessibleDescription.Contains("4 px")&&preview.AccessibleDescription.Contains("650"),"actual "+reviewLanguage+" deskstrip diagram exposes reveal and delay");
                        using(var frame=new Bitmap(previewForm.Width,previewForm.Height)){previewForm.DrawToBitmap(frame,new Rectangle(Point.Empty,previewForm.Size));frame.Save(Path.Combine(output,$"deskstrip-edge-{reviewLanguage}.png"));}
                        preview.ShowState(MotionDesk.Widgets.DockPosition.Right,false);
                        Verify(!preview.AccessibleDescription.Contains("650")&&preview.AccessibleDescription.Contains("Right"),"actual "+reviewLanguage+" deskstrip diagram follows edge and disabled state");
                        foreach(var size in new[]{new Size(130,115),new Size(360,168),new Size(550,210)})
                        {
                            previewForm.ClientSize=size;
                            foreach(var edge in Enum.GetValues<MotionDesk.Widgets.DockPosition>())
                            {
                                preview.ShowState(edge,true);
                                Application.DoEvents();
                                using var edgeFrame=new Bitmap(preview.Width,preview.Height);
                                preview.DrawToBitmap(edgeFrame,new Rectangle(Point.Empty,edgeFrame.Size));
                                Verify(preview.AccessibleDescription.Contains("4 px"),"R5 DeskStrip shared edge diagram "+edge+" "+size+": "+reviewLanguage);
                            }
                        }
                        previewForm.Close();
                    }
                    // Actual card layout, synthetic content only: no notification permission or dismissal against Windows.
                    using(var notificationForm=new Form{ClientSize=new Size(340,220)})
                    {
                        int dismissed=0;
                        using var fixtureCard=new MotionDesk.Widgets.NotificationCard("Fixture app",
                            "A longer notification message to exercise wrapping and the dismiss control in a compact widget.",
                            "23/12/2026 10:30",SystemFonts.DefaultFont,SystemFonts.DefaultFont,
                            "Dismiss fixture",()=>dismissed++);
                        notificationForm.Controls.Add(fixtureCard);
                        notificationForm.Show();
                        foreach(int width in new[]{140,220,320})
                        {
                            fixtureCard.Width=width;
                            Application.DoEvents();
                            var dismiss=AllControls(fixtureCard).OfType<Button>().Single(x=>x.Name=="notification-dismiss");
                            var body=AllControls(fixtureCard).OfType<Label>().Single(x=>x.Name=="notification-body");
                            Verify(dismiss.Right<=fixtureCard.ClientSize.Width && body.Right<=fixtureCard.ClientSize.Width &&
                                body.Bottom<=fixtureCard.ClientSize.Height && dismiss.TabStop,
                                "R5 notification card fits width "+width+": "+reviewLanguage);
                        }
                        AllControls(fixtureCard).OfType<Button>().Single(x=>x.Name=="notification-dismiss").PerformClick();
                        Verify(dismissed==1,"R5 notification card keyboard-capable action routes once: "+reviewLanguage);
                        using(var frame=new Bitmap(fixtureCard.Width,fixtureCard.Height))
                        {
                            fixtureCard.DrawToBitmap(frame,new Rectangle(Point.Empty,frame.Size));
                            frame.Save(Path.Combine(output,$"notification-card-fixture-{reviewLanguage}.png"));
                        }
                        notificationForm.Close();
                    }
                    Console.WriteLine("TRACE launch group construct "+reviewLanguage);
                    using var groupDialog=new DeskStripLaunchGroupDialog("Office",new[]{@"C:\fixture\one.exe",@"C:\fixture\old.exe"},
                        new[]{@"C:\fixture\one.exe",@"C:\fixture\two.exe"},new[]{"Office"});
                    Console.WriteLine("TRACE launch group show "+reviewLanguage);
                    groupDialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    Console.WriteLine("TRACE launch group shown "+reviewLanguage);
                    var groupList=AllControls(groupDialog).OfType<ListView>().Single(x=>x.Name=="deskstrip-group-items");
                    Button GroupButton(string id)=>AllControls(groupDialog).OfType<Button>().Single(x=>x.Name==id);
                    Verify(groupList.Items.Count==3&&groupList.CheckedItems.Count==2&&GroupButton("deskstrip-group-save").Enabled,"actual "+reviewLanguage+" retains saved unpinned path");
                    groupList.Items[0].Selected=true;Application.DoEvents();GroupButton("deskstrip-group-down").PerformClick();Application.DoEvents();
                    Verify((string)groupList.Items[0].Tag! == @"C:\fixture\old.exe"&&groupList.CheckedItems.Count==2,"actual "+reviewLanguage+" reorder retains selection and identity");
                    using(var frame=new Bitmap(groupDialog.Width,groupDialog.Height)){groupDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,groupDialog.Size));frame.Save(Path.Combine(output,$"deskstrip-group-{reviewLanguage}.png"));}
                    GroupButton("deskstrip-group-reset").PerformClick();Application.DoEvents();
                    Verify((string)groupList.Items[0].Tag! == @"C:\fixture\one.exe","actual "+reviewLanguage+" reset restores original order");
                    groupDialog.Close();
                    Console.WriteLine("TRACE launch group closed "+reviewLanguage);
                    }
                }
                File.WriteAllText(Path.Combine(output,args[1].TrimStart('-')+"-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual rule and launch-group UI; isolated disabled-rule storage; no native move or launch",checks}));
                return 0;
            }
            if(args.Length==2 && args[1]=="--explorer-library-review")
            {
                var explorerSaved=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase)
                {{"same",new[]{@"C:\Work"}},{"conflict",new[]{@"C:\Old"}}};
                var explorerIncoming=new ExplorerSessionStore.SessionLibrary(1,new[]{
                    new ExplorerSessionStore.PortableSession(1,"New",new[]{@"C:\New"}),
                    new ExplorerSessionStore.PortableSession(1,"Same",new[]{@"C:\Work"}),
                    new ExplorerSessionStore.PortableSession(1,"Conflict",new[]{@"C:\Other"})});
                var explorerReview=ExplorerSessionStore.BuildLibraryReview(explorerIncoming,explorerSaved);
                Verify(explorerReview.Rows.Select(x=>x.State).SequenceEqual(new[]{"New","Identical","Conflict"}),"library preview classifies with existing merge policy");
                Verify(explorerReview.Rows[2].SavedFolders.SequenceEqual(new[]{@"C:\Old"}),"conflict preserves saved ordered paths");
                Verify(explorerReview.Token==ExplorerSessionStore.BuildLibraryReview(explorerIncoming,explorerSaved.Reverse().ToDictionary(x=>x.Key,x=>x.Value)).Token,"library token stable independent of catalogue enumeration");
                explorerSaved["conflict"]=new[]{@"C:\Changed"};
                Verify(explorerReview.Token!=ExplorerSessionStore.BuildLibraryReview(explorerIncoming,explorerSaved).Token,"library token detects changed saved paths");
                Verify(ExplorerSessionStore.FitsLibraryCapacity(31,1)&&!ExplorerSessionStore.FitsLibraryCapacity(31,2),"library capacity rejects entire overflow");
                var explorerActual=ExplorerSessionStore.ReviewLibrary(explorerIncoming);
                var explorerResult=ExplorerSessionStore.MergeReviewedLibrary(explorerIncoming,explorerActual.Token);
                Verify(explorerResult.Added==3,"reviewed merge persists only fixture metadata");
                bool explorerRejected=false;
                try{ExplorerSessionStore.MergeReviewedLibrary(explorerIncoming,explorerActual.Token);}catch(InvalidOperationException){explorerRejected=true;}
                Verify(explorerRejected,"stale import review rejected before write");
                foreach(var explorerLanguage in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(explorerLanguage);
                    using var explorerDialog=new ExplorerLibraryReviewDialog(explorerReview);
                    explorerDialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var explorerTable=AllControls(explorerDialog).OfType<ListView>().Single(x=>x.Name=="explorer-library-items");
                    var explorerDetail=AllControls(explorerDialog).OfType<TextBox>().Single(x=>x.Name=="explorer-library-details");
                    Button ExplorerButton(string id)=>AllControls(explorerDialog).OfType<Button>().Single(x=>x.Name==id);
                    Verify(explorerTable.Items.Count==3&&explorerTable.CheckedItems.Count==1&&ExplorerButton("explorer-library-apply").Enabled,"actual "+explorerLanguage+" review selects only new entries");
                    explorerTable.Items[0].Selected=false;explorerTable.Items[2].Selected=true;Application.DoEvents();
                    Verify(explorerDetail.Text.Contains(@"C:\Other")&&explorerDetail.Text.Contains(@"C:\Old"),"actual "+explorerLanguage+" conflict compares full paths");
                    using(var explorerFrame=new Bitmap(explorerDialog.Width,explorerDialog.Height))
                    {
                        explorerDialog.DrawToBitmap(explorerFrame,new Rectangle(Point.Empty,explorerDialog.Size));
                        explorerFrame.Save(Path.Combine(output,$"explorer-library-{explorerLanguage}.png"));
                    }
                    ExplorerButton("explorer-library-none").PerformClick();Application.DoEvents();
                    Verify(!ExplorerButton("explorer-library-apply").Enabled,"actual "+explorerLanguage+" empty selection cannot import");
                    ExplorerButton("explorer-library-new").PerformClick();Application.DoEvents();
                    Verify(ExplorerButton("explorer-library-apply").Enabled,"actual "+explorerLanguage+" select new restores valid selection");
                    explorerDialog.Close();
                    using var explorerCapacityDialog=new ExplorerLibraryReviewDialog(explorerReview with {ExistingCount=32});
                    explorerCapacityDialog.Show();Application.DoEvents();
                    Verify(!AllControls(explorerCapacityDialog).OfType<Button>().Single(x=>x.Name=="explorer-library-apply").Enabled,"actual "+explorerLanguage+" overflow blocked");
                    explorerCapacityDialog.Close();
                }
                File.WriteAllText(Path.Combine(output,"explorer-library-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual library review and isolated fixture metadata transaction; no native Explorer actions",checks}));
                return 0;
            }
            if(args.Length==2 && args[1]=="--taskbar-placement")
            {
                var taskScreen=new Rectangle(-1920,0,1920,1080);
                var taskWork=new Rectangle(-1920,0,1920,1040);
                var taskNative=new Rectangle(-1920,1040,1920,40);
                var taskContext=new TaskbarPlacementPreview.Context("Fixture monitor",taskScreen,taskWork,taskNative,false,Array.Empty<Rectangle>());
                var taskProfile=OpsisTaskbarDesigner.CreatePreset("Floating Glass");
                var taskFit=TaskbarPlacementPreview.Calculate(taskProfile,taskContext,3);
                Verify(taskFit.State=="Fits" && taskFit.Resolved==OpsisTaskbarDesigner.CalculateBounds(taskProfile,taskScreen,taskWork,taskNative,3),"preview uses actual negative-coordinate placement");
                var taskDockContext=taskContext with {Reservations=new[]{taskFit.Requested}};
                var taskShift=TaskbarPlacementPreview.Calculate(taskProfile,taskDockContext,3);
                Verify(taskShift.State=="Shifted" && taskWork.Contains(taskShift.Resolved)&&!taskShift.Resolved.IntersectsWith(taskFit.Requested),"preview resolves DeskStrip conflict using existing authority");
                var taskBlocked=TaskbarPlacementPreview.Calculate(taskProfile,taskContext with {Reservations=new[]{taskWork}},3);
                Verify(taskBlocked.State=="Suppressed"&&taskBlocked.Resolved.IsEmpty,"preview shows no safe placement");
                var taskMissing=TaskbarPlacementPreview.Calculate(OpsisTaskbarDesigner.Default,taskContext with {Native=Rectangle.Empty},3);
                Verify(taskMissing.State=="NoNative"&&taskMissing.Resolved.IsEmpty,"secondary native mode without native bar is suppressed");
                var taskVertical=TaskbarPlacementPreview.Calculate(OpsisTaskbarDesigner.CreatePreset("Vertical Studio"),taskContext,3);
                Verify(taskVertical.Resolved.Height>taskVertical.Resolved.Width && taskWork.Contains(taskVertical.Resolved),"vertical preview uses real work area");
                var taskBusy=TaskbarPlacementPreview.Calculate(taskProfile,taskContext,20);
                Verify(taskBusy.Resolved.Width>taskFit.Resolved.Width,"dynamic preview uses explicit sample item count");
                var taskToken=OpsisTaskbarDesigner.EditToken(taskProfile,null);
                Verify(taskToken==OpsisTaskbarDesigner.EditToken(OpsisTaskbarDesigner.Copy(taskProfile),null),"review token stable for identical saved state");
                Verify(taskToken!=OpsisTaskbarDesigner.EditToken(taskProfile,OpsisTaskbarDesigner.Copy(taskProfile)),"review token distinguishes inherited and explicit override");
                var taskChanged=OpsisTaskbarDesigner.Copy(taskProfile);taskChanged.Thickness++;
                Verify(taskToken!=OpsisTaskbarDesigner.EditToken(taskChanged,null),"review token detects changed persisted geometry");
                foreach(var taskLanguage in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(taskLanguage);
                    using var taskDesigner=new OpsisTaskbarDesignerForm();
                    taskDesigner.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var taskPreview=AllControls(taskDesigner).OfType<TaskbarPlacementPreview>().Single();
                    Verify(taskPreview.Visible && taskPreview.Height>72 && taskPreview.AccessibleName.Length>0,"actual "+taskLanguage+" designer uses accessible placement diagram");
                    var taskRegions=new[]{"taskbar-designer-heading","taskbar-designer-settings","taskbar-placement-preview","taskbar-designer-actions"}
                        .Select(id=>AllControls(taskDesigner).Single(c=>c.Name==id)).ToArray();
                    Rectangle TaskRect(Control c)=>new(c.PointToScreen(Point.Empty),c.ClientSize);
                    Verify(taskRegions.All(c=>c.Visible&&c.Width>0&&c.Height>0) &&
                        taskRegions.SelectMany((c,i)=>taskRegions.Skip(i+1).Select(other=>!TaskRect(c).IntersectsWith(TaskRect(other)))).All(x=>x),
                        "actual "+taskLanguage+" four designer regions do not overlap");
                    var taskApply=AllControls(taskDesigner).Single(c=>c.Name=="taskbar-designer-apply");
                    Verify(TaskRect(taskRegions[3]).Contains(TaskRect(taskApply))&&TaskRect(taskDesigner).Contains(TaskRect(taskApply)),
                        "actual "+taskLanguage+" apply button within visible footer");
                    using(var taskFrame=new Bitmap(taskDesigner.Width,taskDesigner.Height))
                    {
                        taskDesigner.DrawToBitmap(taskFrame,new Rectangle(Point.Empty,taskDesigner.Size));
                        taskFrame.Save(Path.Combine(output,$"taskbar-designer-{taskLanguage}.png"));
                    }
                    var edge=AllControls(taskDesigner).OfType<ComboBox>().Single(x=>x.Name=="taskbar-edge");
                    var floating=AllControls(taskDesigner).OfType<CheckBox>().Single(x=>x.Name=="taskbar-floating");
                    var segmented=AllControls(taskDesigner).OfType<CheckBox>().Single(x=>x.Name=="taskbar-segmented");
                    var dynamicLength=AllControls(taskDesigner).OfType<CheckBox>().Single(x=>x.Name=="taskbar-dynamic");
                    var margin=AllControls(taskDesigner).OfType<NumericUpDown>().Single(x=>x.Name=="taskbar-margin");
                    var length=AllControls(taskDesigner).OfType<NumericUpDown>().Single(x=>x.Name=="taskbar-length");
                    var thickness=AllControls(taskDesigner).OfType<NumericUpDown>().Single(x=>x.Name=="taskbar-thickness");
                    var note=AllControls(taskDesigner).Single(x=>x.Name=="taskbar-geometry-note");
                    floating.Checked=segmented.Checked=dynamicLength.Checked=false;edge.SelectedItem="Native";Application.DoEvents();
                    Verify(!margin.Enabled&&!length.Enabled&&!thickness.Enabled,"actual "+taskLanguage+" native geometry disables inactive controls");
                    edge.SelectedItem="Left";Application.DoEvents();
                    Verify(!margin.Enabled&&!length.Enabled&&thickness.Enabled&&note.Text.Contains(taskLanguage=="el"?"Αριστερά":"Left"),
                        "actual "+taskLanguage+" attached left geometry exposes effective controls");
                    var oldMargin=margin.Value;
                    floating.Checked=true;edge.SelectedItem="Right";Application.DoEvents();
                    Verify(margin.Enabled&&length.Enabled&&thickness.Enabled&&note.Text.Contains("FLOAT")&&margin.Value==oldMargin,
                        "actual "+taskLanguage+" right FLOAT enables retained geometry values");
                    Verify(taskPreview.AccessibleDescription.Contains("FLOAT")&&taskPreview.AccessibleDescription.Contains(taskLanguage=="el"?"Δεξιά":"Right"),
                        "actual "+taskLanguage+" FLOAT preview exposes effective mode");
                    Verify((string)edge.SelectedItem=="Right"&&edge.GetItemText(edge.SelectedItem)==(taskLanguage=="el"?"Δεξιά":"Right"),
                        "actual "+taskLanguage+" localized edge retains exact persisted key");
                    segmented.Checked=true;dynamicLength.Checked=true;Application.DoEvents();
                    Verify(note.Text.Contains("FLOAT")&&note.Text.Contains(taskLanguage=="el"?"Τμηματική":"Segmented")&&
                        note.Text.Contains(taskLanguage=="el"?"Δυναμικό":"Dynamic"),"actual "+taskLanguage+" combined FLOAT modes are all described");
                    segmented.Checked=false;dynamicLength.Checked=false;Application.DoEvents();
                    Verify(taskPreview.AccessibleDescription.Contains(taskLanguage=="el"?"Διακεκομμένο":"Dashed"),
                        "actual "+taskLanguage+" diagram legend available in accessible description");
                    using(var taskFrame=new Bitmap(taskDesigner.Width,taskDesigner.Height))
                    {
                        taskDesigner.DrawToBitmap(taskFrame,new Rectangle(Point.Empty,taskDesigner.Size));
                        taskFrame.Save(Path.Combine(output,$"taskbar-float-{taskLanguage}.png"));
                    }
                    taskDesigner.Size=new Size(740,520);Application.DoEvents();
                    Verify(taskRegions.All(c=>c.Visible&&c.Width>0&&c.Height>0)&&
                        taskRegions.SelectMany((c,k)=>taskRegions.Skip(k+1).Select(other=>!TaskRect(c).IntersectsWith(TaskRect(other)))).All(x=>x)&&
                        TaskRect(taskRegions[3]).Contains(TaskRect(taskApply)),
                        "actual "+taskLanguage+" narrow FLOAT layout retains diagram and apply footer");
                    using(var taskFrame=new Bitmap(taskDesigner.Width,taskDesigner.Height))
                    {
                        taskDesigner.DrawToBitmap(taskFrame,new Rectangle(Point.Empty,taskDesigner.Size));
                        taskFrame.Save(Path.Combine(output,$"taskbar-float-narrow-{taskLanguage}.png"));
                    }
                    // Capture the same production control with explicit synthetic conflict inputs.
                    taskPreview.SetPlacement(taskShift);Application.DoEvents();
                    using(var taskFrame=new Bitmap(taskPreview.Width,taskPreview.Height))
                    {
                        taskPreview.DrawToBitmap(taskFrame,new Rectangle(Point.Empty,taskPreview.Size));
                        taskFrame.Save(Path.Combine(output,$"taskbar-conflict-fixture-{taskLanguage}.png"));
                    }
                    taskDesigner.Close();
                }
                File.WriteAllText(Path.Combine(output,"taskbar-placement-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual designer and deterministic placement fixtures; no saved changes or native activation",checks}));
                return 0;
            }
            if(args.Length==2 && args[1]=="--start-pin-review")
            {
                var pinFixture=new[]{"first.lnk","missing.lnk","last.lnk"};
                var pinIndexed=new[]{new StartStudioPreferences.Shortcut("First","first.lnk","Office"),new StartStudioPreferences.Shortcut("Last","last.lnk","Tools")};
                foreach(var pinLanguage in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(pinLanguage);
                    using var pinDialog=new StartPinReviewDialog(pinFixture,pinIndexed);
                    pinDialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var pinTable=AllControls(pinDialog).OfType<ListView>().Single(x=>x.Name=="start-pin-list");
                    Button PinButton(string id)=>AllControls(pinDialog).OfType<Button>().Single(x=>x.Name==id);
                    Verify(pinTable.Items.Count==3 && !PinButton("start-pin-save").Enabled && pinDialog.CancelButton!=null,
                        pinLanguage+" full saved pin order, including absent shortcut, initially clean");
                    Verify(pinTable.Items[1].SubItems[3].Text== (pinLanguage=="el"?"Εκτός ευρετηρίου":"Not indexed"),
                        pinLanguage+" missing index state is explicit");
                    pinTable.Items[0].Selected=true;Application.DoEvents();
                    PinButton("start-pin-down").PerformClick();Application.DoEvents();
                    Verify(pinDialog.RequestedOrder.SequenceEqual(new[]{"missing.lnk","first.lnk","last.lnk"}) && PinButton("start-pin-save").Enabled,
                        pinLanguage+" staged reorder preserves unavailable shortcut");
                    PinButton("start-pin-remove").PerformClick();Application.DoEvents();
                    Verify(pinDialog.RequestedOrder.SequenceEqual(new[]{"missing.lnk","last.lnk"}),"staged unpin removes only selected identity");
                    using(var pinFrame=new Bitmap(pinDialog.Width,pinDialog.Height))
                    {
                        pinDialog.DrawToBitmap(pinFrame,new Rectangle(Point.Empty,pinDialog.Size));
                        pinFrame.Save(Path.Combine(output,$"start-pin-review-{pinLanguage}.png"));
                    }
                    PinButton("start-pin-reset").PerformClick();Application.DoEvents();
                    Verify(pinDialog.RequestedOrder.SequenceEqual(pinFixture)&&!PinButton("start-pin-save").Enabled,"undo restores complete original order");
                    pinDialog.Close();
                }
                File.WriteAllText(Path.Combine(output,"start-pin-review-report.json"),JsonSerializer.Serialize(new{passed=true,scope="actual Start pin review, fixture data, no persistence",checks}));
                return 0;
            }
            if (args.Length == 2 && args[1] == "--workspace-review")
            {
                // Exercise the existing review owner and actual dialog without applying a profile.
                var oldZone=MotionDesk.Widgets.ZoneLayoutStore.BuildTemplate("Columns",2,2);
                var newZone=MotionDesk.Widgets.ZoneLayoutStore.BuildTemplate("Rows",2,2);
                var currentZones=new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData?>{{"DISPLAY1",oldZone}};
                var targetZones=new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData?>{{"DISPLAY1",newZone}};
                var profile=new WorkspaceProfile { Name="Review fixture" };
                profile.AppSettings.GridSnap=true;profile.AppSettings.SnapThreshold=24;profile.AppSettings.GridSize=20;
                profile.Wallpaper.VideoPath="";profile.Wallpaper.PerformanceMode="Balanced";profile.Wallpaper.Enabled=false;
                profile.Widgets.Add(new MotionDesk.Widgets.WidgetSnapshot {WidgetId="clock",X=30,Y=20,Width=200,Height=100});
                var live=new[]{new MotionDesk.Widgets.WidgetSnapshot {WidgetId="clock",X=10,Y=20,Width=200,Height=100}};
                var values=new WorkspaceProfileService.WorkspaceValues(false,12,20,"","Balanced",false);
                Rectangle Resolve(MotionDesk.Widgets.WidgetSnapshot w)=>new(w.X,w.Y,w.Width,w.Height);
                var review=WorkspaceProfileService.BuildReview(profile,"fixture-topology",live,currentZones,targetZones,values,Resolve);
                Verify(review.Changes.Count==1 && review.Zones.Count==1 && review.Settings.Count==2,"review contains actual widget, zone and setting differences");
                var repeat=WorkspaceProfileService.BuildReview(profile,"fixture-topology",live,currentZones,targetZones,values,Resolve);
                Verify(repeat.Digest==review.Digest,"same reviewed state has stable digest");
                var stale=WorkspaceProfileService.BuildReview(profile,"fixture-topology",live,currentZones,targetZones,values with {SnapThreshold=13},Resolve);
                Verify(stale.Digest!=review.Digest,"changed live snap state invalidates review");
                var moved=WorkspaceProfileService.BuildReview(profile,"fixture-topology",profile.Widgets,currentZones,targetZones,values,Resolve);
                Verify(moved.Digest!=review.Digest,"changed live widget geometry invalidates review");
                var changedZone=WorkspaceProfileService.BuildReview(profile,"fixture-topology",live,targetZones,targetZones,values,Resolve);
                Verify(changedZone.Digest!=review.Digest && changedZone.Zones.Count==0,"changed live zone layout invalidates review");
                var docked=WorkspaceProfileService.BuildReview(profile,"changed-working-area",live,currentZones,targetZones,values,Resolve);
                Verify(docked.Digest!=review.Digest,"changed monitor topology invalidates review");
                var workspaceLegacyReview=WorkspaceProfileService.BuildReview(profile,"fixture-topology",live,new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData?>(),new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData?>(),values,Resolve);
                Verify(workspaceLegacyReview.Zones.Count==0,"legacy no-zone profile leaves DeskZones alone");
                var same=WorkspaceProfileService.BuildReview(profile,"fixture-topology",profile.Widgets,targetZones,targetZones,
                    new WorkspaceProfileService.WorkspaceValues(true,24,20,"","Balanced",false),Resolve);
                Verify(same.Changes.Count==0 && same.Zones.Count==0 && same.Settings.Count==0,"no-difference state stays empty");
                var workspaceImportFixture=new WorkspaceProfile { Name="Mapping fixture",
                    Monitors=new(){new ProfileMonitor{Id="A"},new ProfileMonitor{Id="B"}},
                    Zones=new(){new ProfileZone("A",oldZone),new ProfileZone("B",newZone)} };
                var workspaceDisplays=new[]{
                    new MonitorTopologyService.Display("one","DISPLAY1",new Rectangle(0,0,1920,1080),new Rectangle(0,0,1920,1040),96,true),
                    new MonitorTopologyService.Display("two","DISPLAY2",new Rectangle(-2560,0,2560,1440),new Rectangle(-2560,0,2560,1400),144,false)};
                var workspaceMappingReview=WorkspaceProfileService.BuildPortableReview(workspaceImportFixture,workspaceDisplays);
                var workspaceValidMap=new Dictionary<string,string>{{"A","one"},{"B","two"}};
                Verify(WorkspaceProfileService.IsReviewedMappingValid(workspaceMappingReview,workspaceValidMap),"reviewed import accepts distinct connected monitor IDs");
                Verify(!WorkspaceProfileService.IsReviewedMappingValid(workspaceMappingReview,new Dictionary<string,string>{{"A","one"},{"B","one"}}),"reviewed import rejects conflicting explicit zone targets");
                Verify(!WorkspaceProfileService.IsReviewedMappingValid(workspaceMappingReview,new Dictionary<string,string>{{"A","one"}}),"reviewed import rejects incomplete mapping");
                Verify(!WorkspaceProfileService.IsReviewedMappingValid(workspaceMappingReview,new Dictionary<string,string>{{"A","one"},{"B","missing"}}),"reviewed import rejects disconnected mapping");
                var workspaceDpiChange=WorkspaceProfileService.BuildPortableReview(workspaceImportFixture,
                    new[]{workspaceDisplays[0],workspaceDisplays[1] with {Dpi=120}});
                Verify(workspaceDpiChange.Digest!=workspaceMappingReview.Digest,"reviewed import detects DPI change");
                workspaceImportFixture.Name="Changed fixture";
                Verify(WorkspaceProfileService.BuildPortableReview(workspaceImportFixture,workspaceDisplays).Digest!=workspaceMappingReview.Digest,"reviewed import detects changed source profile");
                var workspaceContainerFixture=new[]{new Opsis.Containers.Container{Id="one",Title="First"},new Opsis.Containers.Container{Id="two",Title="Second",Hidden=true}};
                var workspaceCopyDigest=MotionDesk.Containers.ContainerHost.WorkspaceCopyDigest(workspaceContainerFixture,new[]{"one"});
                Verify(workspaceCopyDigest!=null && workspaceCopyDigest==MotionDesk.Containers.ContainerHost.WorkspaceCopyDigest(workspaceContainerFixture,new[]{"one"}),"reviewed container copy has deterministic digest");
                workspaceContainerFixture[0].Title="Changed";
                Verify(workspaceCopyDigest!=MotionDesk.Containers.ContainerHost.WorkspaceCopyDigest(workspaceContainerFixture,new[]{"one"}),"changed source metadata invalidates selection review");
                Verify(MotionDesk.Containers.ContainerHost.WorkspaceCopyDigest(workspaceContainerFixture,new[]{"missing"})==null,"missing container cannot be reviewed");
                Verify(MotionDesk.Containers.ContainerHost.WorkspaceCopyDigest(workspaceContainerFixture,new[]{"one","one"})==null,"duplicate source identities cannot be reviewed");
                foreach(var language in new[]{"en","el"})
                {
                    LocalizationManager.SetLanguage(language);
                    using var workspaceSelectionDialog=new ContainerWorkspaceSelectionDialog(workspaceContainerFixture,"one");
                    workspaceSelectionDialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var workspaceSelectionList=AllControls(workspaceSelectionDialog).OfType<ListView>().Single(x=>x.Name=="container-workspace-items");
                    var workspaceSelectionName=AllControls(workspaceSelectionDialog).OfType<TextBox>().Single(x=>x.Name=="container-workspace-name");
                    var workspaceSelectionCreate=AllControls(workspaceSelectionDialog).OfType<Button>().Single(x=>x.Name=="container-workspace-create");
                    Verify(workspaceSelectionList.Items.Count==2 && workspaceSelectionList.Items[0].Checked && !workspaceSelectionCreate.Enabled,"actual "+language+" selection requires a name");
                    workspaceSelectionName.Text="Reviewed fixture";
                    Verify(workspaceSelectionCreate.Enabled,"actual "+language+" valid selection enables creation");
                    using(var frame=new Bitmap(workspaceSelectionDialog.Width,workspaceSelectionDialog.Height))
                    {
                        workspaceSelectionDialog.DrawToBitmap(frame,new Rectangle(Point.Empty,workspaceSelectionDialog.Size));
                        frame.Save(Path.Combine(output,$"container-workspace-{language}.png"));
                    }
                    workspaceSelectionList.Items[0].Checked=false;Application.DoEvents();
                    Verify(!workspaceSelectionCreate.Enabled,"actual "+language+" empty selection disables creation");
                    workspaceSelectionDialog.Close();
                    using var dialog=WorkspaceProfileReviewDialog.Create(profile.Name,review);
                    dialog.Show();for(int n=0;n<12;n++){Application.DoEvents();Thread.Sleep(20);}
                    var table=AllControls(dialog).OfType<ListView>().Single(x=>x.Name=="workspace-review-rows");
                    var detail=AllControls(dialog).OfType<TextBox>().Single(x=>x.Name=="workspace-review-detail");
                    Verify(table.Items.Count==4 && table.Columns.Count==4 && detail.ReadOnly && dialog.CancelButton!=null,
                        "actual "+language+" review shows four accessible comparison rows and cancellation");
                    table.Items[0].Selected=false;table.Items[1].Selected=true;Application.DoEvents();
                    Verify(detail.Text.Contains("DeskZones") && detail.Text.Contains("DISPLAY1"),"actual "+language+" selection displays zone details");
                    var workspaceZonePair=AllControls(dialog).Single(x=>x.Name=="workspace-review-zone-pair");
                    var workspaceZoneBefore=AllControls(dialog).OfType<MotionDesk.Widgets.ZonePreviewPanel>().Single(x=>x.Name=="workspace-review-zone-before");
                    var workspaceZoneAfter=AllControls(dialog).OfType<MotionDesk.Widgets.ZonePreviewPanel>().Single(x=>x.Name=="workspace-review-zone-after");
                    Verify(workspaceZonePair.Visible==!SystemInformation.HighContrast &&
                        workspaceZoneBefore.AccessibleDescription!=workspaceZoneAfter.AccessibleDescription,
                        "actual "+language+" zone selection exposes original preview controls and text");

                    foreach(var size in new[]{new Size(880,560),new Size(640,450)})
                    {
                        dialog.ClientSize=size;Application.DoEvents();
                        using var bitmap=new Bitmap(dialog.Width,dialog.Height);
                        dialog.DrawToBitmap(bitmap,new Rectangle(Point.Empty,dialog.Size));
                        bitmap.Save(Path.Combine(output,$"workspace-review-{language}-{size.Width}.png"));
                    }
                    dialog.Close();
                }
                File.WriteAllText(Path.Combine(output,"workspace-review-report.json"),
                    JsonSerializer.Serialize(new{passed=true,scope="actual profile review dialog; fixture inputs; no profile application",checks}));
                return 0;
            }
            if (args.Length == 2 && args[1] == "--3750-reconciliation")
            {
                foreach (var locale in LocalizationManager.Supported)
                {
                    LocalizationManager.SetLanguage(locale.Code);
                    Verify(LocalizationManager.T("VersionNotes.3.0.0.3625") != "VersionNotes.3.0.0.3625" &&
                        LocalizationManager.T("Guide.Welcome") != "Guide.Welcome", "3625 locale keys present: " + locale.Code);
                }
                LocalizationManager.SetLanguage("en");
                using var shell = new MainWindow();
                shell.Show();
                void Pump() { for (int n = 0; n < 20; n++) { Application.DoEvents(); Thread.Sleep(20); } }
                shell.NavigateTo("About"); Pump();
                AllControls(shell).OfType<Button>().Single(x => x.Name == "open-opsis-help").PerformClick(); Pump();
                using (var help = Application.OpenForms.OfType<HelpForm>().Single())
                {
                    var tabs = AllControls(help).OfType<TabControl>().Single(x => x.Name == "HelpTabs");
                    tabs.SelectedIndex = (int)HelpSection.History; Pump();
                    var notes = AllControls(help).OfType<RichTextBox>().Single(x => x.Name == "HistoryNotes");
                    Verify(notes.Visible && notes.Text.Contains(AppVersion.Short) && notes.Text.Contains("3.0.0.3625") &&
                        !AllControls(help).Any(x => x.Name == "HistoryVersionPicker"), "actual About opens unified current and historical releases");
                    var before = notes.Text;
                    tabs.SelectedIndex = (int)HelpSection.License; Pump();
                    tabs.SelectedIndex = (int)HelpSection.History; Pump();
                    Verify(notes.Text == before, "history stable after tab switching");
                    help.Close();
                }
                shell.NavigateTo("Personalization"); Pump();
                AllControls(shell).OfType<Button>().Single(x => x.Name == "personalization-tab-recovery").PerformClick(); Pump();
                Verify(AllControls(shell).OfType<Button>().Any(x => x.Text == "Preview legacy cleanup" && x.Enabled) &&
                    AllControls(shell).OfType<Button>().Any(x => x.Text == "Rollback registry cleanup" && x.Enabled),
                    "existing recovery page exposes both registry actions without touching real registry");
                shell.NavigateTo("DeskMusicVisualizer"); Pump();
                Verify(AllControls(shell).OfType<Opsis.UI.FlatComboBox>().Count() >= 4 &&
                    AllControls(shell).OfType<OpsisMusicOverlay.AnchorPill>().Count() == 9,
                    "actual visualizer contains shared selectors and all position pills");
                using (var frame = new Bitmap(shell.Width, shell.Height))
                {
                    shell.DrawToBitmap(frame, new Rectangle(Point.Empty, shell.Size));
                    frame.Save(Path.Combine(output, "3750-visualizer.png"));
                }
                shell.Close();
                File.WriteAllText(Path.Combine(output, "ui-smoke-report.json"),
                    JsonSerializer.Serialize(new { passed = true, scope = "3750-reconciliation", checks }));
                return 0;
            }
            var sizes = new[] { new Size(800, 600), new Size(1280, 720), new Size(1600, 900) };
            var disconnected = OpsisMusicOverlay.MusicOverlayPage.BuildDisplayChoices(
                new[] { "DISPLAY1", "DISPLAY1" }, "DISPLAY2", "Primary", "disconnected");
            Verify(disconnected.Length == 3 && disconnected[0].Id == null &&
                disconnected[2].Id == "DISPLAY2" && disconnected[2].Name.Contains("disconnected"),
                "U98 visualizer retains disconnected display identity without duplicate entries");
            var reconnected = OpsisMusicOverlay.MusicOverlayPage.BuildDisplayChoices(
                new[] { "DISPLAY1", "DISPLAY2" }, "DISPLAY2", "Primary", "disconnected");
            Verify(reconnected.Length == 3 && reconnected[2].Id == "DISPLAY2" && reconnected[2].Name == "DISPLAY2",
                "U98 visualizer restores normal monitor label after reconnection");
            var positionBefore = new OpsisMusicOverlay.MusicOverlaySettings(Display: "DISPLAY2", X: .1234, Y: .8765);
            var horizontalEdit = OpsisMusicOverlay.MusicOverlayPage.PositionForEdit(positionBefore, .42, null);
            var verticalEdit = OpsisMusicOverlay.MusicOverlayPage.PositionForEdit(positionBefore, null, .35);
            Verify(horizontalEdit.X == .42 && horizontalEdit.Y == .8765 &&
                verticalEdit.X == .1234 && verticalEdit.Y == .35,
                "U98 one-axis edit preserves exact unedited coordinate");
            var missingInput = OpsisMusicOverlay.MusicOverlayPage.BuildInputChoices(
                new[] { ("mic1", "Microphone"), ("mic1", "Duplicate") }, "mic2", "System output", "Unavailable");
            Verify(missingInput.Length == 3 && missingInput[0].Id == null && missingInput[0].Available &&
                missingInput[2].Id == "mic2" && !missingInput[2].Available,
                "U99 missing saved audio input remains explicit, not disguised as system output");
            var restoredInput = OpsisMusicOverlay.MusicOverlayPage.BuildInputChoices(
                new[] { ("mic1", "Microphone"), ("mic2", "Line in") }, "mic2", "System output", "Unavailable");
            Verify(restoredInput.Length == 3 && restoredInput[2].Id == "mic2" && restoredInput[2].Available &&
                restoredInput[2].Name == "Line in", "U99 reconnected input has original identity and label");
            // Isolated VM native registration probe; no synthetic keyboard input.
            using (var flipOwner = new Form { Text = "DeskFlip U115 fixture" })
            {
                _ = flipOwner.Handle;
                bool registered = false;
                try
                {
                    registered = MotionDesk.Widgets.DeskFlipEngine.TryEnableAltTab(flipOwner);
                    Verify(MotionDesk.Widgets.DeskFlipEngine.AltTabEnabled == registered,
                        "G06 U115 real registration state matches both-or-none admission: " + registered);
                    string attempt = MotionDesk.Widgets.DeskFlipEngine.LastAltTabAttempt;
                    Verify(registered ? attempt == "registered" :
                        attempt == "session-policy" || attempt == "invalid-owner" ||
                        attempt == "different-owner" || attempt.StartsWith("forward-win32-", StringComparison.Ordinal) ||
                        attempt.StartsWith("reverse-win32-", StringComparison.Ordinal) ||
                        attempt.StartsWith("exception-", StringComparison.Ordinal),
                        "G06 U117 native registration diagnostic: " + attempt);
                }
                finally { MotionDesk.Widgets.DeskFlipEngine.DisableAltTab(); }
                Verify(!MotionDesk.Widgets.DeskFlipEngine.AltTabEnabled,
                    "G06 U115 actual optional registration owner released");
                if (registered)
                {
                    Verify(MotionDesk.Widgets.DeskFlipEngine.TryEnableAltTab(flipOwner),
                        "G06 U115 native re-registration after release");
                    flipOwner.Dispose();
                    Verify(!MotionDesk.Widgets.DeskFlipEngine.AltTabEnabled,
                        "G06 U115 owner disposal releases native registrations");
                }
            }
            using (var winOwner = new Form())
            {
                _ = winOwner.Handle;
                bool registered = MotionDesk.Widgets.DeskFlipEngine.TryEnableWinTab(winOwner);
                try
                {
                    Verify(registered == MotionDesk.Widgets.DeskFlipEngine.WinTabEnabled, "G06 U122 Win pair both-or-none: " + registered);
                    Console.WriteLine("G06 U122 Win pair: " + MotionDesk.Widgets.DeskFlipEngine.LastWinTabAttempt + " " + MotionDesk.Widgets.DeskFlipEngine.LastWinPairDetail);
                    Console.WriteLine("G06 U122 Alt pair: " + MotionDesk.Widgets.DeskFlipEngine.LastAltPairDetail);
                }
                finally { MotionDesk.Widgets.DeskFlipEngine.RestoreWindowsShortcuts(); }
                Verify(!MotionDesk.Widgets.DeskFlipEngine.WinTabEnabled && !MotionDesk.Widgets.DeskFlipEngine.AltTabEnabled, "G06 U122 restore all pairs");
                bool reverseOnly = MotionDesk.Widgets.DeskFlipEngine.TryEnableWinTab(winOwner, reverseOnly: true);
                try
                {
                    Verify(reverseOnly == MotionDesk.Widgets.DeskFlipEngine.WinTabEnabled &&
                        reverseOnly == MotionDesk.Widgets.DeskFlipEngine.WinTabReverseOnly, "G06 U123 reverse-only state matches registration: " + reverseOnly);
                    Console.WriteLine("G06 U123 reverse-only: " + MotionDesk.Widgets.DeskFlipEngine.LastWinTabAttempt + " " + MotionDesk.Widgets.DeskFlipEngine.LastWinPairDetail);
                    if (reverseOnly)
                    {
                        Verify(MotionDesk.Widgets.DeskFlipEngine.LastWinPairDetail.StartsWith("forward=not-requested;"),
                            "G06 U123 reverse-only never attempts native Win Tab");
                        Verify(!MotionDesk.Widgets.DeskFlipEngine.TryEnableWinTab(winOwner),
                            "G06 U123 mode change requires explicit restore");
                        MotionDesk.Widgets.DeskFlipEngine.DisableAltTab();
                        Verify(MotionDesk.Widgets.DeskFlipEngine.WinTabEnabled && MotionDesk.Widgets.DeskFlipEngine.WinTabReverseOnly,
                            "G06 U123 restoring Alt preserves Win reverse-only");
                    }
                }
                finally { MotionDesk.Widgets.DeskFlipEngine.RestoreWindowsShortcuts(); }
                Verify(!MotionDesk.Widgets.DeskFlipEngine.WinTabEnabled && !MotionDesk.Widgets.DeskFlipEngine.WinTabReverseOnly,
                    "G06 U123 reverse-only released by restore all");
                if (reverseOnly)
                {
                    Verify(MotionDesk.Widgets.DeskFlipEngine.TryEnableWinTab(winOwner, reverseOnly: true),
                        "G06 U123 reverse-only reusable after restore");
                    MotionDesk.Widgets.DeskFlipEngine.DisableWinTab();
                }
                MotionDesk.Widgets.DeskFlipEngine.SetShortcutStyle(true, "Compact list");
                MotionDesk.Widgets.DeskFlipEngine.SetShortcutStyle(false, "Thumbnail grid");
                Verify(MotionDesk.Widgets.DeskFlipEngine.ShortcutStyle(true) == "Compact list" && MotionDesk.Widgets.DeskFlipEngine.ShortcutStyle(false) == "Thumbnail grid", "G06 U122 independent pair styles");
            }
            Verify(MotionDesk.Widgets.DeskFlipEngine.IsAltTabConflict("forward-win32-1409") &&
                MotionDesk.Widgets.DeskFlipEngine.IsAltTabConflict("reverse-win32-1409") &&
                !MotionDesk.Widgets.DeskFlipEngine.IsAltTabConflict("session-policy"),
                "G06 U118 already-registered diagnostic distinguished from policy denial");
            // Test only chord classification and installation/teardown, not real input.
            Verify(MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(true,false,false,false,true,true)==1 &&
                MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(true,false,false,true,true,true)==-1 &&
                MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(false,true,false,false,true,true)==2 &&
                MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(false,true,false,true,true,true)==-2,
                "G06 U124 four reserved chord classifications");
            Verify(MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(true,false,true,false,true,true)==0 &&
                MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(true,true,false,false,true,true)==0 &&
                MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(false,true,false,false,true,false)==0 &&
                MotionDesk.Widgets.DeskFlipReservedShortcuts.Classify(false,false,false,false,true,true)==0,
                "G06 U124 unrelated and disabled chords pass through");
            using (var reservedOwner = new Form())
            {
                _ = reservedOwner.Handle;
                bool altRemap = false, winRemap = false;
                try
                {
                    altRemap = MotionDesk.Widgets.DeskFlipEngine.TryEnableReservedTab(reservedOwner, false);
                    winRemap = MotionDesk.Widgets.DeskFlipEngine.TryEnableReservedTab(reservedOwner, true);
                    Verify(altRemap == MotionDesk.Widgets.DeskFlipEngine.ReservedAltEnabled &&
                        winRemap == MotionDesk.Widgets.DeskFlipEngine.ReservedWinEnabled,
                        "G06 U124 optional remap admission: Alt="+altRemap+" Win="+winRemap);
                    MotionDesk.Widgets.DeskFlipEngine.DisableAltTab();
                    Verify(!MotionDesk.Widgets.DeskFlipEngine.ReservedAltEnabled &&
                        MotionDesk.Widgets.DeskFlipEngine.ReservedWinEnabled == winRemap,
                        "G06 U124 independent remap restore");
                }
                finally { MotionDesk.Widgets.DeskFlipEngine.RestoreWindowsShortcuts(); }
                Verify(!MotionDesk.Widgets.DeskFlipEngine.AltTabEnabled && !MotionDesk.Widgets.DeskFlipEngine.WinTabEnabled,
                    "G06 U124 remap restored; physical input not tested");
            }
            // Check the alternate chord with the existing native owner, no synthetic input.
            Verify(MotionDesk.Widgets.DeskFlipEngine.ReverseShortcutKey != Keys.F,
                "G06 U119 reverse chord preserves Native Containers focus chord");
            using (var reverseKeys = new MotionDesk.Widgets.HotkeyManager())
            {
                bool reverseRegistered = reverseKeys.RegisterCtrlAltShift(
                    MotionDesk.Widgets.DeskFlipEngine.ReverseShortcutKey, () => { });
                if (reverseRegistered)
                {
                    Console.WriteLine("PASS G06 U119 actual reverse shortcut registration");
                    // Register the independent Containers chord while the reverse chord is held.
                    bool containerRegistered = reverseKeys.RegisterCtrlAltShift(Keys.F, () => { });
                    if (containerRegistered) Verify(true, "G06 U121 both independent native chords coexist");
                    else Console.WriteLine("SKIP G06 U121 Containers chord unavailable: " + reverseKeys.LastRegistrationError);
                }
                else Console.WriteLine("SKIP G06 U119 reverse shortcut unavailable: " + reverseKeys.LastRegistrationError);
            }
            using (var retryKeys = new MotionDesk.Widgets.HotkeyManager())
            {
                bool reRegistered = retryKeys.RegisterCtrlAltShift(MotionDesk.Widgets.DeskFlipEngine.ReverseShortcutKey, () => { });
                if (reRegistered) Verify(true, "G06 U121 reverse shortcut reusable after owner disposal");
                else Console.WriteLine("SKIP G06 U121 reverse re-registration unavailable: " + retryKeys.LastRegistrationError);
            }
            // Use only owned fixture windows; no user input, no private desktop capture.
            using (var firstFlip = new Form { Text = "DeskFlip U116 first", StartPosition = FormStartPosition.Manual, Location = new Point(40,40), Size = new Size(240,160) })
            using (var secondFlip = new Form { Text = "DeskFlip U116 second", StartPosition = FormStartPosition.Manual, Location = new Point(310,40), Size = new Size(240,160) })
            {
                firstFlip.Show(); secondFlip.Show(); Application.DoEvents();
                var handles = new[] { firstFlip.Handle, secondFlip.Handle };
                Verify(handles.All(MotionDesk.Widgets.DeskFlipOverlay.IsEligibleWindow), "G06 U116 actual fixture windows eligible");
                // WDA_MONITOR on a window owned by this test process only.
                if (SetWindowDisplayAffinity(handles[0], 1))
                {
                    try
                    {
                        Verify(!MotionDesk.Widgets.DeskFlipOverlay.AllowsWindowSnapshot(handles[0]),
                            "G06 U118 actual protected fixture refuses thumbnail admission");
                    }
                    finally
                    {
                        Verify(SetWindowDisplayAffinity(handles[0], 0), "G06 U118 fixture affinity restored");
                    }
                }
                else Console.WriteLine("SKIP G06 U118 native affinity unsupported: " +
                    System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                // Modern exclusion mode, when the runner supports it.
                if (SetWindowDisplayAffinity(handles[0], 0x11))
                {
                    try { Verify(!MotionDesk.Widgets.DeskFlipOverlay.AllowsWindowSnapshot(handles[0]),
                        "G03 U120 actual exclusion affinity refuses thumbnail admission"); }
                    finally { Verify(SetWindowDisplayAffinity(handles[0], 0), "G03 U120 exclusion affinity restored"); }
                }
                else Console.WriteLine("SKIP G03 U120 exclusion affinity unsupported: " +
                    System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                if (MotionDesk.Widgets.DeskFlipEngine.CanOpen())
                {
                    foreach (var flipStyle in new[] { "Flip 3D", "Thumbnail grid", "Compact list" })
                    {
                        using var overlay = new MotionDesk.Widgets.DeskFlipOverlay(flipStyle, fixtureWindows:handles);
                        Verify(overlay.AvailableCount==2, "G06 U116 real candidate identities: "+flipStyle);
                        int beforeReverse = overlay.SelectedIndex;
                        overlay.MoveSelection(-1);
                        Verify(overlay.SelectedIndex != beforeReverse, "G06 U118 reverse cycles real candidates: "+flipStyle);
                        overlay.MoveSelection(1);
                        Verify(overlay.SelectedIndex == beforeReverse, "G06 U118 forward restores original selection: "+flipStyle);
                        using var rendered = new Bitmap(640,480);
                        overlay.Size = rendered.Size;
                        overlay.DrawToBitmap(rendered, new Rectangle(Point.Empty,rendered.Size));
                        rendered.Save(Path.Combine(output,"deskflip-u116-"+flipStyle.Replace(' ','-')+".png"));
                        secondFlip.Hide();
                        Verify(overlay.AvailableCount==1, "G06 U116 hidden fixture removed from eligible targets: "+flipStyle);
                        overlay.MoveSelection(1);
                        Verify(overlay.SelectedIndex==0,"G06 U116 navigation avoids hidden fixture: "+flipStyle);
                        // Hide the currently selected target, not merely a candidate.
                        secondFlip.Show();
                        firstFlip.Hide();
                        Verify(overlay.RepairSelection() && overlay.SelectedIndex==1,
                            "G06 U120 stale selected target repaired without another key: "+flipStyle);
                        firstFlip.Show();
                        secondFlip.Show();
                    }
                }
                else Console.WriteLine("SKIP G06 U116 overlay fixture: session policy denied");
                if (MotionDesk.Widgets.DeskFlipEngine.CanOpen())
                {
                    // Compact list avoids starting a capture worker. Only owned test
                    // windows may receive focus; no synthetic keyboard input.
                    using (var staleOverlay = new MotionDesk.Widgets.DeskFlipOverlay("Compact list", fixtureWindows:handles))
                    {
                        secondFlip.Hide();
                        Verify(!staleOverlay.SwitchTo(1), "G06 U121 stale activation explicitly refused");
                        secondFlip.Show();
                    }
                    using (var focusOverlay = new MotionDesk.Widgets.DeskFlipOverlay("Compact list", fixtureWindows:handles))
                    {
                        focusOverlay.Show();
                        Application.DoEvents();
                        if (GetForegroundWindow() == focusOverlay.Handle)
                        {
                            bool switched = focusOverlay.SwitchTo(0);
                            Application.DoEvents();
                            if (switched) Verify(GetForegroundWindow() == handles[0], "G06 U121 owned fixture actually receives foreground");
                            else Console.WriteLine("SKIP G06 U121 native foreground request refused");
                            Verify(!focusOverlay.Visible, "G06 U121 overlay closes after foreground request");
                        }
                        else Console.WriteLine("SKIP G06 U121 runner denied overlay foreground");
                    }
                }
                // The compact style does not spawn a thumbnail capture worker.
                // Exercise actual WinForms ownership and teardown repeatedly on
                // the same two synthetic windows, not the user's desktop.
                if (MotionDesk.Widgets.DeskFlipEngine.CanOpen())
                {
                    int visibleCycles = 0;
                    for (int cycle = 0; cycle < 50; cycle++)
                    {
                        using var repeated = new MotionDesk.Widgets.DeskFlipOverlay("Compact list", fixtureWindows:handles);
                        Verify(repeated.AvailableCount == 2, "G06 U138 fixture admission cycle " + (cycle + 1));
                        repeated.Show();
                        Application.DoEvents();
                        if (!repeated.IsDisposed && repeated.Visible)
                        {
                            visibleCycles++;
                            int selection = repeated.SelectedIndex;
                            repeated.MoveSelection(1);
                            Verify(repeated.SelectedIndex != selection, "G06 U138 actual overlay selection cycle " + (cycle + 1));
                        }
                        if (!repeated.IsDisposed) repeated.Close();
                        Application.DoEvents();
                        Verify(repeated.IsDisposed && !repeated.IsHandleCreated,
                            "G06 U138 overlay handle released cycle " + (cycle + 1));
                    }
                    Verify(visibleCycles > 0, "G06 U138 VM allowed actual visible DeskFlip overlay");
                    Console.WriteLine("G06 U138 DeskFlip lifetime cycles=50; visible=" + visibleCycles + "; physical chord delivery not tested");
                }
                else Console.WriteLine("SKIP G06 U138 overlay lifetime fixture: session policy denied");
                secondFlip.Hide();
                Verify(!MotionDesk.Widgets.DeskFlipOverlay.IsEligibleWindow(handles[1]), "G06 U116 actual hidden window refused");
            }
            // Exercise the same ink selector used by the shared action and tab renderers.
            if (!SystemInformation.HighContrast)
            {
                foreach (var fill in new[] { Color.White, Color.Black, Color.FromArgb(119,119,119), Color.Cyan, Color.Navy })
                    foreach (var preferred in new[] { Color.White, Color.Black, Color.Gray, Color.Cyan })
                        Verify(TextContrast.Ratio(MainWindow.ActionCaptionInk(preferred, fill, true), fill) >= 4.5,
                            "U108 action/tab actual-fill caption contrast: " + fill.ToArgb() + "/" + preferred.ToArgb());
            }
            using (var authoredCombo = new ComboBox { DrawMode = DrawMode.OwnerDrawFixed, FlatStyle = FlatStyle.Popup, DropDownStyle = ComboBoxStyle.DropDownList })
            {
                MainWindow.StyleNativeCombo(authoredCombo);
                Verify(authoredCombo.FlatStyle == FlatStyle.Popup && authoredCombo.DrawMode == DrawMode.OwnerDrawFixed,
                    "U108 authored dropdown retains its border and drawing mode");
            }
            using (var authoredTabs = new TabControl { Padding = new Point(18, 8) })
            {
                MainWindow.StyleStudioTabs(authoredTabs);
                Verify(authoredTabs.Padding == new Point(18, 8), "U108 shared tabs retain authored Help spacing");
            }
            // Real WinForms controls in the common secondary-window adapter.
            var dialogThemeBefore = AppSettings.Load().ThemeMode;
            try
            {
                using var dialog = new Form { Text = "Secondary theme fixture" };
                using var button = new Button { Text = "Confirm", BackColor = SystemColors.Control, ForeColor = SystemColors.ControlText };
                using var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = SystemColors.Window, ForeColor = SystemColors.WindowText };
                using var authored = new Label { BackColor = Color.Navy, ForeColor = Color.Gold, Text = "Authored colour" };
                combo.Items.AddRange(new object[] { "One", "Two" }); combo.SelectedIndex = 0;
                using var swatch = new Button { Text = "Swatch", BackColor = Color.Navy, ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false };
                swatch.FlatAppearance.BorderColor = Color.Gold;
                swatch.FlatAppearance.MouseOverBackColor = Color.Purple;
                using var editable = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Text = "typed value" };
                dialog.Controls.Add(button); dialog.Controls.Add(combo); dialog.Controls.Add(authored);
                dialog.Controls.Add(swatch); dialog.Controls.Add(editable);
                foreach (string mode in new[] { "Dark", "Light", "Dark", "Light" })
                {
                    ThemeManager.SetMode(mode);
                    SecondaryWindowStyler.Style(dialog);
                    var tokens = new OpsisUiTokens();
                    Verify(dialog.BackColor.ToArgb() == tokens.Background.ToArgb() &&
                        button.BackColor.ToArgb() == tokens.Surface.ToArgb() &&
                        combo.BackColor.ToArgb() == tokens.Surface.ToArgb(),
                        "Secondary form/button/combo follow repeated theme change: " + mode);
                    Verify(TextContrast.Ratio(button.ForeColor, button.BackColor) >= 4.5 &&
                        TextContrast.Ratio(combo.ForeColor, combo.BackColor) >= 4.5 &&
                        combo.DrawMode == DrawMode.OwnerDrawFixed && combo.SelectedIndex == 0,
                        "Secondary dropdown selection and text contrast: " + mode);
                    Verify(TextContrast.Ratio(MainWindow.ActionOutline(tokens.Border,tokens.Surface),tokens.Surface) >= 3.0,
                        "U107 action outline remains distinguishable: " + mode);
                    Verify(authored.BackColor == Color.Navy && authored.ForeColor == Color.Gold,
                        "Secondary adapter preserves authored colours: " + mode);
                    Verify(swatch.BackColor == Color.Navy && swatch.FlatAppearance.BorderColor == Color.Gold &&
                        swatch.FlatAppearance.MouseOverBackColor == Color.Purple,
                        "U102 secondary adapter preserves authored button border and hover: " + mode);
                    Verify(editable.DrawMode == DrawMode.Normal && editable.Text == "typed value",
                        "U102 editable combo retains native editing and entered text: " + mode);
                }
                button.BackColor = Color.Purple;
                ThemeManager.SetMode("Dark");
                SecondaryWindowStyler.Style(dialog);
                Verify(button.BackColor == Color.Purple, "Secondary adapter preserves later explicit colour edit");
            }
            finally { ThemeManager.SetMode(dialogThemeBefore); }
            using (var composite = new Panel { AccessibleName = "Native settings", AccessibleDescription = "Requires explicit approval" })
            using (var inner = new TextBox { Text = "private composite value" })
            using (var independent = new TextBox { Name = "independent-input", Text = "private independent value" })
            {
                composite.Controls.Add(inner);
                composite.Controls.Add(independent);
                Verify(HelpForm.ControlTopic(inner) == "Native settings" &&
                    HelpForm.ControlDescription(inner) == "Requires explicit approval",
                    "G02 unnamed composite editor uses authored owner context, never edit value");
                Verify(HelpForm.ControlTopic(independent) == "independent-input" &&
                    HelpForm.ControlDescription(independent) == "",
                    "G02 named editor retains independent topic and does not inherit unrelated reason");
                composite.AccessibleName = null;
                composite.AccessibleDescription = null;
                composite.Text = "private composite caption";
                Verify(HelpForm.ControlTopic(inner) == "" && HelpForm.ControlDescription(inner) == "",
                    "G02 unnamed editor without authored metadata does not expose ancestor text");
            }
            using (var secret = new TextBox { Name = "fixture-input", Text = "private-user-value" })
            using (var choice = new ComboBox { Name = "fixture-combo", Text = "private-selected-value" })
            using (var action = new Button { Text = "Restore", AccessibleDescription = "Requires backup" })
            {
                Verify(HelpForm.ControlTopic(secret) == "fixture-input" &&
                    HelpForm.ControlTopic(choice) == "fixture-combo", "F1 never copies edit values into help");
                Verify(HelpForm.ControlTopic(action) == "Restore" &&
                    HelpForm.ControlDescription(action) == "Requires backup", "F1 separates action caption and reason");
                var helpHistory = new[] { (Version: AppVersion.Short, Date: ""), (Version: "3.0.0.3625", Date: "2026-12") };
                HelpForm.ShowSingle(null, helpHistory, HelpSection.Instructions,
                    "Personalization / explorer", "unknown-control-fixture", "Requires backup");
                Application.DoEvents();
                var help = Application.OpenForms.Cast<Form>().Single(f => f.Name == "OpsisHelp");
                var search = AllControls(help).OfType<TextBox>().Single(x => x.Name == "HelpSearch");
                var hint = AllControls(help).Single(x => x.Name == "HelpContext");
                var tabs = AllControls(help).OfType<TabControl>().Single(x => x.Name == "HelpTabs");
                Verify(search.Text == "Personalization / explorer" && tabs.SelectedIndex == 0 &&
                    hint.Text.Contains("Requires backup"), "F1 category fallback and reason visible in actual help window");
                HelpForm.ShowSingle(null, helpHistory, HelpSection.History);
                Application.DoEvents();
                Verify(!hint.Visible && hint.Text.Length == 0 && tabs.SelectedIndex == 2,
                    "Reused help window clears old context when opening history");
                var notes = AllControls(help).OfType<RichTextBox>().Single(x => x.Name == "HistoryNotes");
                Verify(notes.Visible && notes.Text.Contains("3.0.0.3625") && notes.Text.Contains(AppVersion.Short),
                    "Unified release history includes current 3750 and published 3625");
                Verify(!AllControls(help).Any(x => x.Name == "HistoryVersionPicker"), "Unified release history has no legacy version selector");
                help.Close();
            }
            using (var iconSheet = new Bitmap(11 * 80, 80))
            using (var g = Graphics.FromImage(iconSheet))
            {
                var styles = OpsisStartButtonArt.Styles;
                Verify(styles.Length == 11, "11 start-button designs registered");
                for (int i = 0; i < styles.Length; i++)
                    OpsisStartButtonArt.Draw(g, new Rectangle(i * 80, 0, 80, 80), styles[i]);
                iconSheet.Save(Path.Combine(output, "start-button-gallery.png"));
            }
            var forms = new Func<Form>[]
            {
                () => new StartStudioForm(),
                () => new OpsisTaskbarDesignerForm(),
                () => new AppearancePreviewForm(new AppearancePresets.Preset { Name = "Windows 11 RC preview" })
            };
            // The recovered pack includes eight exact city IDs also used by native Weather.
            // Verify filtering is case-insensitive, preserves all non-overlapping original pages,
            // and exposes legacy entries again if no native scene exists.
            string[] oldCities = ["eu-amsterdam", "eu-berlin", "eu-brussels", "eu-budapest", "eu-lisbon", "eu-london", "eu-prague", "eu-vienna"];
            var originalIds = oldCities.Concat(new[] { "ancient-rome-320", "opsis-glass-signature", "opsis-christmas-spectrum" }).ToArray();
            var legacy = originalIds.Select(id => new WallpaperGalleryCatalog.Entry(id, id, id, "European Capitals", id+"/index.html", null, "", "")).ToArray();
            var unique = WallpaperGalleryCatalog.WithoutNativeWeatherDuplicates(legacy, oldCities.Select(x=>x.ToUpperInvariant()));
            Verify(unique.Select(x=>x.Id).SequenceEqual(originalIds.Skip(8)), "Native Weather suppresses eight exact legacy city duplicates");
            Verify(WallpaperGalleryCatalog.WithoutNativeWeatherDuplicates(legacy, Array.Empty<string>()).Count == legacy.Length,
                "Legacy gallery pages remain available if native Weather is absent");
            var measured = new System.Collections.Generic.List<object>();
            var process = Process.GetCurrentProcess();
            long baselinePrivate = process.PrivateMemorySize64;
            foreach (var factory in forms)
            {
                using var form = factory();
                var title = form.GetType().Name;
                foreach (var size in sizes)
                {
                    form.ClientSize = size;
                    form.PerformLayout();
                    Verify(form.ClientSize.Width == size.Width && form.ClientSize.Height == size.Height,
                        title + " sizing " + size.Width + "x" + size.Height);
                    using var screenshot = new Bitmap(size.Width, size.Height);
                    form.DrawToBitmap(screenshot, new Rectangle(Point.Empty, size));
                    screenshot.Save(Path.Combine(output, title + "-" + size.Width + "x" + size.Height + ".png"));
                }
                var controls = AllControls(form).ToArray();
                if (form is AppearancePreviewForm)
                {
                    Verify(controls.Length == 2 && controls.Any(c => c.AccessibleName == "Appearance preview canvas" && c.Width > 0 && c.Height > 0)
                        && controls.Any(c => c is Label && c.Text.Contains("Visual simulation", StringComparison.Ordinal)),
                        title + " custom canvas and disclosure label");
                }
                else Verify(controls.Length >= 3, title + " child control tree");
                Verify(controls.All(c => c.Width >= 0 && c.Height >= 0), title + " nonnegative control sizes");
                measured.Add(new { title, controlCount = controls.Length, preferredSize = form.PreferredSize.ToString() });
            }
            // Exercise actual Start Studio UI event handlers and reload saved values, not just count controls.
            var startBefore = StartStudioPreferences.Read();
            try
            {
                using var start = new StartStudioForm();
                var startControls = AllControls(start).ToArray();
                var stylePicker = startControls.OfType<ComboBox>().Single(c => c.Items.Count == OpsisStartButtonArt.Styles.Length &&
                    c.Items.Cast<object>().Select(x => x.ToString()).SequenceEqual(OpsisStartButtonArt.Styles));
                var layoutPicker = startControls.OfType<ComboBox>().Single(c => c.Items.Cast<object>().Select(x => x.ToString()).SequenceEqual(new[] { "List", "Tiles", "Compact" }));
                var results = startControls.OfType<ListView>().Single();
                foreach (string style in OpsisStartButtonArt.Styles)
                {
                    stylePicker.SelectedItem = style;
                    Verify(StartStudioPreferences.Read().StartButtonStyle == style, "Start button selection persisted: " + style);
                }
                foreach (var (layout, view) in new[] { ("List", View.Details), ("Tiles", View.Tile), ("Compact", View.SmallIcon) })
                {
                    layoutPicker.SelectedItem = layout;
                    Verify(results.View == view && StartStudioPreferences.Read().DisplayStyle == layout, "Start layout UI + persisted state: " + layout);
                }
                using var reopened = new StartStudioForm();
                Verify(AllControls(reopened).OfType<ComboBox>().Any(c => c.SelectedItem as string == "Compact") &&
                    AllControls(reopened).OfType<ComboBox>().Any(c => c.SelectedItem as string == OpsisStartButtonArt.Styles[^1]),
                    "Start Studio reopens with selected layout and emblem");
            }
            finally
            {
                StartStudioPreferences.SetDisplay(startBefore.DisplayStyle, startBefore.GroupByFolder);
                StartStudioPreferences.SetStartButton(startBefore.StartButtonStyle);
            }
            // U87: the actual Theme buttons must agree with the selected language.
            var u87Language = AppSettings.Load().Language;
            try
            {
                foreach (var locale in new[] { "el", "en" })
                {
                    LocalizationManager.SetLanguage(locale);
                    using var themeFixture = new MainWindow();
                    themeFixture.Show();
                    themeFixture.NavigateTo("Theme");
                    Application.DoEvents();
                    var palette = AllControls(themeFixture).Single(x=>x.Name=="theme-palette-effective");
                    string themeBefore = AppSettings.Peek().ThemeMode;
                    var actual = ThemeManager.Current.Background;
                    Verify(palette.AccessibleDescription.Contains($"#{actual.R:X2}{actual.G:X2}{actual.B:X2}"),
                        "R5 theme preview reads the actual effective palette: "+locale);
                    using(var paletteFrame=new Bitmap(palette.Width,palette.Height))
                    {
                        palette.DrawToBitmap(paletteFrame,new Rectangle(Point.Empty,paletteFrame.Size));
                        paletteFrame.Save(Path.Combine(output,$"theme-effective-palette-{locale}.png"));
                    }
                    Verify(AppSettings.Peek().ThemeMode==themeBefore,"R5 palette preview makes no settings writes: "+locale);
                    var rtl = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "theme-rtl-preview");
                    var readability = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "theme-readability-preview");
                    Verify(rtl.Text == (locale == "el" ? "Προεπισκόπηση αραβικών (δεξιά προς αριστερά)…" : "Preview Arabic right-to-left layout…") &&
                        readability.Text == (locale == "el" ? "Προεπισκόπηση καταστάσεων και μεγάλων μεταφράσεων…" : "Preview button states and longest translations…"),
                        "G02 U87 Theme diagnostic buttons use selected language: " + locale);
                    bool CaptionFits(Button x)
                    {
                        int inset = Math.Max(x.Padding.Horizontal, x.LogicalToDeviceUnits(28));
                        int required = TextRenderer.MeasureText(x.Text, x.Font,
                            new Size(Math.Max(1, x.ClientSize.Width - inset), int.MaxValue),
                            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
                        return required + x.LogicalToDeviceUnits(4) <= x.ClientSize.Height;
                    }
                    Verify(CaptionFits(rtl) && CaptionFits(readability),
                        "G02 U88 physical Theme review captions fit: " + locale);
                    Verify(rtl.Parent == readability.Parent && rtl.Top == readability.Top && rtl.Height == readability.Height,
                        "U95 Theme preview actions share a baseline and row height: " + locale);
                    rtl.Width = 180;
                    Application.DoEvents();
                    Verify(CaptionFits(rtl) && CaptionFits(readability) && rtl.Height == readability.Height,
                        "G02 U88 narrower Theme action resizes caption height: " + locale);
                    themeFixture.NavigateTo("Widgets");
                    Application.DoEvents();
                    var unlock = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "widgets-temporary-unlock");
                    var lockNow = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "widgets-lock-now");
                    Verify(CaptionFits(unlock) && CaptionFits(lockNow),
                        "G02 U88 physical Widgets review captions fit: " + locale);
                    themeFixture.NavigateTo("Personalization");
                    Application.DoEvents();
                    var appearanceTab = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "personalization-tab-appearance");
                    appearanceTab.PerformClick();
                    Application.DoEvents();
                    var saveTheme = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "personalization-save-current-theme");
                    Verify(CaptionFits(saveTheme), "U102 Personalization save current theme caption fits: " + locale);
                    themeFixture.NavigateTo("Widgets");
                    Application.DoEvents();
                    var widgetList = AllControls(themeFixture).OfType<ListBox>().Single(x => x.Name == "widget-catalog-list");
                    var widgetSearch = AllControls(themeFixture).OfType<TextBox>().Single(x => x.Name == "widget-catalog-search");
                    var widgetOpen = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "widget-catalog-open");
                    var widgetRemove = AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "widget-catalog-remove");
                    Verify(widgetList.DrawMode == DrawMode.OwnerDrawFixed && widgetList.ItemHeight >= 32, "R5 native widget metadata rows: " + locale);
                    var activeWidgetSummary=AllControls(themeFixture).Single(x=>x.Name=="active-widget-summary");
                    Verify(activeWidgetSummary.Text.Contains(locale=="el"?"Ορατά: ":"Visible: "),
                        "R5 active widget inventory exposes observed visibility: "+locale);
                    widgetSearch.Text = "__opsis_no_matching_widget_20261223__";
                    Application.DoEvents();
                    Verify(widgetList.Items.Count == 0 && !widgetOpen.Enabled && !widgetRemove.Enabled, "R5 widget empty selection disables actions: " + locale);
                    widgetSearch.Clear();
                    Application.DoEvents();
                    themeFixture.NavigateTo("Personalization");
                    Application.DoEvents();
                    AllControls(themeFixture).OfType<Button>().Single(x => x.Name == "personalization-tab-ecosystem").PerformClick();
                    Application.DoEvents();
                    var moduleGallery = AllControls(themeFixture).OfType<FlowLayoutPanel>().Single(x => x.Name == "opsis-module-tiles");
                    var moduleVisual = AllControls(themeFixture).Single(x => x.Name == "opsis-module-visual");
                    var moduleSearch = AllControls(themeFixture).OfType<TextBox>().Single(x => x.Name == "opsis-module-search");
                    foreach (int width in new[] { 1280, 980, 840, 1280 })
                    {
                        themeFixture.Size = new Size(width, 800);
                        Application.DoEvents();
                        Verify(moduleGallery.AutoScroll && !moduleGallery.AutoSize && moduleGallery.Height > 100 &&
                            moduleGallery.Width <= moduleGallery.Parent!.ClientSize.Width && moduleVisual.Width <= moduleVisual.Parent!.ClientSize.Width,
                            "R5 bounded module gallery and visual width " + width + ": " + locale);
                        Verify(moduleGallery.Controls.OfType<Button>().All(x => x.Width + x.Margin.Horizontal <= moduleGallery.ClientSize.Width),
                            "R5 module cards fit viewport " + width + ": " + locale);
                    }
                    moduleSearch.Text = "__opsis_no_matching_module_20261223__";
                    Application.DoEvents();
                    Verify(moduleGallery.Controls.Count == 0 &&
                        AllControls(themeFixture).OfType<Button>().Where(x => x.Name is "opsis-module-toggle" or "opsis-module-settings" or "opsis-module-compatibility").All(x => !x.Enabled),
                        "R5 module empty state disables actions: " + locale);
                    moduleSearch.Clear();
                    Application.DoEvents();
                    Verify(moduleGallery.Controls.Count == OpsisModCore.Catalog.Count, "R5 module search restores complete inventory: " + locale);
                    var workArea = new Rectangle(2,2,191,109);
                    var layoutFixture = MotionDesk.Widgets.ZoneLayoutStore.BuildTemplate("Columns",3,2);
                    var mapped = layoutFixture.Zones.Select(z=>MotionDesk.Widgets.ZonePreviewPanel.PreviewBounds(z,workArea)).ToArray();
                    Verify(mapped.Length==3 && mapped[0].Left==workArea.Left && mapped[2].Right==workArea.Right &&
                        mapped[0].Right==mapped[1].Left && mapped[1].Right==mapped[2].Left,
                        "R5 shared zone renderer exact adjacent edges: " + locale);
                    var zoneDevice=Screen.FromControl(themeFixture).DeviceName;
                    string beforeZone=JsonSerializer.Serialize(MotionDesk.Widgets.ZoneLayoutStore.CaptureExplicit(new[]{zoneDevice}));
                    moduleSearch.Text="desktop.snap-layouts";
                    Application.DoEvents();
                    Verify(moduleGallery.Controls.Count==1 && moduleVisual.AccessibleName.Contains("DeskZones"),
                        "R5 module uses actual zone layout geometry: " + locale);
                    using(var zoneFrame=new Bitmap(moduleVisual.Width,moduleVisual.Height))
                    {
                        moduleVisual.DrawToBitmap(zoneFrame,new Rectangle(Point.Empty,zoneFrame.Size));
                        zoneFrame.Save(Path.Combine(output,$"module-deskzones-{locale}.png"));
                    }
                    Verify(beforeZone==JsonSerializer.Serialize(MotionDesk.Widgets.ZoneLayoutStore.CaptureExplicit(new[]{zoneDevice})),
                        "R5 module preview does not persist or adopt zone layouts: " + locale);
                    moduleSearch.Text="explorer.native";
                    Application.DoEvents();
                    Verify(moduleGallery.Controls.Count==1 && !string.IsNullOrWhiteSpace(moduleVisual.AccessibleName),
                        "R5 Explorer preference module has an explicit preview state: " + locale);
                    using(var explorerFrame=new Bitmap(moduleVisual.Width,moduleVisual.Height))
                    {
                        moduleVisual.DrawToBitmap(explorerFrame,new Rectangle(Point.Empty,explorerFrame.Size));
                        explorerFrame.Save(Path.Combine(output,$"module-explorer-native-{locale}.png"));
                    }
                    string beforeLauncher=JsonSerializer.Serialize(StartStudioPreferences.Read());
                    moduleSearch.Text="start.launcher";
                    Application.DoEvents();
                    Verify(moduleGallery.Controls.Count==1 && moduleVisual.AccessibleName.Contains("Start Studio"),
                        "R5 launcher module shows stored preferences: "+locale);
                    using(var launcherFrame=new Bitmap(moduleVisual.Width,moduleVisual.Height))
                    {
                        moduleVisual.DrawToBitmap(launcherFrame,new Rectangle(Point.Empty,launcherFrame.Size));
                        launcherFrame.Save(Path.Combine(output,$"module-start-launcher-{locale}.png"));
                    }
                    Verify(beforeLauncher==JsonSerializer.Serialize(StartStudioPreferences.Read()),
                        "R5 launcher preview does not edit pinned order: "+locale);
                    moduleSearch.Text="start.native-preferences";
                    Application.DoEvents();
                    Verify(moduleGallery.Controls.Count==1 && !string.IsNullOrWhiteSpace(moduleVisual.AccessibleName),
                        "R5 native Start preview explicit state: "+locale);
                    string beforeTaskbar=JsonSerializer.Serialize(OpsisTaskbarDesigner.ReadMonitorProfiles());
                    moduleSearch.Text="taskbar.designer";
                    Application.DoEvents();
                    var modulePlacement=AllControls(themeFixture).OfType<TaskbarPlacementPreview>().Single(x=>x.Name=="module-taskbar-placement");
                    Verify(moduleGallery.Controls.Count==1 && modulePlacement.Visible &&
                        !string.IsNullOrWhiteSpace(modulePlacement.AccessibleDescription),
                        "R5 module uses same taskbar placement control as designer: "+locale);
                    Verify(moduleVisual.Height>=moduleVisual.LogicalToDeviceUnits(220),
                        "R5 taskbar diagram retains compact readable height: "+locale);
                    using(var taskbarModuleFrame=new Bitmap(moduleVisual.Width,moduleVisual.Height))
                    {
                        moduleVisual.DrawToBitmap(taskbarModuleFrame,new Rectangle(Point.Empty,taskbarModuleFrame.Size));
                        taskbarModuleFrame.Save(Path.Combine(output,$"module-taskbar-{locale}.png"));
                    }
                    Verify(beforeTaskbar==JsonSerializer.Serialize(OpsisTaskbarDesigner.ReadMonitorProfiles()),
                        "R5 taskbar module preview does not persist monitor profiles: "+locale);
                    moduleSearch.Clear();
                    Application.DoEvents();

                    using (var sceneFrame = OpsisScreensaverPreviewForm.RenderCatalogPreview(new OpsisScreensaverStudio.Profile { Mode = "Clock" }, new Size(960, 540), new DateTime(2026, 12, 23, 12, 30, 0)))
                    {
                        Verify(sceneFrame.Size == new Size(960, 540) && sceneFrame.GetPixel(0,0).GetBrightness() < .15f,
                            "R5 shared screensaver native renderer outputs bounded scene: " + locale);
                        bool hasClock = false;
                        for (int y=200;y<340 && !hasClock;y+=2) for(int x=300;x<660 && !hasClock;x+=2)
                            hasClock = sceneFrame.GetPixel(x,y).GetBrightness() > .5f;
                        Verify(hasClock,"R5 screensaver actual clock pixels present: " + locale);
                        sceneFrame.Save(Path.Combine(output,$"native-screensaver-catalog-{locale}.png"));
                    }


                    themeFixture.NavigateTo("WeatherSettings");
                    Application.DoEvents();
                    var weatherControls = AllControls(themeFixture).ToArray();
                    Verify(weatherControls.OfType<TextBox>().Count(x => x.Name == "wallpaper-weather-location-search") == 1,
                        "R5 shared weather shortcut opens one location editor: " + locale);
                    Verify(weatherControls.Count(x => x.Name == "wallpaper-weather-info-visible") == 1 &&
                        weatherControls.Count(x => x.Name == "wallpaper-weather-info-card") == 1,
                        "R5 weather settings have exactly one visibility and card owner: " + locale);
                    Verify(weatherControls.All(x => x.Name != "performance-hardware-tier" && x.Name != "performance-adaptive-quality"),
                        "R5 global controls removed from wallpaper details: " + locale);
                    var globalLink = weatherControls.OfType<Button>().Single(x => x.Name == "wallpaper-global-performance-link");
                    globalLink.PerformClick();
                    Application.DoEvents();
                    var performanceControls = AllControls(themeFixture).ToArray();
                    Verify(performanceControls.Count(x => x.Name == "performance-global-settings") == 1 &&
                        performanceControls.Count(x => x.Name == "performance-hardware-tier") == 1 &&
                        performanceControls.Count(x => x.Name == "performance-adaptive-quality") == 1,
                        "R5 global performance has one editable owner: " + locale);
                    foreach(var feature in new[] {"Wallpaper","Widgets","DeskStrip","Effects"})
                        Verify(performanceControls.Count(x=>x.Name=="performance-feature-"+feature)==1,
                            "R5 feature performance owner "+feature+": "+locale);
                    themeFixture.Close();
                }
            }
            finally { LocalizationManager.SetLanguage(u87Language); }
            // Exercise the real Studio sidebar, not the hidden compatibility NavButton map.
            var skinFixture = AppSettings.Load();
            skinFixture.MainWindowSkin = "Studio";
            skinFixture.WindowSkinRevision = 1;
            skinFixture.Save();
            // Exercise every registered sidebar navigation button, capture the
            // real main window and record layout/scroll properties for each page.
            using (var shell = new MainWindow())
            {
                shell.Size = new Size(1280, 800);
                shell.Show();
                Application.DoEvents();
                var pageKeys = shell.PageKeys.ToArray();
                string[] requiredPages = ["Dashboard", "Theme", "Personalization", "Wallpaper", "Widgets", "DeskZones", "DeskContainers", "DeskStrip", "DeskMusicVisualizer", "Performance", "Automation", "Settings", "About"];
                Verify(pageKeys.Distinct(StringComparer.Ordinal).Count() == pageKeys.Length, "sidebar keys are unique");
                foreach (var required in requiredPages)
                    Verify(pageKeys.Contains(required), "required sidebar page exists: " + required);
                var binding = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var navButtons = typeof(MainWindow).GetField("_navButtons", binding)?.GetValue(shell) as System.Collections.IDictionary
                    ?? throw new InvalidOperationException("sidebar button map missing");
                var studioLinks = typeof(MainWindow).GetField("_studioLinks", binding)?.GetValue(shell) as System.Collections.IDictionary
                    ?? throw new InvalidOperationException("Studio navigation link map missing");
                Verify(studioLinks.Count == navButtons.Count, "Studio exposes all registered pages");
                var content = typeof(MainWindow).GetField("_content", binding)?.GetValue(shell) as Control
                    ?? throw new InvalidOperationException("page content host missing");
                var currentKey = typeof(MainWindow).GetField("_currentPageKey", binding)
                    ?? throw new InvalidOperationException("current page identity missing");
                Verify(SelectSecondSharedCaptionCommand(shell), "command palette executes the selected command when captions match");
                Verify(string.Equals(currentKey.GetValue(shell) as string, "DeskStrip", StringComparison.Ordinal) &&
                    CommandHistoryStore.RecentIds().FirstOrDefault() == "DeskStrip",
                    "command palette uses the selected row identity for navigation and history");
                var pageTimings = new System.Collections.Generic.List<object>();
                var pageFailures = new System.Collections.Generic.List<string>();
                foreach (var key in pageKeys)
                {
                    try
                    {
                    var elapsed = Stopwatch.StartNew();
                    Verify(studioLinks[key] is Button { Visible: true, Enabled: true }, "visible enabled Studio sidebar button: " + key);
                    var navButton = (Button)studioLinks[key]!;
                    if (navButton.Parent is ScrollableControl navScroll) navScroll.ScrollControlIntoView(navButton);
                    navButton.PerformClick(); // click the actual displayed Studio link
                    for (int tick = 0; tick < 6; tick++)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(15);
                    }
                    elapsed.Stop();
                    Verify(string.Equals(currentKey.GetValue(shell) as string, key, StringComparison.Ordinal), "sidebar click selects " + key);
                    Verify(content.Controls.Count > 0 && !AllControls(content).Any(c => c.Name == "opsis-page-build-error"),
                        "sidebar page " + key + " builds without error fallback");
                    if (key == "DeskMusicVisualizer")
                    {
                        var sections = AllControls(content).Where(c => c.Name.StartsWith("visualizer-", StringComparison.Ordinal)).ToArray();
                        Verify(sections.Length == 5 && sections.All(c => c is TableLayoutPanel && c.Controls.Count > 1),
                            "U97 visualizer has five functional, populated settings cards");
                        Verify(AllControls(content).OfType<Opsis.UI.FlatComboBox>().Count() >= 4 &&
                            !AllControls(content).OfType<ComboBox>().Any(),
                            "U107 visualizer selection lists use the pinned shared OpsisUI drop-down");
                        Verify(AllControls(content).OfType<Opsis.UI.FlatToggle>().Count() >= 2 &&
                            AllControls(content).OfType<OpsisMusicOverlay.AnchorPill>().Count() == 9,
                            "3625 visualizer has shared toggles and all nine keyboard-accessible position pills");
                    }
                    if (key == "About")
                    {
                        var updateControls = AllControls(content).ToArray();
                        var checkUpdate = updateControls.OfType<Button>().Single(c => c.Name == "check-opsis-update");
                        var installUpdate = updateControls.OfType<Button>().Single(c => c.Name == "install-opsis-update");
                        var notesUpdate = updateControls.OfType<Button>().Single(c => c.Name == "notes-opsis-update");
                        var cancelUpdate = updateControls.OfType<Button>().Single(c => c.Name == "cancel-opsis-update");
                        var updateProgress = updateControls.OfType<ProgressBar>().Single(c => c.Name == "progress-opsis-update");
                        var updateStatus = updateControls.OfType<Label>().Single(c => c.Name == "status-opsis-update");
                        Verify(checkUpdate.Visible && checkUpdate.Enabled && !installUpdate.Visible && !notesUpdate.Visible &&
                            !cancelUpdate.Visible && !updateProgress.Visible && updateStatus.Visible &&
                            updateStatus.Text.Contains(AppVersion.Label),
                            "GearWin-style About update actions start with check and current version only");
                        Verify(AllControls(content).OfType<Button>().Count(c=>c.Name=="open-opsis-help") == 1 &&
                            !AllControls(content).Any(c=>c.Name=="open-opsis-history"),
                            "U107 single Help action owns instructions, history and license");
                        var findAction = AllControls(content).OfType<Button>().Single(c=>c.Name=="open-opsis-feature-search");
                        findAction.PerformClick();
                        Application.DoEvents();
                        var searchInput = AllControls(shell).OfType<TextBox>().Single(c=>c.Name=="universal-feature-search");
                        Verify(searchInput.Focused, "U97 Find feature focuses shared header search");
                        searchInput.Text = "containers";
                        Application.DoEvents();
                        var results = AllControls(shell).OfType<ListBox>().Single(c=>c.Name=="universal-feature-results");
                        Verify(results.Visible && results.Items.Count > 1, "U97 header search returns feature results");
                        searchInput.Text = "";
                        Verify(!results.Visible && results.Items.Count == 0, "U97 clearing search discards hidden stale commands");
                    }
                    if (key == "Personalization")
                    {
                        var sectionIds = new[] { "appearance", "start-taskbar", "explorer", "desktop", "shell", "wallpaper-widgets", "automation", "ecosystem", "recovery" };
                        foreach (var id in sectionIds)
                        {
                            var tab = AllControls(content).OfType<Button>().Single(b => b.Name == "personalization-tab-" + id);
                            Verify(tab.Visible && tab.Enabled, "Personalization tab available: " + id);
                            Verify(tab.Width == tab.Height && tab.Width >= 100,
                                "U107 square Personalization category tile: " + id);
                            tab.PerformClick();
                            for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                            Verify(content.Controls.Count == 1 && content.Controls[0].AccessibleName == "Personalization: " + id &&
                                !AllControls(content).Any(c => c.Name == "opsis-page-build-error"), "Personalization actual content: " + id);
                            var cardRows = AllControls(content).Where(c => c.Visible && c.GetType().Name == "FlatToggle" &&
                                c.Parent?.GetType().Name == "FixedWidthFlowPanel").ToArray();
                            foreach (var row in cardRows)
                                Verify(row.Left >= 0 && row.Right <= row.Parent!.ClientSize.Width && row.Width > 0,
                                    "Unclipped card switch " + id + ": " + row.Name);
                            using var shot = new Bitmap(shell.Width, shell.Height);
                            shell.DrawToBitmap(shot, new Rectangle(Point.Empty, shell.Size));
                            shot.Save(Path.Combine(output, "personalization-" + id + ".png"));
                        }
                    }
                    if (key == "Settings")
                    {
                        var datePicker = AllControls(content).OfType<DateTimePicker>().Single(c => c.Name == "seasonal-logo-date");
                        var preview = AllControls(content).OfType<Button>().Single(c => c.Name == "seasonal-logo-preview");
                        var today = AllControls(content).OfType<Button>().Single(c => c.Name == "seasonal-logo-today");
                        var seasonField = typeof(MainWindow).GetField("_displayedSeason", binding)
                            ?? throw new InvalidOperationException("Seasonal logo state missing");
                        var previewField = typeof(MainWindow).GetField("_seasonalPreviewDate", binding)
                            ?? throw new InvalidOperationException("Seasonal preview state missing");
                        var brand = typeof(MainWindow).GetField("_studioBrand", binding)?.GetValue(shell) as Control
                            ?? throw new InvalidOperationException("Studio seasonal brand missing");
                        foreach (var sample in new[] { (new DateTime(2026,12,1),"Christmas"),
                            (new DateTime(2026,2,15),"Carnival"), (new DateTime(2026,4,12),"Easter"),
                            (new DateTime(2026,3,25),"National"), (new DateTime(2026,7,1),"Original") })
                        {
                            datePicker.Value = sample.Item1;
                            preview.PerformClick();
                            Application.DoEvents();
                            Verify(seasonField.GetValue(shell)?.ToString() == sample.Item2, "seasonal preview button selects " + sample.Item2);
                            using var brandShot = new Bitmap(brand.Width, brand.Height);
                            brand.DrawToBitmap(brandShot, new Rectangle(Point.Empty, brand.Size));
                            brandShot.Save(Path.Combine(output, "seasonal-studio-" + sample.Item2 + ".png"));
                        }
                        today.PerformClick();
                        Application.DoEvents();
                        Verify(previewField.GetValue(shell) == null, "seasonal today button clears temporary preview");
                    }
                    var controls = AllControls(content).ToArray();
                    Verify(controls.Length > 0 && controls.Any(c => c.Visible && c.Width > 0 && c.Height > 0),
                        "sidebar page " + key + " has visible usable content");
                    var scrollables = controls.OfType<ScrollableControl>().Where(c => c.AutoScroll).ToArray();
                    var buttons = controls.OfType<ButtonBase>().ToArray();
                    var inputs = controls.OfType<TextBoxBase>().Count() +
                                 controls.OfType<ComboBox>().Count() +
                                 controls.OfType<NumericUpDown>().Count();
                    pageTimings.Add(new { page = key, elapsedMs = elapsed.Elapsed.TotalMilliseconds,
                        controls = controls.Length, clickableButtons = buttons.Length, settingsInputs = inputs, scrollingContainers = scrollables.Length,
                        visibleScrollbars = scrollables.Count(c => c.VerticalScroll.Visible) });
                    using var screenshot = new Bitmap(shell.Width, shell.Height);
                    shell.DrawToBitmap(screenshot, new Rectangle(Point.Empty, shell.Size));
                    var safeKey = string.Concat(key.Where(char.IsLetterOrDigit));
                    screenshot.Save(Path.Combine(output, "sidebar-page-" + safeKey + ".png"));
                    }
                    catch (Exception ex) { pageFailures.Add(key + ": " + ex.Message); Console.Error.WriteLine(pageFailures[^1]); }
                }
                File.WriteAllText(Path.Combine(output, "sidebar-pages.json"), JsonSerializer.Serialize(new { requiredPages, actualPages = pageKeys, measurements = pageTimings, failures = pageFailures }, new JsonSerializerOptions { WriteIndented = true }));
                Verify(pageFailures.Count == 0, "all sidebar pages load without failures: " + string.Join("; ", pageFailures));
                // Exercise the real unified Theme page and header toggle.
                // Keep fixture preferences isolated and restore them before the
                // rest of the shell audit.
                var themeSettingsBefore = AppSettings.Load();
                var themeOriginalMode = themeSettingsBefore.ThemeMode;
                var themeOriginalAccent = themeSettingsBefore.FollowWindowsAccent;
                var themeOriginalWallpaperAccent = themeSettingsBefore.WallpaperAccentEnabled;
                try
                {
                    themeSettingsBefore.FollowWindowsAccent = false;
                    themeSettingsBefore.WallpaperAccentEnabled = false;
                    themeSettingsBefore.Save();
                    ThemeManager.SetMode("Dark");
                    shell.NavigateTo("Theme");
                    for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    var themePicker = AllControls(content).OfType<Opsis.UI.FlatComboBox>().Single(c => c.Name == "theme-family-selector");
                    Verify(themePicker.Items.Count == 28 && themePicker.Items.Distinct().Count() == 28 &&
                        !AllControls(content).Any(c => c.Name == "theme-family-choice"),
                        "single unified dropdown exposes Follow Windows and all 27 distinct theme families without theme buttons");
                    var layoutPicker = AllControls(content).OfType<Opsis.UI.FlatComboBox>().Single(c => c.Name == "window-layout-selector");
                    Verify(layoutPicker.Items.Contains("Atlas") && !layoutPicker.Items.Contains("Split"),
                        "U95 Atlas remains selectable and redundant Split is absent");
                    themePicker.SelectedItem = "Windows 98 Retro";
                    for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    Verify(AppSettings.Load().ThemeMode == "gear:Windows 98 Retro:dark" &&
                        !shell.IsDisposed && !AllControls(content).Any(c => c.Name == "opsis-page-build-error"),
                        "U95 Windows 98 Retro actual dropdown selection applies without closing the main window");
                    themePicker = AllControls(content).OfType<Opsis.UI.FlatComboBox>().Single(c => c.Name == "theme-family-selector");
                    themePicker.SelectedItem = "Windows Vista";
                    themePicker.SelectedItem = "Windows 98 Retro";
                    for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    Verify(AppSettings.Load().ThemeMode == "gear:Windows 98 Retro:dark" && !shell.IsDisposed,
                        "U96 latest queued theme selection wins, including return to current palette");
                    themePicker = AllControls(content).OfType<Opsis.UI.FlatComboBox>().Single(c => c.Name == "theme-family-selector");
                    Verify(!AllControls(content).Any(c => c.Text.Contains("GearWin palettes", StringComparison.OrdinalIgnoreCase) ||
                        c.Text.Contains("Παλέτες GearWin", StringComparison.Ordinal)), "separate GearWin palette section removed");
                    themePicker.SelectedItem = "Windows Vista";
                    for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    Verify(AppSettings.Load().ThemeMode == "gear:Windows Vista:dark" &&
                        ThemeManager.Current.Background.ToArgb() == Color.FromArgb(10,14,20).ToArgb(),
                        "selecting Windows Vista applies exact dark GearWin theme");
                    var headerPicker = AllControls(shell).OfType<Button>().Single(c => c.Name == "header-theme-picker");
                    var headerToggle = AllControls(shell).OfType<Button>().Single(c => c.Name == "header-theme-toggle");
                    Verify(headerPicker.Visible && headerToggle.Visible && headerPicker.Right <= headerToggle.Left &&
                        headerPicker.Top == headerToggle.Top, "header theme selector and dark-light switch are aligned");
                    headerToggle.PerformClick();
                    for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    Verify(AppSettings.Load().ThemeMode == "gear:Windows Vista:light" &&
                        ThemeManager.Current.Background.ToArgb() == Color.FromArgb(190,220,240).ToArgb() &&
                        shell.BackColor.ToArgb() == ThemeManager.Current.Background.ToArgb(),
                        "header toggle preserves theme family and applies exact light theme to shell");
                    using (var themeShot = new Bitmap(shell.Width, shell.Height))
                    {
                        shell.DrawToBitmap(themeShot, new Rectangle(Point.Empty, shell.Size));
                        themeShot.Save(Path.Combine(output, "unified-themes-vista-light.png"));
                    }
                    headerToggle.PerformClick();
                    for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    Verify(AppSettings.Load().ThemeMode == "gear:Windows Vista:dark" && ThemeManager.Current.IsDark,
                        "header toggle returns to the same dark family");
                    using (var themeShot = new Bitmap(shell.Width, shell.Height))
                    {
                        shell.DrawToBitmap(themeShot, new Rectangle(Point.Empty, shell.Size));
                        themeShot.Save(Path.Combine(output, "unified-themes-vista-dark.png"));
                    }
                    // G22: reacquire the header after each theme refresh.
                    for (int cycle = 1; cycle <= 50; cycle++)
                    {
                        var toggleNow = AllControls(shell).OfType<Button>().Single(c => c.Name == "header-theme-toggle");
                        toggleNow.PerformClick();
                        bool expectedDark = cycle % 2 == 0;
                        string expectedMode = expectedDark ? "gear:Windows Vista:dark" : "gear:Windows Vista:light";
                        for (int tick = 0; tick < 10; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                        Verify(AppSettings.Load().ThemeMode == expectedMode &&
                            ThemeManager.Current.IsDark == expectedDark &&
                            shell.BackColor.ToArgb() == ThemeManager.Current.Background.ToArgb(),
                            "G22 theme toggle " + cycle + "/50 persisted and applied");
                    }
                }
                finally
                {
                    var restoredTheme = AppSettings.Load();
                    restoredTheme.FollowWindowsAccent = themeOriginalAccent;
                    restoredTheme.WallpaperAccentEnabled = themeOriginalWallpaperAccent;
                    restoredTheme.Save();
                    ThemeManager.SetMode(themeOriginalMode);
                    Application.DoEvents();
                }
                // Classic owns the animated collapsing sidebar. Switch the real shell explicitly.
                var setSkin = typeof(MainWindow).GetMethod("SetWindowSkin", binding)
                    ?? throw new InvalidOperationException("Skin switch method missing");
                setSkin.Invoke(shell, new[] { Enum.Parse(setSkin.GetParameters()[0].ParameterType, "Classic") });
                for (int tick = 0; tick < 45; tick++) { Application.DoEvents(); System.Threading.Thread.Sleep(12); }
                Verify(navButtons.Values.Cast<Control>().All(c => c.Visible && c.Enabled), "Classic sidebar buttons visible after skin switch");
                // Validate the sidebar width animation and scroll container in the real shell.
                var navField = typeof(MainWindow).GetField("_nav",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var navPanel = navField?.GetValue(shell) as FlowLayoutPanel;
                Verify(navPanel is { Visible: true }, "Classic sidebar scroll container visible");
                if (navPanel != null)
                {
                    Verify(navPanel.ClientSize.Width > 30, "sidebar navigation occupies usable width");
                    var sideField = typeof(MainWindow).GetField("_sidebar",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    var sidebarPanel = sideField?.GetValue(shell) as Panel;
                    var toggle = typeof(MainWindow).GetMethod("ToggleSidebarCollapsed",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Verify(sidebarPanel != null && toggle != null, "Classic collapse controls exist");
                    if (sidebarPanel != null && toggle != null)
                    {
                        var beforeWidth = sidebarPanel.Width;
                        toggle.Invoke(shell, null);
                        for (int t = 0; t < 45; t++)
                        {
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(12);
                        }
                        var changedWidth = sidebarPanel.Width;
                        Verify(changedWidth != beforeWidth, "sidebar collapse transition reaches different width");
                        using (var screenshot = new Bitmap(shell.Width, shell.Height))
                        {
                            shell.DrawToBitmap(screenshot, new Rectangle(Point.Empty, shell.Size));
                            screenshot.Save(Path.Combine(output, "sidebar-collapsed.png"));
                        }
                        toggle.Invoke(shell, null);
                        for (int t = 0; t < 45; t++)
                        {
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(12);
                        }
                        Verify(sidebarPanel.Width == beforeWidth,
                            "sidebar expand returns to original width");
                    }
                }
                measured.Add(new { title = "MainWindow pages", controlCount = pageKeys.Length, measurements = pageTimings });
                shell.Close();
            }
            // GDI+/WinForms repeated construction stress; bounded memory observation.
            for (int i = 0; i < 80; i++)
            {
                using var form = new StartStudioForm();
                using var b = new Bitmap(48, 48);
                using var g = Graphics.FromImage(b);
                OpsisStartButtonArt.Draw(g, new Rectangle(0, 0, 48, 48),
                    OpsisStartButtonArt.Styles[i % OpsisStartButtonArt.Styles.Length]);
            }
            process.Refresh();
            var deltaMb = (process.PrivateMemorySize64 - baselinePrivate) / 1048576.0;
            measured.Add(new { title = "Stress", controlCount = 80, privateMemoryDeltaMiB = deltaMb });
            Verify(deltaMb < 256, "80-cycle Start Studio/GDI stress bounded private memory delta");
            File.WriteAllText(Path.Combine(output, "ui-smoke-report.json"),
                JsonSerializer.Serialize(new { passed = true, runtimeSeconds = watch.Elapsed.TotalSeconds,
                    environment = Environment.OSVersion.VersionString, checks, measured }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("UI smoke PASS in " + watch.Elapsed);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "ui-smoke-report.json"),
                JsonSerializer.Serialize(new { passed = false, runtimeSeconds = watch.Elapsed.TotalSeconds,
                    error = ex.ToString(), checks }, new JsonSerializerOptions { WriteIndented = true }));
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static bool SelectSecondSharedCaptionCommand(MainWindow shell)
    {
        const string caption = "Palette duplicate-caption smoke";
        const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        const System.Reflection.BindingFlags staticPrivate = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var stringsField = typeof(LocalizationManager).GetField("_strings", staticPrivate)
            ?? throw new InvalidOperationException("locale strings missing");
        var original = (Dictionary<string, string>)stringsField.GetValue(null)!;
        var fixture = new Dictionary<string, string>(original, original.Comparer)
        {
            ["DeskZones.SectionContainers"] = caption,
            ["Personalization.SectionDeskStrip"] = caption
        };
        var show = typeof(MainWindow).GetMethod("ShowCommandPalette", instance)
            ?? throw new InvalidOperationException("command palette missing");
        var doubleClick = typeof(Control).GetMethod("OnDoubleClick", instance)
            ?? throw new InvalidOperationException("double-click dispatch missing");
        // RC smoke uses its own OPSIS_APPDATA profile. Remove prior fixture runs
        // so the two commands keep their registration order in the palette.
        CommandHistoryStore.Remove("DeskContainers");
        CommandHistoryStore.Remove("DeskStrip");
        bool performed = false;
        Exception? failure = null;
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Modal);
            if (dialog == null) return;
            timer.Stop();
            try
            {
                var list = AllControls(dialog).OfType<ListBox>().Single();
                if (list.Items.Count != 2 || list.Items.Cast<object>().Any(item =>
                    item.ToString()?.Contains(caption, StringComparison.Ordinal) != true))
                    throw new InvalidOperationException("palette did not show both commands with the shared caption");
                list.SelectedIndex = 1;
                doubleClick.Invoke(list, new object[] { EventArgs.Empty });
                performed = true;
            }
            catch (Exception ex) { failure = ex; }
            finally { if (!dialog.IsDisposed && dialog.Visible) dialog.Close(); }
        };
        try
        {
            stringsField.SetValue(null, fixture);
            timer.Start();
            show.Invoke(shell, new object[] { caption });
        }
        finally
        {
            timer.Stop();
            stringsField.SetValue(null, original);
        }
        if (failure != null) throw new InvalidOperationException("command palette fixture failed", failure);
        return performed;
    }

    private static System.Collections.Generic.IEnumerable<Control> AllControls(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var nested in AllControls(child)) yield return nested;
        }
    }
}
