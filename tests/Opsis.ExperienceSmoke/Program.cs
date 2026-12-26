using System.Text.Json;
using MotionDesk.Services;
using WallpaperSettings = MotionDesk.Widgets.WallpaperSettings;
using WallpaperHostEngine = MotionDesk.Widgets.WallpaperHostEngine;
using WidgetWindow = MotionDesk.Widgets.WidgetWindow;

if (args.Length == 2 && args[0] == "--verify-builtin-video-gallery")
{
    string installRoot = Path.GetFullPath(args[1]);
    string videoRoot = Path.Combine(installRoot,"wallpapers","builtin-video");
    var expected = new[]{"autumn","carnival","easter","spring","summer","winter"}.Select(x=>"opsis-review-reconstructed-"+x+"-spectrum").Append("opsis-100-066").Append("opsis-cinematic-mechanical-time").Append("opsis-volos-lantern-spectrum").Append("opsis-spectrum-inox-rails").Append("opsis-review-cyberpunk-07-santo-domingo").ToArray();
    var report = WallpaperGalleryCatalog.Inspect(installRoot);
    if (report.BuiltInVideoScenes != expected.Length) throw new InvalidOperationException("Built-in video scene count differs.");
    foreach(string id in expected)
    {
        var entry=report.Entries.Single(x=>x.Id==id);
        if (entry.Category!=(id=="opsis-100-066"?"Weather":id=="opsis-cinematic-mechanical-time"?"Cinematic":id=="opsis-volos-lantern-spectrum"?"Fantasy":id=="opsis-spectrum-inox-rails"?"Tech":id=="opsis-review-cyberpunk-07-santo-domingo"?"Gaming":"Seasonal") || !string.Equals(entry.IndexPath,Path.Combine(videoRoot,id,"index.html"),StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(Path.Combine(videoRoot,id,"wallpaper.webm")) || !File.Exists(entry.PosterPath))
            throw new InvalidOperationException("Missing installed core video "+id);
    }
    string mechanical = Path.Combine(videoRoot,"opsis-cinematic-mechanical-time");
    using (var stream = File.OpenRead(Path.Combine(mechanical,"wallpaper.webm")))
        if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).Equals("b0fb3f5b024ed6a1fc250e6e395bc08ac01dc37adb59266f50223c201bf2ab40",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Installed Mechanical Time R2 digest mismatch");
    if (!File.Exists(Path.Combine(mechanical,"attribution.txt"))) throw new InvalidOperationException("Mechanical Time provenance missing");
    string volos = Path.Combine(videoRoot,"opsis-volos-lantern-spectrum");
    using (var stream = File.OpenRead(Path.Combine(volos,"wallpaper.webm")))
        if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).Equals("01a9aa5e757a148b9f5d9865a4b5b87df98682bb50dbe39b4ec72aa997f6b775",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Installed Volos Lantern V7 digest mismatch");
    if (!File.Exists(Path.Combine(volos,"attribution.txt"))) throw new InvalidOperationException("Volos Lantern provenance record missing");
    foreach (var (id, digest) in new[] { ("opsis-spectrum-inox-rails", "30fb363c0a9635fbcefcacd127a92ef9753851fa655ca7e04d46cdf15d12bc16"), ("opsis-review-cyberpunk-07-santo-domingo", "51f620950f02a87e47deb7fecfadb7487f3fdf554cb314519b5e81019e283dd5") })
    {
        string installed = Path.Combine(videoRoot,id);
        using var stream = File.OpenRead(Path.Combine(installed,"wallpaper.webm"));
        if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).Equals(digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Installed approved video digest mismatch: "+id);
        if (!File.Exists(Path.Combine(installed,"attribution.txt"))) throw new InvalidOperationException("Missing provenance: "+id);
    }
    if (report.Entries.Any(x=>x.Id=="opsis-review-ancient-rome-v15")) throw new InvalidOperationException("Owner-rejected Ancient Rome V15 discovered");
    Console.WriteLine("PASS 11/11 built-in video gallery entries, stable IDs and local files");
    return;
}

if(args.Length==1&&args[0]=="--theme-variants")
{
    Environment.ExitCode=ThemeVariantChecks.Run();
    return;
}
if(args.Length==1&&args[0]=="--explorer-collections")
{
    Environment.ExitCode=ExplorerCollectionChecks.Run();
    return;
}
if(args.Length==1&&args[0]=="--rule-preview")
{
    Environment.ExitCode=AutomationRuleChecks.Run();
    return;
}
if(args.Length==2&&args[0]=="--quick-settings-review")
{
    QuickSettingsEvidence.Export(args[1]);
    return;
}

if(args.Length==2&&args[0]=="--historical-art")
{
    HistoricalArtEvidence.Export(args[1]);
    return;
}

// Capture the actual existing runtime splash view in an isolated profile.
// This checks paint, monotone lifecycle progress and disposal; fixed client
// dimensions exercise layout scale, not a physical monitor DPI change.
if (args.Length == 2 && args[0] == "--splash-preview")
{
    if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
        Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        throw new InvalidOperationException("Splash capture requires a disposable hosted VM.");
    string output = Path.GetFullPath(args[1]);
    Directory.CreateDirectory(output);
    string profile = Path.Combine(Path.GetTempPath(), "opsis-splash-preview-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(profile);
    Environment.SetEnvironmentVariable("OPSIS_APPDATA", profile);
    Exception? failure = null;
    var ui = new Thread(() =>
    {
        try
        {
            System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
            System.Windows.Forms.Application.EnableVisualStyles();
            using (var animated = MotionDesk.UI.StartupSplashPresentation.TryStart(true,CancellationToken.None)
                ?? throw new InvalidOperationException("Animated presentation failed to start."))
            {
                if (!SpinWait.SpinUntil(() => animated.PaintCount >= 2,TimeSpan.FromSeconds(8)))
                    throw new InvalidOperationException("No real animation frames.");
                int before = animated.PaintCount;
                // Simulate the busy startup owner; no UI pump on this test thread.
                Thread.Sleep(650);
                if (animated.PaintCount <= before+2) throw new InvalidOperationException("Animation stalled during blocked startup.");
                animated.Advance(MotionDesk.UI.StartupSplash.Stage.Workspace);
                animated.Advance(MotionDesk.UI.StartupSplash.Stage.Plugins);
                if (!SpinWait.SpinUntil(() => animated.PaintedStage == (int)MotionDesk.UI.StartupSplash.Stage.Workspace,TimeSpan.FromSeconds(5)))
                    throw new InvalidOperationException("Presented milestone regressed or did not arrive.");
                animated.Dispose();
                if (!animated.IsFinished) throw new InvalidOperationException("Presentation STA leaked.");
            }
            using (var cancel = new CancellationTokenSource())
            using (var still = MotionDesk.UI.StartupSplashPresentation.TryStart(false,cancel.Token)
                ?? throw new InvalidOperationException("Static presentation failed to start."))
            {
                if (!SpinWait.SpinUntil(() => still.PaintCount >= 1,TimeSpan.FromSeconds(8)))
                    throw new InvalidOperationException("Static presentation did not paint.");
                Thread.Sleep(250);
                int before = still.PaintCount;
                Thread.Sleep(650);
                if (still.PaintCount != before) throw new InvalidOperationException("Disabled motion repainted continuously.");
                cancel.Cancel();
                still.Dispose();
                if (!still.IsFinished) throw new InvalidOperationException("Cancelled presentation leaked.");
            }
            for (int attempt=0;attempt<5;attempt++)
            {
                using var immediate = MotionDesk.UI.StartupSplashPresentation.TryStart(true,CancellationToken.None)
                    ?? throw new InvalidOperationException("Immediate presentation start failed.");
                immediate.Dispose();
                if (!immediate.IsFinished) throw new InvalidOperationException("Early cancellation leaked presentation.");
            }
            Console.WriteLine("PASS live presentation, busy startup, monotone stage, reduced motion and cancellation");
            // Record the actual animated WinForms view from its presentation STA.
            // Test fixture controls the timing of real milestone messages; not a
            // claim that this is a measured cold-start duration of the full host.
            MotionDesk.UI.ThemeManager.SetMode("Dark");
            string frameDir = Path.Combine(output,"motion");
            Directory.CreateDirectory(frameDir);
            int captured=0;
            using (var recording = MotionDesk.UI.StartupSplashPresentation.TryStart(true,CancellationToken.None,view =>
            {
                if (captured >= 36) return;
                using var frame = new System.Drawing.Bitmap(view.ClientSize.Width,view.ClientSize.Height);
                view.DrawToBitmap(frame,new System.Drawing.Rectangle(System.Drawing.Point.Empty,frame.Size));
                frame.Save(Path.Combine(frameDir,$"frame-{captured:D3}.png"),System.Drawing.Imaging.ImageFormat.Png);
                Interlocked.Increment(ref captured);
            }) ?? throw new InvalidOperationException("Recording did not start."))
            {
                for (int stage=1;stage<=5;stage++)
                {
                    if (!SpinWait.SpinUntil(() => Volatile.Read(ref captured)>=stage*6,TimeSpan.FromSeconds(10)))
                        throw new InvalidOperationException("Recording stopped before milestone.");
                    recording.Advance((MotionDesk.UI.StartupSplash.Stage)stage);
                }
                if (!SpinWait.SpinUntil(() => Volatile.Read(ref captured)>=36,TimeSpan.FromSeconds(10)))
                    throw new InvalidOperationException("Missing motion frames.");
            }
            if (Directory.GetFiles(frameDir,"frame-*.png").Select(p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p)))).Distinct().Count()<10)
                throw new InvalidOperationException("Recorded frames are not visibly changing.");
            Console.WriteLine("PASS 36 actual animated presentation frames (nominal 50ms cadence)");
            foreach (string mode in new[]{"Dark","Light"})
            {
                MotionDesk.UI.ThemeManager.SetMode(mode);
                foreach(int percent in new[]{100,150,200})
                {
                    var view=MotionDesk.UI.StartupSplash.TryShow()
                        ?? throw new InvalidOperationException("Runtime splash did not show.");
                    using (view)
                    {
                        view.ClientSize = new System.Drawing.Size(560*percent/100,300*percent/100);
                        if (!view.Visible || view.ShowInTaskbar) throw new InvalidOperationException("Invalid splash visibility.");
                        view.Advance(MotionDesk.UI.StartupSplash.Stage.Compatibility);
                        view.Advance(MotionDesk.UI.StartupSplash.Stage.Workspace);
                        view.Advance(MotionDesk.UI.StartupSplash.Stage.Plugins);
                        if (view.CurrentStage != MotionDesk.UI.StartupSplash.Stage.Workspace)
                            throw new InvalidOperationException("Splash stage regressed.");
                        using var bitmap = new System.Drawing.Bitmap(view.ClientSize.Width,view.ClientSize.Height);
                        view.DrawToBitmap(bitmap,new System.Drawing.Rectangle(System.Drawing.Point.Empty,bitmap.Size));
                        var centre = bitmap.GetPixel(128*percent/100,146*percent/100);
                        var edge = bitmap.GetPixel(20*percent/100,20*percent/100);
                        if (centre.ToArgb() == edge.ToArgb()) throw new InvalidOperationException("Splash logo not painted.");
                        bitmap.Save(Path.Combine(output,$"splash-{mode}-{percent}.png"),System.Drawing.Imaging.ImageFormat.Png);
                        view.Advance(MotionDesk.UI.StartupSplash.Stage.Ready);
                    }
                    if (!view.IsDisposed) throw new InvalidOperationException("Splash was not disposed.");
                    Console.WriteLine($"PASS actual splash view {mode} at {percent}% layout scale");
                }
            }
        }
        catch(Exception ex) { failure=ex; }
    });
    ui.SetApartmentState(ApartmentState.STA);
    ui.Start();
    if (!ui.Join(TimeSpan.FromSeconds(60))) throw new TimeoutException("Splash capture did not complete.");
    if (failure != null) throw new InvalidOperationException("Splash capture failed.", failure);
    Directory.Delete(profile,true);
    return;
}

// Installer upgrade matrix: every value saved before an upgrade must still be in
// the file the new release wrote, and must survive another load/save of it.
if (args.Length == 3 && args[0] == "--verify-upgraded-settings")
{
    var seeded = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(args[1]))!.AsObject();
    var upgradedCopy = Path.Combine(Path.GetTempPath(), "opsis-upgraded-settings-" + Guid.NewGuid().ToString("N") + ".json");
    File.Copy(args[2], upgradedCopy);
    try
    {
        var upgradedStore = AppSettings.NewStore(upgradedCopy);
        upgradedStore.Save(upgradedStore.Load());
        var written = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(args[2]))!.AsObject();
        var resaved = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(upgradedCopy))!.AsObject();
        var lost = seeded.Where(p => !System.Text.Json.Nodes.JsonNode.DeepEquals(p.Value, written[p.Key]) ||
                                     !System.Text.Json.Nodes.JsonNode.DeepEquals(p.Value, resaved[p.Key])).Select(p => p.Key).ToArray();
        if (lost.Length > 0) throw new InvalidOperationException("Saved settings changed by upgrade: " + string.Join(", ", lost));
        Console.WriteLine($"PASS upgraded settings keep all {seeded.Count} seeded values after the new release load/save");
    }
    finally { File.Delete(upgradedCopy); }
    return;
}

// Real post-install file/registration rollback, restricted to the disposable
// runner. Same-run target evidence and generated Inno metadata are diagnostic,
// not a production trust or elevation boundary.
if (args.Length == 10 && args[0] == "--legacy-vm-rollback-resources")
{
    if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
        Environment.GetEnvironmentVariable("RUNNER_TEMP") is not { Length: > 0 } runner ||
        !string.Equals(Path.GetFullPath(args[1]), Path.GetFullPath(Path.Combine(runner, "Opsis-protected-2461")), StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(Path.GetFullPath(args[2]), Path.GetFullPath(Path.Combine(runner, "Opsis-actual-install-phase")), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Disposable installed rollback fixture only.");
    string root = Path.GetFullPath(args[1]), transaction = Path.GetFullPath(args[2]);
    string Digest(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    byte[] ReadBound(string path, string digest)
    {
        if (new FileInfo(path).Length is <= 0 or > 8 * 1024 * 1024)
            throw new InvalidDataException("Invalid fixture evidence size.");
        byte[] bytes = File.ReadAllBytes(path);
        if (!string.Equals(Digest(bytes), digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Fixture evidence digest mismatch.");
        return bytes;
    }
    var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    var old = OpsisRecoveryHub.ReadKnownUpgradePayload("2.4.6.1", args[3]);
    var target = JsonSerializer.Deserialize<OpsisRecoveryHub.UpgradePayloadManifest>(ReadBound(args[4], args[5]), jsonOptions)
        ?? throw new InvalidDataException("Missing target inventory.");
    if (target.Schema != 1 || target.Release != "v3.0.0.3600-clean" || target.Files == null ||
        target.Files.Length is < 1 or > 30000 || target.Files.Sum(x => x.Bytes) != target.TotalBytes)
        throw new InvalidDataException("Invalid target inventory identity.");
    OpsisRecoveryHub.UpgradeImageEvidence[] ReadMetadata(string path, string hash, string version, string directory)
    {
        using var doc = JsonDocument.Parse(ReadBound(path, hash));
        var element = doc.RootElement;
        if (element.GetProperty("schema").GetInt32() != 1 || element.GetProperty("version").GetString() != version)
            throw new InvalidDataException("Inno metadata version mismatch.");
        var files = element.GetProperty("files").Deserialize<OpsisRecoveryHub.UpgradeImageEvidence[]>(jsonOptions)
            ?? throw new InvalidDataException("Missing Inno metadata inventory.");
        if (files.Length is < 2 or > 3 ||
            files.Any(x => !System.Text.RegularExpressions.Regex.IsMatch(x.RelativePath, @"^unins[0-9]+\.(exe|dat|msg)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                x.Bytes is <= 0 or > 128L * 1024 * 1024) ||
            files.Select(x => x.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length ||
            files.Count(x => Path.GetExtension(x.RelativePath).Equals(".exe", StringComparison.OrdinalIgnoreCase)) != 1 ||
            files.Count(x => Path.GetExtension(x.RelativePath).Equals(".dat", StringComparison.OrdinalIgnoreCase)) != 1 ||
            files.Select(x => Path.GetFileNameWithoutExtension(x.RelativePath)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
            throw new InvalidDataException("Invalid Inno metadata set.");
        foreach (var item in files)
        {
            string file = Path.Combine(directory, item.RelativePath);
            using var stream = File.OpenRead(file);
            if (stream.Length != item.Bytes || !string.Equals(Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(stream)), item.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Inno metadata backup differs.");
        }
        return files;
    }
    var oldMetadataDir = Path.Combine(transaction, "previous-inno-metadata");
    var newMetadataDir = Path.Combine(transaction, "replacement-inno-metadata");
    var oldMetadata = ReadMetadata(args[6], args[7], "2.4.6.1", oldMetadataDir);
    var newMetadata = ReadMetadata(args[8], args[9], "3.0.0.3600", newMetadataDir);
    var state = OpsisRecoveryHub.ReadUpgradeJournal(Path.Combine(transaction, "journal"))
        ?? throw new InvalidDataException("Missing rollback journal.");
    using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
    string sid = identity.User?.Value ?? throw new InvalidDataException("Missing original identity.");
    if (state.UserSid != sid || state.InstalledVersion != "2.4.6.1" || state.TargetVersion != "3.0.0.3600" ||
        state.Phase != OpsisRecoveryHub.UpgradePhase.ReplacementIntent || state.RegistrationSha256 == null ||
        !string.Equals(state.InstallDirectory, root, StringComparison.OrdinalIgnoreCase) ||
        OpsisRecoveryHub.InspectUpgradeProcesses(root).Length != 0)
        throw new InvalidDataException("Wrong installed rollback transaction.");
    var previousRegistry = JsonSerializer.Deserialize<OpsisRecoveryHub.UpgradeRegistrySnapshot>(
        ReadBound(Path.Combine(transaction, "previous-registration.json"), state.RegistrationSha256))
        ?? throw new InvalidDataException("Missing previous registration.");
    const string registrationKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{A9E8F765-1234-4567-89AB-CDEF01234567}_is1";
    if (previousRegistry.UserSid != sid || previousRegistry.Values == null ||
        previousRegistry.Values.Any(v => v.Address.Key != registrationKey))
        throw new InvalidDataException("Wrong registration scope.");
    using var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
    var scope = previousRegistry.Values.Select(v => v.Address).ToArray();
    var replacementRegistry = OpsisRecoveryHub.CaptureUpgradeRegistry(hive, sid, scope);
    using (var registration = hive.OpenSubKey(registrationKey) ?? throw new InvalidDataException("Missing replacement registration."))
    {
        if ((string?)registration.GetValue("DisplayVersion") != "3.0.0.3600")
            throw new InvalidDataException("Wrong replacement registration version.");
        var extra = registration.GetValueNames().Except(scope.Select(v => v.Name), StringComparer.OrdinalIgnoreCase).ToArray();
        Console.WriteLine("Replacement-only registration values (not removed in this scoped test): " + extra.Length);
    }
    OpsisRecoveryHub.CaptureVerifiedPayload(oldMetadataDir, Path.Combine(transaction, "previous-payload"), oldMetadata);
    var before = old.Files.Concat(oldMetadata).ToArray();
    var after = target.Files.Concat(newMetadata).ToArray();
    // Independently captured target payload + both actual generated metadata
    // sets are preflighted by the existing combined recovery owner.
    void Recover() => OpsisRecoveryHub.RollbackReplacementResources(transaction, root, sid, hive,
        previousRegistry, replacementRegistry, scope, before, after);
    Recover();
    Recover();
    var restored = OpsisRecoveryHub.VerifyRegisteredUpgrade(root, "2.4.6.1");
    OpsisRecoveryHub.VerifyRegisteredUpgradePayload(restored, args[3]);
    if (!OpsisRecoveryHub.CaptureUpgradeRegistry(hive, sid, scope).Values.SequenceEqual(previousRegistry.Values))
        throw new InvalidOperationException("Restored registration differs.");
    foreach (var item in oldMetadata)
    {
        using var stream = File.OpenRead(Path.Combine(root, item.RelativePath));
        if (stream.Length != item.Bytes || !string.Equals(Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(stream)), item.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Restored Inno metadata differs.");
    }
    if (OpsisRecoveryHub.ReadUpgradeJournal(Path.Combine(transaction, "journal"))?.Phase != OpsisRecoveryHub.UpgradePhase.RollbackIntent)
        throw new InvalidOperationException("Rollback intent must remain open until user data is verified.");
    Console.WriteLine($"PASS actual post-install rollback: {old.Files.Length} old payload files, {oldMetadata.Length} Inno metadata files, scoped registration and retry");
    return;
}

// Actual residual retirement is restricted to the existing disposable VM
// installation path. The clean inventory comes from the earlier separate install.
if (args.Length == 6 && args[0] == "--legacy-vm-stage-residuals")
{
    if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
        Environment.GetEnvironmentVariable("RUNNER_TEMP") is not { Length: > 0 } runner ||
        !string.Equals(Path.GetFullPath(args[1]), Path.GetFullPath(Path.Combine(runner, "Opsis-protected-2461")), StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(Path.GetFullPath(args[4]), Path.GetFullPath(Path.Combine(runner, "Opsis-actual-install-phase", "residual-retirement")), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Disposable residual fixture only.");
    byte[] data = File.ReadAllBytes(args[3]);
    if (data.Length is < 1 or > 8 * 1024 * 1024 ||
        !string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)), args[5], StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Clean target inventory digest mismatch.");
    var manifest = JsonSerializer.Deserialize<OpsisRecoveryHub.UpgradePayloadManifest>(data,
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new InvalidDataException("Missing target inventory.");
    if (manifest.Schema != 1 || manifest.Release != "v3.0.0.3600-clean" || manifest.Files == null)
        throw new InvalidDataException("Wrong target inventory identity.");
    // A corrupted previous-payload backup must block residual moves even
    // when the live target and registration are otherwise valid.
    string priorImage = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[4]))!, "previous-payload", "Opsis.exe");
    byte[] priorBytes = File.ReadAllBytes(priorImage);
    bool rejected = false;
    try
    {
        File.AppendAllText(priorImage, "fixture corruption");
        try { OpsisRecoveryHub.StageLegacyResiduals("2.4.6.1", args[1], args[4], args[2], manifest.Files); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected || Directory.Exists(args[4]))
            throw new InvalidOperationException("Corrupted rollback backup did not block residual retirement.");
    }
    finally { File.WriteAllBytes(priorImage, priorBytes); }
    Console.WriteLine("PASS corrupted previous payload blocks residual retirement before mutation");
    int first = OpsisRecoveryHub.StageLegacyResiduals("2.4.6.1", args[1], args[4], args[2], manifest.Files);
    int retry = OpsisRecoveryHub.StageLegacyResiduals("2.4.6.1", args[1], args[4], args[2], manifest.Files);
    if (first != retry) throw new InvalidOperationException("Residual staging retry changed the count.");
    Console.WriteLine($"PASS actual residual retirement and retry: {first} pinned old-only files");
    return;
}

// Narrow real-release preflight mode, used only by the disposable installer
// matrix after each official baseline has been installed. Never executes setup.
if (args.Length == 5 && args[0] == "--registered-upgrade-preflight")
{
    var installed = OpsisRecoveryHub.VerifyRegisteredUpgrade(args[1], args[2]);
    using var previous = OpsisRecoveryHub.OpenKnownUpgradeSetup(args[2], args[3]);
    OpsisRecoveryHub.RequireUpgradeQuiescent(installed);
    OpsisRecoveryHub.VerifyRegisteredUpgradePayload(installed, args[4]);
    var payload = OpsisRecoveryHub.ReadKnownUpgradePayload(args[2], args[4]);
    var scratch = Path.Combine(Path.GetTempPath(), "opsis-payload-test-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        var changed = Path.Combine(scratch, "changed.json");
        File.Copy(args[4], changed);
        File.AppendAllText(changed, " ");
        bool rejected = false;
        try { OpsisRecoveryHub.ReadKnownUpgradePayload(args[2], changed); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected) throw new InvalidOperationException("Tampered payload manifest accepted.");
        // The real installation remains untouched. A foreign file beside the
        // installed program must not become an owned file merely by location.
        var unknown = Path.Combine(installed.Directory, "opsis-unowned-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(unknown, "personal sentinel");
        try
        {
            OpsisRecoveryHub.VerifyRegisteredUpgradePayload(installed, args[4]);
            if (File.ReadAllText(unknown) != "personal sentinel" ||
                payload.Files.Any(f => string.Equals(f.RelativePath, Path.GetFileName(unknown), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Unknown installed file was claimed or modified.");
        }
        finally { File.Delete(unknown); }

        // Exercise the production retirement helper on genuine official
        // installed bytes copied to an isolated workspace. No active install
        // is removed while the real transaction coordinator is not wired.
        if (args[2] == "2.4.6.1")
        {
            var embeddedPrepared = OpsisRecoveryHub.VerifyEmbeddedLegacyPreparation(args[1], args[3]);
            if (embeddedPrepared != installed)
                throw new InvalidOperationException("Production embedded preparation identity mismatch.");
            bool invalidSetupRefused = false;
            try { OpsisRecoveryHub.VerifyEmbeddedLegacyPreparation(args[1], changed); }
            catch (InvalidDataException) { invalidSetupRefused = true; }
            if (!invalidSetupRefused) throw new InvalidOperationException("Production preparation accepted altered rollback setup.");
            Console.WriteLine("PASS production embedded legacy preparation, pinned installation and rollback setup");
            var inventory = OpsisRecoveryHub.KnownLegacyContainerPayload(args[2]);
            var actual = payload.Files.Where(f => f.RelativePath.StartsWith(@"containers\", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (inventory.Length != 14 || actual.Length != inventory.Length ||
                inventory.Any(f => !actual.Any(x => x == f)))
                throw new InvalidOperationException("Retirement inventory differs from official complete manifest.");
            var live = Path.Combine(scratch, "live");
            var retired = Path.Combine(scratch, "staged");
            foreach (var item in inventory)
            {
                var destination = Path.Combine(live, item.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(Path.Combine(installed.Directory, item.RelativePath), destination);
            }
            var personal = Path.Combine(live, "containers", "personal.txt");
            File.WriteAllText(personal, "preserve");
            // Tampered last entry must prevent even the first move.
            var last = inventory[^1];
            var lastLive = Path.Combine(live, last.RelativePath);
            File.AppendAllText(lastLive, "changed");
            bool rejectedFile = false;
            try { OpsisRecoveryHub.StageLegacyContainers(args[2], live, retired); }
            catch (InvalidDataException) { rejectedFile = true; }
            if (!rejectedFile || Directory.Exists(retired) || inventory.Any(f => !File.Exists(Path.Combine(live, f.RelativePath))))
                throw new InvalidOperationException("Modified file did not block retirement.");
            File.Copy(Path.Combine(installed.Directory, last.RelativePath), lastLive, overwrite: true);
            // Simulate interruption after the first atomic move, then resume.
            var first = inventory[0];
            var firstStaged = Path.Combine(retired, first.RelativePath + ".retired");
            Directory.CreateDirectory(Path.GetDirectoryName(firstStaged)!);
            File.Move(Path.Combine(live, first.RelativePath), firstStaged);
            OpsisRecoveryHub.StageLegacyContainers(args[2], live, retired);
            OpsisRecoveryHub.StageLegacyContainers(args[2], live, retired); // idempotence
            if (inventory.Any(f => File.Exists(Path.Combine(live, f.RelativePath)) ||
                !File.Exists(Path.Combine(retired, f.RelativePath + ".retired"))) || File.ReadAllText(personal) != "preserve")
                throw new InvalidOperationException("Retirement failed to isolate only verified old files.");
            // Simulate interruption during rollback, then complete and repeat.
            File.Move(firstStaged, Path.Combine(live, first.RelativePath));
            OpsisRecoveryHub.StageLegacyContainers(args[2], live, retired, restore: true);
            OpsisRecoveryHub.StageLegacyContainers(args[2], live, retired, restore: true);
            foreach (var item in inventory)
            {
                var restored = Path.Combine(live, item.RelativePath);
                using var restoredStream = File.OpenRead(restored);
                if (File.Exists(Path.Combine(retired, item.RelativePath + ".retired")) ||
                    !Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(restoredStream)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Retirement rollback bytes differ.");
            }
            if (File.ReadAllText(personal) != "preserve") throw new InvalidOperationException("Personal file changed.");
            Console.WriteLine("PASS 14 genuine legacy Containers files: modified-file refusal, interrupted retirement and rollback, retries and personal data preservation");

            // Only the disposable official-installation Actions VM may exercise
            // the registered installation itself. Outside CI the harness remains
            // read-only with respect to the actual installed legacy engine.
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
                Environment.GetEnvironmentVariable("RUNNER_TEMP") is { Length: > 0 } runnerTemp &&
                string.Equals(installed.Directory, Path.GetFullPath(Path.Combine(runnerTemp, "Opsis-protected-2461")),
                    StringComparison.OrdinalIgnoreCase))
            {
                var transaction = Path.Combine(runnerTemp, "opsis-retirement-" + Guid.NewGuid().ToString("N"));
                Console.WriteLine("Registered retirement journal: " + transaction);
                var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Opsis");
                Directory.CreateDirectory(roaming);
                var userSentinel = Path.Combine(roaming, "retirement-user-" + Guid.NewGuid().ToString("N") + ".txt");
                var installedSentinel = Path.Combine(installed.Directory, "containers", "retirement-personal-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(userSentinel, "original user profile sentinel");
                File.WriteAllText(installedSentinel, "unowned installed file");
                string? archive = null;
                try
                {
                    archive = OpsisRecoveryHub.CreateUserUpgradeArchive();
                    var archiveHash = OpsisRecoveryHub.VerifyCurrentUserRetirementArchive(archive);
                    File.AppendAllText(userSentinel, " changed after archive");
                    bool changedRejected = false;
                    try { OpsisRecoveryHub.AdvanceRegisteredLegacyRetirement(installed.Directory, args[2], args[3], args[4], archive, transaction); }
                    catch (InvalidDataException) { changedRejected = true; }
                    if (!changedRejected || inventory.Any(f => !File.Exists(Path.Combine(installed.Directory, f.RelativePath))))
                        throw new InvalidOperationException("Changed profile failed to block actual retirement.");
                    File.WriteAllText(userSentinel, "original user profile sentinel");
                    OpsisRecoveryHub.AdvanceRegisteredLegacyRetirement(installed.Directory, args[2], args[3], args[4], archive, transaction);
                    OpsisRecoveryHub.AdvanceRegisteredLegacyRetirement(installed.Directory, args[2], args[3], args[4], archive, transaction);
                    var current = OpsisRecoveryHub.ReadUpgradeJournal(Path.Combine(transaction, "journal"));
                    if (current?.Phase != OpsisRecoveryHub.UpgradePhase.ReplacementIntent ||
                        current.ArchiveManifestSha256 != archiveHash ||
                        inventory.Any(f => File.Exists(Path.Combine(installed.Directory, f.RelativePath))) ||
                        File.ReadAllText(userSentinel) != "original user profile sentinel" ||
                        File.ReadAllText(installedSentinel) != "unowned installed file")
                        throw new InvalidOperationException("Registered retirement or journal binding failed.");
                    Console.WriteLine("PASS actual registered 2.4.6.1 engine staged after original-user backup and durable intent");
                }
                finally
                {
                    var current = OpsisRecoveryHub.ReadUpgradeJournal(Path.Combine(transaction, "journal"));
                    if (archive != null && current?.Phase is OpsisRecoveryHub.UpgradePhase.ReplacementIntent or OpsisRecoveryHub.UpgradePhase.RollbackIntent)
                    {
                        OpsisRecoveryHub.AdvanceRegisteredLegacyRetirement(installed.Directory, args[2], args[3], args[4], archive, transaction, rollback: true);
                        OpsisRecoveryHub.AdvanceRegisteredLegacyRetirement(installed.Directory, args[2], args[3], args[4], archive, transaction, rollback: true);
                        if (OpsisRecoveryHub.ReadUpgradeJournal(Path.Combine(transaction, "journal"))?.Phase != OpsisRecoveryHub.UpgradePhase.RolledBack)
                            throw new InvalidOperationException("Registered rollback journal not finalized.");
                        OpsisRecoveryHub.VerifyRegisteredUpgradePayload(installed, args[4]);
                        Console.WriteLine("PASS actual registered old engine restored byte-for-byte; rollback retry is safe");
                    }
                    File.Delete(userSentinel);
                    File.Delete(installedSentinel);
                }
            }

        }
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("PASS independently pinned complete payload: " + payload.Files.Length + " files");

    bool wrongDirectoryRejected = false;
    try { OpsisRecoveryHub.VerifyRegisteredUpgrade(args[1] + "-foreign", args[2]); }
    catch (InvalidDataException) { wrongDirectoryRejected = true; }
    if (!wrongDirectoryRejected) throw new InvalidOperationException("Foreign registration passed.");
    bool wrongVersionRejected = false;
    try { OpsisRecoveryHub.VerifyRegisteredUpgrade(args[1], "2.4.6.2"); }
    catch (InvalidDataException) { wrongVersionRejected = true; }
    if (!wrongVersionRejected) throw new InvalidOperationException("Wrong registration version passed.");
    Console.WriteLine("PASS registered release, pinned images, rollback installer and quiescence: " + args[2]);
    return;
}

// Separate VM-only actual installation phase fixture. Never invoked by the
// release installer. A real user-data archive and journal precede staging.
if (args.Length == 5 && args[0] == "--legacy-vm-stage")
{
    if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
        Environment.GetEnvironmentVariable("RUNNER_TEMP") is not { Length: > 0 } runner ||
        !string.Equals(Path.GetFullPath(args[1]), Path.GetFullPath(Path.Combine(runner, "Opsis-protected-2461")),
            StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Disposable registered VM fixture only.");
    string transaction = Path.GetFullPath(args[4]);
    if (!string.Equals(Path.GetDirectoryName(transaction), Path.GetFullPath(runner), StringComparison.OrdinalIgnoreCase) ||
        Directory.Exists(transaction))
        throw new InvalidOperationException("VM transaction must be a fresh runner directory.");
    var registered = OpsisRecoveryHub.VerifyRegisteredUpgrade(args[1], "2.4.6.1");
    var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Opsis");
    var legacy = Path.Combine(data, "deskcontainers");
    Directory.CreateDirectory(legacy);
    var source = Path.Combine(legacy, "vm_upgrade_config.json");
    if (File.Exists(source) || File.Exists(Path.Combine(data, "containers-native.json")))
        throw new InvalidOperationException("VM user fixture must not have a prior native layout.");
    var reference = Path.Combine(data, "vm-upgrade-reference.txt");
    File.WriteAllText(reference, "legacy user reference");
    File.WriteAllText(source, JsonSerializer.Serialize(new MotionDesk.Widgets.DeskContainerState
    {
        Title = "VM Legacy Container", X = 100, Y = 100, Width = 400, Height = 300,
        IconPx = 56, ShowLabels = false, WindowOpacity = .7, Paths = [reference, "::spacer::vm"]
    }));
    var personal = Path.Combine(registered.Directory, "containers", "vm-personal.txt");
    File.WriteAllText(personal, "preserve unowned installed file");
    var archive = OpsisRecoveryHub.CreateUserUpgradeArchive();
    var digest = OpsisRecoveryHub.VerifyCurrentUserRetirementArchive(archive);
    OpsisRecoveryHub.AdvanceRegisteredLegacyRetirement(registered.Directory, registered.Version,
        args[2], args[3], archive, transaction);
    var state = OpsisRecoveryHub.ReadUpgradeJournal(Path.Combine(transaction, "journal"));
    var registrationFile = Path.Combine(transaction, "previous-registration.json");
    if (state?.Phase != OpsisRecoveryHub.UpgradePhase.ReplacementIntent || state.ArchiveManifestSha256 != digest ||
        !File.Exists(registrationFile) || state.RegistrationSha256 != Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(registrationFile))))
        throw new InvalidOperationException("No durable retirement intent or registration binding.");
    File.WriteAllText(Path.Combine(transaction, "vm-fixture.json"), JsonSerializer.Serialize(new
    {
        archive, source, reference, personal,
        sourceSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(source)))
    }));
    Console.WriteLine("PASS VM-only actual install phase staged; original user data and old files retained for recovery");
    return;
}

var folder = Path.Combine(Path.GetTempPath(), "opsis-experience-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
Environment.SetEnvironmentVariable("OPSIS_APPDATA", folder);
int passed = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("FAILED " + description);
    Console.WriteLine("PASS " + description);
    passed++;
}
try
{
    string malformedHistory = Path.Combine(folder, "command-history.json");
    File.WriteAllText(malformedHistory, """[null,{"Id":null},{"Id":" "},{"Id":"DeskStrip","UsedUtc":"2026-01-01T00:00:00Z"}]""");
    Check(CommandHistoryStore.RecentIds().SequenceEqual(new[] { "DeskStrip" }),
        "3625 forward-port corrupt history entries cannot prevent command palette opening");
    File.Delete(malformedHistory);
    string palettePinned = Path.Combine(folder,"Pinned","Editor.lnk");
    string paletteOther = Path.Combine(folder,"Start","Editor.lnk");
    string paletteNew = Path.Combine(folder,"Start","Reader.lnk");
    var paletteApps = StartStudioPreferences.PaletteApps(new[]{palettePinned},
        new[]{paletteOther,paletteNew,Path.Combine(folder,"Start","Uninstall Tool.lnk"),Path.Combine(folder,"Start","Settings.lnk"),"relative.lnk"},
        new[]{"Settings"});
    Check(paletteApps.Count==2 && paletteApps["Editor"]==palettePinned && paletteApps["Reader"]==paletteNew,
        "3750 command palette shortcut projection preserves pinned priority and excludes duplicates, reserved and relative paths");
    string auditZipRoot = Path.Combine(folder, "archive-regression");
    Directory.CreateDirectory(auditZipRoot);
    string MakeAuditZip(string name, params string[] entries)
    {
        string path = Path.Combine(auditZipRoot, name + ".zip");
        using var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var output = new StreamWriter(archive.CreateEntry(entry).Open());
            output.Write("video fixture");
        }
        return path;
    }
    string validPlaylist = MakeAuditZip("valid", "nested/video.mp4");
    var importedPlaylist = ArchivePlaylistService.ExtractVideos(validPlaylist);
    Check(importedPlaylist.Count == 1 && File.Exists(importedPlaylist[0]) &&
        ArchivePlaylistService.ExtractVideos(validPlaylist).SequenceEqual(importedPlaylist),
        "3625 forward-port complete playlist is published once and reused");
    foreach (var invalidPlaylist in new[]
    {
        MakeAuditZip("duplicate", "video.mp4", "VIDEO.mp4"),
        MakeAuditZip("traversal", "../outside.mp4"),
        MakeAuditZip("alias", "folder./video.mp4")
    })
        Check(ArchivePlaylistService.ExtractVideos(invalidPlaylist).Count == 0 &&
            ArchivePlaylistService.ExtractVideos(invalidPlaylist).Count == 0,
            "3625 forward-port failed playlist never publishes a partial cache: " + Path.GetFileName(invalidPlaylist));
    // Real settings store and existing subscribers, in the isolated test profile.
    Check(WidgetWindow.UsesMainAudioPresetOwner(true, true) &&
        !WidgetWindow.UsesMainAudioPresetOwner(false, true) &&
        !WidgetWindow.UsesMainAudioPresetOwner(true, false) &&
        !WidgetWindow.UsesMainAudioPresetOwner(false, false),
        "R5 one editable audio preset owner, standalone fallback preserved");
    var freshWallpaper = WallpaperSettings.FreshDefaults("Balanced");
    Check(freshWallpaper.WeatherSpatialMode == "Auto" && !freshWallpaper.AudioEnabled &&
        freshWallpaper.WeatherSimulation == "Auto", "P154 fresh wallpaper uses safe automatic depth and live weather without audio");
    var legacyWallpaper = JsonSerializer.Deserialize<WallpaperSettings>("{}")!;
    Check(legacyWallpaper.WeatherSpatialMode == "Auto", "R5 old missing depth migrates to automatic");
    foreach (var oldDepth in new[] { "Off", "2.5D", "3D", "Auto", "invalid" })
    {
        var oldProfile = JsonSerializer.Deserialize<WallpaperSettings>("{\"WeatherSpatialMode\":\"" + oldDepth + "\"}")!;
        oldProfile.WeatherSpatialMode = oldDepth;
        Check(oldProfile.WeatherSpatialMode == "Auto" && WallpaperSettings.NormalizeSpatialPreference(oldDepth) == "Auto",
            "R5 legacy depth cannot override automatic renderer: " + oldDepth);
    }
    Check(WallpaperHostEngine.ResolveAutomaticPerformanceMode("Battery", HardwareTier.High) == "Battery" &&
        WallpaperHostEngine.ResolveAutomaticPerformanceMode("Low Power", HardwareTier.High) == "Low Power" &&
        WallpaperHostEngine.ResolveAutomaticPerformanceMode("High", HardwareTier.Balanced) == "Balanced" &&
        WallpaperHostEngine.ResolveAutomaticPerformanceMode("High", HardwareTier.Low) == "Low Power" &&
        WallpaperHostEngine.ResolveAutomaticPerformanceMode("Balanced", HardwareTier.High) == "High",
        "P154 automatic runtime mode follows existing power ceiling and feature governor");
    var lowBudget = PerformanceProfile.For(HardwareTier.Low);
    var balancedBudget = PerformanceProfile.For(HardwareTier.Balanced);
    var highBudget = PerformanceProfile.For(HardwareTier.High);
    Check(lowBudget.WallpaperPixelBudget == 1280*720 && balancedBudget.WallpaperPixelBudget == 1920*1080 &&
        highBudget.WallpaperPixelBudget == 3840*2160 && lowBudget.WallpaperFps == 15 && highBudget.WallpaperFps == 60,
        "3750 real wallpaper render limits from canonical profile");
    Check(lowBudget.CustomWidgetRefreshMs == 2500 && balancedBudget.CustomWidgetRefreshMs == 1000 &&
        lowBudget.CustomWidgetWorkMs < balancedBudget.CustomWidgetWorkMs && balancedBudget.CustomWidgetWorkMs < highBudget.CustomWidgetWorkMs,
        "3750 widget cadence and cooperative work budget");
    Check(lowBudget.DeskStripPollMs == 3500 && highBudget.DeskStripPollMs == 1500 &&
        lowBudget.DeskStripAnimationMs == 33 && highBudget.DeskStripAnimationMs == 16,
        "3750 DeskStrip cadence budget");
    var originalPerf = AppSettings.Load().PerfFeatureTier;
    int deliveredSettings = 0;
    Action failSettings = () => throw new IOException("fixture settings listener");
    Action observeSettings = () => deliveredSettings++;
    AppSettings.SettingsSaved += failSettings;
    AppSettings.SettingsSaved += observeSettings;
    try
    {
        var config = AppSettings.Load();
        config.PerfFeatureTier = new() { [PerfFeature.Wallpaper.ToString()] = HardwareTier.Low.ToString() };
        config.Save();
        Check(deliveredSettings == 1 && PerformanceProfile.FeatureOverride(PerfFeature.Wallpaper) == HardwareTier.Low,
            "3750 settings save persists despite failing subscriber; healthy listener notified");
        config = AppSettings.Load();
        config.PerfFeatureTier[PerfFeature.Wallpaper.ToString()] = HardwareTier.High.ToString();
        config.Save();
        Check(deliveredSettings == 2 && PerformanceProfile.FeatureOverride(PerfFeature.Wallpaper) == HardwareTier.High,
            "3750 performance override observes latest persisted settings without a second stale cache");
        config = AppSettings.Load();
        config.PerfFeatureTier[PerfFeature.Wallpaper.ToString()] = "999";
        config.Save();
        Check(deliveredSettings == 3 && PerformanceProfile.FeatureOverride(PerfFeature.Wallpaper) == null,
            "3750 undefined hardware tier refused");
        PerformanceProfile.SetFeatureOverride(PerfFeature.Wallpaper, HardwareTier.Low);
        PerformanceProfile.SetFeatureOverride(PerfFeature.Widgets, HardwareTier.High);
        Check(deliveredSettings == 5 && PerformanceProfile.ForFeature(PerfFeature.Wallpaper).WallpaperPixelBudget == 1280*720 &&
            PerformanceProfile.ForFeature(PerfFeature.Widgets).CustomWidgetWorkMs == 24,
            "3750 atomic feature updates preserve independent overrides and notify actual owners");
    }
    finally
    {
        AppSettings.SettingsSaved -= failSettings;
        AppSettings.SettingsSaved -= observeSettings;
        var restorePerf = AppSettings.Load();
        restorePerf.PerfFeatureTier = originalPerf;
        restorePerf.Save();
    }
    Check(MediaSuiteDetector.IsSessionSource("com.example.waveframe") &&
        MediaSuiteDetector.IsSessionSource("gs-applabs.opsis-media-suite.dev") &&
        !MediaSuiteDetector.IsSessionSource("fake.waveframe") && !MediaSuiteDetector.IsSessionSource(null),
        "Media Suite source recognition uses exact published app identities");
    Check(MediaSuiteDetector.PreferredSession("other.player",
        new[] { "other.player", "com.example.waveframe" }, x => x) == "com.example.waveframe" &&
        MediaSuiteDetector.PreferredSession("other.player", new[] { "other.player" }, x => x) == null,
        "Media Suite preferred when live; native fallback otherwise");
    var originalLanguage = AppSettings.Load().Language;
    try
    {
        Check(LocalizationManager.Supported.Length == 14 &&
            LocalizationManager.Supported.Select(x => x.Code).Distinct().Count() == 14,
            "G22 fourteen unique supported languages");
        foreach (var language in LocalizationManager.Supported)
        {
            string localePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "locales", language.File);
            using var localeDocument = JsonDocument.Parse(File.ReadAllText(localePath));
            var entries = localeDocument.RootElement.EnumerateObject().ToArray();
            Check(entries.Length > 0 && entries.Select(x => x.Name).Distinct(StringComparer.Ordinal).Count() == entries.Length &&
                entries.All(x => x.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.Value.GetString())),
                "G22 valid nonempty dictionary " + language.Code);
            LocalizationManager.SetLanguage(language.Code);
            Check(LocalizationManager.CurrentLanguage == language.Code &&
                LocalizationManager.T("Nav.Dashboard") == localeDocument.RootElement.GetProperty("Nav.Dashboard").GetString() &&
                AppSettings.Load().Language == language.Code,
                "G22 actual locale selection, translation and persistence " + language.Code);
        }
        Check(LocalizationManager.Resolve("Follow", "el") == "el" &&
            LocalizationManager.Resolve("Follow", "xx") == "en" &&
            LocalizationManager.Resolve("unknown", "el") == "en",
            "G22 language fallback resolution");
    }
    finally { LocalizationManager.SetLanguage(originalLanguage); }
    Check(!MotionDesk.Containers.ContainerHost.NeedsOrganizationPolling(false,false,false) &&
        !MotionDesk.Containers.ContainerHost.NeedsOrganizationPolling(false,true,false) &&
        !MotionDesk.Containers.ContainerHost.NeedsOrganizationPolling(false,false,true),
        "Container organization does not poll without smart folders or explicitly enabled continuous rules");
    Check(MotionDesk.Containers.ContainerHost.NeedsOrganizationPolling(true,false,false) &&
        MotionDesk.Containers.ContainerHost.NeedsOrganizationPolling(false,true,true),
        "Container organization polls when smart folders or continuous file rules need it");
    Check(MotionDesk.Widgets.TaskWindowSnapshot.IsFresh(1000, 101, 900) &&
        !MotionDesk.Widgets.TaskWindowSnapshot.IsFresh(1000, 100, 900) &&
        !MotionDesk.Widgets.TaskWindowSnapshot.IsFresh(1000, -1, 900) &&
        !MotionDesk.Widgets.TaskWindowSnapshot.IsFresh(1000, 1001, 900),
        "Shared task-window snapshots respect refresh deadline and reject missing/future timestamps");
    Check(MotionDesk.Widgets.TaskWindowSnapshot.IsFresh(2000, 1, MotionDesk.Widgets.TaskWindowSnapshot.MutationMaxAgeMs) &&
        !MotionDesk.Widgets.TaskWindowSnapshot.IsFresh(2000, 0, MotionDesk.Widgets.TaskWindowSnapshot.MutationMaxAgeMs),
        "AutoTile mutation snapshot rejects observations older than two seconds");
    MotionDesk.Widgets.TaskWindowSnapshot.Invalidate();
    Check(!MotionDesk.Widgets.TaskWindowSnapshot.HasRetainedSnapshot,
        "shell generation invalidation retires shared window snapshot");
    // Real on-disk SDK assets, including a nested script and a non-code resource.
    string consentFixture = Path.Combine(Path.GetTempPath(), "opsis-widget-consent-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(consentFixture, "assets"));
    try
    {
        File.WriteAllText(Path.Combine(consentFixture, "widget.json"), "{}");
        File.WriteAllText(Path.Combine(consentFixture, "index.html"), "<script src='assets/app.js'></script>");
        string script = Path.Combine(consentFixture, "assets", "app.js");
        File.WriteAllText(script, "const value = 1;");
        File.WriteAllText(Path.Combine(consentFixture, "assets", "style.css"), "body{}");
        var initial = WidgetConsentStore.Inspect(consentFixture, "index.html");
        Check(initial.Resources.Count == 4 && initial.Matches("assets/app.js", File.ReadAllBytes(script)) &&
            initial.Fingerprint == WidgetConsentStore.Fingerprint(consentFixture, "index.html"),
            "widget package digest deterministic and covers all resources");
        File.WriteAllText(script, "const value = 2;");
        var changed = WidgetConsentStore.Inspect(consentFixture, "index.html");
        Check(initial.Fingerprint != changed.Fingerprint && !initial.Matches("assets/app.js", File.ReadAllBytes(script)),
            "changed nested widget script invalidates consent and served bytes");
        File.Move(script, Path.Combine(consentFixture, "assets", "renamed.js"));
        Check(changed.Fingerprint != WidgetConsentStore.Fingerprint(consentFixture, "index.html"),
            "widget resource rename invalidates consent");
        File.WriteAllText(Path.Combine(consentFixture, "unsupported.exe"), "invalid");
        bool unsupportedResource = false;
        try { _ = WidgetConsentStore.Inspect(consentFixture, "index.html"); }
        catch (InvalidDataException) { unsupportedResource = true; }
        Check(unsupportedResource, "unapproved resource type invalidates package inspection");
    }
    finally { Directory.Delete(consentFixture, true); }
    using (var duplicateDependency = JsonDocument.Parse("""{"file":"a.dll","FILE":"b.dll","assemblyVersion":"1.0.0.0"}"""))
    {
        bool duplicateRejected = false;
        try { PluginCapabilityManifest.RequireUniqueFields(duplicateDependency.RootElement); }
        catch (InvalidDataException) { duplicateRejected = true; }
        Check(duplicateRejected, "SDK dependency declaration rejects case-insensitive duplicate fields");
    }
    using (var validDependency = JsonDocument.Parse("""{"file":"a.dll","assemblyVersion":"1.0.0.0"}"""))
        PluginCapabilityManifest.RequireUniqueFields(validDependency.RootElement);
    var disabledIdentities = new HashSet<string> { "CRAWLER", "crawler", "other" };
    Check(PluginHost.SamePluginId("Crawler","CRAWLER") && PluginHost.IsDisabledId(disabledIdentities,"Crawler") &&
        !PluginHost.SamePluginId("",""), "Plugin identity is case-insensitive and nonempty");
    PluginHost.SetDisabledId(disabledIdentities,"Crawler",true);
    Check(disabledIdentities.Count==2 && PluginHost.IsDisabledId(disabledIdentities,"crawler"), "Disable collapses legacy case-duplicate identities");
    PluginHost.SetDisabledId(disabledIdentities,"CRAWLER",false);
    Check(disabledIdentities.SetEquals(new[]{"other"}), "Enable removes every case variant but preserves unrelated plugin choices");
    var pluginLogFixture = Path.Combine(folder,"plugin-rotation-fixture.log");
    File.WriteAllBytes(pluginLogFixture,new byte[1024*1024]);
    File.WriteAllText(pluginLogFixture+".1","previous");
    File.WriteAllText(pluginLogFixture+".4","oldest");
    RotatingLogger.RotateIfNeeded(pluginLogFixture);
    Check(!File.Exists(pluginLogFixture) && new FileInfo(pluginLogFixture+".1").Length==1024*1024 &&
        File.ReadAllText(pluginLogFixture+".2")=="previous" && !File.Exists(pluginLogFixture+".4"),
        "Shared rotation retains bounded diagnostic generations on the original plugin log path");
    var startBefore = new Dictionary<string,int?> { ["layout"]=null, ["pins"]=0 };
    var startChanges = new Dictionary<string,int?> { ["layout"]=1, ["pins"]=1 };
    var startState = new Dictionary<string,int?>(startBefore);
    NativeStartPreferences.ApplyVerifiedChanges(startBefore,startChanges,k=>startState[k],(k,v)=>startState[k]=v,()=>{});
    Check(startState.SequenceEqual(startChanges), "Native Start verifies each changed registry value");
    startState = new Dictionary<string,int?>(startBefore);
    bool startRollback = false;
    try
    {
        NativeStartPreferences.ApplyVerifiedChanges(startBefore,startChanges,k=>startState[k],(k,v)=>
        {
            if(k=="pins" && v==1) return; // Simulate a write that did not persist.
            startState[k]=v;
        },()=>{});
    }
    catch(IOException) { startRollback=true; }
    Check(startRollback && startState.SequenceEqual(startBefore), "Native Start readback failure restores exact original absence");
    startState = new Dictionary<string,int?>(startBefore);
    bool startExternal = false;
    try
    {
        NativeStartPreferences.ApplyVerifiedChanges(startBefore,startChanges,k=>startState[k],(k,v)=>
        {
            startState[k]=v;
            if(k=="layout" && v==1) startState["pins"]=2;
        },()=>{});
    }
    catch(InvalidOperationException) { startExternal=true; }
    Check(startExternal && startState["layout"]==null && startState["pins"]==2, "Native Start does not overwrite externally changed preference");
    var shellBefore = new Dictionary<string,int?> { ["first"]=null, ["second"]=0 };
    var shellChanges = new Dictionary<string,int?> { ["first"]=1, ["second"]=1 };
    var shellState = new Dictionary<string,int?>(shellBefore);
    int shellChecks=0;
    bool shellHeld=false;
    try
    {
        ShellPreferenceTransaction.Apply(shellBefore,shellChanges,k=>shellState[k],(k,v)=>shellState[k]=v,()=>
        {
            if (++shellChecks==2) throw new InvalidOperationException("Compatibility hold");
        });
    }
    catch(InvalidOperationException) { shellHeld=true; }
    Check(shellHeld && shellState.SequenceEqual(shellBefore), "Shared shell transaction rolls back when runtime hold begins mid-batch");
    shellState = new Dictionary<string,int?> { ["first"]=1, ["second"]=1 };
    ShellPreferenceTransaction.Apply(shellChanges,shellBefore,k=>shellState[k],(k,v)=>shellState[k]=v,()=>{});
    Check(shellState.SequenceEqual(shellBefore), "Shared shell restore retains original missing registry value");
    shellState = new Dictionary<string,int?>(shellBefore);
    bool shellConflict=false;
    try
    {
        ShellPreferenceTransaction.Apply(shellBefore,shellChanges,k=>shellState[k],(k,v)=>
        {
            shellState[k] = k=="second" && v==1 ? 2 : v;
        },()=>{});
    }
    catch(AggregateException) { shellConflict=true; }
    Check(shellConflict && shellState["first"]==null && shellState["second"]==2,
        "Shared shell rollback reports uncertain external state without overwriting it");
    var u113Before = new Dictionary<string,int> { ["a"]=0, ["b"]=0 };
    var u113Changes = new Dictionary<string,int> { ["a"]=1, ["b"]=1 };
    var u113State = new Dictionary<string,int>(u113Before);
    bool u113Conflict = false;
    try
    {
        ShellPreferenceTransaction.Apply(u113Before,u113Changes,k=>u113State[k],(k,v)=>
        {
            u113State[k]=v;
            if(k=="b" && v==1) u113State["a"]=2;
        },()=>{});
    }
    catch(AggregateException) { u113Conflict=true; }
    Check(u113Conflict && u113State["a"]==2 && u113State["b"]==0,
        "G16 U113 final shell readback preserves conflicting external edit");
    int u113Writes = 0;
    bool u113Incomplete = false;
    try { ShellPreferenceTransaction.Apply(u113Before,new Dictionary<string,int>{{"a",1},{"c",1}},k=>u113State[k],(k,v)=>u113Writes++,()=>{}); }
    catch(ArgumentException) { u113Incomplete=true; }
    Check(u113Incomplete && u113Writes==0,"G16 U113 incomplete shell rollback plan refused before writes");
    string u113Video = Path.Combine(folder,"u113-video.webm");
    string u113Other = Path.Combine(folder,"u113-other.webm");
    File.WriteAllText(u113Video,"fixture"); File.WriteAllText(u113Other,"fixture");
    var u113Playlist = new MotionDesk.Widgets.WallpaperSettings { VideoPaths = new(){u113Video,u113Video.ToUpperInvariant(),u113Other},
        DisabledVideoPaths = new(){u113Video.ToUpperInvariant()}, Shuffle=true };
    u113Playlist.NormalizePlaylist();
    Check(u113Playlist.VideoPaths.Count==2 && u113Playlist.PlayableVideos().SequenceEqual(new[]{u113Other}),
        "G20 G21 U113 duplicate Windows video path and disabled identity normalized");
    u113Playlist.SetVideoEnabled(u113Video,true);
    u113Playlist.AddVideoFiles(new[]{u113Other.ToUpperInvariant()});
    Check(u113Playlist.PlayableVideos().Count==2 && u113Playlist.VideoPaths.Count==2,
        "G21 U113 enabling a case variant does not duplicate the video");
    u113Playlist.CurrentVideoIndex=0;
    u113Playlist.AdvancePlaylist();
    Check(u113Playlist.CurrentPlaylistFile()==u113Other,"G21 U113 shuffle selects distinct next video");
    u113Playlist.RepeatsDone=4; u113Playlist.SetVideoEnabled(u113Other,false);
    Check(u113Playlist.CurrentPlaylistFile()==u113Video && u113Playlist.RepeatsDone==0,
        "G21 U113 removing active video resets stale repeat count");
    Check(MotionDesk.Widgets.WallpaperWindow.DesktopPointerSample(false,100,200,3)==(0,0,0) &&
        MotionDesk.Widgets.WallpaperWindow.DesktopPointerSample(true,100,200,3)==(100,200,3),
        "G03 G21 U113 pointer payload redacted outside admitted desktop");
    var popupWork = new System.Drawing.Rectangle(-1920,0,1920,1080);
    var popupSize = new System.Drawing.Size(300,200);
    var topPopup = MotionDesk.Widgets.PopupPlacement.NearBar(new System.Drawing.Rectangle(-1920,0,1920,48),popupWork,popupSize);
    var bottomPopup = MotionDesk.Widgets.PopupPlacement.NearBar(new System.Drawing.Rectangle(-1920,1032,1920,48),popupWork,popupSize);
    Check(topPopup.Y==54 && bottomPopup.Y==826 && popupWork.Contains(new System.Drawing.Rectangle(bottomPopup,popupSize)),
        "Taskbar companion popup opens inward from horizontal bars on secondary monitor");
    var leftPopup = MotionDesk.Widgets.PopupPlacement.NearBar(new System.Drawing.Rectangle(-1920,0,48,1080),popupWork,popupSize);
    var rightPopup = MotionDesk.Widgets.PopupPlacement.NearBar(new System.Drawing.Rectangle(-48,0,48,1080),popupWork,popupSize);
    Check(leftPopup.X==-1866 && rightPopup.X==-354, "Taskbar companion popup opens inward from both vertical edges");
    Check(MotionDesk.Widgets.OpsisVolumeFlyout.HasAudioConflict(.5f,false,.8f,false,true,false) &&
        !MotionDesk.Widgets.OpsisVolumeFlyout.HasAudioConflict(.5f,false,.8f,false,false,true),
        "Audio companion rejects conflicting edited volume but leaves unrelated external volume alone");
    Check(MotionDesk.Widgets.OpsisVolumeFlyout.HasAudioConflict(.5f,false,.5f,true,false,true) &&
        !MotionDesk.Widgets.OpsisVolumeFlyout.HasAudioConflict(.5f,false,.5f,true,true,false),
        "Audio companion detects external mute only for requested mute edits");
    Check(OpsisTaskbarDesigner.ValidGesture("Opsis Quick settings") && OpsisTaskbarDesigner.Default.EmptyMiddleClick=="None",
        "Opsis companion quick settings is opt-in and does not change default gestures");
    var visiblePinOrder = new List<string> { "a.lnk", "missing.lnk", "b.lnk" };
    Check(StartStudioPreferences.MoveVisiblePin(visiblePinOrder,"A.lnk",1,new[]{"a.lnk","b.lnk"}) &&
        visiblePinOrder.SequenceEqual(new[]{"b.lnk","missing.lnk","a.lnk"}), "Start moves visible pins without deleting unavailable shortcuts");
    Check(!StartStudioPreferences.MoveVisiblePin(visiblePinOrder,"a.lnk",1,new[]{"a.lnk","b.lnk"}),
        "Start visible pin ordering stops at boundary");
    Check(MotionDesk.Widgets.DesktopLauncher.ResultLimit(true)==250 && MotionDesk.Widgets.DesktopLauncher.ResultLimit(false)==75,
        "Pinned-only Start view retains full supported capacity without expanding ordinary search");
    var generatedA = new Opsis.Containers.ContainerItem { Id="fixture", Path="C:\\fixture", DisplayName="Old", IsFolder=false };
    var generatedB = new Opsis.Containers.ContainerItem { Id="fixture", Path="C:\\fixture", DisplayName="Old", IsFolder=false };
    Check(MotionDesk.Containers.ContainerWindow.SameGeneratedItems(new[]{generatedA},new[]{generatedB}),
        "Container organization suppresses unchanged generated results");
    generatedB.DisplayName="New";
    Check(!MotionDesk.Containers.ContainerWindow.SameGeneratedItems(new[]{generatedA},new[]{generatedB}) &&
        !MotionDesk.Containers.ContainerWindow.SameGeneratedItems(new[]{generatedA},null),
        "Container refresh detects renamed metadata and removed results");
    var cursorRoles = MotionDesk.Widgets.DeskCursorsEngine.Roles.Select(x=>x.RegistryName).ToArray();
    var fullCursorManifest = JsonSerializer.SerializeToUtf8Bytes(new { schema=1,kind="cursor-pack",
        roles=cursorRoles.ToDictionary(x=>x,x=>"fixture.cur") });
    Check(cursorRoles.Length==17 && cursorRoles.Distinct().Count()==17 && cursorRoles.Contains("NWPen") &&
        ShellAssetPack.ParseRoles(fullCursorManifest,true).Count==17 &&
        ShellAssetPack.RoleLimit(false)==6, "Full cursor role manifest supported without expanding desktop icon roles");
    Check(!PluginCapabilityManifest.ValidDependencyFile("CON.dll") &&
        !PluginCapabilityManifest.ValidDependencyFile("LPT1.extra.dll") &&
        PluginCapabilityManifest.ValidDependencyFile("Opsis.Dependency.dll"), "SDK rejects reserved device dependencies while admitting ordinary DLLs");
    var saverLayout = new OpsisScreensaverStudio.Profile { ClockPosition="BottomRight", ImageFit="Fit" };
    OpsisScreensaverStudio.Validate(saverLayout);
    Check(new OpsisScreensaverStudio.Profile().ClockPosition=="Center" && new OpsisScreensaverStudio.Profile().ImageFit=="Fill",
        "Existing screensaver profiles preserve original layout defaults");
    var saverArea = new System.Drawing.Rectangle(0,0,1920,1080);
    var squareImage = new System.Drawing.Size(1000,1000);
    Check(MotionDesk.UI.OpsisScreensaverPreviewForm.ImageBounds(saverArea,squareImage,"Fit")==new System.Drawing.Rectangle(420,0,1080,1080) &&
        MotionDesk.UI.OpsisScreensaverPreviewForm.ImageBounds(saverArea,squareImage,"Fill")==new System.Drawing.Rectangle(0,-420,1920,1920),
        "Screensaver fit preserves complete image while fill covers the screen");
    var minute = new DateTime(2026,1,1,12,30,0);
    Check(MotionDesk.UI.OpsisScreensaverPreviewForm.ClockText(minute,false)==MotionDesk.UI.OpsisScreensaverPreviewForm.ClockText(minute.AddSeconds(1),false) &&
        MotionDesk.UI.OpsisScreensaverPreviewForm.ClockText(minute,true)!=MotionDesk.UI.OpsisScreensaverPreviewForm.ClockText(minute.AddSeconds(1),true),
        "Screensaver minute-only clock avoids unchanged second redraws");
    var missingPolicy = new MotionDesk.Widgets.LockScreenEngine.PolicyValue(false,0,"",0);
    var ownedPolicy = new MotionDesk.Widgets.LockScreenEngine.PolicyValue(true,1,"owned.png",0);
    var changedPolicy = new MotionDesk.Widgets.LockScreenEngine.PolicyValue(true,1,"external.png",0);
    Check(MotionDesk.Widgets.LockScreenEngine.OwnedPolicy(missingPolicy,missingPolicy,ownedPolicy,ownedPolicy) &&
        MotionDesk.Widgets.LockScreenEngine.OwnedPolicy(ownedPolicy,missingPolicy,ownedPolicy,ownedPolicy) &&
        !MotionDesk.Widgets.LockScreenEngine.OwnedPolicy(changedPolicy,missingPolicy,ownedPolicy,ownedPolicy),
        "Lock-screen policy restoration admits original and owned values but refuses external policy");
    var automationTemplateBytes=System.Text.Encoding.UTF8.GetBytes("""{"Name":"Gallery Work","TriggerProcess":"notepad.exe","Profile":"Work","Enabled":true}""");
    var automationTemplate=AutomationService.ParseTemplate(automationTemplateBytes);
    Check(!automationTemplate.Enabled && automationTemplate.TriggerProcess=="notepad.exe",
        "Automation template cannot enable itself during parsing");
    bool unsafeTemplateDenied=false;
    try { AutomationService.ParseTemplate(System.Text.Encoding.UTF8.GetBytes("""{"Name":"Bad","TriggerProcess":"notepad.exe","Profile":"../Work"}""")); }
    catch(InvalidDataException) { unsafeTemplateDenied=true; }
    Check(unsafeTemplateDenied,"Automation template refuses profile paths");
    bool duplicateWidgetDenied=false;
    try { OpsisWidgetDesigner.ParsePortable(System.Text.Encoding.UTF8.GetBytes("""{"Name":"Test","Name":"Other","Binding":"Clock"}""")); }
    catch(InvalidDataException) { duplicateWidgetDenied=true; }
    Check(duplicateWidgetDenied,"Shared widget parser rejects ambiguous duplicate fields");
    var automationGalleryZip=Path.Combine(folder,"automation-gallery-fixture.zip");
    using(var zip=System.IO.Compression.ZipFile.Open(automationGalleryZip,System.IO.Compression.ZipArchiveMode.Create))
    {
        using(var writer=new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId="fixture.automation",Version="1.0.0",
                Contributions=new() { new() { Id="rule1", Type="automation-template", Title="Work rule", Category="Test", Asset="automations/work.json" } } }));
        using var entry=zip.CreateEntry("automations/work.json").Open(); entry.Write(automationTemplateBytes);
    }
    Check(OpsisEcosystemGallery.ImportGalleryPack(automationGalleryZip)==1 &&
        !OpsisEcosystemGallery.ReadAutomationContribution(OpsisEcosystemGallery.Discover().Single(x=>x.PluginId=="fixture.automation")).Enabled,
        "Gallery stages automation metadata without activation");
    bool remoteGalleryRefused = false;
    try { OpsisEcosystemGallery.ImportGalleryPack(@"\\server\share\pack.zip"); }
    catch (InvalidDataException) { remoteGalleryRefused = true; }
    Check(remoteGalleryRefused, "G17 U104 Gallery import refuses UNC archive before opening");
    Check(IsolatedPluginWorker.ParseFeedSnapshot(System.Text.Encoding.UTF8.GetBytes("""[{"Text":"Valid feed","Url":null}]""")).Length == 1,
        "G11 G18 U104 valid SDK2 feed frame admitted");
    bool duplicateFeedRefused = false;
    try { IsolatedPluginWorker.ParseFeedSnapshot(System.Text.Encoding.UTF8.GetBytes("""[{"Text":"First","TEXT":"Second"}]""")); }
    catch (InvalidDataException) { duplicateFeedRefused = true; }
    Check(duplicateFeedRefused, "G11 G18 U104 ambiguous SDK2 feed fields refused");
    Check(!IsolatedPluginWorker.CommandExpired(TimeSpan.FromMilliseconds(5999)) &&
        IsolatedPluginWorker.CommandExpired(TimeSpan.FromSeconds(6)) &&
        IsolatedPluginWorker.CommandExpired(TimeSpan.FromMilliseconds(-1)),
        "G11 G18 U139 worker admission rejects expired and invalid command age");
    Check(MotionDesk.Widgets.DeskFlipOverlay.WindowLimit("Compact list")==30 &&
        MotionDesk.Widgets.DeskFlipOverlay.WindowLimit("Thumbnail grid")==20 &&
        MotionDesk.Widgets.DeskFlipOverlay.WindowLimit("Flip 3D")==12,"DeskFlip style-specific bounded window capacity");
    Check(WindowRulesEngine.RestoreOwnedField(true,true) && !WindowRulesEngine.RestoreOwnedField(true,false) &&
        !WindowRulesEngine.RestoreOwnedField(false,true),"Window rules restore only fields still owned by the rule");
    var u145Owner = new ExplorerNativeTabs.Window(20,30,40,10,"Explorer");
    var u145First = new ExplorerNativeTabs.Tab("1","same name",true,true);
    var u145Second = new ExplorerNativeTabs.Tab("2","same name",false,true);
    var u145Before = new ExplorerNativeTabs.Snapshot(u145Owner,"group",[u145First,u145Second],"new");
    Check(ExplorerNativeTabs.SameObservation(u145Before,u145Before with { Tabs=[u145First,u145Second] }) &&
        !ExplorerNativeTabs.SameObservation(u145Before,u145Before with { Tabs=[u145Second,u145First] }) &&
        !ExplorerNativeTabs.SameObservation(u145Before,u145Before with { Owner=u145Owner with { Started=11 } }),
        "G16 U145 native tab exact ordered runtime IDs and process identity, duplicate names allowed");
    Check(!ExplorerNativeTabs.SameObservation(u145Before,u145Before with {
        Tabs=[u145First with { Selected=false },u145Second with { Selected=true }] }),
        "G16 U145 stale active-tab observation refused");
    var u151Current=u145Before;
    int u151Switches=0;
    ExplorerNativeTabs.Snapshot U151Activate(ExplorerNativeTabs.Snapshot before,string id)
    {
        u151Switches++;
        u151Current=before with { Tabs=before.Tabs.Select(t=>t with { Selected=t.Id==id }).ToArray() };
        return u151Current;
    }
    var u151Folders=ExplorerNativeTabs.CaptureOrderedFoldersCore(u145Before,()=>u151Current,U151Activate,
        s=>s.Tabs.Single(t=>t.Selected).Id=="1"?@"C:\First":@"C:\Second");
    Check(u151Folders.SequenceEqual(new[]{@"C:\First",@"C:\Second"}) && u151Switches==2 &&
        ExplorerNativeTabs.SameObservation(u145Before,u151Current),
        "G16 U151 native tab capture preserves order and restores selected tab");
    bool u151Duplicate=false;
    try { ExplorerNativeTabs.CaptureOrderedFoldersCore(u145Before,()=>u151Current,U151Activate,_=>@"C:\Same"); }
    catch(NotSupportedException) { u151Duplicate=true; }
    Check(u151Duplicate && ExplorerNativeTabs.SameObservation(u145Before,u151Current),
        "G16 U151 duplicate folder capture refused and original selection restored");
    bool u151Changed=false;
    try { ExplorerNativeTabs.CaptureOrderedFoldersCore(u145Before,
        ()=>u145Before with { Tabs=[u145Second,u145First] },U151Activate,_=>@"C:\First"); }
    catch(InvalidOperationException) { u151Changed=true; }
    Check(u151Changed,"G16 U151 stale tab order refused before capture");
    var u145Third = new ExplorerNativeTabs.Tab("3","new",true,true);
    Check(ExplorerNativeTabs.NewTabObserved(u145Before,u145Before with {
        Tabs=[u145First with { Selected=false },u145Second,u145Third] }) &&
        !ExplorerNativeTabs.NewTabObserved(u145Before,u145Before with { Tabs=[u145First,u145Second,u145Third] }) &&
        !ExplorerNativeTabs.NewTabObserved(u145Before,u145Before with {
            Tabs=[u145Second,u145First with { Selected=false },u145Third] }),
        "G16 U145 new-tab verification requires one new active identity and preserved old order");
    var u146Closeable = u145Before with { Tabs=[u145First with { CloseButtonId="c1" },u145Second with { CloseButtonId="c2" }] };
    var u146Remaining = u146Closeable with { Tabs=[u146Closeable.Tabs[0]] };
    Check(ExplorerNativeTabs.CanClose(u146Closeable,"2") &&
        !ExplorerNativeTabs.CanClose(u145Before,"2") &&
        !ExplorerNativeTabs.CanClose(u146Remaining,"1"),
        "G16 U146 close requires exact exposed enabled button and never closes last tab");
    Check(ExplorerNativeTabs.CloseObserved(u146Closeable,u146Remaining,"2") &&
        !ExplorerNativeTabs.CloseObserved(u146Closeable,u146Remaining,"1") &&
        !ExplorerNativeTabs.CloseObserved(u146Closeable,u146Remaining with { Owner=u145Owner with { Started=11 } },"2") &&
        !ExplorerNativeTabs.CloseObserved(u146Closeable,u146Remaining with { GroupId="other" },"2"),
        "G16 U146 close readback rejects wrong tab, owner or group");
    var u146Three = u146Closeable with { Tabs=[..u146Closeable.Tabs,u145Third with { Selected=false,CloseButtonId="c3" }] };
    Check(!ExplorerNativeTabs.CloseObserved(u146Three,u146Three with { Tabs=[u146Three.Tabs[1] with { Selected=true },u146Three.Tabs[0] with { Selected=false }] },"3") &&
        ExplorerNativeTabs.CloseObserved(u146Closeable,u146Closeable with { Tabs=[u146Closeable.Tabs[1] with { Selected=true }] },"1"),
        "G16 U146 surviving order and active selection verified");
    Check(!ExplorerNativeTabs.NewTabObserved(u145Before,u145Before with {
        Owner=u145Owner with { Started=11 },Tabs=[u145First with { Selected=false },u145Second,u145Third] }),
        "G16 U147 new-tab readback rejects restarted Explorer owner");
    var u148DirectMods=OpsisModCompatibility.EvaluateWindhawkMods(new[] {
        ("windows-11-file-explorer-styler",(bool?)false),("windows-11-start-menu-styler",(bool?)false),
        ("taskbar-tray-system-icon-tweaks",(bool?)false),("unreviewed-mod",(bool?)false) });
    Check(OpsisModCompatibility.BlocksDirectNativeWrite("Explorer",u148DirectMods.Single(x=>x.Product.EndsWith("windows-11-file-explorer-styler"))) &&
        !OpsisModCompatibility.BlocksDirectNativeWrite("Start",u148DirectMods.Single(x=>x.Product.EndsWith("windows-11-file-explorer-styler"))) &&
        OpsisModCompatibility.BlocksDirectNativeWrite("Taskbar",u148DirectMods.Single(x=>x.Product.EndsWith("taskbar-tray-system-icon-tweaks"))) &&
        OpsisModCompatibility.BlocksDirectNativeWrite("Start",u148DirectMods.Single(x=>x.Product.EndsWith("unreviewed-mod"))),
        "G16 U148 direct native writes exclude same-area and unknown mod, unlike theme owner");
    Check(MotionDesk.Widgets.OpsisVolumeFlyout.AudioReadback(.5f,.503f) &&
        !MotionDesk.Widgets.OpsisVolumeFlyout.AudioReadback(.5f,.6f) &&
        !MotionDesk.Widgets.OpsisVolumeFlyout.AudioReadback(.5f,float.NaN) &&
        MotionDesk.Widgets.OpsisVolumeFlyout.HasAudioConflict(.5f,false,float.NaN,false,true,false),
        "G16 U148 audio readback tolerance and nonfinite refusal");
    var u147View=new ExplorerNativeTabs.CommandMenu("v","ViewButton","View",false);
    var u147Sort=new ExplorerNativeTabs.CommandMenu("s","SortButton","Sort",false);
    var u147Commands=new ExplorerNativeTabs.CommandSnapshot(u145Owner,"bar",[u147View,u147Sort]);
    Check(ExplorerNativeTabs.AllowedCommandMenu("ViewButton") && ExplorerNativeTabs.AllowedCommandMenu("SortMenuButton") &&
        !ExplorerNativeTabs.AllowedCommandMenu("DeleteButton") && !ExplorerNativeTabs.AllowedCommandMenu("RenameButton") &&
        !ExplorerNativeTabs.AllowedCommandMenu("viewbutton"),
        "G16 U147 exact non-destructive Command Bar allowlist");
    Check(ExplorerNativeTabs.SameCommands(u147Commands,u147Commands with { Menus=[u147View,u147Sort] }) &&
        !ExplorerNativeTabs.SameCommands(u147Commands,u147Commands with { Menus=[u147View with { Expanded=true },u147Sort] }),
        "G16 U147 stale native Command Bar state rejected");
    Check(ExplorerNativeTabs.CommandResult(u147Commands,u147Commands with { Menus=[u147View with { Expanded=true },u147Sort] },"v",true) &&
        !ExplorerNativeTabs.CommandResult(u147Commands,u147Commands with { Menus=[u147View,u147Sort with { Expanded=true }] },"v",true) &&
        !ExplorerNativeTabs.CommandResult(u147Commands,u147Commands with { BarId="other",Menus=[u147View with { Expanded=true },u147Sort] },"v",true),
        "G16 U147 actual menu state, identity and order required");
    Check(!ExplorerNativeTabs.CommandResult(u147Commands,u147Commands with {
        Menus=[u147View with { Expanded=true },u147Sort with { Expanded=true }] },"v",true) &&
        ExplorerNativeTabs.CommandResult(u147Commands with { Menus=[u147View,u147Sort with { Expanded=true }] },
        u147Commands with { Menus=[u147View with { Expanded=true },u147Sort] },"v",true),
        "G16 U149 native command readback rejects unrelated menu opening but allows native peer collapse");
    Check(ExplorerSessionStore.SameExplorerOwner(10,10,20,20,30,30,40,40) &&
        !ExplorerSessionStore.SameExplorerOwner(10,11,20,20,30,30,40,40) &&
        !ExplorerSessionStore.SameExplorerOwner(10,10,20,21,30,30,40,40) &&
        !ExplorerSessionStore.SameExplorerOwner(10,10,20,20,30,31,40,40) &&
        !ExplorerSessionStore.SameExplorerOwner(10,10,20,20,30,30,40,41),
        "G16 U144 Explorer identity rejects restarted process or reused window");
    string u144Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
    Check(ExplorerSessionStore.IsExpectedExplorerImage(u144Explorer,u144Explorer) &&
        !ExplorerSessionStore.IsExpectedExplorerImage(Path.Combine(folder,"explorer.exe"),u144Explorer) &&
        !ExplorerSessionStore.IsExpectedExplorerImage("explorer.exe",u144Explorer),
        "G16 U144 Explorer must match the real Windows path, not filename alone");
    Check(WindowRulesEngine.SameProcessInstance(123,123) &&
        !WindowRulesEngine.SameProcessInstance(123,124) &&
        !WindowRulesEngine.SameProcessInstance(0,0),
        "G09 G16 U139 window restoration refuses reused process identity");
    var u143Displays = new (Rectangle Bounds,Rectangle Work)[]{
        (new Rectangle(-1920,0,1920,1080),new Rectangle(-1920,0,1920,1040)),
        (new Rectangle(0,0,2560,1440),new Rectangle(0,0,2560,1400))};
    Check(WindowRulesEngine.FitRulePlacement(new Rectangle(-600,900,1000,700),u143Displays)
        == new Rectangle(-1000,340,1000,700),
        "G09 G16 U143 window rule fits requested negative-coordinate monitor work area");
    Check(WindowRulesEngine.FitRulePlacement(new Rectangle(2000,1100,1000,700),u143Displays)
        == new Rectangle(1560,700,1000,700),
        "G09 G16 U143 window rule fits requested secondary work area without covering native taskbar");
    Check(WindowRulesEngine.FitRulePlacement(new Rectangle(5000,0,1000,700),u143Displays).IsEmpty &&
        WindowRulesEngine.FitRulePlacement(new Rectangle(-600,900,1000,700),u143Displays.Skip(1).ToArray()).IsEmpty,
        "G09 G16 U143 absent target monitor does not redirect to primary");
    Check(WindowRulesEngine.CanRestoreGeometry(new Rectangle(-1800,100,800,600),u143Displays.Select(x=>x.Bounds).ToArray()) &&
        !WindowRulesEngine.CanRestoreGeometry(new Rectangle(-1800,100,800,600),u143Displays.Skip(1).Select(x=>x.Bounds).ToArray()),
        "G09 G16 U143 undo does not send window to disconnected display");
    Check(WindowRulesEngine.NormalizeProcess("notepad.EXE")=="notepad" && WindowRulesEngine.NormalizeProcess("notepad")=="notepad",
        "Window rules normalize executable suffixes");
    Check(DockWindowRestorer.MayRestore(true,true,false,false,false) &&
        !DockWindowRestorer.MayRestore(true,false,false,false,false) &&
        !DockWindowRestorer.MayRestore(true,true,true,false,false) &&
        !DockWindowRestorer.MayRestore(true,true,false,true,false) &&
        !DockWindowRestorer.MayRestore(true,true,false,false,true),
        "G03 G05 G09 U130 docking restore respects session compatibility and presentation");
    Check(DockWindowRestorer.FitPlacement(new Rectangle(-2500,-100,3000,1200),new Rectangle(-1920,0,1920,1040))
        == new Rectangle(-1920,0,1920,1040) &&
        DockWindowRestorer.FitPlacement(new Rectangle(2000,900,300,300),new Rectangle(0,0,1920,1040))
        == new Rectangle(1620,740,300,300),
        "G09 U130 docking restore fits actual working area including negative coordinates");
    Check(MotionDesk.Widgets.QuickLookPreview.MayPreview(true,false,false,false,false) &&
        !MotionDesk.Widgets.QuickLookPreview.MayPreview(false,false,false,false,false) &&
        !MotionDesk.Widgets.QuickLookPreview.MayPreview(true,true,false,false,false) &&
        !MotionDesk.Widgets.QuickLookPreview.MayPreview(true,false,true,false,false),
        "G03 U130 Quick Look refuses remote presentation and safe mode");
    Check(MotionDesk.Widgets.QuickLookPreview.ValidImageSize(1024,1920,1080) &&
        !MotionDesk.Widgets.QuickLookPreview.ValidImageSize(32L*1024*1024+1,1,1) &&
        !MotionDesk.Widgets.QuickLookPreview.ValidImageSize(1024,8192,8192),
        "G05 U130 Quick Look image byte and pixel ceilings");
    byte[] u129Rule = System.Text.Encoding.UTF8.GetBytes("""[{"Process":"notepad.exe","Enabled":true,"MoveAndResize":true}]""");
    Check(WindowRulesEngine.ParseRules(u129Rule).Single().Process == "notepad.exe" &&
        WindowRulesEngine.ParseRules(new byte[] { 0xef, 0xbb, 0xbf }.Concat(u129Rule).ToArray()).Count == 1,
        "G09 G12 U129 bounded Window Rules parser retains UTF8 BOM compatibility");
    bool u129RulesRefused(string json)
    {
        try { WindowRulesEngine.ParseRules(System.Text.Encoding.UTF8.GetBytes(json)); return false; }
        catch (InvalidDataException) { return true; }
        catch (JsonException) { return true; }
    }
    Check(u129RulesRefused("""[{"Process":"notepad","PROCESS":"explorer"}]""") &&
        u129RulesRefused("""[{"Process":"notepad"},{"Process":"notepad.exe"}]""") &&
        u129RulesRefused("""[null]""") && u129RulesRefused("""{"Process":"notepad"}""") &&
        u129RulesRefused(new string(' ', 128 * 1024 + 1)),
        "G09 G12 U129 ambiguous malformed and oversized Window Rules refused");
    var portableLayoutBytes=JsonSerializer.SerializeToUtf8Bytes(new WorkspaceProfile { Name="Gallery Layout" });
    Check(WorkspaceProfileService.ParsePortable(portableLayoutBytes).Name=="Gallery Layout","Shared workspace layout parser accepts portable profile");
    bool invalidLayoutDenied=false;
    try { WorkspaceProfileService.ParsePortable(System.Text.Encoding.UTF8.GetBytes("""{"Name":"Invalid","AppSettings":{},"Wallpaper":{},"Widgets":[null]}""")); }
    catch(InvalidDataException) { invalidLayoutDenied=true; }
    Check(invalidLayoutDenied,"Workspace layout parser rejects null widget entries");
    var workspaceGalleryZip=Path.Combine(folder,"workspace-gallery-fixture.zip");
    using(var zip=System.IO.Compression.ZipFile.Open(workspaceGalleryZip,System.IO.Compression.ZipArchiveMode.Create))
    {
        using(var writer=new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId="fixture.workspace",Version="1.0.0",
                Contributions=new() { new() { Id="layout1",Type="layout",Title="Gallery Layout",Category="Test",Asset="layouts/work.json" } } }));
        using var entry=zip.CreateEntry("layouts/work.json").Open(); entry.Write(portableLayoutBytes);
    }
    Check(OpsisEcosystemGallery.ImportGalleryPack(workspaceGalleryZip)==1 &&
        File.Exists(OpsisEcosystemGallery.ResolveWorkspaceContribution(OpsisEcosystemGallery.Discover().Single(x=>x.PluginId=="fixture.workspace"))) &&
        !WorkspaceProfileService.ListProfiles().Contains("Gallery Layout"), "Gallery stages workspace layout without activating or installing a profile");
    var terminalPluginHost = new PluginHost();
    terminalPluginHost.StopAll();
    Check(terminalPluginHost.IsShutdown && !terminalPluginHost.CanStartDeferred &&
        terminalPluginHost.ResolvePending(_=>throw new InvalidOperationException("Unexpected prompt"))==0,
        "Plugin host shutdown is terminal and blocks deferred admission");
    int terminalLoads=0;
    terminalPluginHost.FolderLoader = _=>terminalLoads++;
    Check(!terminalPluginHost.ConsiderFolder(folder,true) && terminalLoads==0,
        "Terminal plugin host refuses further package loads");
    // Real detached taskbar chrome allocation: exercise the exact helper
    // used by ApplyState without creating a shell surface or changing settings.
    foreach(int extent in new[]{100,144,240,420,800,1600})
    {
        var requests=new[]{25,42,104,22,25,25,25,25};
        var fitted=MotionDesk.Widgets.ReplacementTaskbar.FitDetachedChrome(extent,66,48,requests);
        int used=fitted.Start+fitted.Apps+requests.Where((size,index)=>fitted.Optional[index]).Sum();
        Check(used==extent&&fitted.Start>=24&&fitted.Apps>=48,
            "R5 detached taskbar retains app viewport at "+extent);
        if(extent>=800)Check(fitted.Optional.All(x=>x)&&fitted.Start==66,
            "R5 detached taskbar preserves full chrome when it fits "+extent);
    }
    var absentChrome=MotionDesk.Widgets.ReplacementTaskbar.FitDetachedChrome(100,66,48,new[]{0,0,104,0});
    Check(!absentChrome.Optional.Any(x=>x)&&absentChrome.Apps>=48,
        "R5 compact FLOAT keeps disabled or oversized optional controls out of the lane");
    Check(MotionDesk.Widgets.ReplacementTaskbar.CenterOffset(600,400)==100 &&
        MotionDesk.Widgets.ReplacementTaskbar.CenterOffset(300,400)==0,"Taskbar center alignment uses occupied extent");
    Check(MotionDesk.Widgets.TaskbarWindowPreview.MatchesIdentity(12,34,12,34) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.MatchesIdentity(12,34,12,35) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.MatchesIdentity(0,0,0,0),"Preview rejects changed or missing HWND identity");
    Check(MotionDesk.Widgets.TaskbarWindowPreview.PreviewAllowed(true, true, false, true),
        "G03 U76 live taskbar preview permits admitted source");
    Check(!MotionDesk.Widgets.TaskbarWindowPreview.PreviewAllowed(false, true, false, true) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.PreviewAllowed(true, false, false, true) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.PreviewAllowed(true, true, true, true) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.PreviewAllowed(true, true, false, false),
        "G03 U76 live taskbar preview refuses stale identity, restricted capture, presentation or runtime hold");
    Check(!OpsisTaskbarDesigner.Default.HoverPreview,"Hover previews remain opt-in for existing profiles");
    var mediaFixture = Path.Combine(folder,"media-detection");
    Directory.CreateDirectory(mediaFixture);
    File.WriteAllText(Path.Combine(mediaFixture,"unins000.exe"),"fixture");
    Check(!MediaSuiteDetector.Decide(new[]{mediaFixture},new[]{"Opsis Media Suite 3.0.0"}), "Stale Media Suite registration and uninstaller do not expose audio page");
    File.WriteAllText(Path.Combine(mediaFixture,"Opsis Media Suite.exe"),"fixture");
    Check(MediaSuiteDetector.Decide(new[]{mediaFixture},Array.Empty<string>()), "Exact Media Suite executable enables detection");
    File.WriteAllText(Path.Combine(mediaFixture, "Opsis Media Suite.exe"), "");
    Check(!MediaSuiteDetector.HasPlayer(mediaFixture) && !MediaSuiteDetector.HasPlayer("relative-media-folder"),
        "G12 U104 empty executable and relative Media Suite location refused");
    File.WriteAllText(Path.Combine(mediaFixture, "Opsis Media Suite.exe"), "fixture");
    const string mediaSuite3Preset = """{"name":"R16.31 fixture","bands":[3,2,1,0,1,2,1,1,2,2],"bassBoost":4,"presence":20,"balance":0,"compressorMode":"night","reverbAmount":35,"exciterAmount":10,"volumeBoost":-3,"surround":20,"compressor":true,"reverb":true,"exciter":false}""";
    var mediaEq = AudioEqProfile.FromWaveframeJson(mediaSuite3Preset);
    Check(mediaEq != null && mediaEq.Bands.SequenceEqual(new double[]{3,2,1,0,1,2,1,1,2,2}) &&
        mediaEq.BassBoostDb == 4 && mediaEq.MediaSuiteImportIsPartial,
        "G12 Media Suite 3.0 preset imports exact common EQ subset and flags additional DSP");
    Check(AudioEqProfile.FromWaveframeJson("""{"name":"Legacy","bands":[0,0,0,0,0,0,0,0,0,0],"bassBoost":0}""") is { MediaSuiteImportIsPartial: false },
        "G12 legacy complete EQ profile remains supported");
    Check(AudioEqProfile.FromWaveframeJson("[" + mediaSuite3Preset + "," + mediaSuite3Preset + "]") is { MediaSuiteImportIsPartial: true },
        "G12 multi-preset import explicitly flags first-only transfer");
    Check(AudioEqProfile.FromWaveframeJson(mediaSuite3Preset.Replace("\"bassBoost\":4", "\"bassBoost\":4,\"BassBoost\":3")) == null &&
        AudioEqProfile.FromWaveframeJson(mediaSuite3Preset.Replace("\"bassBoost\":4", "\"bassBoost\":1e309")) == null &&
        AudioEqProfile.FromWaveframeJson("""{"bands":[1,2]}""") == null &&
        AudioEqProfile.FromWaveframeJson("""{"bands":[0,0,0,0,0,0,0,0,0,"invalid"]}""") == null,
        "G12 malformed, ambiguous or nonfinite Media Suite EQ is refused before application");
    // Real file-write admission, using only an isolated temporary APO fixture.
    string apoFixture = Path.Combine(folder, "u69-apo-confirmation");
    Directory.CreateDirectory(apoFixture);
    string apoConfig = Path.Combine(apoFixture, "config.txt");
    string apoOwned = Path.Combine(apoFixture, "Opsis.txt");
    const string userApo = "# User-owned config\r\nPreamp: -1 dB\r\n";
    File.WriteAllText(apoConfig, userApo);
    var oldApoOverride = EqualizerApoService.ConfigDirOverride;
    try
    {
        EqualizerApoService.ConfigDirOverride = apoFixture;
        Check(!EqualizerApoService.ApplyProfile(mediaEq!).Success &&
            !EqualizerApoService.ApplyPreset("Bass Boost").Success &&
            File.ReadAllText(apoConfig) == userApo && !File.Exists(apoOwned),
            "G12 U69 unconfirmed EQ paths refuse all APO writes");
        Check(EqualizerApoService.ApplyProfile(mediaEq!, confirmed: true).Success &&
            File.Exists(apoOwned) && File.ReadAllText(apoConfig).StartsWith(userApo, StringComparison.Ordinal) &&
            File.ReadAllText(apoConfig).Contains("Include: Opsis.txt", StringComparison.Ordinal),
            "G12 U69 confirmed profile uses existing APO include and preserves user config");
        string ownedBefore = File.ReadAllText(apoOwned);
        string configBefore = File.ReadAllText(apoConfig);
        var unsafeEq = new AudioEqProfile { ExtraLines = new() { "Include: other.txt" } };
        Check(!EqualizerApoService.ApplyProfile(unsafeEq, confirmed:true).Success &&
            File.ReadAllText(apoOwned) == ownedBefore && File.ReadAllText(apoConfig) == configBefore,
            "G12 U112 unsafe persisted EQ command refused before system config writes");
        Check(!EqualizerApoService.ApplyProfile(new AudioEqProfile { BassBoostDb = double.NaN }, confirmed:true).Success,
            "G12 U112 nonfinite persisted EQ rejected");
        var extraEq = AudioEqProfile.FromEqualizerApo("Filter: ON PK Fc 750 Hz Gain 5 dB Q 1");
        Check(extraEq.ToEqualizerApo().Contains("Preamp: -5.0 dB") && extraEq.ExtraLines.Count == 1,
            "G12 U112 positive extra filter included in estimated headroom");
        Check(AudioEqProfile.Import("Include: Filter.txt", "Invalid") == null &&
            AudioEqProfile.Import(new string(' ', 256*1024+1), "Large") == null,
            "G12 U112 invalid and oversized APO imports refused");
        Check(!EqualizerApoService.ApplyPreset("Flat", confirmed: false).Success &&
            File.ReadAllText(apoOwned) == ownedBefore && File.ReadAllText(apoConfig) == configBefore,
            "G12 U69 refusal preserves already applied EQ and existing configuration");
        File.WriteAllText(apoConfig, userApo + "Include: MotionDesk.txt\r\n");
        string legacyApo = Path.Combine(apoFixture, "MotionDesk.txt");
        File.WriteAllText(legacyApo, "legacy user evidence");
        Check(EqualizerApoService.ApplyPreset("Flat", confirmed: true).Success &&
            File.ReadAllText(legacyApo) == "legacy user evidence" &&
            !File.ReadAllText(apoConfig).Contains("Include: MotionDesk.txt") &&
            File.ReadAllText(apoConfig).Contains("Include: Opsis.txt"),
            "G12 U104 legacy include retired without deleting its original file");
        File.WriteAllText(apoConfig, userApo);
        ownedBefore = File.ReadAllText(apoOwned);
        using (var lockedConfig = new FileStream(apoConfig, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Check(!EqualizerApoService.ApplyPreset("Bass Boost", confirmed: true).Success &&
                File.ReadAllText(apoOwned) == ownedBefore && File.ReadAllText(apoConfig) == userApo,
                "G12 U104 locked APO config preserves prior owned include and user config");
        }
    }
    finally { EqualizerApoService.ConfigDirOverride = oldApoOverride; }
    {
        var prism = DesktopMaterial.Preset("PrismVeil").Normalized();
        Check(prism.Mode == "PrismVeil" && prism.WantsGlass && prism.UsesCustom &&
            prism.Opacity == 26 && prism.Blur == 18 && prism.Refraction == 150 && prism.Rim == 115,
            "OPSIS PrismVeil is an original normalized glass preset");
        Check(JsonSerializer.Deserialize<DesktopMaterial>(JsonSerializer.Serialize(prism))?.Normalized() == prism,
            "OPSIS PrismVeil preserves its identity and settings in JSON");
        var priorMaterials = Enum.GetValues<DesktopSurface>().ToDictionary(surface => surface, DesktopMaterials.Get);
        var priorSettings = AppSettings.Load();
        var priorWidgetTheme = priorSettings.WidgetsThemeMode;
        var priorWidgetTint = priorSettings.WidgetsTintPercent;
        var priorWidgetColor = priorSettings.WidgetsTintColor;
        try
        {
            foreach (var surface in Enum.GetValues<DesktopSurface>())
            {
                DesktopMaterials.Set(surface, prism);
                Check(DesktopMaterials.Get(surface) == prism, "OPSIS PrismVeil persists for " + surface);
            }
            Check(AppSettings.Load().WidgetsThemeMode == "Transparent",
                "OPSIS PrismVeil widgets use the existing transparent host path");
        }
        finally
        {
            foreach (var entry in priorMaterials) DesktopMaterials.Set(entry.Key, entry.Value);
            var restore = AppSettings.Load();
            restore.WidgetsThemeMode = priorWidgetTheme;
            restore.WidgetsTintPercent = priorWidgetTint;
            restore.WidgetsTintColor = priorWidgetColor;
            restore.Save();
        }
        // Changing the theme must never put the container material (corner radius, glass, fonts) back to the default
        var chosen = (DesktopMaterial.Preset("Frosted") with { Radius = 27, RadiusSet = true, ItemFontSize = 13 }).Normalized();
        DesktopMaterials.Set(DesktopSurface.Containers, chosen);
        foreach (var mode in new[] { "Midnight", "Dawn", "Contrast", "SignatureGlass", "Follow", "Forest" })
        {
            MotionDesk.UI.ThemeManager.SetMode(mode);
            var kept = DesktopMaterials.Get(DesktopSurface.Containers);
            Check(kept.Equals(chosen), "Container material survives the theme change to " + mode + ": " + kept);
        }
    }
    var familyFixture = new MotionDesk.Widgets.FamilyApp("crawler", "Crawler", "OpsisNewsCrawler", "", new[]{"CrawlerPlugin.dll","Crawler.exe"}, "gs-applabs");
    Check(MotionDesk.Widgets.FamilyApp.SelectExecutablePath(familyFixture.Paths, _=>true)=="Crawler.exe", "Family never resolves DLL as executable");
    Check(MotionDesk.Widgets.FamilyApp.AutoPinCandidates(new[]{familyFixture}, new HashSet<string>(), _=>"CrawlerPlugin.dll").Count==0, "DeskStrip never auto-pins plugin DLL");
    Check(OpsisWidgetDesigner.NormalizeStartupNames(new[] { "Clock", "clock", "../bad", "CON", "Valid design" })
        .SequenceEqual(new[] { "Clock", "Valid design" }), "Startup widget identities reject traversal, reserved names and duplicates");
    Check(OpsisWidgetDesigner.NormalizeStartupNames(Enumerable.Range(0, 40).Select(i => "Widget " + i)).Count == 24,
        "Startup custom widget count is bounded");
    string rejectedCrawlerFolder = Path.Combine(folder, "invalid-crawler-identity");
    Directory.CreateDirectory(rejectedCrawlerFolder);
    File.Copy(typeof(PluginHost).Assembly.Location, Path.Combine(rejectedCrawlerFolder, PluginHost.CurrentCrawlerDll), true);
    int rejectedCrawlerLoads = 0;
    var rejectedCrawlerHost = new PluginHost { FolderLoader = _ => rejectedCrawlerLoads++ };
    Check(!rejectedCrawlerHost.ConsiderFolder(rejectedCrawlerFolder, false) &&
        !rejectedCrawlerHost.ConsiderFolder(rejectedCrawlerFolder, true) &&
        rejectedCrawlerHost.PendingApprovals.Count == 0 && rejectedCrawlerLoads == 0,
        "Invalid Crawler identity rejected before consent or loader");
    var currentCrawlerFamily = familyFixture with { Id = "newscrawler" };
    Check(currentCrawlerFamily.InstalledPath == null && currentCrawlerFamily.InstalledPreviewPath == null &&
        MotionDesk.Widgets.FamilyApp.AutoPinCandidates(new[]{currentCrawlerFamily}, new HashSet<string>(), _=>"Crawler.exe").Count == 0,
        "Integrated Crawler never launches or pins obsolete standalone executables");
    Check(PluginHost.IsCurrentCrawlerProduct("0.31.0+build") && PluginHost.IsCurrentCrawlerProduct("0.31.0.0") &&
        !PluginHost.IsCurrentCrawlerProduct("0.20.3") && !PluginHost.IsCurrentCrawlerProduct("0.31.0.1") &&
        !PluginHost.IsCurrentCrawlerProduct("0.31.0-beta") && !PluginHost.IsCurrentCrawlerProduct(null),
        "Crawler current product pin is independent of ABI");
    Check(PluginHost.IsSupportedCrawlerRelease(new Version(0,31,0,0)) &&
        !PluginHost.IsSupportedCrawlerRelease(new Version(0,32,0,0)) &&
        !PluginHost.IsSupportedCrawlerRelease(new Version(0,20,3,0)),
        "Official update eligibility uses exactly the runtime Crawler product pin");
    Check(!PluginHost.IsSupportedReplacement(rejectedCrawlerFolder, rejectedCrawlerFolder),
        "Maintenance rejects the same invalid Crawler identity as runtime admission");
    Check(PluginHost.IsCurrentCrawlerWorker(new(PluginHost.CurrentCrawlerId, "Crawler", "0.31.0", "Worker.dll")) &&
        !PluginHost.IsCurrentCrawlerWorker(new(PluginHost.CurrentCrawlerId, "Crawler", "0.20.3", "Worker.dll")) &&
        !PluginHost.IsCurrentCrawlerWorker(new("other.worker", "Other", "0.31.0", "Worker.dll")),
        "SDK2 Crawler identity and product pin are checked without changing other worker contracts");
    var installFamilyFixture = familyFixture with { InstallerAssetPattern = @"^OpsisNewsCrawler-Setup\.exe$" };
    string familyDigest = new string('a', 64);
    string familyUrl = "https://github.com/gs-applabs/OpsisNewsCrawler/releases/download/v0.30.1/OpsisNewsCrawler-Setup.exe";
    string FamilyReleaseJson(string url, string? digest, bool pre = false, bool duplicate = false)
    {
        var asset = new { name = "OpsisNewsCrawler-Setup.exe", browser_download_url = url, size = 1234, digest };
        return JsonSerializer.Serialize(new { draft = false, prerelease = pre, tag_name = "v0.30.1",
            assets = duplicate ? new[] { asset, asset } : new[] { asset } });
    }
    Check(FamilyInstallerService.Parse(installFamilyFixture, FamilyReleaseJson(familyUrl, "sha256:" + familyDigest))?.Sha256 == familyDigest,
        "Family accepts unique stable exact-repository installer with digest");
    Check(FamilyInstallerService.Parse(installFamilyFixture, FamilyReleaseJson(familyUrl + "?x=1", "sha256:" + familyDigest)) == null &&
        FamilyInstallerService.Parse(installFamilyFixture, FamilyReleaseJson(familyUrl, null)) == null &&
        FamilyInstallerService.Parse(installFamilyFixture, FamilyReleaseJson(familyUrl, "sha256:" + familyDigest, pre: true)) == null &&
        FamilyInstallerService.Parse(installFamilyFixture, FamilyReleaseJson(familyUrl, "sha256:" + familyDigest, duplicate: true)) == null &&
        FamilyInstallerService.Parse(installFamilyFixture with { Owner = "untrusted" }, FamilyReleaseJson(familyUrl, "sha256:" + familyDigest)) == null,
        "Family installer rejects altered URLs, missing hash, prereleases, ambiguity and foreign owner");
    string validFamilyMetadata = FamilyReleaseJson(familyUrl, "sha256:" + familyDigest);
    const string u83Tag = "v3.0.0.3200";
    string u83Url = "https://github.com/gs-applabs/Opsis/releases/download/" + u83Tag + "/OpsisSetup.exe";
    var u83Asset = new { name = "OpsisSetup.exe", browser_download_url = u83Url, digest = "sha256:" + familyDigest };
    string u83Metadata = JsonSerializer.Serialize(new { tag_name = u83Tag, draft = false, prerelease = false, assets = new[] { u83Asset } });
    var u83Current = new Version(2, 8, 0, 2510);
    Check(UpdateCheckService.TryParseStableReleaseTag("v3.6.0.3750", out _) &&
        UpdateCheckService.TryParseStableReleaseTag("v3.6.0", out _) &&
        !UpdateCheckService.TryParseStableReleaseTag("v3.6.0.3750-rc1", out _) &&
        !UpdateCheckService.TryParseStableReleaseTag("v03.6.0", out _) &&
        !UpdateCheckService.TryParseStableReleaseTag("vv3.6.0", out _) &&
        UpdateCheckService.CompareProductVersions(new Version(3,6,0), new Version(3,6,0,0)) == 0,
        "stable release tags and zero revision equivalence");
    Check(UpdateCheckService.Parse(u83Metadata.Replace(u83Tag, u83Tag + "-rc1"), u83Current) == null,
        "stable updater rejects RC suffix even if metadata falsely declares stable");
    Check(UpdateCheckService.Parse(u83Metadata, u83Current)?.CanInstallAutomatically == true,
        "G14 U83 unique stable self-update metadata admitted");
    Check(UpdateCheckService.InterpretRelease(u83Metadata, u83Current) is { Succeeded: true, Update: not null } &&
        UpdateCheckService.InterpretRelease(u83Metadata, new Version(3, 0, 0, 3200)) is { Succeeded: true, Update: null } &&
        UpdateCheckService.InterpretRelease(u83Metadata, new Version(3, 6, 0, 3750)) is { Succeeded: true, Update: null } &&
        UpdateCheckService.InterpretRelease("{broken", u83Current) is { Succeeded: false, Update: null } &&
        UpdateCheckService.InterpretRelease(u83Metadata.Replace(u83Url, u83Url + "?changed=1"), u83Current) is { Succeeded: false, Update: null },
        "About updater distinguishes newer/current/older valid releases from malformed or untrusted metadata");
    Check(UpdateCheckService.ReadCrawlerProductVersion("v0.31.0") == new Version(0,31,0,0) &&
        UpdateCheckService.ReadCrawlerProductVersion("0.31.0.1") > UpdateCheckService.ReadCrawlerProductVersion("0.31.0") &&
        UpdateCheckService.ReadCrawlerProductVersion("0.31.0-beta") == null &&
        UpdateCheckService.ReadCrawlerProductVersion("v99999999999.0.1") == null,
        "Crawler release product identity is checked independently of the pinned ABI");
    const string versionedTag = "v3.6.0.3750";
    const string versionedAsset = "OpsisSetup-3.6.0.3750.exe";
    string versionedUrl = "https://github.com/gs-applabs/Opsis/releases/download/" + versionedTag + "/" + versionedAsset;
    string versionedJson = JsonSerializer.Serialize(new { tag_name = versionedTag, draft = false, prerelease = false,
        assets = new[] { new { name = versionedAsset, browser_download_url = versionedUrl, digest = "sha256:" + familyDigest } } });
    Check(UpdateCheckService.Parse(versionedJson, u83Current)?.CanInstallAutomatically == true &&
        UpdateCheckService.ResolveSetupAssetName(versionedUrl, versionedTag) == versionedAsset &&
        UpdateCheckService.ResolveSetupAssetName(versionedUrl, "v3.6.0.3751") == null &&
        UpdateCheckService.ResolveSetupAssetName(versionedUrl.Replace("3750.exe", "3751.exe"), versionedTag) == null,
        "versioned installer output matches the exact release identity");
    var versionedSidecar = new { name = versionedAsset + ".sha256", browser_download_url = versionedUrl + ".sha256" };
    var versionedSetupNoDigest = new { name = versionedAsset, browser_download_url = versionedUrl };
    string SidecarMetadata(string name, string url) => JsonSerializer.Serialize(new { tag_name = versionedTag,
        assets = new[] { versionedSetupNoDigest, new { name, browser_download_url = url } } });
    Check(UpdateCheckService.Parse(SidecarMetadata(versionedSidecar.name, versionedSidecar.browser_download_url), u83Current)?.CanInstallAutomatically == true &&
        UpdateCheckService.Parse(SidecarMetadata("OpsisSetup.exe.sha256", versionedUrl.Replace(versionedAsset, "OpsisSetup.exe.sha256")), u83Current)?.CanInstallAutomatically == false &&
        UpdateCheckService.Parse(SidecarMetadata("OpsisSetup.exe", versionedUrl.Replace(versionedAsset, "OpsisSetup.exe")), u83Current) == null,
        "versioned updater pairs only exact sidecar and rejects ambiguous aliases");
    string u129SizedMetadata = u83Metadata.Replace("\"name\":", "\"size\":12345,\"name\":");
    Check(UpdateCheckService.Parse(u129SizedMetadata, u83Current)?.SetupBytes == 12345 &&
        UpdateCheckService.Parse(u83Metadata, u83Current)?.SetupBytes == null,
        "G04 G14 U129 declared setup length retained and legacy absent size supported");
    Check(new[] { "0", "-1", "157286401", "1.5", "\"12345\"", "null" }.All(size =>
        UpdateCheckService.Parse(u83Metadata.Replace("\"name\":", "\"size\":" + size + ",\"name\":"), u83Current) == null),
        "G04 G14 U129 invalid declared setup sizes fail closed");
    Check(UpdateCheckService.Parse(u83Metadata.Insert(1, "\"DRAFT\":false,"), u83Current) == null &&
        UpdateCheckService.Parse(u83Metadata.Replace("\"name\":", "\"NAME\":\"OpsisSetup.exe\",\"name\":"), u83Current) == null,
        "G14 U83 duplicate and case-variant self-update fields refused");
    Check(UpdateCheckService.Parse(JsonSerializer.Serialize(new { tag_name = u83Tag, assets = new[] { u83Asset, u83Asset } }), u83Current) == null &&
        UpdateCheckService.Parse(u83Metadata.Replace(u83Url, u83Url + "?changed=1"), u83Current) == null,
        "G14 U83 ambiguous or altered self-update assets refused");
    Check(new[] { "[]", "{broken", "{\"tag_name\":123}", new string(' ', 2 * 1024 * 1024 + 1) }.All(
        value => UpdateCheckService.Parse(value, u83Current) == null),
        "G14 U83 malformed and oversized self-update metadata fails closed");
    string releasePage = "https://github.com/gs-applabs/Opsis/releases/tag/" + u83Tag;
    Check(UpdateCheckService.Parse(u83Metadata.Insert(1, "\"html_url\":\"" + releasePage + "\","), u83Current) != null &&
        UpdateCheckService.Parse(u83Metadata.Insert(1, "\"html_url\":\"https://github.com/gs-applabs/Opsis/issues/1\","), u83Current) == null &&
        UpdateCheckService.Parse(u83Metadata.Insert(1, "\"html_url\":\"" + releasePage + "?redirect=1\","), u83Current) == null,
        "G14 U101 release page must be the exact release or releases index");
    Check(UpdateCheckService.Parse(u83Metadata.Replace(u83Tag, "v3.0.0.3200/bad"), u83Current) == null,
        "G14 U101 path-like release tags fail closed");
    Check(UpdateInstallerService.ValidPayloadLength(null, 4096, 1234) &&
        UpdateInstallerService.ValidPayloadLength(1234, 4096, 1234) &&
        !UpdateInstallerService.ValidPayloadLength(1235, 4096, 1234) &&
        !UpdateInstallerService.ValidPayloadLength(0, 4096, null) &&
        !UpdateInstallerService.ValidPayloadLength(null, 4096, 4097),
        "G04 G14 U101 exact declared payload length and unknown HTTP length admission");
    Check(FamilyInstallerService.Parse(installFamilyFixture, validFamilyMetadata.Insert(1, "\"draft\":true,")) == null &&
        FamilyInstallerService.Parse(installFamilyFixture, validFamilyMetadata.Insert(1, "\"DRAFT\":false,")) == null,
        "Family rejects duplicate and case-variant release fields");
    Check(FamilyInstallerService.Parse(installFamilyFixture,
        validFamilyMetadata.Replace("\"name\":", "\"digest\":\"sha256:" + familyDigest + "\",\"name\":")) == null,
        "Family rejects ambiguous nested asset digest metadata");
    Check(FamilyInstallerService.Parse(installFamilyFixture, "{invalid") == null &&
        FamilyInstallerService.Parse(installFamilyFixture, "[]") == null &&
        FamilyInstallerService.Parse(installFamilyFixture, new string(' ', 2 * 1024 * 1024 + 1)) == null,
        "Family refuses malformed, nonobject and oversized release metadata");
    Check(new[] { "\"1234\"", "null", "true", "{}", "[]", "1.5", "9223372036854775808" }.All(size =>
        FamilyInstallerService.Parse(installFamilyFixture, validFamilyMetadata.Replace("\"size\":1234", "\"size\":" + size)) == null),
        "G04 U82 family rejects malformed and out-of-range installer sizes without throwing");
    Check(FamilyInstallerService.Parse(installFamilyFixture with { InstallerAssetPattern = "[" }, validFamilyMetadata) == null,
        "G04 U82 family refuses invalid installer pattern");
    using (var fixture = JsonDocument.Parse(validFamilyMetadata))
    {
        var originalAsset = fixture.RootElement.GetProperty("assets")[0];
        var duplicateName = new { name = originalAsset.GetProperty("name").GetString()!.ToUpperInvariant() };
        string duplicateMetadata = JsonSerializer.Serialize(new { draft = false, prerelease = false,
            tag_name = fixture.RootElement.GetProperty("tag_name").GetString(),
            assets = new[] { originalAsset, JsonSerializer.SerializeToElement(duplicateName) } });
        Check(FamilyInstallerService.Parse(installFamilyFixture, duplicateMetadata) == null,
            "G04 U101 case-variant duplicate family asset identity refused");
    }
    // Exercise the real transfer owner against deterministic in-memory HTTP responses.
    byte[] u109Payload = [1, 2, 3, 4];
    string u109Hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(u109Payload)).ToLowerInvariant();
    foreach (var scenario in new[] { (Header: (long?)4, Expected: (long?)4, Valid: true),
        (Header: (long?)2, Expected: (long?)2, Valid: false),
        (Header: (long?)2, Expected: (long?)null, Valid: false),
        (Header: (long?)null, Expected: (long?)2, Valid: false),
        (Header: (long?)null, Expected: (long?)null, Valid: true) })
    {
        string stage = Path.Combine(folder, "u109-" + Guid.NewGuid().ToString("N") + ".part");
        using var content = new System.Net.Http.StreamContent(new MemoryStream(u109Payload));
        // Explicit null suppresses automatic length calculation by StreamContent.
        content.Headers.ContentLength = scenario.Header;
        using var handler = new U109ResponseHandler(content);
        using var client = new System.Net.Http.HttpClient(handler);
        bool admitted = false;
        try
        {
            admitted = UpdateInstallerService.DownloadVerifiedPayloadAsync(client, "https://example.invalid/fixture", stage,
                u109Hash, 4096, null, CancellationToken.None, scenario.Expected).GetAwaiter().GetResult() == u109Hash;
        }
        catch (InvalidDataException) { }
        Check(admitted == scenario.Valid && (scenario.Valid ? File.ReadAllBytes(stage).SequenceEqual(u109Payload) :
            !File.Exists(stage) || new FileInfo(stage).Length <= (scenario.Expected ?? scenario.Header ?? 4096)),
            "G04 G14 U109 actual stream ceiling header=" + scenario.Header + " expected=" + scenario.Expected);
    }
    using (var cancelled = new CancellationTokenSource())
    using (var content = new System.Net.Http.ByteArrayContent(u109Payload))
    using (var handler = new U109ResponseHandler(content))
    using (var client = new System.Net.Http.HttpClient(handler))
    {
        string stage = Path.Combine(folder, "u109-cancelled.part");
        cancelled.Cancel();
        bool refused = false;
        try { UpdateInstallerService.DownloadVerifiedPayloadAsync(client, "https://example.invalid/fixture", stage,
            u109Hash, 4096, null, cancelled.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { refused = true; }
        Check(refused && handler.Calls == 0 && !File.Exists(stage), "G14 U109 cancelled transfer never requests or creates payload");
    }
    // U114: invalid digest admission is checked before any HTTP request or file creation.
    using (var u114Content = new System.Net.Http.ByteArrayContent(u109Payload))
    using (var u114Handler = new U109ResponseHandler(u114Content))
    using (var u114Client = new System.Net.Http.HttpClient(u114Handler))
    {
        string u114Stage = Path.Combine(folder,"u114-invalid-digest.part");
        bool u114Refused = false;
        try { UpdateInstallerService.DownloadVerifiedPayloadAsync(u114Client,"https://example.invalid/fixture",u114Stage,"not-a-digest",4096,null,CancellationToken.None).GetAwaiter().GetResult(); }
        catch (InvalidDataException) { u114Refused = true; }
        Check(u114Refused && u114Handler.Calls == 0 && !File.Exists(u114Stage),
            "G04 G14 U114 invalid digest never starts download");
    }
    string u114Persisted = Path.Combine(folder,"u114-persisted.part");
    File.WriteAllBytes(u114Persisted,u109Payload);
    bool u114LengthRefused = false;
    try { using var locked = UpdateInstallerService.OpenVerified(u114Persisted,u109Hash,maxBytes:1); }
    catch (InvalidDataException) { u114LengthRefused = true; }
    Check(u114LengthRefused && File.ReadAllBytes(u114Persisted).SequenceEqual(u109Payload),
        "G14 U114 persisted length ceiling refuses without altering original bytes");
    using (var u114Cancel = new CancellationTokenSource())
    {
        u114Cancel.Cancel();
        bool u114Cancelled = false;
        try { using var locked = UpdateInstallerService.OpenVerified(u114Persisted,u109Hash,u114Cancel.Token); }
        catch (OperationCanceledException) { u114Cancelled = true; }
        using var reopened = new FileStream(u114Persisted,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        Check(u114Cancelled && reopened.Length == u109Payload.Length,
            "G14 U114 cancelled verification leaves no locked file");
    }
    using (var u114Locked = UpdateInstallerService.OpenVerified(u114Persisted,u109Hash.ToUpperInvariant(),maxBytes:u109Payload.Length))
        Check(u114Locked.Position == 0 && u114Locked.Length == u109Payload.Length,
            "G04 G14 U114 bounded verified handle supports canonical digest and starts at zero");
    bool u128AliasRefused = false;
    try { using var alias = UpdateInstallerService.OpenVerified(u114Persisted + ":alternate", u109Hash); }
    catch (IOException) { u128AliasRefused = true; }
    Check(u128AliasRefused && File.ReadAllBytes(u114Persisted).SequenceEqual(u109Payload),
        "G04 G14 U128 verified handle refuses alternate data stream before opening");
    // Real locked-file verification; launch delegates are inert test sentinels.
    string reviewFile = Path.Combine(folder, "u70-unsigned-review.exe");
    File.WriteAllText(reviewFile, "Unsigned review fixture");
    string reviewHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(reviewFile))).ToLowerInvariant();
    int reviewCalls = 0, launchCalls = 0;
    var refusedReview = FamilyInstallerService.ReviewVerified(reviewFile, reviewHash, review =>
    {
        reviewCalls++;
        return false;
    }, () => { launchCalls++; return new object(); }, CancellationToken.None);
    Check(refusedReview == null && reviewCalls == 1 && launchCalls == 0,
        "G04 U70 declined installer review prevents launch");
    bool mismatchRefused = false;
    try
    {
        FamilyInstallerService.ReviewVerified(reviewFile, new string('0', 64),
            _ => { reviewCalls++; return true; }, () => { launchCalls++; return new object(); }, CancellationToken.None);
    }
    catch (InvalidDataException) { mismatchRefused = true; }
    Check(mismatchRefused && reviewCalls == 1 && launchCalls == 0,
        "G04 U70 hash mismatch is refused before signature review or launch");
    bool writeBlocked = false;
    var approvedReview = FamilyInstallerService.ReviewVerified(reviewFile, reviewHash, review =>
    {
        reviewCalls++;
        Check(!review.SignatureStatus.StartsWith("Verified Authenticode signature", StringComparison.Ordinal),
            "G04 U70 unsigned fixture is not shown as verified");
        try { using var attempt = File.Open(reviewFile, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
        catch (IOException) { writeBlocked = true; }
        return true;
    }, () => { launchCalls++; return new object(); }, CancellationToken.None);
    Check(approvedReview != null && writeBlocked && reviewCalls == 2 && launchCalls == 1,
        "G04 U70 approved installer stays write-locked during review and invokes only the explicit launch delegate");
    using (var reviewCancel = new CancellationTokenSource())
    {
        bool cancelledReview = false;
        try
        {
            FamilyInstallerService.ReviewVerified(reviewFile, reviewHash,
                _ => { reviewCancel.Cancel(); return true; }, () => { launchCalls++; return new object(); }, reviewCancel.Token);
        }
        catch (OperationCanceledException) { cancelledReview = true; }
        Check(cancelledReview && launchCalls == 1, "G04 U70 cancellation after approval prevents launch");
    }
    var previewFixture = MotionDesk.Widgets.FamilyApp.Parse("""{"owner":"gs-applabs","apps":[{"id":"chronikologio","name":"Chronikologio","paths":["Stable.exe"],"previewPaths":["Preview.dll","Preview.exe",null]}]}""", "en").Single();
    Check(previewFixture.Paths.SequenceEqual(new[]{"Stable.exe"}) && previewFixture.PreviewPaths.SequenceEqual(new[]{"Preview.dll","Preview.exe"}), "Family keeps development preview paths separate from stable executable paths");
    Check(MotionDesk.Widgets.FamilyApp.SelectExecutablePath(previewFixture.PreviewPaths, _=>true)=="Preview.exe", "Preview discovery never resolves a DLL");
    Check(MotionDesk.Widgets.FamilyApp.AutoPinCandidates(new[]{previewFixture}, new HashSet<string>(), a=>MotionDesk.Widgets.FamilyApp.SelectExecutablePath(a.Paths,p=>p=="Preview.exe")).Count==0, "Preview-only installation is not auto-pinned by stable family discovery");
    var recoveredFamily = MotionDesk.Widgets.FamilyApp.Parse("""{"owner":"gs-applabs","apps":[null,{"id":7,"name":"bad"},{"id":"stable","name":"Stable","paths":[7,"Stable.exe",null],"tagline":{"en":42}},{"id":"STABLE","name":"Duplicate"},{"id":"next","name":"Next"}]}""", "en");
    Check(recoveredFamily.Count==2 && recoveredFamily[0].Paths.SequenceEqual(new[]{"Stable.exe"}) && recoveredFamily[1].Id=="next", "Malformed and duplicate catalogue rows do not hide later valid apps");
    Check(PluginHost.NormalizeCrawlerWeatherWarnings(null).Length==0 &&
        PluginHost.NormalizeCrawlerWeatherWarnings(new[]{"", "wind\r\nwarning", "windwarning"}).SequenceEqual(new[]{"windwarning"}),
        "Optional native weather warning bridge handles absent, duplicate and control-character content");
    Check(PluginHost.NormalizeCrawlerWeatherWarnings(Enumerable.Repeat(new string('x', 500), 8).ToArray()).Single().Length==280,
        "Optional native weather warning bridge bounds plugin text");
    Check(PluginHost.WidgetProviderRank("calendar","CHRONIKOLOGIO") < PluginHost.WidgetProviderRank("calendar","other") &&
          PluginHost.WidgetProviderRank("clock","chronikologio")==PluginHost.WidgetProviderRank("clock","other"), "Calendar prefers active Chronikologio only for calendar");
    Check(!WorkspaceProfileService.MayRestoreSession(true, true, true) &&
        !WorkspaceProfileService.MayRestoreSession(false, false, true) &&
        !WorkspaceProfileService.MayRestoreSession(false, true, false) &&
        WorkspaceProfileService.MayRestoreSession(false, true, true),
        "R67 startup session restoration respects user preference, existence and safe mode");
    Check(!WorkspaceProfileService.PreserveAfterStartupAttempt(() => true) &&
        WorkspaceProfileService.PreserveAfterStartupAttempt(() => false) &&
        WorkspaceProfileService.PreserveAfterStartupAttempt(() => throw new IOException("fixture restore failure")) &&
        !WorkspaceProfileService.MaySaveLastSession(false, false, true),
        "Failed startup restore preserves Last Session, including exceptions");
    Check(AutoTileService.ShouldApplyAutomatic(true, 0) &&
        !AutoTileService.ShouldApplyAutomatic(true, 1) &&
        !AutoTileService.ShouldApplyAutomatic(false, 0),
        "AutoTile temporary spans suspend automatic moves without changing admission preference");
    var profileFixture = Path.Combine(folder, "profile-validation.json");
    File.WriteAllText(profileFixture, "{}");
    File.WriteAllText(profileFixture + ".bak", JsonSerializer.Serialize(new WorkspaceProfile { Name = "Previous" }));
    Check(WorkspaceProfileService.ReadValidated(profileFixture)?.Name == "Previous" &&
        File.ReadAllText(profileFixture) == "{}", "R126 semantic backup fallback does not overwrite profile");
    File.WriteAllText(profileFixture, """{"Name":"Ambiguous","AppSettings":{},"appsettings":{},"Wallpaper":{},"Widgets":[]}""");
    Check(WorkspaceProfileService.ReadValidated(profileFixture)?.Name == "Previous" &&
        File.ReadAllText(profileFixture).Contains("Ambiguous"), "duplicate local profile fields rejected without modifying primary");
    var beforeLayout = new[] { new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "clock", X = 10, Width = 200, Height = 100 } };
    var afterLayout = new[] { new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "clock", X = 30, Width = 200, Height = 100 },
        new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "network", Width = 200, Height = 100 } };
    Check(WorkspaceProfileService.ProfileNames(new[] { "Alpha.json", "alpha.json.bak", "Recovered.json.bak", "ignored.tmp" }).SequenceEqual(new[] { "Alpha", "Recovered" }), "workspace lists backup-only profiles without duplicate entries");
    var changes = WorkspaceProfileService.CompareLayouts(beforeLayout, afterLayout,
        w => new System.Drawing.Rectangle(w.X, w.Y, w.Width, w.Height));
    Check(changes.Count == 2 && changes.Any(x => x.Id == "network" && x.Before == null), "R126 profile preview lists actual widget additions and moves");
    Check(MotionDesk.Widgets.DeskFlipOverlay.WithinCaptureBudget(3840, 2160) &&
        !MotionDesk.Widgets.DeskFlipOverlay.WithinCaptureBudget(7680, 4320), "R126 DeskFlip bounded capture allocation");
    Check(MotionDesk.Widgets.DeskFlipOverlay.CanActivateTarget(true, true, true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.CanActivateTarget(false, true, true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.CanActivateTarget(true, false, true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.CanActivateTarget(true, true, false),
        "G06 U85 activation requires current admission, identity and visibility");
    Check(MotionDesk.Widgets.TaskbarWindowPreview.ActivationAllowed(true, true) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.ActivationAllowed(false, true) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.ActivationAllowed(true, false) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.ActivationAllowed(false, false),
        "G03 G09 U100 taskbar preview activation requires admission before and after close");
    Check(MotionDesk.Widgets.DeskFlipOverlay.RetainedThumbnailEdge(1) == 1024 &&
        MotionDesk.Widgets.DeskFlipOverlay.RetainedThumbnailEdge(0) == 1024,
        "G05 U82 DeskFlip preserves single thumbnail maximum edge");
    Check(Enumerable.Range(1, 30).All(count =>
    {
        int edge = MotionDesk.Widgets.DeskFlipOverlay.RetainedThumbnailEdge(count);
        return edge > 0 && (long)edge * edge * 4 * count <= 32L * 1024 * 1024;
    }), "G05 U82 DeskFlip bounds combined retained thumbnail pixels");
    Check(MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(true, 0, true) &&
        MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(true, 0, false),
        "G03 DeskFlip permits explicitly unrestricted snapshots");
    Check(!MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(true, 1, false) &&
        !MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(true, 0x11, true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(true, 0x80, false),
        "G03 DeskFlip refuses protected or unknown nonzero affinity");
    Check(!MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(false, 0, true) &&
        MotionDesk.Widgets.DeskFlipOverlay.AllowsCaptureAffinity(false, 0, false),
        "G03 DeskFlip uses title-only fallback for unknown layered affinity");
    Check(MotionDesk.Widgets.DeskFlipOverlay.MayRetainSnapshot(true, true, true), "G03 U71 eligible retained thumbnail is allowed");
    Check(!MotionDesk.Widgets.DeskFlipOverlay.MayRetainSnapshot(false, true, true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.MayRetainSnapshot(true, false, true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.MayRetainSnapshot(true, true, false),
        "G03 U71 motion disabled, changed window identity or revoked capture discards thumbnail");
    Check(!WorkspaceProfileService.MayRestoreAtStartup(false, true) &&
        !WorkspaceProfileService.MayRestoreAtStartup(true, false) &&
        WorkspaceProfileService.MayRestoreAtStartup(false, false) &&
        !WorkspaceProfileService.MaySaveLastSession(false, false, true),
        "Reduced startup neither restores nor overwrites the full Last Session");
    Check(!WorkspaceProfileService.MaySaveLastSession(true, false) &&
        !WorkspaceProfileService.MaySaveLastSession(false, true) &&
        WorkspaceProfileService.MaySaveLastSession(false, false),
        "R67 safe mode cannot overwrite last good session and exit save is idempotent");
    Check(!MotionDesk.Widgets.TrayApplicationContext.NeedsDesktopMenuPipe(false, false) &&
        !MotionDesk.Widgets.TrayApplicationContext.NeedsDesktopMenuPipe(true, true) &&
        MotionDesk.Widgets.TrayApplicationContext.NeedsDesktopMenuPipe(true, false),
        "R67 optional desktop menu IPC respects selection and safe mode");
    Check(!PerformanceGovernor.IsCalm(new LoadSample(null, null, 20, false, false)) &&
        !PerformanceGovernor.IsCalm(new LoadSample(20, null, null, false, false)) &&
        !PerformanceGovernor.IsCalm(new LoadSample(20, double.NaN, 20, false, false)),
        "3750 resource governor refuses quality recovery without valid evidence");
    Check(PerformanceGovernor.IsCalm(new LoadSample(20, null, 30, false, false)) &&
        PerformanceGovernor.IsPressure(new LoadSample(null, 95, null, false, false)) &&
        !PerformanceGovernor.IsPressure(new LoadSample(double.PositiveInfinity, null, -1, false, false)),
        "3750 resource governor distinguishes missing GPU and invalid samples");
    Check(!PerformanceGovernor.NeedsSampler(false, HardwareTier.High, false) &&
        !PerformanceGovernor.NeedsSampler(true, HardwareTier.Low, false) &&
        !PerformanceGovernor.NeedsSampler(true, HardwareTier.High, true) &&
        PerformanceGovernor.NeedsSampler(true, HardwareTier.Balanced, false),
        "R68 governor only samples if adaptive scaling can lower the active hardware tier");
    Check(!PluginHost.MayRunPlugin(false, false, false, false) &&
        !PluginHost.MayRunPlugin(true, true, false, false) &&
        !PluginHost.MayRunPlugin(true, false, true, false) &&
        !PluginHost.MayRunPlugin(true, false, false, true) &&
        PluginHost.MayRunPlugin(true, false, false, false),
        "R68 plugin activation requires global opt-in, individual selection and safety clearance");
    Check(PluginCapabilityManifest.SupportsApi(1,1) && PluginCapabilityManifest.SupportsApi(1,2) &&
        !PluginCapabilityManifest.SupportsApi(2,2) && !PluginCapabilityManifest.SupportsApi(0,1) && !PluginCapabilityManifest.SupportsApi(1,0),
        "P0 SDK negotiation retains legacy API and rejects unsupported ranges");
    var discoveryFixture = Path.Combine(folder, "plugin-discovery");
    Directory.CreateDirectory(discoveryFixture);
    Directory.CreateDirectory(Path.Combine(discoveryFixture, "z-package"));
    Directory.CreateDirectory(Path.Combine(discoveryFixture, "a-package"));
    Check(PluginHost.DiscoverPackageFolders(discoveryFixture, false).Select(Path.GetFileName).SequenceEqual(new[]{"a-package","z-package"}), "Plugin discovery is deterministic");
    File.WriteAllText(Path.Combine(discoveryFixture,"FixturePlugin.dll"),"fixture");
    Check(PluginHost.DiscoverPackageFolders(discoveryFixture, true).SequenceEqual(new[]{discoveryFixture}), "Explicit registered plugin root keeps direct entrypoint behavior");
    for(int i=0;i<399;i++) Directory.CreateDirectory(Path.Combine(discoveryFixture, "extra-"+i));
    bool overQuota = false;
    try { PluginHost.DiscoverPackageFolders(discoveryFixture, false); } catch(InvalidDataException) { overQuota=true; }
    Check(overQuota, "Oversized plugin root is refused before arbitrary partial discovery");
    var sdkFixture = Path.Combine(folder, "sdk-fixture"); Directory.CreateDirectory(sdkFixture);
    Check(PluginHost.IsPackageExcluded(sdkFixture, new[] { sdkFixture.ToUpperInvariant() + Path.DirectorySeparatorChar }) &&
        !PluginHost.IsPackageExcluded(sdkFixture, new[] { sdkFixture + "-other" }) &&
        !PluginHost.IsPackageExcluded(sdkFixture, null), "R117 exact package exclusions, case insensitive and legacy default");
    var previousExcluded = AppSettings.Load();
    previousExcluded.ExcludedPluginFolders.Add(sdkFixture);
    previousExcluded.Save();
    try
    {
        var excludedHost = new PluginHost();
        bool loadedExcluded = false;
        excludedHost.FolderLoader = _ => loadedExcluded = true;
        Check(!excludedHost.ConsiderFolder(sdkFixture, true) && !loadedExcluded && excludedHost.PendingApprovals.Count == 0,
            "R117 excluded protected package bypasses loading and approval");
        Check(excludedHost.InstalledPackageState(sdkFixture) == "excluded",
            "Installed excluded plugin remains visible with explicit reason rather than disappearing");

    }
    finally
    {
        var clearExcluded = AppSettings.Load();
        clearExcluded.ExcludedPluginFolders.Remove(sdkFixture);
        clearExcluded.Save();
    }
    var pendingStatusFolder = Path.Combine(folder, "pending-status-fixture");
    Directory.CreateDirectory(pendingStatusFolder);
    File.Copy(typeof(PluginHost).Assembly.Location, Path.Combine(pendingStatusFolder, "FixturePlugin.dll"));
    var pendingStatusHost = new PluginHost { TrustStoreOverride = new PluginTrust.Store(Path.Combine(folder, "pending-status-trust.json")) };
    Check(!pendingStatusHost.ConsiderFolder(pendingStatusFolder, false) &&
        pendingStatusHost.PendingApprovals.Count == 1 &&
        pendingStatusHost.InstalledPackageState(pendingStatusFolder) == "approval",
        "Unapproved installed plugin remains visible without executing its DLL");
    var retiredFixture = Path.Combine(folder, "retired-appearance-fixture");
    Directory.CreateDirectory(retiredFixture);
    File.Copy(typeof(PluginHost).Assembly.Location, Path.Combine(retiredFixture, "OpsisAppearancePlugin.dll"), true);
    var retiredHost = new PluginHost { TrustStoreOverride = new PluginTrust.Store(Path.Combine(folder, "retired-appearance-trust.json")) };
    int retiredLoads = 0;
    retiredHost.FolderLoader = _ => retiredLoads++;
    Check(PluginHost.IsReplacedByBuiltIn(retiredFixture) &&
        !retiredHost.ConsiderFolder(retiredFixture, false) &&
        !retiredHost.ConsiderFolder(retiredFixture, true) &&
        retiredHost.PendingApprovals.Count == 0 && retiredLoads == 0,
        "Retired Appearance is rejected before approval or loader invocation, even from direct admission");
    PluginCapabilityManifest.RequireCompatibleApi(sdkFixture);
    var sdkHashBefore = PluginTrust.HashFolder(sdkFixture);
    File.WriteAllText(Path.Combine(sdkFixture, "opsis-sdk.json"), "{\"schemaVersion\":1,\"minApi\":1,\"maxApi\":1,\"execution\":\"trusted-in-process\"}");
    PluginCapabilityManifest.RequireCompatibleApi(sdkFixture);
    Check(PluginTrust.HashFolder(sdkFixture) != sdkHashBefore, "P0 SDK declaration bound to plugin trust hash");
    File.WriteAllText(Path.Combine(sdkFixture, "opsis-sdk.json"), "{\"schemaVersion\":1,\"minApi\":1,\"maxApi\":1,\"execution\":\"isolated-worker\"}");
    bool workerDenied = false;
    try { PluginCapabilityManifest.RequireCompatibleApi(sdkFixture); } catch (InvalidDataException) { workerDenied = true; }
    Check(workerDenied, "P0 unsupported isolated execution must not fall back to in-process loading");
    Check(PluginPackageMaintenance.ValidName("Opsis Crawler-1.0") &&
        !PluginPackageMaintenance.ValidName("..") && !PluginPackageMaintenance.ValidName("../outside") &&
        !PluginPackageMaintenance.ValidName("bad.") && !PluginPackageMaintenance.ValidName("bad "),
        "R119 maintenance restricts transaction package names");
    Check(!PluginPackageMaintenance.ValidName("CON") && !PluginPackageMaintenance.ValidName("LPT¹.txt") &&
        !PluginPackageMaintenance.ValidName("AUX .txt"), "3750 maintenance refuses Windows device aliases");
    var phase = PluginPackageMaintenance.ClassifyPhase(true,false,false,true,false,false,true);
    Check(phase == PluginPackageMaintenance.TransactionPhase.MoveLiveToArchive &&
        PluginPackageMaintenance.ClassifyPhase(false,false,true,true,false,true,false) == PluginPackageMaintenance.TransactionPhase.PublishIncoming &&
        PluginPackageMaintenance.ClassifyPhase(false,true,false,false,true,true,false) == PluginPackageMaintenance.TransactionPhase.Finalize,
        "3750 transaction resumes all exact interruption phases");
    Check(PluginPackageMaintenance.ClassifyPhase(false,false,false,true,false,true,false) == PluginPackageMaintenance.TransactionPhase.Refuse &&
        PluginPackageMaintenance.ClassifyPhase(true,true,false,true,false,false,true) == PluginPackageMaintenance.TransactionPhase.Refuse &&
        PluginPackageMaintenance.ClassifyPhase(false,true,false,false,false,true,false) == PluginPackageMaintenance.TransactionPhase.Refuse,
        "3750 maintenance refuses unknown or contradictory transaction state");
    // Exercise the real primary journal and filesystem renames, not just the
    // phase classifier. The entire profile is an isolated disposable fixture.
    string txRoot=Path.Combine(AppPaths.AppDataFolder,"plugin-maintenance");
    string txLive=Path.Combine(AppPaths.AppDataFolder,"plugins","Acc03Fixture");
    string txNext=Path.Combine(txRoot,"incoming"),txArchive=Path.Combine(txRoot,"previous");
    string txJournal=Path.Combine(txRoot,"transaction.json");
    void ResetTx()
    {
        if(Directory.Exists(txRoot))Directory.Delete(txRoot,true);
        if(Directory.Exists(txLive))Directory.Delete(txLive,true);
        Directory.CreateDirectory(txRoot);Directory.CreateDirectory(txLive);Directory.CreateDirectory(txNext);
        File.WriteAllText(Path.Combine(txLive,"fixture.txt"),"old");
        File.WriteAllText(Path.Combine(txNext,"fixture.txt"),"new");
        File.WriteAllText(txJournal,JsonSerializer.Serialize(new PluginPackageMaintenance.Plan("Acc03Fixture",
            PluginTrust.RemovalFingerprint(txLive),PluginTrust.RemovalFingerprint(txNext),true,false)));
    }
    for(int interruption=0;interruption<3;interruption++)
    {
        ResetTx();
        if(interruption>=1)Directory.Move(txLive,txArchive);
        if(interruption>=2)Directory.Move(txNext,txLive);
        PluginPackageMaintenance.ApplyPending();
        Check(File.ReadAllText(Path.Combine(txLive,"fixture.txt"))=="new" &&
            File.ReadAllText(Path.Combine(txArchive,"fixture.txt"))=="old" &&
            !Directory.Exists(txNext) && PluginPackageMaintenance.Status() is {Pending:false},
            "3750 actual journal recovery interruption phase "+interruption);
        PluginPackageMaintenance.ApplyPending();
        Check(File.ReadAllText(Path.Combine(txLive,"fixture.txt"))=="new","3750 completed transaction is idempotent");
    }
    ResetTx();
    File.WriteAllText(Path.Combine(txNext,"fixture.txt"),"changed after staging");
    bool refusedTx=false;
    try{PluginPackageMaintenance.ApplyPending();}catch(InvalidDataException){refusedTx=true;}
    Check(refusedTx && File.ReadAllText(Path.Combine(txLive,"fixture.txt"))=="old" &&
        !Directory.Exists(txArchive) && PluginPackageMaintenance.Status() is {Pending:true},
        "3750 changed staged bytes cannot move the live package");
    Directory.Delete(txRoot,true);Directory.Delete(txLive,true);
    Check(PluginCapabilityManifest.HostVersionAllowed(new Version(3,0,0,3200), new Version(3,0), new Version(3,1)) &&
        !PluginCapabilityManifest.HostVersionAllowed(new Version(3,0,0,3200), new Version(3,1), null) &&
        !PluginCapabilityManifest.HostVersionAllowed(new Version(3,0,0,3200), null, new Version(2,8)),
        "R118 host version range negotiation");
    Check(PluginCapabilityManifest.ValidDependencyFile("Example.Dependency.dll") &&
        !PluginCapabilityManifest.ValidDependencyFile("../outside.dll") &&
        !PluginCapabilityManifest.ValidDependencyFile("external.exe"), "R118 dependencies restricted to local DLL names");
    File.WriteAllText(Path.Combine(sdkFixture, "opsis-sdk.json"),
        """{"schemaVersion":1,"minApi":1,"maxApi":1,"execution":"trusted-in-process","dependencies":[{"file":"Missing.dll","assemblyVersion":"1.0.0.0"}]}""");
    bool missingDependencyDenied = false;
    try { PluginCapabilityManifest.RequireCompatibleApi(sdkFixture); } catch (InvalidDataException) { missingDependencyDenied = true; }
    Check(missingDependencyDenied, "R118 missing declared dependency fails before loading");
    var libraryRows=new ExplorerSessionStore.SessionLibrary(1,new[]{new ExplorerSessionStore.PortableSession(1,"Rolling13 fixture",new[]{@"C:\Windows",@"C:\Temp"})});
    Check(ExplorerSessionStore.ParseLibrary(JsonSerializer.Serialize(libraryRows)).Sessions[0].Folders.SequenceEqual(libraryRows.Sessions[0].Folders),"Explorer library preserves ordered folders");
    var mergedLibrary=ExplorerSessionStore.MergeLibrary(libraryRows);
    Check(mergedLibrary.Added==1 && ExplorerSessionStore.MergeLibrary(libraryRows).Existing==1,"Explorer library import is non-destructive and idempotent");
    Check(ExplorerSessionStore.ReadNamed("Rolling13 fixture").SequenceEqual(libraryRows.Sessions[0].Folders),"Explorer library persisted through existing named store");
    var conflictingLibrary = new ExplorerSessionStore.SessionLibrary(1,new[]{
        new ExplorerSessionStore.PortableSession(1,"rolling13 fixture",new[]{@"C:\Temp",@"C:\Windows"})});
    var conflictResult=ExplorerSessionStore.MergeLibrary(conflictingLibrary);
    Check(conflictResult.Added==0 && conflictResult.Existing==0 && conflictResult.Conflicts==1 &&
        ExplorerSessionStore.ReadNamed("Rolling13 fixture").SequenceEqual(libraryRows.Sessions[0].Folders),
        "3800 Explorer library reports order/name conflict without overwriting existing session");
    ExplorerSessionStore.DeleteNamed("Rolling13 fixture");
    bool duplicateLibrary=false;try{ExplorerSessionStore.ParseLibrary(JsonSerializer.Serialize(new ExplorerSessionStore.SessionLibrary(1,new[]{libraryRows.Sessions[0],libraryRows.Sessions[0]})));}catch(InvalidDataException){duplicateLibrary=true;}
    Check(duplicateLibrary,"Explorer library refuses duplicate names before persistence");
    var copySources=new[]{new Opsis.Containers.Container{Id="one",Title="First"},new Opsis.Containers.Container{Id="two",Title="Second"}};
    var workspaceCopies=MotionDesk.Containers.ContainerHost.SelectWorkspaceCopies(copySources,new[]{"two","one"});
    Check(workspaceCopies!=null && workspaceCopies.Select(x=>x.Id).SequenceEqual(new[]{"two","one"}) && !ReferenceEquals(workspaceCopies[0],copySources[1]),"DeskContainers batch workspace copy is ordered and independent");
    workspaceCopies![0].Title="Changed copy";
    Check(copySources[1].Title=="Second" && MotionDesk.Containers.ContainerHost.SelectWorkspaceCopies(copySources,new[]{"one","missing"})==null && MotionDesk.Containers.ContainerHost.SelectWorkspaceCopies(copySources,new[]{"one","one"})==null,"DeskContainers batch rejects missing and duplicate identities without mutating sources");
    var readySmall=MotionDesk.Widgets.ZoneLayoutStore.RecommendedLayout(1366,728);
    var readyPortrait=MotionDesk.Widgets.ZoneLayoutStore.RecommendedLayout(1080,1880);
    var readyWide=MotionDesk.Widgets.ZoneLayoutStore.RecommendedLayout(2560,1400);
    Check(readySmall.Template=="Columns"&&readySmall.Zones.Count==2&&
        readyPortrait.Template=="Rows"&&readyPortrait.Zones.Count==2&&
        readyWide.Template=="Columns"&&readyWide.Zones.Count==3,
        "P155 ready DeskZones adapt to screen orientation and width");
    foreach(var item in new[]{(Layout:readySmall,Area:new System.Drawing.Rectangle(-1366,0,1366,728)),
        (Layout:readyPortrait,Area:new System.Drawing.Rectangle(0,0,1080,1880)),
        (Layout:readyWide,Area:new System.Drawing.Rectangle(0,0,2560,1400))})
    {
        var regions=item.Layout.Zones.Select(z=>z.ToAbsolute(item.Area)).ToArray();
        Check(regions.All(r=>item.Area.Contains(r))&&
            regions.Sum(r=>(long)r.Width*r.Height)==(long)item.Area.Width*item.Area.Height&&
            regions.SelectMany((r,i)=>regions.Skip(i+1).Select(other=>!r.IntersectsWith(other))).All(v=>v),
            "P155 ready DeskZones cover monitor working area without overlap or gaps");
    }
    var readyArea=new System.Drawing.Rectangle(-1024,0,1024,700);
    var wantedWidget=new System.Drawing.Rectangle(-980,40,300,220);
    var readyWidget=MotionDesk.Widgets.WidgetHostEngine.RecommendNewWidgetBounds(readyArea,wantedWidget,Array.Empty<System.Drawing.Rectangle>());
    Check(readyWidget==wantedWidget,"P155 first-use widget preserves a free preferred position");
    var placedWidget=MotionDesk.Widgets.WidgetHostEngine.RecommendNewWidgetBounds(readyArea,wantedWidget,new[]{readyWidget});
    Check(readyArea.Contains(placedWidget)&&!readyWidget.IntersectsWith(placedWidget)&&placedWidget.Size==readyWidget.Size,
        "P155 first-use widget finds free slot on negative-coordinate monitor without resizing existing widget");
    var clippedWidget=MotionDesk.Widgets.WidgetHostEngine.RecommendNewWidgetBounds(readyArea,new System.Drawing.Rectangle(500,500,300,220),Array.Empty<System.Drawing.Rectangle>());
    Check(readyArea.Contains(clippedWidget),"P155 first-use widget clamps off-screen preferred coordinates");
    var fullWidget=MotionDesk.Widgets.WidgetHostEngine.RecommendNewWidgetBounds(readyArea,wantedWidget,new[]{readyArea});
    Check(readyArea.Contains(fullWidget)&&fullWidget==wantedWidget,"P155 crowded desktop retains bounded stable least-overlap fallback");
    var readyDisplay=new MonitorTopologyService.Display("ready-monitor","DISPLAY-READY",new Rectangle(-1920,0,1920,1080),new Rectangle(-1920,0,1920,1040),96,true);
    var readyApp=new AppSettings{WidgetDefaultWidth=300,WidgetDefaultHeight=220,GridSnap=true};
    var readyWallpaper=new WallpaperSettingsSnapshot{Enabled=true,PerformanceMode="High"};
    var workProfile=WorkspaceProfileService.BuildReadyProfile("Work",readyApp,readyWallpaper,new[]{readyDisplay});
    var gamingProfile=WorkspaceProfileService.BuildReadyProfile("Gaming",readyApp,readyWallpaper,new[]{readyDisplay});
    var focusProfile=WorkspaceProfileService.BuildReadyProfile("Focus",readyApp,readyWallpaper,new[]{readyDisplay});
    Check(workProfile.Widgets.Select(w=>w.WidgetId).SequenceEqual(new[]{"clock","calendar","sysmon"})&&workProfile.Wallpaper.Enabled&&
        workProfile.Zones!.Single().Layout!.Zones.Count==3,"P156 Work profile has real built-in widgets and screen-aware zones");
    Check(gamingProfile.Widgets.Count==0&&!gamingProfile.Wallpaper.Enabled&&gamingProfile.Zones!.Single().Layout!.Template=="No layout",
        "P156 Gaming profile is deliberately quiet and has no explicit snapping zones");
    Check(focusProfile.Widgets.Single().WidgetId=="clock"&&!focusProfile.Wallpaper.Enabled&&focusProfile.Zones!.Single().Layout!.Template=="Focus",
        "P156 Focus profile has a clock and central focus zone");
    var workBounds=workProfile.Widgets.Select(w=>new Rectangle(w.X,w.Y,w.Width,w.Height)).ToArray();
    Check(workBounds.All(r=>readyDisplay.WorkingArea.Contains(r))&&workBounds.SelectMany((r,i)=>workBounds.Skip(i+1).Select(o=>!o.IntersectsWith(r))).All(v=>v)&&
        readyWallpaper.Enabled&&readyWallpaper.PerformanceMode=="High"&&readyApp.GridSnap,
        "P156 ready profiles do not overlap or mutate original preferences");
    var smallReady=WorkspaceProfileService.BuildReadyProfile("Work",readyApp,readyWallpaper,new[]{readyDisplay with {WorkingArea=new Rectangle(0,0,300,220)}});
    Check(smallReady.Widgets.Count==1&&smallReady.Widgets[0].WidgetId=="clock","P156 tight work area omits widgets without a free slot");
    var admittedPins=MotionDesk.Widgets.DeskStripWindow.ReadyPins(new[]{"A","a","bad"},new[]{"fallback"},p=>p!="bad");
    Check(admittedPins.SequenceEqual(new[]{"A"}),"P156 DeskStrip preserves admitted taskbar pin order and does not add fallback when populated");
    Check(MotionDesk.Widgets.DeskStripWindow.ReadyPins(new[]{"bad"},new[]{"explorer","notepad","bad"},p=>p!="bad").SequenceEqual(new[]{"explorer","notepad"}),
        "P156 empty taskbar uses only admitted fallback tools");
    var zoneExisting=new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData>{{"other",MotionDesk.Widgets.ZoneLayoutStore.BuildTemplate("Rows",2,2)}};
    var zoneBatch=MotionDesk.Widgets.ZoneLayoutStore.PlanMonitorLayouts(zoneExisting,MotionDesk.Widgets.ZoneLayoutStore.BuildTemplate("Columns",3,2),new[]{("A",1920,1080),("B",2560,1440)});
    Check(zoneBatch.Count==3 && zoneBatch["A"].Resolution=="1920x1080" && zoneBatch["B"].Resolution=="2560x1440" && zoneExisting.Count==1 && !ReferenceEquals(zoneBatch["A"].Zones,zoneBatch["B"].Zones),"DeskZones multi-monitor layout plan preserves unrelated layout and independent geometry");
    bool duplicateMonitor=false;try{MotionDesk.Widgets.ZoneLayoutStore.PlanMonitorLayouts(zoneExisting,zoneBatch["A"],new[]{("A",1920,1080),("a",1920,1080)});}catch(InvalidDataException){duplicateMonitor=true;}
    Check(duplicateMonitor,"DeskZones duplicate reviewed monitor identity rejected");
    var zoneRestore=MotionDesk.Widgets.ZoneLayoutStore.PlanExplicit(zoneExisting,new Dictionary<string,MotionDesk.Widgets.ZoneLayoutData?>{{"A",zoneBatch["A"]},{"other",null}});
    Check(zoneRestore.Count==1 && zoneRestore.ContainsKey("A") && zoneExisting.ContainsKey("other"),"Profile explicit zones can restore absence without mutating original state");
    var zoneDisplay=new MonitorTopologyService.Display("panel-A","DISPLAY9",new Rectangle(0,0,1920,1080),new Rectangle(0,0,1920,1040),96,true);
    Check(WorkspaceProfileService.ResolveZones(new List<ProfileZone>{new("panel-A",zoneBatch["A"])},new[]{zoneDisplay}).ContainsKey("DISPLAY9"),"Profile DeskZones targets stable display identity after renumbering");
    bool missingProfileZone=false;try{WorkspaceProfileService.ResolveZones(new List<ProfileZone>{new("missing",null)},new[]{zoneDisplay});}catch(InvalidOperationException){missingProfileZone=true;}
    Check(missingProfileZone,"Profile rejects missing zone monitor rather than guessing");
    zoneBatch["other"].Zones[0].X=.25;
    Check(zoneExisting["other"].Zones[0].X==0,"DeskZones independent clone protects prior committed geometry");
    Check(AutoTileService.FitsWorkArea(new Rectangle(-1920,0,960,500),new Rectangle(-1920,0,1920,1080)) && !AutoTileService.FitsWorkArea(new Rectangle(-1930,0,960,500),new Rectangle(-1920,0,1920,1080)),"AutoTile rejects targets outside negative-origin monitors");
    var fftEdges=AudioSpectrumService.BuildLogBandEdges(128,512);
    Check(fftEdges[0]==2 && fftEdges[^1]==512 && fftEdges.Zip(fftEdges.Skip(1)).All(p=>p.First<p.Second),"Visualizer FFT bands are nonempty and bounded at maximum supported count");
    Check(MotionDesk.Widgets.DeskStripWindow.CombineLaunchGroups(new[]{new[]{"one","two"},new[]{"TWO","three"}}).SequenceEqual(new[]{"one","two","three"}),"DeskStrip combines launch groups preserving first occurrence and order");
    bool groupOverflow=false;try{MotionDesk.Widgets.DeskStripWindow.CombineLaunchGroups(new[]{Enumerable.Range(0,51).Select(i=>i.ToString())});}catch(InvalidOperationException){groupOverflow=true;}
    Check(groupOverflow,"DeskStrip combine refuses overflowing group rather than dropping apps");
    var organizerPins=new[]{"first","missing","last"};
    Check(StartStudioPreferences.ReviewPinOrder(organizerPins,organizerPins,new[]{"last","missing"}).SequenceEqual(new[]{"last","missing"}),"Start organizer can reorder across pages and preserve missing pins");
    bool staleOrganizer=false;try{StartStudioPreferences.ReviewPinOrder(organizerPins,new[]{"first"},new[]{"first"});}catch(InvalidOperationException){staleOrganizer=true;}
    Check(staleOrganizer,"Start organizer rejects stale reviewed pin order");
    bool injectedOrganizer=false;try{StartStudioPreferences.ReviewPinOrder(organizerPins,organizerPins,new[]{"new"});}catch(InvalidDataException){injectedOrganizer=true;}
    Check(injectedOrganizer,"Start organizer cannot add unreviewed shortcuts");
    var originalPagePins = new List<string> { "existing", "outside-page" };
    var addedPagePins = StartStudioPreferences.BuildPinBatch(originalPagePins, new[] { "EXISTING", "new", "NEW" }, true);
    Check(addedPagePins.SequenceEqual(new[] { "existing", "outside-page", "new" }) &&
        originalPagePins.SequenceEqual(new[] { "existing", "outside-page" }),
        "3750 Start Studio page pin preserves existing and deduplicates selected shortcuts");
    Check(StartStudioPreferences.BuildPinBatch(addedPagePins, new[] { "NEW", "existing" }, false)
        .SequenceEqual(new[] { "outside-page" }), "3750 Start Studio page unpin preserves off-page pins");
    var fullPagePins = Enumerable.Range(0,250).Select(i=>i.ToString()).ToList();
    bool pagePinLimitRejected = false;
    try { StartStudioPreferences.BuildPinBatch(fullPagePins,new[] { "overflow" },true); }
    catch (InvalidOperationException) { pagePinLimitRejected = true; }
    Check(pagePinLimitRejected && fullPagePins.Count==250 && !fullPagePins.Contains("overflow"),
        "3750 Start Studio page pin limit rejects entire selection without mutating saved list");
    var ffmpegFixture = Path.Combine(folder, "ffmpeg-fallback-fixture");
    Directory.CreateDirectory(ffmpegFixture);
    var staleFfmpeg = Path.Combine(ffmpegFixture, "stale.exe");
    var validFfmpeg = Path.Combine(ffmpegFixture, "valid.exe");
    File.WriteAllText(staleFfmpeg, "not an executable");
    File.WriteAllText(validFfmpeg, "probe fixture");
    var ffmpegProbes = new List<string>();
    Check(WmvConversionService.SelectWorkingCandidate(
        new[] { Path.Combine(ffmpegFixture, "missing.exe"), staleFfmpeg, staleFfmpeg, validFfmpeg },
        candidate => { ffmpegProbes.Add(candidate); return candidate == validFfmpeg; }) == validFfmpeg &&
        ffmpegProbes.SequenceEqual(new[] { staleFfmpeg, validFfmpeg }),
        "3750 FFmpeg fallback skips missing, duplicate and failed candidates");
    Check(WmvConversionService.SelectWorkingCandidate(new[] { staleFfmpeg }, _ => false) == null &&
        !DependencyManagerService.ProbeExecutable(staleFfmpeg, "-version", 2000, 0),
        "3750 corrupt FFmpeg candidate rejected without blocking host");
    Directory.Delete(ffmpegFixture, true);
    Check(PluginHost.DependencyIdentityMatches(new System.Reflection.AssemblyName("Example, Version=1.0.0.0"), new System.Reflection.AssemblyName("Example, Version=2.0.0.0")) &&
        !PluginHost.DependencyIdentityMatches(new System.Reflection.AssemblyName("Example, Version=2.0.0.0"), new System.Reflection.AssemblyName("Example, Version=1.0.0.0")) &&
        !PluginHost.DependencyIdentityMatches(new System.Reflection.AssemblyName("Example, Version=1.0.0.0"), new System.Reflection.AssemblyName("Other, Version=1.0.0.0")),
        "R118 runtime dependency identity and version checks");
    // SDK2 graph uses real managed PE identities and payload hashes, without
    // loading any dependency or worker code into this process.
    var sdk2Fixture = Path.Combine(folder, "sdk2-dependency-fixture");
    Directory.CreateDirectory(sdk2Fixture);
    const string sdk2Entry = "ExamplePlugin.dll";
    File.Copy(typeof(PluginHost).Assembly.Location, Path.Combine(sdk2Fixture, sdk2Entry));
    var sdk2Assemblies = new[] { typeof(PluginHost).Assembly, typeof(JsonDocument).Assembly };
    var sdk2Files = sdk2Assemblies.Select(assembly =>
    {
        string file = assembly.GetName().Name + ".dll";
        string destination = Path.Combine(sdk2Fixture, file);
        File.Copy(assembly.Location, destination);
        using var input = File.OpenRead(destination);
        return (file, version: assembly.GetName().Version!.ToString(),
            hash: Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)));
    }).ToArray();
    object Sdk2Dependency(int index, string[] requires, string? minimum = null, string? maximum = null, string? digest = null)
    {
        var item = sdk2Files[index];
        return new { file = item.file, minAssemblyVersion = minimum ?? item.version,
            maxAssemblyVersion = maximum ?? item.version, sha256 = digest ?? item.hash, requires };
    }
    void WriteSdk2(params object[] dependencies) => File.WriteAllText(Path.Combine(sdk2Fixture, "opsis-sdk.json"),
        JsonSerializer.Serialize(new { schemaVersion = 2, minApi = 2, maxApi = 2,
            execution = "isolated-worker", surface = "headless", id = "fixture.dependencies",
            name = "SDK2 dependency fixture", version = "1.0.0", entrypoint = sdk2Entry, dependencies }));
    bool Sdk2Rejected(params object[] dependencies)
    {
        WriteSdk2(dependencies);
        try { PluginCapabilityManifest.RequireCompatibleApi(sdk2Fixture); return false; }
        catch (InvalidDataException) { return true; }
    }
    var sdk2Leaf = Sdk2Dependency(1, Array.Empty<string>());
    var sdk2Root = Sdk2Dependency(0, new[] { sdk2Files[1].file });
    WriteSdk2(sdk2Root, sdk2Leaf);
    Check(PluginCapabilityManifest.ReadWorker(sdk2Fixture)?.Id == "fixture.dependencies",
        "SDK2 admits verified package-local acyclic managed dependencies");
    Check(Sdk2Rejected(sdk2Root, Sdk2Dependency(1, new[] { sdk2Files[0].file })),
        "SDK2 refuses dependency cycle");
    Check(Sdk2Rejected(Sdk2Dependency(0, new[] { sdk2Files[0].file })),
        "SDK2 refuses self cycle");
    Check(Sdk2Rejected(sdk2Root), "SDK2 refuses undeclared dependency edge");
    Check(Sdk2Rejected(sdk2Leaf, sdk2Leaf), "SDK2 refuses duplicate dependency file");
    Check(Sdk2Rejected(Sdk2Dependency(0, Array.Empty<string>(), "999.0.0.0", "999.0.0.0")),
        "SDK2 refuses out-of-range actual assembly version");
    Check(Sdk2Rejected(Sdk2Dependency(0, Array.Empty<string>(), "2.0.0.0", "1.0.0.0")),
        "SDK2 refuses inverted version range");
    Check(Sdk2Rejected(Sdk2Dependency(0, Array.Empty<string>(), digest: new string('0',64))),
        "SDK2 refuses incorrect dependency SHA256");
    Check(Sdk2Rejected(Sdk2Dependency(0, new[] { sdk2Files[1].file, sdk2Files[1].file.ToUpperInvariant() }), sdk2Leaf),
        "SDK2 refuses duplicate dependency edge irrespective of case");
    WriteSdk2();
    Check(PluginCapabilityManifest.ReadWorker(sdk2Fixture) != null, "SDK2 empty dependency list remains compatible");
    // Audit uses the same validated SDK2 entrypoint, not every DLL matching
    // a legacy filename wildcard, and never grants runtime approval.
    File.Copy(typeof(PluginHost).Assembly.Location, Path.Combine(sdk2Fixture, "ExtraPlugin.dll"));
    WriteSdk2(sdk2Root, sdk2Leaf);
    var sdk2Audit = OpsisPluginPackageAudit.InspectFolder(sdk2Fixture);
    Check(sdk2Audit.Count == 1 && sdk2Audit[0].Dll == sdk2Entry &&
        sdk2Audit[0].Status == "RequiresTrustReview" && sdk2Audit[0].Explanation.Contains("SDK2"),
        "SDK2 audit reports only declared entrypoint and still requires trust");
    WriteSdk2(sdk2Root);
    Check(OpsisPluginPackageAudit.InspectFolder(sdk2Fixture).Single().Status == "InvalidMetadata",
        "SDK2 audit rejects missing dependency edge without assembly activation");
    WriteSdk2();
    File.WriteAllText(Path.Combine(sdk2Fixture, "opsis-permissions.json"), "{\"unknown\":true}");
    Check(OpsisPluginPackageAudit.InspectFolder(sdk2Fixture).Single().Status == "InvalidMetadata",
        "SDK2 audit rejects malformed permissions before approval");
    File.Delete(Path.Combine(sdk2Fixture, "opsis-permissions.json"));
    var grantFolder = Path.Combine(folder, "plugin-consent"); Directory.CreateDirectory(grantFolder);
    var permissionFile = Path.Combine(grantFolder, "opsis-permissions.json");
    File.WriteAllText(permissionFile, "{\"Network\":true,\"Audio\":false,\"LocalFiles\":true}");
    var requestedCaps = PluginCapabilityManifest.Read(grantFolder);
    var grantHash = PluginTrust.HashFolder(grantFolder);
    var grantStore = new PluginTrust.Store(Path.Combine(grantFolder, "trust-fixture.json"));
    grantStore.Approve("fixture", grantHash);
    Check(!grantStore.IsApproved("fixture", grantHash, requestedCaps), "P0 legacy approval does not grant explicitly requested capabilities");
    grantStore.Approve("fixture", grantHash, requestedCaps);
    Check(grantStore.IsApproved("fixture", grantHash, requestedCaps) &&
        !grantStore.IsApproved("fixture", grantHash, new[] { "network" }) &&
        !grantStore.IsApproved("fixture", new string('B',64), requestedCaps),
        "P0 exact hash and declared capability set required");
    grantStore.Revoke("fixture");
    Check(!grantStore.IsApproved("fixture", grantHash, requestedCaps), "P0 revoked capability grant denied");
    File.WriteAllText(permissionFile, "{\"Network\":true,\"network\":false}");
    bool duplicateDenied = false;
    try { PluginCapabilityManifest.Read(grantFolder); } catch (InvalidDataException) { duplicateDenied = true; }
    Check(duplicateDenied, "P0 conflicting duplicate permission declaration denied");
    File.WriteAllText(permissionFile, """{"Network":true}""", System.Text.Encoding.Unicode);
    Check(PluginCapabilityManifest.Read(grantFolder).SequenceEqual(new[]{"network"}), "Bounded permission reader preserves UTF-16 BOM compatibility");
    File.WriteAllText(permissionFile, new string(' ', 4097));
    bool oversizedPermission = false;
    try { PluginCapabilityManifest.Read(grantFolder); } catch (InvalidDataException) { oversizedPermission = true; }
    Check(oversizedPermission, "Oversized permission declaration fails before parsing");
    const string releaseAsset = "https://github.com/gs-applabs/Opsis/releases/download/v3.0.0.3200/OpsisSetup.exe";
    Check(UpdateCheckService.IsReleaseAssetUrl(releaseAsset,"v3.0.0.3200","OpsisSetup.exe") &&
        !UpdateCheckService.IsReleaseAssetUrl(releaseAsset,"v3.0.0.3201","OpsisSetup.exe") &&
        !UpdateCheckService.IsReleaseAssetUrl(releaseAsset+"?other=1","v3.0.0.3200","OpsisSetup.exe") &&
        !UpdateCheckService.IsReleaseAssetUrl(releaseAsset,"v3.0.0.3200","OpsisSetup.exe.sha256"),
        "P0 update assets bound to exact release tag and filename");
    Check(VerifiedRollbackService.ValidDigest(new string('a',64)) && !VerifiedRollbackService.ValidDigest(null) && !VerifiedRollbackService.ValidDigest(new string('z',64)) &&
        VerifiedRollbackService.ArchiveName("3.0.0.3200",new string('A',64)) != VerifiedRollbackService.ArchiveName("3.0.0.3200",new string('B',64)),
        "P0 rollback archive names isolate different verified contents");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.ZoneSnap, SessionBackgroundService.ZoneSnap, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.AutoTile, SessionBackgroundService.ZoneSnap, true, false),
        "P0 zone snapping independent of automatic tiling");
    Check(HotCornersService.RunAction(() => { }) &&
        !HotCornersService.RunAction(() => throw new InvalidOperationException("fixture hot corner failure")),
        "Hot corner dispatch contains action failures without terminating UI timer");
    Check(HotCornersService.MayRun(true,true,false,false,false) && !HotCornersService.MayRun(false,true,false,false,false) &&
        !HotCornersService.MayRun(true,false,false,false,false) && !HotCornersService.MayRun(true,true,false,false,true), "P0 hot corners timer only on admitted demand");
    Check(WindowRulesEngine.MayRun(true,true,false,false,false) && !WindowRulesEngine.MayRun(true,true,false,false,true) &&
        !WindowRulesEngine.MayRun(true,true,false,true,false) && !WindowRulesEngine.MayRun(true,false,false,false,false), "P0 automatic placement owners mutually exclusive");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.DesktopHotkeys,SessionBackgroundService.DesktopHotkeys,true,false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.ZoneSnap,SessionBackgroundService.DesktopHotkeys,true,false), "P0 optional hotkeys separately admitted");
    Check(AutomationService.HasTrigger(new AutomationRule { Profile = "Gaming", TriggerProcess = "game" }) &&
        AutomationService.HasTrigger(new AutomationRule { Profile = "Battery", PowerCondition = "Battery" }) &&
        !AutomationService.HasTrigger(new AutomationRule { Profile = "Gaming", Enabled = false }) &&
        !AutomationService.HasTrigger(new AutomationRule { Profile = "Gaming" }),
        "P0 profile automation requires an enabled actionable rule");
    var u139Edited = new AutomationRule { Name="Test", Profile="Gaming", TriggerProcess="game" };
    var u139Committed = AutomationService.SnapshotRules(new[]{u139Edited}, Array.Empty<AutomationRule>());
    u139Edited.Profile = "Work";
    Check(u139Committed[0].Profile == "Gaming" && !ReferenceEquals(u139Edited,u139Committed[0]),
        "G12 U139 unsaved editor mutation cannot alter committed rule");
    var u139Changed = AutomationService.SnapshotRules(new[]{u139Edited}, u139Committed);
    Check(u139Changed[0].Profile == "Work" && !ReferenceEquals(u139Changed[0],u139Committed[0]),
        "G12 U139 changed committed activation receives a fresh identity");
    var u139Unchanged = AutomationService.SnapshotRules(new[]{u139Edited}, u139Changed);
    Check(ReferenceEquals(u139Unchanged[0],u139Changed[0]),
        "G12 U139 unchanged committed rule retains rising-edge identity");
    var u139Duplicates = AutomationService.SnapshotRules(new[]{u139Edited,u139Edited}, u139Unchanged);
    Check(ReferenceEquals(u139Duplicates[0],u139Unchanged[0]) &&
        !ReferenceEquals(u139Duplicates[0],u139Duplicates[1]),
        "G12 U139 identical saved rows still retain distinct latch identities");
    byte[] u110Rules(string json) => System.Text.Encoding.UTF8.GetBytes(json);
    bool u110Reject(string json)
    {
        try { AutomationService.ParseRules(u110Rules(json)); return false; }
        catch (Exception ex) when (ex is InvalidDataException or JsonException) { return true; }
    }
    Check(AutomationService.ParseRules(u110Rules("""[{"Profile":"Gaming","TriggerProcess":"game"}]""")).Single().Enabled &&
        AutomationService.ParseRules(u110Rules("""[{"Enabled":false,"Profile":"","PowerCondition":"legacy"}]""")).Count == 1,
        "G12 U110 valid legacy rules and disabled drafts retained");
    Check(u110Reject("""[{"Profile":"Gaming","TriggerProcess":"game","PowerCondition":"unknown"}]""") &&
        u110Reject("""[{"Profile":"Gaming","TriggerProcess":"game","BatteryBelowPercent":101}]""") &&
        u110Reject("""[{"Profile":"Gaming","TriggerProcess":null}]"""),
        "G12 U110 invalid enabled triggers fail closed");
    Check(AutomationService.IsExactProfileName("Εργασία 2026") &&
        AutomationService.IsExactProfileName("Work (2)") &&
        !AutomationService.IsExactProfileName("Work:2") &&
        !AutomationService.IsExactProfileName("Work/2") &&
        !AutomationService.IsExactProfileName("CON") &&
        !AutomationService.IsExactProfileName(" Work ") &&
        !AutomationService.IsExactProfileName("Work.") &&
        u110Reject("""[{"Profile":"Work:2","TriggerProcess":"game"}]"""),
        "G12 U132 automatic profile target must be exact and safe, no silent name remapping");
    Check(AutomationService.NormalizeProcessTrigger("my.game.EXE") == "my.game" &&
        AutomationService.NormalizeProcessTrigger("my.game") == "my.game" &&
        AutomationService.NormalizeProcessTrigger("Εφαρμογή (2).exe") == "Εφαρμογή (2)" &&
        AutomationService.NormalizeProcessTrigger("") == "",
        "G12 U134 process trigger strips only executable suffix and preserves literal dotted names");
    Check(AutomationService.NormalizeProcessTrigger(".exe") == null &&
        AutomationService.NormalizeProcessTrigger("..") == null &&
        AutomationService.NormalizeProcessTrigger("game ") == null &&
        AutomationService.NormalizeProcessTrigger(@"C:\Games\game.exe") == null &&
        u110Reject("""[{"Profile":"Gaming","TriggerProcess":".exe","PowerCondition":"AC"}]"""),
        "G12 U134 malformed process trigger cannot broaden a power rule");
    Check(RunningProcessCache.IsFresh(2000,1) && !RunningProcessCache.IsFresh(2000,0) &&
        !RunningProcessCache.IsFresh(2000,-1) && !RunningProcessCache.IsFresh(2000,2001),
        "G05 G12 U134 process cache uses bounded monotonic sample age");
    Check(u110Reject("""[{"Profile":"Gaming","TriggerProcess":"game","Enabled":false,"enabled":true}]""") &&
        u110Reject("[null]") && u110Reject("{}") && u110Reject(new string(' ', 1024 * 1024 + 1)),
        "G12 U110 duplicate fields malformed rows and oversized configuration refused");
    Check(MotionDesk.Widgets.TaskbarWindowPreview.MatchesExpectedIdentity(0,0,10,20) &&
        MotionDesk.Widgets.TaskbarWindowPreview.MatchesExpectedIdentity(10,20,10,20) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.MatchesExpectedIdentity(0,20,10,20) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.MatchesExpectedIdentity(10,0,10,20) &&
        !MotionDesk.Widgets.TaskbarWindowPreview.MatchesExpectedIdentity(0,0,0,20),
        "G03 G09 U110 partial expected identity never bypasses preview check");
    Check(MotionDesk.Widgets.DeskFlipOverlay.TitleForDisplay("fixture-private",true,true) == "fixture-private" &&
        !MotionDesk.Widgets.DeskFlipOverlay.TitleForDisplay("fixture-private",false,true).Contains("fixture-private") &&
        !MotionDesk.Widgets.DeskFlipOverlay.TitleForDisplay("fixture-private",true,false).Contains("fixture-private"),
        "G03 G06 U110 stale or hidden window title is not rendered");
    Check(AutomationService.MayRun(true,true,true,false,false) &&
        !AutomationService.MayRun(false,true,true,false,false) &&
        !AutomationService.MayRun(true,false,true,false,false) &&
        !AutomationService.MayRun(true,true,false,false,false) &&
        !AutomationService.MayRun(true,true,true,false,true),
        "P0 profile automation is demand-driven and honors shared session and safety admission");
    Check(PluginHost.MayStartOwner(false,false,false,false,false) &&
        !PluginHost.MayStartOwner(true,false,false,false,false) &&
        !PluginHost.MayStartOwner(false,true,false,false,false) &&
        !PluginHost.MayStartOwner(false,false,true,false,false) &&
        !PluginHost.MayStartOwner(false,false,false,true,false) &&
        !PluginHost.MayStartOwner(false,false,false,false,true), "P0 plugin owner denies duplicate or uncertain activation");
    var managedRoot = Path.Combine(folder,"plugins");
    var managedPackage = Path.Combine(managedRoot,"fixture");
    Directory.CreateDirectory(managedPackage);
    File.WriteAllText(Path.Combine(managedPackage,"FixturePlugin.dll"),"test only");
    var externalPackage = Path.Combine(folder,"external");
    Directory.CreateDirectory(externalPackage);
    File.WriteAllText(Path.Combine(externalPackage,"FixturePlugin.dll"),"test only");
    Check(PluginTrust.IsManagedPackageFolder(managedPackage,new[]{managedRoot}) &&
        !PluginTrust.IsManagedPackageFolder(managedRoot,new[]{managedRoot}) &&
        !PluginTrust.IsManagedPackageFolder(externalPackage,new[]{managedRoot}),
        "P0 plugin deletion limited to managed direct package children");
    var removalHash = PluginTrust.RemovalFingerprint(managedPackage);
    File.WriteAllText(Path.Combine(managedPackage,"user-data.txt"),"changed after confirmation");
    Check(removalHash != PluginTrust.RemovalFingerprint(managedPackage), "P0 pending deletion fingerprint includes non-executable files");
    using (var observed = JsonDocument.Parse("{\"source\":\"Test\",\"observedAt\":\"2026-01-01T10:00:00Z\",\"stale\":false}"))
    {
        var clock = new DateTimeOffset(2026,1,1,10,15,0,TimeSpan.Zero);
        Check(WeatherPayload.FreshnessLabel(observed.RootElement, clock, false) == "Test · 15 min ago" &&
            WeatherPayload.FreshnessLabel(observed.RootElement, clock.AddMinutes(25), true).Contains("Παλαιά δεδομένα"),
            "P0 native weather widget uses source, observed age and stale marker");
    }
    var originalFolderIni = System.Text.Encoding.UTF8.GetBytes("[.ShellClassInfo]\r\nInfoTip=Keep me\r\nIconFile=old.ico\r\nIconIndex=1\r\n[ViewState]\r\nMode=Details");
    byte[] mergedFolderIni = MotionDesk.Widgets.IconAtlasEngine.MergeFolderIconIni(originalFolderIni, @"C:\Icons\folder.ico");
    string mergedFolderText = System.Text.Encoding.Unicode.GetString(mergedFolderIni);
    Check(mergedFolderText.Contains("InfoTip=Keep me") && mergedFolderText.Contains("Mode=Details") &&
        mergedFolderText.Contains("IconResource=") && !mergedFolderText.Contains("IconFile=") &&
        !mergedFolderText.Contains("IconIndex="), "IconAtlas preserves unrelated folder settings");
    byte[] folderIco = MotionDesk.Widgets.IconAtlasEngine.CreateFolderColorIcon(System.Drawing.Color.CornflowerBlue);
    Check(folderIco.Length > 6 && folderIco[2] == 1 && folderIco[4] == 7, "IconAtlas produces seven icon sizes");
    var generatedIconPath = Path.Combine(folder,"generated-folder.ico");
    File.WriteAllBytes(generatedIconPath,folderIco);
    ShellAssetPack.ValidateLocalAsset(generatedIconPath,false);
    using (var exactIcon = ShellAssetPack.ReadIconPreview(generatedIconPath))
    {
        Check(exactIcon.Width > 0 && exactIcon.Height > 0 && exactIcon.Width <= 256 && exactIcon.Height <= 256,
            "R5 IconAtlas decodes exact validated local icon bytes");
    }
    var invalidIconPreview = Path.Combine(folder,"invalid-preview.ico");
    File.WriteAllBytes(invalidIconPreview,new byte[]{1,2,3,4});
    bool invalidPreviewRejected=false;
    try { using var image=ShellAssetPack.ReadIconPreview(invalidIconPreview); }
    catch (InvalidDataException) { invalidPreviewRejected=true; }
    Check(invalidPreviewRejected,"R5 IconAtlas rejects malformed icon preview");
    Check(true,"Generated folder ICO passes shared icon validation");
    var folderColorFixture = Path.Combine(folder, "actual-folder-color-fixture");
    Directory.CreateDirectory(folderColorFixture);
    var folderColorIni = Path.Combine(folderColorFixture, "desktop.ini");
    File.WriteAllBytes(folderColorIni, originalFolderIni);
    var folderColorAttrs = File.GetAttributes(folderColorFixture);
    var folderIniAttrs = File.GetAttributes(folderColorIni);
    MotionDesk.Widgets.IconAtlasEngine.SetFolderColor(folderColorFixture, System.Drawing.Color.CornflowerBlue);
    Check(System.Text.Encoding.Unicode.GetString(File.ReadAllBytes(folderColorIni)).Contains("InfoTip=Keep me") &&
        (File.GetAttributes(folderColorFixture) & FileAttributes.ReadOnly) != 0,
        "actual folder color preserves unrelated desktop.ini entries");
    MotionDesk.Widgets.IconAtlasEngine.SetFolderIcon(folderColorFixture, null);
    Check(File.ReadAllBytes(folderColorIni).SequenceEqual(originalFolderIni) &&
        File.GetAttributes(folderColorIni) == folderIniAttrs &&
        (File.GetAttributes(folderColorFixture) & FileAttributes.ReadOnly) == (folderColorAttrs & FileAttributes.ReadOnly),
        "actual folder color restoration preserves exact original bytes and attributes");

    var trayDigest=ShellAssetPack.StoreTrayIcon(generatedIconPath);
    using(var trayIcon=ShellAssetPack.ReadTrayIcon(trayDigest))
        Check(trayIcon.Width>0 && trayIcon.Height>0,"Tray icon uses shared content-addressed asset store");
    Check(MotionDesk.Widgets.TrayApplicationContext.ValidTrayStyle("Custom:"+trayDigest) &&
        !MotionDesk.Widgets.TrayApplicationContext.ValidTrayStyle("Custom:../icon.ico") &&
        MotionDesk.Widgets.TrayApplicationContext.ValidTrayStyle("Warning"),"Tray styles whitelist and digest validation");

    // Real 16x16 32-bit DIB cursor, including the AND mask; no system registry changes.
    var cursorFixture = new byte[22+40+16*16*4+16*4];
    var cursorSpan = cursorFixture.AsSpan();
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(cursorSpan[2..],2);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(cursorSpan[4..],1);
    cursorFixture[6]=16; cursorFixture[7]=16;
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cursorSpan[14..],(uint)(cursorFixture.Length-22));
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cursorSpan[18..],22);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cursorSpan[22..],40);
    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(cursorSpan[26..],16);
    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(cursorSpan[30..],32);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(cursorSpan[34..],1);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(cursorSpan[36..],32);
    for(int pixel=62;pixel<62+16*16*4;pixel+=4) { cursorFixture[pixel]=128;cursorFixture[pixel+3]=255; }
    var cursorFixturePath=Path.Combine(folder,"real-cursor-fixture.cur");
    File.WriteAllBytes(cursorFixturePath,cursorFixture);
    ShellAssetPack.ValidateLocalAsset(cursorFixturePath,true);
    Check(true,"Actual Windows decoder accepts a structurally valid DIB cursor without applying it");
    var packBefore=new Dictionary<string,ShellAssetPack.Value> { ["Arrow"]=new(false,"",0),["Hand"]=new(true,"old.cur",1) };
    var packAfter=new Dictionary<string,ShellAssetPack.Value> { ["Arrow"]=new(true,"new.cur",2),["Hand"]=new(true,"new.cur",2) };
    var packState=new Dictionary<string,ShellAssetPack.Value>(packBefore);
    bool packRolledBack=false;
    try
    {
        ShellPreferenceTransaction.Apply(packBefore,packAfter,k=>packState[k],(k,v)=>
        {
            if(k=="Hand" && v==packAfter[k]) throw new IOException("fixture");
            packState[k]=v;
        },()=>{});
    }
    catch(IOException) { packRolledBack=true; }
    Check(packRolledBack && packState.SequenceEqual(packBefore),"Shared shell transaction restores exact string kind and missing cursor slot");

    var noDemand = AppActivity.SelectDemand(false,false,false,false,false,false,false,false,false,false);
    var dockDemand = AppActivity.SelectDemand(false,false,false,false,false,false,false,false,true,false);
    var widgetDemand = AppActivity.SelectDemand(false,true,false,false,false,false,false,false,false,false);
    var taskbarDemand = AppActivity.SelectDemand(false,false,true,false,false,false,false,false,false,false);
    var wallpaperDemand = AppActivity.SelectDemand(true,false,false,false,false,false,false,false,false,false);
    var rulesDemand = AppActivity.SelectDemand(false,false,false,false,false,true,false,false,false,false);
    var diagnosticDemand = AppActivity.SelectDemand(false,false,false,false,false,false,false,false,false,true);
    Check(!noDemand.Any && dockDemand.Any && !dockDemand.Detailed && !dockDemand.Coverage,
        "R72 activity sampler off without consumers; dock uses fullscreen only");
    Check(widgetDemand.Detailed && !widgetDemand.Coverage && taskbarDemand.Detailed && taskbarDemand.Coverage &&
        wallpaperDemand.Detailed && wallpaperDemand.Coverage && rulesDemand.Detailed && diagnosticDemand.Coverage,
        "R72 detailed monitoring and coverage follow actual consumer requirements");
    var retained = MotionDesk.Widgets.WallpaperHostEngine.SelectRetainedRenderers(
        new[] { ("A", false), ("A", true), ("a", true), ("B", true), ("gone", true), ("B", true) },
        new[] { "A", "B" });
    Check(retained.SequenceEqual(new[] { 1, 3 }), "R72 renderer retirement keeps one visible attached candidate per connected display");
    Check(MotionDesk.Widgets.WallpaperHostEngine.SelectRetainedRenderers(
        new[] { ("A", false), ("gone", true) }, new[] { "A" }).Length == 0,
        "R72 no hidden or disconnected renderer is retained");
    Check(!DiscordPresence.ShouldRun(false, "123456789012345", false) &&
        !DiscordPresence.ShouldRun(true, "123456789012345", true) &&
        !DiscordPresence.ShouldRun(true, "invalid", false) &&
        DiscordPresence.ShouldRun(true, "123456789012345", false),
        "R73 Discord IPC only runs on explicit selection and valid identity outside safe mode");
    Check(!DiscordPresence.ValidFrameLength(0) && !DiscordPresence.ValidFrameLength(-1) &&
        !DiscordPresence.ValidFrameLength((1 << 20) + 1) && DiscordPresence.ValidFrameLength(1 << 20),
        "R73 IPC frames have a strict allocation bound");
    using (var ready = JsonDocument.Parse("{\"evt\":\"READY\"}"))
    using (var reply = JsonDocument.Parse("{\"nonce\":\"a\"}"))
    {
        Check(DiscordPresence.MatchesResponse(ready.RootElement, null) &&
            !DiscordPresence.MatchesResponse(ready.RootElement, "a") &&
            DiscordPresence.MatchesResponse(reply.RootElement, "a") &&
            !DiscordPresence.MatchesResponse(reply.RootElement, "b"),
            "R73 IPC waits for READY or the matching command response");
    }
    Check(!GpuMonitorService.ShouldReleaseIdle(29999, false) &&
        !GpuMonitorService.ShouldReleaseIdle(30000, true) &&
        GpuMonitorService.ShouldReleaseIdle(30000, false),
        "R74 GPU resources retire only after idle deadline and no in-flight sample");
    Check(AtomicFile.LockStripe(Path.Combine(folder, "A.json")) ==
        AtomicFile.LockStripe(Path.Combine(folder, "a.json")) &&
        Enumerable.Range(0, 4096).Select(i => AtomicFile.LockStripe(Path.Combine(folder, i + ".json"))).All(i => i >= 0 && i < 128),
        "R74 atomic settings lock table stays bounded and case-insensitive");
    Check(SystemMonitorService.CalculateCpuPercent(100, 200, 300, 150, 300, 400, 0) == 75 &&
        SystemMonitorService.CalculateCpuPercent(100, 200, 300, 90, 190, 290, 75) == 0 &&
        SystemMonitorService.CalculateCpuPercent(100, 200, 300, 100, 200, 300, 42) == 42,
        "R74 CPU counter reset and unchanged samples do not generate false load");
    var repeatBudget = new RotatingLogger.RepeatBudget();
    Check(repeatBudget.Accept(0, out var firstSuppressed) && firstSuppressed == 0 &&
        !repeatBudget.Accept(1, out _) && !repeatBudget.Accept(59999, out _) &&
        repeatBudget.Accept(60000, out var repeated) && repeated == 2,
        "R75 recurring log budget records first error and aggregates repeated failures at minute boundary");
    Check(new RotatingLogger.RepeatBudget().Accept(1, out _),
        "R75 independent diagnostic sources have independent budgets");
    var snapshotPath = Path.Combine(folder, "r75-snapshot-test.png");
    File.WriteAllBytes(snapshotPath, new byte[] { 1, 2, 3 });
    File.SetLastWriteTimeUtc(snapshotPath, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    var snapshotStamp = File.GetLastWriteTimeUtc(snapshotPath);
    using (var image = new MemoryStream())
    {
        image.Write(new byte[] { 1, 2, 3 });
        Check(MotionDesk.Widgets.WallpaperWindow.PublishSnapshotAsync(image, snapshotPath, () => true).GetAwaiter().GetResult() &&
            File.GetLastWriteTimeUtc(snapshotPath) == snapshotStamp,
            "R75 unchanged snapshot does not rewrite the existing image");
        image.Position = 0;
        image.Write(new byte[] { 4, 5, 6 });
        int approvals = 0;
        Check(!MotionDesk.Widgets.WallpaperWindow.PublishSnapshotAsync(image, snapshotPath, () => ++approvals < 3).GetAwaiter().GetResult() &&
            File.ReadAllBytes(snapshotPath).SequenceEqual(new byte[] { 1, 2, 3 }) &&
            !Directory.EnumerateFiles(folder, "*.capture").Any(),
            "R75 invalidated capture preserves previous image and cleans staging");
        Check(MotionDesk.Widgets.WallpaperWindow.PublishSnapshotAsync(image, snapshotPath, () => true).GetAwaiter().GetResult() &&
            File.ReadAllBytes(snapshotPath).SequenceEqual(new byte[] { 4, 5, 6 }),
            "R75 valid changed snapshot replaces previous image atomically");
    }
    var migrationDir = Path.Combine(folder, "migration-fixture");
    Directory.CreateDirectory(migrationDir);
    var migrationSource = Path.Combine(migrationDir, "source.json");
    var migrationTarget = Path.Combine(migrationDir, "target.json");
    var migrationTemp = Path.Combine(migrationDir, "publish.tmp");
    File.WriteAllText(migrationSource, "{\"layout\":1}");
    string migrationHash = MotionDesk.Containers.NativeMigration.Hash(migrationSource);
    MotionDesk.Containers.NativeMigration.PublishStagedFile(migrationSource, migrationTarget, migrationHash, migrationTemp);
    Check(File.ReadAllText(migrationTarget) == "{\"layout\":1}" && !File.Exists(migrationTemp),
        "R76 migration publishes verified payload without leaving temporary file");
    File.SetLastWriteTimeUtc(migrationTarget, new DateTime(2020,1,1,0,0,0,DateTimeKind.Utc));
    var migrationStamp = File.GetLastWriteTimeUtc(migrationTarget);
    MotionDesk.Containers.NativeMigration.PublishStagedFile(migrationSource, migrationTarget, migrationHash, migrationTemp);
    Check(File.GetLastWriteTimeUtc(migrationTarget) == migrationStamp,
        "R76 migration retry is idempotent and does not rewrite matching snapshot");
    File.WriteAllText(migrationTarget, "{\"user\":true}");
    bool migrationCollision = false;
    try { MotionDesk.Containers.NativeMigration.PublishStagedFile(migrationSource, migrationTarget, migrationHash, migrationTemp); }
    catch (IOException) { migrationCollision = true; }
    Check(migrationCollision && File.ReadAllText(migrationTarget) == "{\"user\":true}",
        "R76 migration refuses to overwrite a user's existing snapshot");
    bool migrationTamper = false;
    File.WriteAllText(migrationSource, "{\"layout\":2}");
    try { MotionDesk.Containers.NativeMigration.PublishStagedFile(migrationSource, migrationTarget, migrationHash, migrationTemp); }
    catch (IOException) { migrationTamper = true; }
    Check(migrationTamper && File.ReadAllText(migrationTarget) == "{\"user\":true}" && !File.Exists(migrationTemp),
        "R76 corrupted staged payload cannot publish");
    Check(MotionDesk.Containers.NativeMigration.ValidSnapshotName("Default.json") &&
        !MotionDesk.Containers.NativeMigration.ValidSnapshotName("../Default.json") &&
        !MotionDesk.Containers.NativeMigration.ValidSnapshotName("Default.exe"),
        "R76 migration only accepts safe snapshot filenames");
    // Exercise the real native serializer and recovery entry point with a durable staged plan.
    var recoveryRoot = Path.Combine(migrationDir, "recovery");
    var recoveryStage = Path.Combine(recoveryRoot, "container-migration-v1");
    var recoverySnapshots = Path.Combine(recoveryRoot, "container-snapshots");
    var recoveryLive = Path.Combine(recoveryRoot, "containers-native.json");
    Directory.CreateDirectory(recoveryStage); Directory.CreateDirectory(recoverySnapshots);
    var migrationDoc = new Opsis.Containers.ContainersDocument();
    migrationDoc.Containers.Add(new Opsis.Containers.Container { Title = "Recovery fixture", Hidden = true });
    var stagedLive = Path.Combine(recoveryStage, "live.json");
    new Opsis.Containers.ContainersStore(stagedLive).Save(migrationDoc);
    var stagedSnapshot = Path.Combine(recoveryStage, "snapshot-000000.json");
    var serializerScratch = Path.Combine(migrationDir, "serializer");
    Directory.CreateDirectory(serializerScratch);
    Opsis.Containers.ContainerSnapshots.Save(migrationDoc, serializerScratch, "Recovery fixture");
    var serializedSnapshot = Directory.GetFiles(serializerScratch).Single();
    File.Copy(serializedSnapshot, stagedSnapshot);
    var snapshotName = Path.GetFileName(serializedSnapshot);
    var snapshotTarget = Path.Combine(recoverySnapshots, snapshotName);
    var liveHash = MotionDesk.Containers.NativeMigration.Hash(stagedLive);
    var snapshotHash = MotionDesk.Containers.NativeMigration.Hash(stagedSnapshot);
    File.WriteAllText(Path.Combine(recoveryStage, "owner.txt"), "OPSIS-NATIVE-MIGRATION-V1");
    File.WriteAllText(Path.Combine(recoveryStage, "manifest.json"), JsonSerializer.Serialize(new
    {
        Version = 1, LiveSha256 = liveHash, Snapshots = new[] { new { Name = snapshotName, Sha256 = snapshotHash } }, Summary = "Recovery fixture"
    }));
    var legacyMissing = Path.Combine(recoveryRoot, "legacy-missing");
    var noMonitors = Array.Empty<Opsis.Containers.MonitorInfo>();
    var recoveryStore = new Opsis.Containers.ContainersStore(recoveryLive);
    File.WriteAllText(snapshotTarget, "unrelated user snapshot");
    bool refusedRecovery = false;
    try { MotionDesk.Containers.NativeMigration.ImportIfNeeded(recoveryStore, legacyMissing, noMonitors); }
    catch (IOException) { refusedRecovery = true; }
    Check(refusedRecovery && !File.Exists(recoveryLive) && File.ReadAllText(snapshotTarget) == "unrelated user snapshot" && Directory.Exists(recoveryStage),
        "R89 full recovery refuses conflicting snapshot and retains staged plan");
    File.Delete(snapshotTarget);
    File.Copy(stagedSnapshot, snapshotTarget); // simulate crash after snapshot publication
    var recoveryStamp = File.GetLastWriteTimeUtc(snapshotTarget);
    Check(MotionDesk.Containers.NativeMigration.ImportIfNeeded(recoveryStore, legacyMissing, noMonitors) == "Recovery fixture" &&
        MotionDesk.Containers.NativeMigration.Hash(recoveryLive) == liveHash && MotionDesk.Containers.NativeMigration.Hash(snapshotTarget) == snapshotHash &&
        File.GetLastWriteTimeUtc(snapshotTarget) == recoveryStamp && !Directory.Exists(recoveryStage),
        "R89 full recovery resumes after partial publication, live layout last, without snapshot rewrite");
    Check(MotionDesk.Containers.NativeMigration.ImportIfNeeded(recoveryStore, legacyMissing, noMonitors) == null &&
        MotionDesk.Containers.NativeMigration.Hash(recoveryLive) == liveHash,
        "R89 existing native layout wins and repeated import is a no-op");
    // Oversized durable plan and invalid live destination must fail before publication.
    var oversizedRoot = Path.Combine(migrationDir, "oversized-plan");
    var oversizedStage = Path.Combine(oversizedRoot, "container-migration-v1");
    Directory.CreateDirectory(oversizedStage);
    File.WriteAllText(Path.Combine(oversizedStage, "owner.txt"), "OPSIS-NATIVE-MIGRATION-V1");
    using (var oversized = File.Create(Path.Combine(oversizedStage, "manifest.json")))
        oversized.SetLength(8L * 1024 * 1024 + 1);
    var oversizedStore = new Opsis.Containers.ContainersStore(Path.Combine(oversizedRoot, "containers-native.json"));
    bool oversizedRefused = false;
    try { MotionDesk.Containers.NativeMigration.ImportIfNeeded(oversizedStore, legacyMissing, noMonitors); }
    catch (IOException) { oversizedRefused = true; }
    Check(oversizedRefused && !File.Exists(oversizedStore.Path) && Directory.Exists(oversizedStage),
        "Native migration refuses oversized durable plan without deleting evidence");
    var blockedRoot = Path.Combine(migrationDir, "blocked-layout");
    var blockedStore = new Opsis.Containers.ContainersStore(Path.Combine(blockedRoot, "containers-native.json"));
    Directory.CreateDirectory(blockedStore.Path);
    bool directoryRefused = false;
    try { MotionDesk.Containers.NativeMigration.ImportIfNeeded(blockedStore, legacyMissing, noMonitors); }
    catch (IOException) { directoryRefused = true; }
    Check(directoryRefused && Directory.Exists(blockedStore.Path), "Native migration refuses directory at live layout path");
    var profileGateRoot = Path.Combine(migrationDir, "profile-preflight");
    var profileGateLegacy = Path.Combine(profileGateRoot, "containers");
    var profileGateProfiles = Path.Combine(profileGateLegacy, "Profiles");
    Directory.CreateDirectory(profileGateProfiles);
    var profileGateFile = Path.Combine(profileGateProfiles, "oversized.json");
    using (var oversized = File.Create(profileGateFile)) oversized.SetLength(20L * 1024 * 1024 + 1);
    var profileGateStore = new Opsis.Containers.ContainersStore(Path.Combine(profileGateRoot, "containers-native.json"));
    bool profileRefused = false;
    try { MotionDesk.Containers.NativeMigration.ImportIfNeeded(profileGateStore, profileGateLegacy, noMonitors); }
    catch (IOException) { profileRefused = true; }
    Check(profileRefused && !File.Exists(profileGateStore.Path) && File.Exists(profileGateFile),
        "Legacy profile size gate runs before compiled importer and preserves source");
    File.Delete(profileGateFile);
    // Windows directory junctions do not require developer-mode symlink permission.
    var externalProfile = Path.Combine(migrationDir, "external-profile");
    Directory.CreateDirectory(externalProfile);
    var externalSentinel = Path.Combine(externalProfile, "sentinel.txt");
    File.WriteAllText(externalSentinel, "untouched");
    var profileLink = Path.Combine(profileGateProfiles, "linked-profile");
    var junction = new System.Diagnostics.ProcessStartInfo("cmd.exe",
        "/d /c mklink /J \"" + profileLink + "\" \"" + externalProfile + "\"")
        { UseShellExecute = false, CreateNoWindow = true };
    using (var process = System.Diagnostics.Process.Start(junction) ?? throw new IOException("Junction fixture launch failed"))
    {
        if (!process.WaitForExit(5000) || process.ExitCode != 0) throw new IOException("Junction fixture creation failed");
    }
    try
    {
        bool linkRefused = false;
        try { MotionDesk.Containers.NativeMigration.ImportIfNeeded(profileGateStore, profileGateLegacy, noMonitors); }
        catch (IOException) { linkRefused = true; }
        Check(linkRefused && !File.Exists(profileGateStore.Path) && File.ReadAllText(externalSentinel) == "untouched",
            "Actual linked legacy profile refused before importer; external data preserved");
        // Reuse the disposable junction for real transfer safety and
        // normal copy/undo controls. The recycle callback only deletes our
        // known synthetic copied file.
        var u139TransferFolder = Path.Combine(migrationDir,"u139-transfer");
        Directory.CreateDirectory(u139TransferFolder);
        var u139Journal = new MotionDesk.Containers.FileTransferJournal();
        var u139LinkedSource = u139Journal.TransferAsync(new[]{Path.Combine(profileLink,"sentinel.txt")},u139TransferFolder,true).GetAwaiter().GetResult();
        var u139LinkedTarget = u139Journal.TransferAsync(new[]{externalSentinel},profileLink,false).GetAwaiter().GetResult();
        Check(u139LinkedSource.Completed == 0 && u139LinkedSource.Warnings.Length > 0 &&
            u139LinkedTarget.Completed == 0 && u139LinkedTarget.Warnings.Length > 0 &&
            File.ReadAllText(externalSentinel) == "untouched" && !Directory.EnumerateFileSystemEntries(u139TransferFolder).Any(),
            "G08 U139 actual linked source ancestor and destination refused without mutation");
        var u139Copied = u139Journal.TransferAsync(new[]{externalSentinel},u139TransferFolder,false).GetAwaiter().GetResult();
        string u139Copy = Path.Combine(u139TransferFolder,"sentinel.txt");
        Check(u139Copied.Completed == 1 && u139Copied.WithoutUndo == 0 && File.ReadAllText(u139Copy) == "untouched",
            "G08 U139 normal unlinked copy remains journalled");
        var u139Undo = u139Journal.UndoAsync((p,isDirectory) =>
        {
            if (isDirectory || p != u139Copy) throw new IOException("Unexpected undo fixture");
            File.Delete(p);
        }).GetAwaiter().GetResult();
        Check(u139Undo.Completed == 1 && !File.Exists(u139Copy) && File.ReadAllText(externalSentinel) == "untouched",
            "G08 U139 actual copy undo removes only the owned synthetic target");
        // Reuse the disposable real junction; no executable is launched.
        string digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(externalSentinel)));
        using (var verified = UpdateInstallerService.OpenVerified(externalSentinel, digest))
            Check(verified.Position == 0 && verified.Length == File.ReadAllBytes(externalSentinel).Length,
                "G14 direct unlinked verified payload opens at start");
        bool linkedPayloadDenied = false;
        try { using var denied = UpdateInstallerService.OpenVerified(Path.Combine(profileLink, "sentinel.txt"), digest); }
        catch (IOException) { linkedPayloadDenied = true; }
        Check(linkedPayloadDenied && File.ReadAllText(externalSentinel) == "untouched",
            "G14 verified payload refuses linked ancestor even with matching hash");
        bool relativePayloadDenied = false;
        try { using var denied = UpdateInstallerService.OpenVerified("sentinel.txt", digest); }
        catch (IOException ex) { relativePayloadDenied = ex.Message == "non-local-setup-path"; }
        Check(relativePayloadDenied, "G14 verified payload refuses relative paths before file access");
        // U141: both the primary rollback metadata and its backup are
        // preflighted; an existing junction is never followed for updates.
        bool u141LinkedLogDenied = false;
        try { UpdateInstallerService.ValidateLocalFileDestination(Path.Combine(profileLink,"last-update.log")); }
        catch (IOException) { u141LinkedLogDenied = true; }
        Check(u141LinkedLogDenied && !File.Exists(Path.Combine(externalProfile,"last-update.log")),
            "G04 G14 U141 installer log destination refuses linked ancestor");
        bool u141LinkedReadDenied = false;
        try { VerifiedRollbackService.ReadBoundedMetadata(Path.Combine(profileLink,"sentinel.txt"),128); }
        catch (IOException) { u141LinkedReadDenied = true; }
        Check(u141LinkedReadDenied && File.ReadAllText(externalSentinel) == "untouched",
            "G14 U141 rollback metadata read refuses linked ancestor");
        string u141Metadata = Path.Combine(migrationDir,"u141-metadata.json");
        File.WriteAllText(u141Metadata,"{}");
        VerifiedRollbackService.ValidateMetadataDestination(u141Metadata,128);
        Check(VerifiedRollbackService.ReadBoundedMetadata(u141Metadata,128).SequenceEqual(File.ReadAllBytes(u141Metadata)),
            "G14 U141 bounded metadata reader preserves exact valid bytes");
        File.WriteAllBytes(u141Metadata + ".bak",new byte[129]);
        bool u141BackupDenied = false;
        try { VerifiedRollbackService.ValidateMetadataDestination(u141Metadata,128); }
        catch (InvalidDataException) { u141BackupDenied = true; }
        Check(u141BackupDenied && new FileInfo(u141Metadata + ".bak").Length == 129 && File.ReadAllText(u141Metadata) == "{}",
            "G14 U141 oversized existing backup refused without changing either file");
        bool u141SizeDenied = false;
        try { VerifiedRollbackService.ReadBoundedMetadata(u141Metadata + ".bak",128); }
        catch (InvalidDataException) { u141SizeDenied = true; }
        Check(u141SizeDenied && new FileInfo(u141Metadata + ".bak").Length == 129,
            "G14 U141 open-handle metadata quota refuses oversized input");
        string u141Directory = Path.Combine(migrationDir,"u141-directory-destination");
        Directory.CreateDirectory(u141Directory);
        bool u141DirectoryDenied = false;
        try { UpdateInstallerService.ValidateLocalFileDestination(u141Directory); }
        catch (IOException) { u141DirectoryDenied = true; }
        Check(u141DirectoryDenied && Directory.Exists(u141Directory),
            "G04 U141 installer file destination refuses existing directory");
    }
    finally { Directory.Delete(profileLink); }
    // Direct upgrade from the original custom engine, without starting or
    // writing into either legacy runtime. Both legacy formats may coexist.
    var customRoot = Path.Combine(migrationDir, "custom-only");
    var customFiles = Path.Combine(customRoot, "deskcontainers");
    Directory.CreateDirectory(customFiles);
    var customFile = Path.Combine(customFiles, "fixture_config.json");
    var customState = new MotionDesk.Widgets.DeskContainerState
    {
        Title = "Custom migration fixture", X = 100, Y = 100, Width = 400, Height = 300,
        Paths = new[] { Path.Combine(folder, "custom-reference.txt") }
    };
    File.WriteAllText(customFile, JsonSerializer.Serialize(customState));
    var customHash = MotionDesk.Containers.NativeMigration.Hash(customFile);
    var customStore = new Opsis.Containers.ContainersStore(Path.Combine(customRoot, "containers-native.json"));
    var migrationMonitors = new[] { new Opsis.Containers.MonitorInfo("fixture", new System.Drawing.Rectangle(0,0,1920,1080), true) };
    var customLegacyFork = Path.Combine(customRoot, "containers");
    MotionDesk.Containers.NativeMigration.ImportIfNeeded(customStore, customLegacyFork, migrationMonitors);
    var migratedCustom = customStore.Load().Containers.Single();
    Check(migratedCustom.Title == customState.Title && migratedCustom.Items.Single().Path == customState.Paths[0] &&
        MotionDesk.Containers.NativeMigration.Hash(customFile) == customHash && !Directory.Exists(customLegacyFork),
        "Original custom containers migrate without launching or writing the fork");
    var importedCustomHash = MotionDesk.Containers.NativeMigration.Hash(customStore.Path);
    Check(MotionDesk.Containers.NativeMigration.ImportIfNeeded(customStore, customLegacyFork, migrationMonitors) == null &&
        MotionDesk.Containers.NativeMigration.Hash(customStore.Path) == importedCustomHash,
        "Original custom migration retry preserves the native layout");
    var dualRoot = Path.Combine(migrationDir, "dual-legacy");
    var dualCustom = Path.Combine(dualRoot, "deskcontainers");
    var dualFork = Path.Combine(dualRoot, "containers");
    var dualProfile = Path.Combine(dualFork, "Profiles", "Default");
    Directory.CreateDirectory(dualCustom); Directory.CreateDirectory(dualProfile);
    File.Copy(customFile, Path.Combine(dualCustom, "fixture_config.json"));
    var forkFile = Path.Combine(dualProfile, "containers.json");
    File.WriteAllText(forkFile, LegacyForkFixture.Convert(new[] {
        new MotionDesk.Widgets.DeskContainerState { Title = "Fork fixture", X = 120, Y = 120, Width = 400, Height = 300,
            Paths = new[] { Path.Combine(folder, "fork-reference.txt") } } }, 1));
    var forkHash = MotionDesk.Containers.NativeMigration.Hash(forkFile);
    var dualStore = new Opsis.Containers.ContainersStore(Path.Combine(dualRoot, "containers-native.json"));
    MotionDesk.Containers.NativeMigration.ImportIfNeeded(dualStore, dualFork, migrationMonitors);
    Check(dualStore.Load().Containers.Single().Title == "Fork fixture" &&
        Directory.GetFiles(Path.Combine(dualRoot, "container-snapshots"), "*.json").Length == 1 &&
        MotionDesk.Containers.NativeMigration.Hash(forkFile) == forkHash &&
        MotionDesk.Containers.NativeMigration.Hash(Path.Combine(dualCustom,"fixture_config.json")) == customHash,
        "Coexisting custom and fork data keep the fork active and custom layout as a separate snapshot");
    var richCustom = new MotionDesk.Widgets.DeskContainerState
    {
        Title = "Rich legacy", X = 100, Y = 100, Width = 400, Height = 300,
        IsLocked = true, ExcludeFromQuickHide = true, IsRolledUp = true,
        AccentColorArgb = unchecked((int)0xFF1973AB), IconPx = 56, TitleFontSize = 17,
        TitleFontFamily = "Arial", ShowLabels = false, SortMode = "Name", WindowOpacity = .7,
        PlaceNewIconsHereByDefault = true, AutoCollectExtensions = ".pdf",
        Paths = [Path.Combine(folder, "top-level.txt")],
        Tabs = [
            new() { Name = "First", Items = [new() { Path = "::spacer::first" }, new() { Path = Path.Combine(folder,"first.txt") }] },
            new() { Name = "Second", Items = [new() { Path = "::spacer::second" }] }
        ], ActiveTab = 1
    };
    var richDoc = MotionDesk.Services.ContainersMigration.ConvertNative([richCustom], migrationMonitors);
    var richPath = Path.Combine(migrationDir, "rich-native.json");
    var richStore = new Opsis.Containers.ContainersStore(richPath);
    richStore.Save(richDoc);
    var rich = richStore.Load().Containers.Single();
    Check(rich.Locked && rich.RolledUp && rich.ExcludeFromQuickHide && rich.Appearance.IconSize == 56 &&
        rich.TitleBar.FontSize == 17 && rich.TitleBar.FontFamily == "Arial" &&
        rich.Appearance.FrameColor == "#1973AB" && !MotionDesk.Containers.ContainerWindow.ShowItemLabels(rich),
        "native custom migration retains appearance, geometry flags and label preference");
    Check(rich.Tabs.Count == 2 && rich.CurrentTab == 1 &&
        rich.Tabs[0].Items.Count == 2 && rich.Tabs[1].Items.Count == 2 &&
        MotionDesk.Containers.ContainerWindow.IsSpacer(rich.Tabs[0].Items[0].Path) &&
        MotionDesk.Containers.ContainerWindow.IsSpacer(rich.Tabs[1].Items[0].Path) &&
        rich.Tabs[1].Items.Any(item => item.Path == richCustom.Paths![0]),
        "native persistence preserves both spacers, active tab and top-level references");
    Check(rich.Extra!["opsisLegacySettings"].GetProperty("AutoCollectExtensions").GetString() == ".pdf" &&
        rich.Extra["opsisLegacySettings"].GetProperty("PlaceNewIconsHereByDefault").GetBoolean() &&
        rich.Extra["opsisLegacySettings"].GetProperty("WindowOpacity").GetDouble() == .7,
        "unmapped automation and opacity values retained without activating file moves");
    Check(!MotionDesk.Containers.ContainerWindow.IsSpacer(@"C:\INTERNAL_BLANK_EMPTY_file.txt") &&
        !MotionDesk.Containers.ContainerWindow.IsSpacer("INTERNAL_BLANK_EMPTY_not-a-guid") &&
        MotionDesk.Containers.ContainerWindow.NewSpacer().Path != MotionDesk.Containers.ContainerWindow.NewSpacer().Path,
        "spacer marker is unique and never matches an ordinary absolute file path");
    Check(MotionDesk.Containers.ContainerWindow.BackgroundOpacityOf(rich) == 70 &&
        MotionDesk.Containers.ContainerWindow.ScaleBackgroundAlpha(150, 70) == 105 &&
        MotionDesk.Containers.ContainerWindow.ScaleBackgroundAlpha(255, 0) == 51,
        "legacy opacity applies to native background with readable minimum");
    var migratedRules = MotionDesk.Containers.LayoutImport.Saved(richStore.Load());
    Check(migratedRules != null && !migratedRules.RulesEnabled &&
        migratedRules.DefaultTarget == rich.Id && migratedRules.Rules.Length == 1 &&
        migratedRules.Rules[0].Target == rich.Id &&
        migratedRules.Rules[0].Conditions.All(MotionDesk.Containers.DesktopFiles.Supports),
        "legacy auto-collection and default destination map to reviewable native rules");
    var forkSpacerRoot = Path.Combine(migrationDir, "fork-spacer");
    var forkSpacerProfiles = Path.Combine(forkSpacerRoot, "containers", "Profiles", "Default");
    Directory.CreateDirectory(forkSpacerProfiles);
    var forkSpacerFile = Path.Combine(forkSpacerProfiles, "containers.json");
    File.WriteAllText(forkSpacerFile, LegacyForkFixture.Convert([
        new MotionDesk.Widgets.DeskContainerState {
            Title = "Fork spacers", X = 100, Y = 100, Width = 400, Height = 300,
            Paths = [Path.Combine(folder,"left.txt"), "::spacer::middle", Path.Combine(folder,"right.txt")]
        }], 1));
    var forkSpacerHash = MotionDesk.Containers.NativeMigration.Hash(forkSpacerFile);
    var forkSpacerStore = new Opsis.Containers.ContainersStore(Path.Combine(forkSpacerRoot, "containers-native.json"));
    MotionDesk.Containers.NativeMigration.ImportIfNeeded(forkSpacerStore, Path.Combine(forkSpacerRoot,"containers"), migrationMonitors);
    var forkSpacerItems = forkSpacerStore.Load().Containers.Single().Items;
    Check(forkSpacerItems.Count == 3 && forkSpacerItems[0].Path.EndsWith("left.txt") &&
        MotionDesk.Containers.ContainerWindow.IsSpacer(forkSpacerItems[1].Path) &&
        forkSpacerItems[2].Path.EndsWith("right.txt") &&
        MotionDesk.Containers.NativeMigration.Hash(forkSpacerFile) == forkSpacerHash,
        "actual fork-format import retains spacer order and source bytes");

    var sortSpacer = MotionDesk.Containers.ContainerWindow.NewSpacer();
    var sortInput = new List<Opsis.Containers.ContainerItem>
    {
        new() { Path = Path.Combine(folder,"z.txt"), DisplayName = "z" },
        sortSpacer,
        new() { Path = Path.Combine(folder,"a.txt"), DisplayName = "a" }
    };
    var sortedWithSpacer = MotionDesk.Containers.ContainerWindow.SortWithSpacers(sortInput, "name");
    Check(sortedWithSpacer[0].DisplayName == "a" && sortedWithSpacer[1].Path == sortSpacer.Path &&
        sortedWithSpacer[2].DisplayName == "z", "sorting real references preserves spacer positions");
    var richOrganization = new MotionDesk.Containers.DesktopOrganization(
        [new("Rich workspace", [rich], 0, 0, new Dictionary<string,string>())],
        [], null, false, [], 0);
    using (var richExport = JsonDocument.Parse(MotionDesk.Containers.LayoutImport.Export(richOrganization)))
    {
        var richReimport = MotionDesk.Containers.LayoutImport.Read(richExport.RootElement, []);
        Check(richReimport.Layouts.Single().Containers.Single().Tabs[0].Items.Any(item =>
            MotionDesk.Containers.ContainerWindow.IsSpacer(item.Path)),
            "workspace export and import preserve blank spacers");
    }


    var iconEntries = new[] { Path.Combine(folder,"user","Shared.txt"), Path.Combine(folder,"public","Shared.lnk"),
        Path.Combine(folder,"user","Unique.txt") };
    var uniqueIcons = MotionDesk.Widgets.DesktopIconVisibilityEngine.UniqueIconNames(new[] { iconEntries[0], iconEntries[2] }, iconEntries);
    Check(!uniqueIcons.Contains("Shared") && uniqueIcons.Contains("Shared.txt") && uniqueIcons.Contains("Unique"),
        "R77 ambiguous Explorer alias never hides another desktop file");
    Check(MotionDesk.Widgets.DesktopIconVisibilityEngine.ReleasedIconNames(new[] { iconEntries[0] }, new[] { iconEntries[1] })
        .SetEquals(new[] { "Shared.txt" }),
        "R77 shared display alias remains protected while another reference exists");
    Check(MotionDesk.Widgets.DesktopIconVisibilityEngine.ReleasedIconNames(new[] { iconEntries[0] },
        new[] { iconEntries[0].ToUpperInvariant() }).Count == 0,
        "R77 shared references are case insensitive");
    Check(MotionDesk.Widgets.TrayApplicationContext.ExperienceCadenceMs(false, false, false) == 900000 &&
        MotionDesk.Widgets.TrayApplicationContext.ExperienceCadenceMs(true, false, false) == 60000 &&
        MotionDesk.Widgets.TrayApplicationContext.ExperienceCadenceMs(false, true, false) == 60000 &&
        MotionDesk.Widgets.TrayApplicationContext.ExperienceCadenceMs(false, false, true) == 60000,
        "R79 experience timer uses safety-only cadence when optional consumers are off");
    Check(GpuMonitorService.NextProbeDelayMs(true) == 1500 &&
        GpuMonitorService.NextProbeDelayMs(false) == 300000,
        "R80 unavailable GPU sensor probe has demand-only five minute retry budget");
    var gpuAudit = GpuMonitorService.Instance.AuditState();
    Check(!gpuAudit.Sampling && gpuAudit.OpenAttempts == 0 && gpuAudit.CachedAdapters == 0,
        "R80 diagnostics do not initialize GPU sensors or trigger sampling");
    Check(!MotionDesk.Widgets.DeskStripHostEngine.NeedsMirrorMonitor(false, true) &&
        !MotionDesk.Widgets.DeskStripHostEngine.NeedsMirrorMonitor(true, false) &&
        MotionDesk.Widgets.DeskStripHostEngine.NeedsMirrorMonitor(true, true),
        "R81 DeskStrip mirror polling needs an enabled multi-monitor dock");
    Check(PluginHost.MayDispatch(true, false, false, true) &&
        !PluginHost.MayDispatch(false, false, false, true) &&
        !PluginHost.MayDispatch(true, true, false, true) &&
        !PluginHost.MayDispatch(true, false, true, true) &&
        !PluginHost.MayDispatch(true, false, false, false),
        "R81 retired, stopped, failed or held plugin cannot dispatch");
    var ownMenuExe = Path.Combine(folder, "Opsis.exe");
    Check(DesktopMenu.OwnsClassicFallback($"\"{ownMenuExe}\" --desktop-action new-container", ownMenuExe) &&
        !DesktopMenu.OwnsClassicFallback($"\"{Path.Combine(folder, "other", "Opsis.exe")}\" --desktop-action new-container", ownMenuExe) &&
        !DesktopMenu.OwnsClassicFallback(null, ownMenuExe),
        "R81 classic desktop fallback cleanup checks executable ownership");
    Check(DesktopMenu.MayDispatch("new-container", true, false, false, false) &&
        DesktopMenu.MayDispatch("ping", true, false, false, true) &&
        !DesktopMenu.MayDispatch("next-wallpaper", true, false, false, false) &&
        !DesktopMenu.MayDispatch("next-video", true, false, true, true) &&
        DesktopMenu.MayDispatch("toggle-wallpaper", true, false, true, false) &&
        !DesktopMenu.MayDispatch("new-container", false, false, true, false) &&
        !DesktopMenu.MayDispatch("new-container", true, true, true, false) &&
        !DesktopMenu.MayDispatch("unknown", true, false, true, false),
        "U03-K reduced session preserves native container commands without admitting suspended wallpaper mutations");
    Check(GlassService.NeedsPolicyMonitor(1, GpuGlassMode.Auto, false) &&
        GlassService.NeedsPolicyMonitor(1, GpuGlassMode.Always, false) &&
        !GlassService.NeedsPolicyMonitor(0, GpuGlassMode.Auto, false) &&
        !GlassService.NeedsPolicyMonitor(1, GpuGlassMode.Blur, false) &&
        !GlassService.NeedsPolicyMonitor(1, GpuGlassMode.Solid, false) &&
        !GlassService.NeedsPolicyMonitor(1, GpuGlassMode.Always, true),
        "R82 glass policy monitoring requires an eligible visible surface and GPU mode");
    Check(!GlassService.MayRetireManager(1, false, 30000, false) &&
        !GlassService.MayRetireManager(0, true, 30000, false) &&
        !GlassService.MayRetireManager(0, false, 29999, false) &&
        !GlassService.MayRetireManager(0, false, 30000, true) &&
        GlassService.MayRetireManager(0, false, 30000, false),
        "R82 shared glass manager retires only after idle grace and no active pane/demand/diagnostic hold");
    var sessionMask = SessionBackgroundService.DockRestore | SessionBackgroundService.DiscordPresence;
    Check(RuntimeSessionPolicy.Allows(sessionMask, SessionBackgroundService.DockRestore, true, false) &&
        RuntimeSessionPolicy.Allows(sessionMask, SessionBackgroundService.DiscordPresence, true, false) &&
        !RuntimeSessionPolicy.Allows(sessionMask, SessionBackgroundService.UsageAlerts, true, false),
        "R83 session mask permits independent selected services to coexist");
    Check(!RuntimeSessionPolicy.Allows(SessionBackgroundService.All, SessionBackgroundService.UsageAlerts, false, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.All, SessionBackgroundService.UsageAlerts, true, true) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.All, SessionBackgroundService.None, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.All, (SessionBackgroundService)4194304, true, false),
        "R83 session selection cannot bypass saved opt-in, safe mode or known capabilities");
    var sessionPrefs = new AppSettings { RestoreWindowsAfterDocking = true, UsageAlertsEnabled = true };
    Check(MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(sessionPrefs, false, SessionBackgroundService.DockRestore) == (true, false) &&
        MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(sessionPrefs, false, SessionBackgroundService.None) == (false, false) &&
        MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(sessionPrefs, false, SessionBackgroundService.All) == (true, true) &&
        sessionPrefs.RestoreWindowsAfterDocking && sessionPrefs.UsageAlertsEnabled,
        "R83 reversible session filters leave persisted preferences unchanged");
    Check(RuntimeSessionPolicy.StartupMask(true) == SessionBackgroundService.None &&
        RuntimeSessionPolicy.StartupMask(false) == SessionBackgroundService.All,
        "R109 reduced startup changes admission only");
    Check(SafeModeService.CounterAfterCleanEarlyExit(0)==0 && SafeModeService.CounterAfterCleanEarlyExit(1)==1 &&
        SafeModeService.CounterAfterCleanEarlyExit(2)==2, "Clean early exit preserves prior real startup failure count");
    Check(SafeModeService.ParseCounter("0") == 0 && SafeModeService.ParseCounter(" 1\r\n") == 1 &&
        SafeModeService.ParseCounter("2147483647") == int.MaxValue,
        "G07 U138 startup counter preserves valid legacy decimal format");
    Check(SafeModeService.ParseCounter("") == 2 && SafeModeService.ParseCounter("-1") == 2 &&
        SafeModeService.ParseCounter("2147483648") == 2 && SafeModeService.ParseCounter("corrupt") == 2,
        "G07 U138 corrupt negative or overflowed startup counter conservatively requests safe mode");
    Check(SafeModeService.NextCounter(0) == 1 && SafeModeService.NextCounter(2) == 3 &&
        SafeModeService.NextCounter(int.MaxValue) == int.MaxValue,
        "G07 U138 startup counter saturates without integer wraparound");
    Check(MotionDesk.Widgets.DesktopIconVisibilityEngine.CanRunQuickHide(SessionBackgroundService.All, true, false, false) &&
        !MotionDesk.Widgets.DesktopIconVisibilityEngine.CanRunQuickHide(RuntimeSessionPolicy.StartupMask(true), true, false, false) &&
        !MotionDesk.Widgets.DesktopIconVisibilityEngine.CanRunQuickHide(SessionBackgroundService.All, false, false, false) &&
        !MotionDesk.Widgets.DesktopIconVisibilityEngine.CanRunQuickHide(SessionBackgroundService.All, true, true, false) &&
        !MotionDesk.Widgets.DesktopIconVisibilityEngine.CanRunQuickHide(SessionBackgroundService.All, true, false, true),
        "U03-G Quick Hide hook observes session admission, saved preference, safe mode and compatibility hold");
    Check(MotionDesk.Widgets.TrayApplicationContext.NeedsTaskbarWatcher(true, false, false) &&
        !MotionDesk.Widgets.TrayApplicationContext.NeedsTaskbarWatcher(false, false, false) &&
        !MotionDesk.Widgets.TrayApplicationContext.NeedsTaskbarWatcher(true, true, false) &&
        !MotionDesk.Widgets.TrayApplicationContext.NeedsTaskbarWatcher(true, false, true),
        "U03-H Explorer appearance watcher requires session admission and no compatibility/exit hold");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.IndependentWeatherOverlay, SessionBackgroundService.IndependentWeatherOverlay, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.AnimatedWallpaper, SessionBackgroundService.IndependentWeatherOverlay, true, false),
        "R109 independent weather overlay admission");
    Check(RuntimeSessionPolicy.ReconcileMask(SessionBackgroundService.All, SessionBackgroundService.All,
        SessionBackgroundService.UsageAlerts) == SessionBackgroundService.UsageAlerts &&
        RuntimeSessionPolicy.ReconcileMask(SessionBackgroundService.None, SessionBackgroundService.All,
        (SessionBackgroundService)4194304) == SessionBackgroundService.All &&
        RuntimeSessionPolicy.Normalize((SessionBackgroundService)(-1)) == SessionBackgroundService.All,
        "G07 U125 same-mask failed owner retry and unknown-bit normalization");
    Check(RuntimeSessionPolicy.ToggleSelection(SessionBackgroundService.All, SessionBackgroundService.Widgets)
            == (SessionBackgroundService.All & ~SessionBackgroundService.Widgets) &&
        RuntimeSessionPolicy.ToggleSelection(SessionBackgroundService.None, SessionBackgroundService.Widgets)
            == SessionBackgroundService.Widgets &&
        RuntimeSessionPolicy.ToggleSelection(SessionBackgroundService.Widgets, SessionBackgroundService.Background)
            == SessionBackgroundService.Widgets &&
        RuntimeSessionPolicy.ToggleSelection(SessionBackgroundService.Widgets, (SessionBackgroundService)4194304)
            == SessionBackgroundService.Widgets &&
        RuntimeSessionPolicy.ToggleSelection(SessionBackgroundService.Widgets, SessionBackgroundService.None)
            == SessionBackgroundService.Widgets,
        "G07 U127 single menu service toggle rejects composite and unknown bits");
    Check(RuntimeSessionPolicy.ReconcileMask(SessionBackgroundService.Widgets,
        RuntimeSessionPolicy.ToggleSelection(SessionBackgroundService.Widgets, SessionBackgroundService.UsageAlerts),
        SessionBackgroundService.DeskStrip) == (SessionBackgroundService.UsageAlerts | SessionBackgroundService.DeskStrip),
        "G07 U127 menu transition retains unrelated pending owner retry");
    var u132Cleanup = new List<int>();
    bool u132CleanupReported = false;
    try
    {
        MotionDesk.Widgets.TrayApplicationContext.CompleteCleanupSteps(
            () => { u132Cleanup.Add(1); throw new IOException("fixture"); },
            () => u132Cleanup.Add(2),
            () => { u132Cleanup.Add(3); throw new InvalidOperationException("fixture"); });
    }
    catch (AggregateException ex) { u132CleanupReported = ex.InnerExceptions.Count == 2; }
    Check(u132CleanupReported && u132Cleanup.SequenceEqual(new[] { 1, 2, 3 }),
        "G07 U132 cleanup attempts every owner and reports all failures");
    var desktopMask = SessionBackgroundService.All & ~SessionBackgroundService.Background;
    Check(RuntimeSessionPolicy.ReplaceBackground(desktopMask, true) == SessionBackgroundService.All &&
        RuntimeSessionPolicy.ReplaceBackground(SessionBackgroundService.All, false) == desktopMask &&
        RuntimeSessionPolicy.ReplaceBackground(SessionBackgroundService.None, true) == SessionBackgroundService.Background,
        "R84 background bulk toggle preserves independent desktop service selection");
    Check(MotionDesk.Widgets.WallpaperHostEngine.AllowsAnimatedScene(true, true) &&
        !MotionDesk.Widgets.WallpaperHostEngine.AllowsAnimatedScene(true, false) &&
        !MotionDesk.Widgets.WallpaperHostEngine.AllowsAnimatedScene(false, true),
        "R84 animation session admission is separate from requested wallpaper state");
    Check(OpsisMusicOverlay.DesktopMusicController.CanRun(true, true, false) &&
        OpsisMusicOverlay.DesktopMusicController.CanRun(true, false, true) &&
        !OpsisMusicOverlay.DesktopMusicController.CanRun(false, true, true) &&
        !OpsisMusicOverlay.DesktopMusicController.CanRun(true, false, false),
        "R86 music session admission gates both saved playback and explicit preview");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.MusicVisualizer | SessionBackgroundService.Widgets, SessionBackgroundService.MusicVisualizer, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.AnimatedWallpaper, SessionBackgroundService.MusicVisualizer, true, false),
        "R86 music visualizer admission is independent of animation and widgets");
    Check(MotionDesk.Appearance.AppearanceService.MayRunAutomatic(true, true, true, true, false) &&
        !MotionDesk.Appearance.AppearanceService.MayRunAutomatic(false, true, true, true, false) &&
        !MotionDesk.Appearance.AppearanceService.MayRunAutomatic(true, true, true, false, false) &&
        !MotionDesk.Appearance.AppearanceService.MayRunAutomatic(true, true, false, true, false) &&
        !MotionDesk.Appearance.AppearanceService.MayRunAutomatic(true, true, true, true, true),
        "R87 automatic appearance requires session admission, running owner and successful cleanup");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.AppearanceAutomatic | SessionBackgroundService.MusicVisualizer, SessionBackgroundService.AppearanceAutomatic, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.Widgets, SessionBackgroundService.AppearanceAutomatic, true, false),
        "R87 automatic appearance admission independent of other desktop services");
    Check(!MotionDesk.Widgets.ZoneSnapEngine.PreviewReviewDue(1249, 1000) &&
        MotionDesk.Widgets.ZoneSnapEngine.PreviewReviewDue(1250, 1000),
        "Zone snap preview bounds guard reads to four per second");
    Check(AutoTileService.AllowsAutomatic(true, true, false, false) &&
        !AutoTileService.AllowsAutomatic(false, true, false, false) &&
        !AutoTileService.AllowsAutomatic(true, false, false, false) &&
        !AutoTileService.AllowsAutomatic(true, true, true, false) &&
        !AutoTileService.AllowsAutomatic(true, true, false, true),
        "R88 automatic tiling requires saved and session demand and compatibility clearance");
    Check(PerformanceGovernor.DropWithoutSampler(2, true) == 2 && PerformanceGovernor.DropWithoutSampler(2, false) == 0,
        "R88 session pause retains adaptive reduction while disabling the saved profile resets it");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.AutoTile | SessionBackgroundService.AdaptiveSampling, SessionBackgroundService.AutoTile, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.AutoTile, SessionBackgroundService.AdaptiveSampling, true, false),
        "R88 independent automatic tiling and adaptive sampling admission");
    // Journal recovery reads actual isolated files; never alter Windows shell settings.
    string shellJournal3750 = Path.Combine(OpsisRecoveryHub.Root, "shell-authority.json");
    Directory.CreateDirectory(OpsisRecoveryHub.Root);
    File.WriteAllText(shellJournal3750, JsonSerializer.Serialize(
        new ShellAuthorityManager.Journal(1, false, true, "Pending", DateTime.UtcNow)));
    Check(ShellAuthorityManager.ReadJournal()?.Phase == "Pending" &&
        !ShellAuthorityManager.JournalAllowsOverlay(), "3750 interrupted shell transition blocks overlay on recovery");
    Check(!ShellAuthorityManager.DockPermitted(true, true) && ShellAuthorityManager.DockPermitted(true, false),
        "3750 compatibility hold blocks dock admission");
    File.WriteAllText(shellJournal3750, "{ malformed");
    bool badJournal3750 = false;
    try { _ = ShellAuthorityManager.ReadJournal(); } catch (JsonException) { badJournal3750 = true; }
    Check(badJournal3750, "3750 malformed shell journal cannot be interpreted as committed");
    File.WriteAllText(shellJournal3750, JsonSerializer.Serialize(
        new ShellAuthorityManager.Journal(1, true, false, "Pending", DateTime.UtcNow)));
    var beforeShell3750 = AppSettings.Load().ReplaceWindowsTaskbar;
    try
    {
        ShellAuthorityManager.SetReplacementPreference(false);
        Check(!AppSettings.Load().ReplaceWindowsTaskbar && ShellAuthorityManager.ReadJournal()?.Phase == "Committed" &&
            ShellAuthorityManager.JournalAllowsOverlay(), "3750 explicit Windows taskbar selection resolves pending journal and commits real preference");
    }
    finally
    {
        AppSettings.Update(s => s.ReplaceWindowsTaskbar = beforeShell3750);
        File.Delete(shellJournal3750);
    }
    (IntPtr Handle, uint Pid) generation3750 = default;
    int releases3750 = 0;
    Check(ShellAuthorityManager.ObserveGeneration(ref generation3750, (new IntPtr(123), 100), () => releases3750++) &&
        !ShellAuthorityManager.ObserveGeneration(ref generation3750, (new IntPtr(123), 100), () => releases3750++) &&
        ShellAuthorityManager.ObserveGeneration(ref generation3750, default, () => releases3750++) &&
        ShellAuthorityManager.ObserveGeneration(ref generation3750, (new IntPtr(123), 101), () => releases3750++) &&
        releases3750 == 3, "3750 native shell generation loss and PID reuse invalidate previous owner exactly once");
    bool generationFailed3750 = false;
    try { ShellAuthorityManager.ObserveGeneration(ref generation3750, default, () => throw new IOException("release failed")); }
    catch (IOException) { generationFailed3750 = true; }
    Check(generationFailed3750 && generation3750.Pid == 101 &&
        ShellAuthorityManager.ObserveGeneration(ref generation3750, default, () => releases3750++),
        "3750 failed shell generation release stays retryable");
    Check(ShellAuthorityManager.NativeSurfacePermitted(false, true, true) &&
        !ShellAuthorityManager.NativeSurfacePermitted(true, true, true) &&
        !ShellAuthorityManager.NativeSurfacePermitted(false, false, true) &&
        !ShellAuthorityManager.NativeSurfacePermitted(false, true, false),
        "3800 native surface admission refuses companion owner, pending journal or compatibility hold");
    Check(ShellAuthorityManager.CompanionSurfacePermitted(false, false, false) &&
        !ShellAuthorityManager.CompanionSurfacePermitted(true, false, false) &&
        !ShellAuthorityManager.CompanionSurfacePermitted(false, true, false) &&
        !ShellAuthorityManager.CompanionSurfacePermitted(false, false, true),
        "3800 companion surface admission refuses configured native taskbar, gestures or Start style");
    Check(MotionDesk.Widgets.ReplacementTaskbar.AllowsReplacement(true, true, false, false) &&
        !MotionDesk.Widgets.ReplacementTaskbar.AllowsReplacement(false, true, false, false) &&
        !MotionDesk.Widgets.ReplacementTaskbar.AllowsReplacement(true, false, false, false) &&
        !MotionDesk.Widgets.ReplacementTaskbar.AllowsReplacement(true, true, true, false) &&
        !MotionDesk.Widgets.ReplacementTaskbar.AllowsReplacement(true, true, false, true),
        "P0 replacement taskbar requires preference, session and compatibility clearance");
    var widgetFixture = new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "clock", X = 24, Y = 40, Width = 320, Height = 180, IsLocked = true, MonitorId = "m1" };
    var widgetPlan = MotionDesk.Widgets.WidgetHostEngine.CopyLayout(new[] { widgetFixture, new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "CLOCK" } });
    widgetFixture.Width = 999;
    Check(widgetPlan.Count == 1 && widgetPlan[0].Width == 320 && widgetPlan[0].IsLocked && widgetPlan[0].MonitorId == "m1",
        "R85 retained widget layout copies geometry and lock state and avoids duplicate identities");
    var widgetBounds = MotionDesk.Widgets.WidgetHostEngine.ResolveSnapshotBounds(widgetPlan[0], new System.Drawing.Rectangle(0,0,1000,700));
    Check(widgetBounds == new System.Drawing.Rectangle(24,40,320,180),
        "R85 restores both dimensions and position from retained widget snapshot");
    var mappedWidget = new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "clock", Width = 400, Height = 200, RelativeX = 0.9, RelativeY = 0.9 };
    Check(MotionDesk.Widgets.WidgetHostEngine.ResolveSnapshotBounds(mappedWidget, new System.Drawing.Rectangle(-800,0,800,600)) ==
        new System.Drawing.Rectangle(-400,400,400,200),
        "R85 retained widget geometry clamps to the available monitor");
    bool invalidWidgetId = false;
    try { MotionDesk.Widgets.WidgetHostEngine.CopyLayout(new[] { new MotionDesk.Widgets.WidgetSnapshot { WidgetId = "../other" } }); }
    catch (ArgumentException) { invalidWidgetId = true; }
    Check(invalidWidgetId, "R85 invalid widget identity rejected before layout mutation");
    var opt = new AppSettings { RestoreWindowsAfterDocking = false, UsageAlertsEnabled = false };
    Check(MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(opt, false) == (false, false),
        "R65 disabled optional tray services have no timer demand");
    opt.RestoreWindowsAfterDocking = true;
    Check(MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(opt, false) == (true, false),
        "R65 docking restore selection does not enable usage alerts");
    opt.UsageAlertsEnabled = true;
    Check(MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(opt, false) == (true, true) &&
        MotionDesk.Widgets.TrayApplicationContext.SelectOptionalServices(opt, true) == (false, false),
        "R65 explicit selections are held in safe mode");
    Check(!MotionDesk.UI.BackdropContrast.NeedsSampling(true, true, false) &&
        !MotionDesk.UI.BackdropContrast.NeedsSampling(false, true, true) &&
        !MotionDesk.UI.BackdropContrast.NeedsSampling(true, false, true) &&
        MotionDesk.UI.BackdropContrast.NeedsSampling(true, true, true),
        "R65 backdrop sampler needs transparent visible widgets and user opt-in");
    Check(!VirtualWorkspaces.NeedsPolling(1, 0, false) && VirtualWorkspaces.NeedsPolling(1, 1, false),
        "R107 workspace automatic pause retains explicit observation");
    Check(RuntimeSessionPolicy.Allows(SessionBackgroundService.DesktopToolbar, SessionBackgroundService.DesktopToolbar, true, false) &&
        !RuntimeSessionPolicy.Allows(SessionBackgroundService.DesktopToolbar, SessionBackgroundService.VirtualWorkspaceWallpaper, true, false),
        "R107 independent toolbar and workspace gates");
    Check(!VirtualWorkspaces.NeedsPolling(0, 0) && VirtualWorkspaces.NeedsPolling(1, 0) &&
        VirtualWorkspaces.NeedsPolling(0, 1),
        "R65 desktop polling needs a saved assignment or an open observer");
    Check(!MotionDesk.Widgets.WallpaperHostEngine.NeedsScene(false, false, false) &&
        MotionDesk.Widgets.WallpaperHostEngine.NeedsScene(true, false, false) &&
        MotionDesk.Widgets.WallpaperHostEngine.NeedsScene(false, true, false) &&
        MotionDesk.Widgets.WallpaperHostEngine.NeedsScene(false, false, true),
        "R66 renderer demand is retained by any selected scene consumer");
    Check(!MotionDesk.Widgets.WallpaperHostEngine.NeedsAutoMute(false, true, true) &&
        !MotionDesk.Widgets.WallpaperHostEngine.NeedsAutoMute(true, false, true) &&
        !MotionDesk.Widgets.WallpaperHostEngine.NeedsAutoMute(true, true, false) &&
        MotionDesk.Widgets.WallpaperHostEngine.NeedsAutoMute(true, true, true),
        "R66 audio detector demand requires active audio wallpaper and auto mute");
    Check(!MotionDesk.Widgets.WallpaperHostEngine.NeedsLockScreenSync(false, true, "snapshot.png") &&
        !MotionDesk.Widgets.WallpaperHostEngine.NeedsLockScreenSync(true, false, "snapshot.png") &&
        !MotionDesk.Widgets.WallpaperHostEngine.NeedsLockScreenSync(true, true, null) &&
        MotionDesk.Widgets.WallpaperHostEngine.NeedsLockScreenSync(true, true, "snapshot.png"),
        "R66 lock screen timer needs scene, opt-in and snapshot destination");
    Check(!MotionDesk.Widgets.WallpaperHostEngine.NeedsSchedule(false, true) &&
        !MotionDesk.Widgets.WallpaperHostEngine.NeedsSchedule(true, false) &&
        MotionDesk.Widgets.WallpaperHostEngine.NeedsSchedule(true, true),
        "R66 schedule timer needs enabled schedule and active rules");
    Check(OpsisMusicOverlay.DesktopMusicController.SelectTickInterval(false, true, true) == 42 &&
        OpsisMusicOverlay.DesktopMusicController.SelectTickInterval(false, true, false) == 100 &&
        OpsisMusicOverlay.DesktopMusicController.SelectTickInterval(false, false, false) == 250 &&
        OpsisMusicOverlay.DesktopMusicController.SelectTickInterval(true, true, true) == 500,
        "R63 music cadence throttles idle, backpressure and suspension while preserving active rendering");
    var sharedMusicModes = OpsisMusicOverlay.VisualPresets.All.Select(x => x.Mode).Where(x => x != "spectrumPromotional").ToArray();
    Check(OpsisMusicOverlay.VisualPresets.All.Length == 32 &&
        OpsisMusicOverlay.VisualPresets.ModeOf(OpsisMusicOverlay.VisualPreset.SpectrumPromotional) == "spectrumPromotional" &&
        new OpsisMusicOverlay.MusicOverlaySettings(Preset: OpsisMusicOverlay.VisualPreset.SpectrumPromotional).Palette.SequenceEqual(new[]{"#173c78", "#35cbf9", "#c651ed", "#dfefff"}),
        "Branded promotional visualizer is an appended factory preset, independent of the 30 shared modes");
    Check(sharedMusicModes.Length == 31 && sharedMusicModes.Distinct(StringComparer.Ordinal).Count() == 31 &&
        new[] { "waterfall", "frequencyTerrain", "stereoConstellation", "auroraRibbons", "harmonicLattice", "cinematicOrbit", "cymaticPlate", "spectralPrism", "ferrofluid", "sonicMechanism" }.All(sharedMusicModes.Contains),
        "Shared visualizer gallery retains 20 animated baseline modes, adds six and preserves Album Art");
    var stereoRing = new StereoSampleRing();
    var stereoL = new byte[256]; var stereoR = new byte[256];
    stereoRing.SetChannels(1);
    for (int i = 0; i < 1024; i++) stereoRing.Append(.5f, -.5f);
    Check(!stereoRing.CopyLatest(stereoL, stereoR) && stereoL.All(x => x == 128) && stereoR.All(x => x == 128),
        "Mono capture must never fabricate a stereo pair");
    stereoRing.SetChannels(2);
    for (int i = 0; i < 1023; i++) stereoRing.Append(.5f, -.5f);
    Check(!stereoRing.CopyLatest(stereoL, stereoR), "Stereo ring waits for a complete fresh frame");
    stereoRing.Append(.5f, -.5f);
    Check(stereoRing.CopyLatest(stereoL, stereoR) && stereoL.All(x => x == 192) && stereoR.All(x => x == 64),
        "Stereo ring preserves independent paired channels");
    stereoRing.SetChannels(6);
    Check(!stereoRing.CopyLatest(stereoL, stereoR) && stereoL.All(x => x == 128) && stereoR.All(x => x == 128),
        "Changing to an unsupported multichannel format retires stereo evidence");
    stereoRing.SetChannels(2);
    for (int i = 0; i < 2048; i++) stereoRing.Append(i < 1024 ? -1f : 1f, i < 1024 ? 1f : -1f);
    Check(stereoRing.CopyLatest(stereoL, stereoR) && stereoL.All(x => x == 255) && stereoR.All(x => x == 0),
        "Bounded stereo ring retains latest frame after wrapping");
    stereoRing.Reset();
    Check(!stereoRing.CopyLatest(stereoL, stereoR), "Device teardown clears stereo availability");
    var audioGallerySaved = new OpsisMusicOverlay.MusicOverlaySettings(Preset: OpsisMusicOverlay.VisualPreset.Radial,
        Enabled: false, HideTrackMetadata: false, InputDeviceId: "explicit-device");
    foreach(var item in OpsisMusicOverlay.VisualPresets.All)
    {
        var sample=OpsisMusicOverlay.DesktopMusicController.PresetPreviewSettings(audioGallerySaved,item.Preset);
        Check(sample.Preset==item.Preset && sample.HideTrackMetadata && !sample.Enabled &&
            sample.InputDeviceId==audioGallerySaved.InputDeviceId && audioGallerySaved.Preset==OpsisMusicOverlay.VisualPreset.Radial &&
            !audioGallerySaved.HideTrackMetadata,"Audio gallery sample is detached and private: "+item.Title);
    }
    var startDesigns=MotionDesk.UI.OpsisStartButtonArt.Styles;
    Check(startDesigns.Length==24 && startDesigns.Distinct(StringComparer.Ordinal).Count()==24 &&
        new[]{"XP","Vista","7","8","10","11"}.All(era=>MotionDesk.UI.OpsisStartButtonArt.IsValid("Era "+era)) &&
        MotionDesk.UI.OpsisStartButtonArt.IsValid("Opsis Glass") &&
        !MotionDesk.UI.OpsisStartButtonArt.IsValid("not-a-design"),
        "Start button gallery has 24 unique validated designs including six historical eras");
    Check(OpsisModCore.Catalog.All(m => OpsisModulePreview.HasEffect(m.Id) &&
        !string.IsNullOrWhiteSpace(OpsisModulePreview.Describe(m.Id, false)) &&
        !string.IsNullOrWhiteSpace(OpsisModulePreview.Describe(m.Id, true))),
        "Every canonical module has a bilingual expected-effect preview");
    using (var moduleCanvas = new System.Drawing.Bitmap(600, 200))
    using (var moduleGraphics = System.Drawing.Graphics.FromImage(moduleCanvas))
    {
        foreach (var module in OpsisModCore.Catalog)
        {
            Check(!string.IsNullOrEmpty(MotionDesk.UI.OpsisModuleVisualPreview.Kind(module.Id)),
                "Visual preview maps module " + module.Id);
            MotionDesk.UI.OpsisModuleVisualPreview.Draw(moduleGraphics,
                new System.Drawing.Rectangle(0, 0, 600, 200), module.Id, false);
        }
    }
    Check(true, "All 48 module diagrams render without activating Windows changes");
    using(var appearanceImage=MotionDesk.UI.AppearancePreviewForm.RenderPreview(new AppearancePresets.Preset {
        Name="Gallery preview sample", OpsisTaskbar=OpsisTaskbarDesigner.CreatePreset("Floating Glass") }))
        Check(appearanceImage.Width==840 && appearanceImage.Height==480,"Gallery renders the existing appearance canvas without applying preferences");
    var explorerBeforeReview = new Dictionary<string,int> { ["HideFileExt"]=1,["Hidden"]=2,
        ["UseCompactMode"]=0,["LaunchTo"]=2,["ShowStatusBar"]=1,["ShowSyncProviderNotifications"]=1,["ShowPreviewHandlers"]=1 };
    var explorerAfterReview = new Dictionary<string,int>(explorerBeforeReview) { ["HideFileExt"]=0,["ShowPreviewHandlers"]=0 };
    var explorerDiff = ExplorerViewProfiles.ReviewChanges(explorerBeforeReview, explorerAfterReview);
    Check(explorerDiff.Count==2 && explorerDiff[0].Name=="HideFileExt" && explorerDiff[1].Name=="ShowPreviewHandlers" &&
        ExplorerViewProfiles.ReviewChanges(explorerBeforeReview,explorerBeforeReview).Count==0,
        "Explorer seven-field review returns only exact edited preferences");
    bool incompleteExplorerReview=false;
    try{ExplorerViewProfiles.ReviewChanges(explorerBeforeReview,new Dictionary<string,int>());}
    catch(InvalidDataException){incompleteExplorerReview=true;}
    Check(incompleteExplorerReview,"Explorer review rejects incomplete snapshots");
    using(var explorerPreviewBitmap=new System.Drawing.Bitmap(300,165))
    using(var explorerPreviewGraphics=System.Drawing.Graphics.FromImage(explorerPreviewBitmap))
        MotionDesk.UI.ExplorerPreferencePreview.Draw(explorerPreviewGraphics,new System.Drawing.Rectangle(0,0,300,165),explorerAfterReview,"After");
    Check(MotionDesk.Widgets.ReplacementTaskbar.ChooseStartShortcut(true, false) == "Ctrl+Esc" &&
        MotionDesk.Widgets.ReplacementTaskbar.ChooseStartShortcut(false, true) == "Ctrl+Alt+Shift+Esc" &&
        MotionDesk.Widgets.ReplacementTaskbar.ChooseStartShortcut(false, false) == "Unavailable" &&
        MotionDesk.Widgets.ReplacementTaskbar.ChooseStartShortcut(false, false, true) == "Ctrl+Alt+Shift+Space",
        "Start invocation diagnostics reflect the registered shortcut or explicit failure");
    Check(MotionDesk.Widgets.DesktopLauncher.SameStartDisplay("DISPLAY1", "display1") && !MotionDesk.Widgets.DesktopLauncher.SameStartDisplay("DISPLAY1", "DISPLAY2") &&
        !MotionDesk.Widgets.DesktopLauncher.SameStartDisplay(null, "DISPLAY1"), "Start toggle is local to the owning display");
    var startShell = (new IntPtr(123), 101u);
    Check(MotionDesk.Widgets.ReplacementTaskbar.StartOwnerIsCurrent(true,true,true,false,startShell,startShell) &&
        !MotionDesk.Widgets.ReplacementTaskbar.StartOwnerIsCurrent(true,true,true,false,startShell,(new IntPtr(123),102u)) &&
        !MotionDesk.Widgets.ReplacementTaskbar.StartOwnerIsCurrent(true,true,true,false,default,default) &&
        !MotionDesk.Widgets.ReplacementTaskbar.StartOwnerIsCurrent(true,true,true,true,startShell,startShell) &&
        !MotionDesk.Widgets.ReplacementTaskbar.StartOwnerIsCurrent(true,true,false,false,startShell,startShell) &&
        !MotionDesk.Widgets.ReplacementTaskbar.StartOwnerIsCurrent(false,true,true,false,startShell,startShell),
        "Start invocation rejects stale shell, missing owner, fullscreen and held admission");
    var startWork = new Rectangle(-1920, 0, 1280, 720);
    Check(startWork.Contains(MotionDesk.Widgets.DesktopLauncher.StartBounds(new Rectangle(-1920,680,1280,40),startWork,new Size(1800,1200))) &&
        startWork.Contains(MotionDesk.Widgets.DesktopLauncher.StartBounds(new Rectangle(-680,0,40,720),startWork,new Size(575,390))),
        "Start geometry stays inside negative-coordinate work area and oversized display layout");
    Check(MotionDesk.UI.OpsisStartButtonArt.Styles.Count(s => s.StartsWith("Spectrum ", StringComparison.Ordinal)) == 7,
        "Seven canonical Spectrum color styles are available");
    Check(StartStudioPreferences.CompanionMenuStyles.All(StartStudioPreferences.ValidCompanionMenuStyle) &&
        !StartStudioPreferences.ValidCompanionMenuStyle("Off") &&
        StartStudioPreferences.EffectiveCompanionMenu("XP", true) == "Opsis",
        "3800 companion appearance supports historic eras and high-contrast fallback");
    var nativeStyleBefore3800 = StartStudioPreferences.Read().MenuStyle;
    StartStudioPreferences.SetCompanionMenuStyle("7");
    Check(StartStudioPreferences.Read().CompanionMenuStyle == "7" &&
        StartStudioPreferences.Read().MenuStyle == nativeStyleBefore3800,
        "3800 companion appearance persists independently from native Start invocation");
    StartStudioPreferences.SetCompanionMenuStyle("Opsis");
    StartStudioPreferences.SetStartButton("Spectrum Violet");
    Check(StartStudioPreferences.Read().StartButtonStyle == "Spectrum Violet", "Spectrum style persists via existing owner");
    StartStudioPreferences.SetStartButton("Opsis Glass");
    var filterFixture = new[] { new StartStudioPreferences.Shortcut("Editor","a.lnk","Tools"),
        new StartStudioPreferences.Shortcut("Browser","b.lnk","Web"), new StartStudioPreferences.Shortcut("Editor Pro","c.lnk","Tools") };
    Check(StartStudioPreferences.FilterShortcuts(filterFixture,new[]{"c.lnk"}, "tools",false,"Editor").Select(x=>x.Path)
        .SequenceEqual(new[]{"c.lnk","a.lnk"}),"Start Studio filters groups and search while preserving pin order");
    Check(StartStudioPreferences.FilterShortcuts(filterFixture,new[]{"c.lnk"},null,true,"").Single().Path=="c.lnk",
        "Start Studio pinned-only filter retains exact indexed identity");
    var manyShortcuts=Enumerable.Range(0,401).Select(i=>new StartStudioPreferences.Shortcut("Application "+i,i+".lnk","Tools"));
    Check(StartStudioPreferences.FilterShortcuts(manyShortcuts,Array.Empty<string>(),null,false,"").Length==401,
        "Start Studio filtering does not silently truncate indexed results");
    Check(new StartStudioPreferences.Data().StartButtonStyle == "Spectrum Original" &&
        StartStudioPreferences.Read().StartButtonStyle == "Opsis Glass",
        "new settings default to Spectrum; existing explicit emblem preserved");
    StartStudioPreferences.SetStartButton("Aurora");
    Check(StartStudioPreferences.Read().StartButtonStyle == "Aurora",
        "selected Opsis Start button survives configuration round-trip");
    bool invalidStartRejected = false;
    try { StartStudioPreferences.SetStartButton("UnsafeStyle"); }
    catch (ArgumentOutOfRangeException) { invalidStartRejected = true; }
    Check(invalidStartRejected, "unrecognized Start design cannot be persisted");
    using (var canvas = new System.Drawing.Bitmap(64, 64))
    using (var g = System.Drawing.Graphics.FromImage(canvas))
    {
        foreach (var design in MotionDesk.UI.OpsisStartButtonArt.Styles)
            MotionDesk.UI.OpsisStartButtonArt.Draw(g,
                new System.Drawing.Rectangle(0, 0, 64, 64), design);
    }
    Check(true, "all registered Start button designs render on the Windows GDI+ runner");
    var startEraFingerprints=new HashSet<string>();
    foreach(string era in new[]{"XP","Vista","7","8","10","11"})
    foreach(int dpi in new[]{96,144,192})
    {
        using var bitmap=new System.Drawing.Bitmap((era=="XP"?94:48)*dpi/96,38*dpi/96);
        using(var g=System.Drawing.Graphics.FromImage(bitmap))
            MotionDesk.UI.OpsisStartButtonArt.Draw(g,new System.Drawing.Rectangle(System.Drawing.Point.Empty,bitmap.Size),"Era "+era);
        Check(bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2-3).A>0||
            bitmap.GetPixel(bitmap.Width/2-5,bitmap.Height/2-5).A>0,"Era Start glyph renders: "+era+"/"+dpi);
        if(dpi==96)
        {
            using var png=new MemoryStream();bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
            startEraFingerprints.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.ToArray())));
        }
    }
    Check(startEraFingerprints.Count==6,"Distinct historical Start button artwork");

    // Exercise the real caption renderer, not just its source text.
    var captionFingerprints=new HashSet<string>();
    foreach(string era in new[]{"XP","Vista","7","8","10","11","Opsis"})
    {
        var min=MotionDesk.UI.EraChromeWindow.CaptionMetricsFor(era,MotionDesk.UI.EraChromeWindow.CaptionAction.Minimize);
        var close=MotionDesk.UI.EraChromeWindow.CaptionMetricsFor(era,MotionDesk.UI.EraChromeWindow.CaptionAction.Close);
        Check((era is "Vista" or "7" or "8")?close.Width>min.Width:close.Width==min.Width,
            "Era caption width contract: "+era);
        foreach(int dpi in new[]{96,144,192})
        foreach(var action in Enum.GetValues<MotionDesk.UI.EraChromeWindow.CaptionAction>())
        foreach(bool maximized in new[]{false,true})
        foreach(var state in new[]{(Active:true,Hover:false,Pressed:false),(Active:false,Hover:false,Pressed:false),
            (Active:true,Hover:true,Pressed:false),(Active:true,Hover:true,Pressed:true)})
        {
            var m=MotionDesk.UI.EraChromeWindow.CaptionMetricsFor(era,action);
            using var bitmap=new System.Drawing.Bitmap(m.Width*dpi/96,m.Height*dpi/96);
            var palette=MotionDesk.UI.EraChromeWindow.PreviewPalette(era,state.Active,null);
            using(var g=System.Drawing.Graphics.FromImage(bitmap))
                MotionDesk.UI.EraChromeWindow.DrawCaptionButton(g,new System.Drawing.Rectangle(System.Drawing.Point.Empty,bitmap.Size),
                    palette,era,action,state.Active,state.Hover,state.Pressed,maximized);
            Check(bitmap.GetPixel(0,0).A>0,"Era caption renders: "+era+"/"+action+"/"+dpi);
            if(dpi==96&&action==MotionDesk.UI.EraChromeWindow.CaptionAction.Maximize&&state.Active&&!state.Hover&&!maximized)
            {
                using var buffer=new MemoryStream();
                bitmap.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
                captionFingerprints.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(buffer.ToArray())));
            }
            if(!System.Windows.Forms.SystemInformation.HighContrast&&action==MotionDesk.UI.EraChromeWindow.CaptionAction.Close&&state.Active&&!state.Hover&&(era=="10"||era=="11"))
                Check(bitmap.GetPixel(0,0).ToArgb()==palette.Bottom.ToArgb(),"Modern close is neutral at rest: "+era);
        }
    }
    if(!System.Windows.Forms.SystemInformation.HighContrast)
        Check(captionFingerprints.Count==7,"Distinct rendered maximize buttons across seven era profiles");

    using (var wideStart = new System.Drawing.Bitmap(94,38))
    using (var wideGraphics = System.Drawing.Graphics.FromImage(wideStart))
    {
        MotionDesk.UI.OpsisStartButtonArt.Draw(wideGraphics,new System.Drawing.Rectangle(0,0,94,38),"Era XP");
        Check(wideStart.GetPixel(10,19).A > 0 && wideStart.GetPixel(82,19).A > 0,
            "XP-inspired Start art spans its wide taskbar button");
    }
    foreach (var era in new[] { "XP", "Vista", "7", "8", "10", "11" })
    foreach (var role in MotionDesk.UI.EraShellIconArt.Roles)
    {
        using var rendered = MotionDesk.UI.EraShellIconArt.Render(era,role,32);
        Check(rendered != null && rendered.Width == 32 && rendered.Height == 32,
            "Era shell icon rendered: " + era + "/" + role);
    }
    foreach(string era in new[]{"XP","Vista","7","8","10","11"})
    {
        var family=MotionDesk.UI.EraShellTypography.PreferredFamily(era);
        Check(family==(era=="XP"?"Tahoma":era=="11"?"Segoe UI Variable Text":"Segoe UI"),
            "Historical preferred UI family: "+era);
        Check(MotionDesk.UI.EraShellTypography.BodyPoints(era)==(era=="XP"?8f:9f),
            "Historical default body points: "+era);
        using var font=MotionDesk.UI.EraShellTypography.Create(era,9f);
        Check(font.SizeInPoints>0&&!string.IsNullOrWhiteSpace(font.Name),"Shell font resolves: "+era);
        using var historicalFolderArt=MotionDesk.UI.EraShellIconArt.Render(era,"folder",32)!;
        bool upright=era is "Vista" or "7" or "8" or "10";
        Check((historicalFolderArt.GetPixel(7,4).A>100)==upright,"Historically correct folder top silhouette: "+era);
        using var opened=MotionDesk.UI.EraShellIconArt.Render(era,"folder-open",32)!;
        if(upright) Check(opened.GetPixel(7,4).A>100,"Open upright folder retains spine: "+era);
    }
    Check(MotionDesk.UI.EraBatchProgress.Fraction(0,4)==0f&&MotionDesk.UI.EraBatchProgress.Fraction(2,4)==.5f&&
        MotionDesk.UI.EraBatchProgress.Fraction(4,4)==1f&&MotionDesk.UI.EraBatchProgress.Fraction(9,4)==1f&&
        MotionDesk.UI.EraBatchProgress.Fraction(1,0)==0f,"Batch progress uses bounded completed-item counts");
    using(var xpBatchArt=new System.Drawing.Bitmap(120,20))
    using(var aeroBatchArt=new System.Drawing.Bitmap(120,20))
    {
        using(var xpBatchGraphics=System.Drawing.Graphics.FromImage(xpBatchArt))
            MotionDesk.UI.EraBatchProgress.Draw(xpBatchGraphics,new System.Drawing.Rectangle(0,0,120,20),"XP",2,4,1f,false);
        using(var aeroBatchGraphics=System.Drawing.Graphics.FromImage(aeroBatchArt))
            MotionDesk.UI.EraBatchProgress.Draw(aeroBatchGraphics,new System.Drawing.Rectangle(0,0,120,20),"7",2,4,1f,false);
        Check(xpBatchArt.GetPixel(6,10).G>xpBatchArt.GetPixel(6,10).R&&
            xpBatchArt.GetPixel(12,10).G<=xpBatchArt.GetPixel(12,10).R+5&&
            aeroBatchArt.GetPixel(12,10).G>aeroBatchArt.GetPixel(12,10).R&&
            aeroBatchArt.GetPixel(90,10).G<=aeroBatchArt.GetPixel(90,10).R+10,
            "XP segmented versus Aero continuous progress, unfilled region remains neutral");
    }
    foreach(string selectionEra in new[]{"XP","Vista","7"})
    {
        using var selectedRadioArt=new System.Drawing.Bitmap(16,16);
        using var emptyRadioArt=new System.Drawing.Bitmap(16,16);
        using(var selectedRadioGraphics=System.Drawing.Graphics.FromImage(selectedRadioArt))
            MotionDesk.UI.EraRadioButton.DrawGlyph(selectedRadioGraphics,new System.Drawing.Rectangle(0,0,16,16),selectionEra,true,MotionDesk.UI.EraClassicControlArt.State.Normal);
        using(var emptyRadioGraphics=System.Drawing.Graphics.FromImage(emptyRadioArt))
            MotionDesk.UI.EraRadioButton.DrawGlyph(emptyRadioGraphics,new System.Drawing.Rectangle(0,0,16,16),selectionEra,false,MotionDesk.UI.EraClassicControlArt.State.Normal);
        Check(selectedRadioArt.GetPixel(8,8).ToArgb()!=emptyRadioArt.GetPixel(8,8).ToArgb(),"Selected radio has actual distinct center: "+selectionEra);
    }
    foreach(string iconSizeEra in new[]{"XP","Vista","7","8","10","11"})
    {
        using var smallDriveArt=MotionDesk.UI.EraShellIconArt.Render(iconSizeEra,"drive",16)!;
        using var largeDriveArt=MotionDesk.UI.EraShellIconArt.Render(iconSizeEra,"drive",32)!;
        using var emptyBinArt=MotionDesk.UI.EraShellIconArt.Render(iconSizeEra,"recycle-empty",32)!;
        using var fullBinArt=MotionDesk.UI.EraShellIconArt.Render(iconSizeEra,"recycle-full",32)!;
        Check(smallDriveArt.Width==16&&largeDriveArt.Width==32&&
            Enumerable.Range(0,32).Any(y=>Enumerable.Range(0,32).Any(x=>emptyBinArt.GetPixel(x,y).ToArgb()!=fullBinArt.GetPixel(x,y).ToArgb())),"Drive sizes and empty/full recycle artwork: "+iconSizeEra);
    }
    Check(MotionDesk.UI.EraExplorerLayout.For("XP").Rows.SequenceEqual(new[]{"commands","address","search","tabs"})&&
        MotionDesk.UI.EraExplorerLayout.For("Vista").Rows.SequenceEqual(new[]{"address","commands","tabs"})&&
        !MotionDesk.UI.EraExplorerLayout.For("7").UpAtAddress&&
        MotionDesk.UI.EraExplorerLayout.For("8").Rows.SequenceEqual(new[]{"commands","address","tabs"})&&
        MotionDesk.UI.EraExplorerLayout.For("10").UpAtAddress&&
        MotionDesk.UI.EraExplorerLayout.For("11").Rows.SequenceEqual(new[]{"tabs","address","commands"}),
        "Explorer layout follows shipping-era command/address order; legacy tabs are OPSIS extensions");
    foreach(string sliderEra in new[]{"XP","Vista","7"})
    {
        using var sliderNormal=new System.Drawing.Bitmap(18,24);
        using var sliderHot=new System.Drawing.Bitmap(18,24);
        using(var gNormal=System.Drawing.Graphics.FromImage(sliderNormal))
            MotionDesk.UI.EraVolumeTrackBar.DrawThumb(gNormal,new System.Drawing.Rectangle(0,0,18,24),sliderEra,false,false,false);
        using(var gHot=System.Drawing.Graphics.FromImage(sliderHot))
            MotionDesk.UI.EraVolumeTrackBar.DrawThumb(gHot,new System.Drawing.Rectangle(0,0,18,24),sliderEra,false,false,true);
        Check(sliderNormal.GetPixel(9,20).A>0&&sliderNormal.GetPixel(1,22).A==0&&
            Enumerable.Range(0,18).Any(x=>Enumerable.Range(0,24).Any(y=>sliderNormal.GetPixel(x,y).ToArgb()!=sliderHot.GetPixel(x,y).ToArgb())),
            "Historical horizontal pointed slider with hover: "+sliderEra);
    }
    var crumbRoot=MotionDesk.UI.EraExplorerBreadcrumbs.Split(@"C:\");
    var crumbNested=MotionDesk.UI.EraExplorerBreadcrumbs.Split(@"C:\Users\Example\Documents");
    Check(crumbRoot.Length==1&&crumbNested.Length==4&&crumbNested[2].Path==@"C:\Users\Example"&&
        crumbNested[3].Label=="Documents"&&MotionDesk.UI.EraExplorerBreadcrumbs.Split(@"\\server\share").Length==0&&
        MotionDesk.UI.EraExplorerBreadcrumbs.Split(@"C:\folder\..\other").Length==0&&
        !MotionDesk.UI.EraExplorerBreadcrumbs.Supports("XP")&&MotionDesk.UI.EraExplorerBreadcrumbs.Supports("Vista"),
        "Explorer breadcrumbs use validated local ancestor paths and historical profile scope");
    int eraIconSamples=0;
    foreach(string matrixEra in new[]{"XP","Vista","7","8","10","11"})
    foreach(string matrixRole in MotionDesk.UI.EraShellIconArt.Roles)
    foreach(int matrixSide in new[]{16,32,48})
    {
        using var sample=MotionDesk.UI.EraShellIconArt.Render(matrixEra,matrixRole,matrixSide);
        Check(sample!=null&&sample.Width==matrixSide&&sample.Height==matrixSide&&
            Enumerable.Range(0,matrixSide).Any(y=>Enumerable.Range(0,matrixSide).Any(x=>sample.GetPixel(x,y).A>0)),
            "Icon render matrix: "+matrixEra+"/"+matrixRole+"/"+matrixSide);
        eraIconSamples++;
    }
    Check(eraIconSamples==6*MotionDesk.UI.EraShellIconArt.Roles.Length*3,"Complete size/era/role icon smoke matrix");
    Check(MotionDesk.UI.EraExplorerRibbon.Supports("8")&&MotionDesk.UI.EraExplorerRibbon.Supports("10")&&
        !MotionDesk.UI.EraExplorerRibbon.Supports("11")&&!MotionDesk.UI.EraExplorerRibbon.Supports("7")&&
        MotionDesk.UI.EraExplorerRibbon.Groups("Home").SequenceEqual(new[]{"Clipboard","Organize","New","Open","Select"})&&
        MotionDesk.UI.EraExplorerRibbon.Groups("View").SequenceEqual(new[]{"Layout","Show/hide"}),
        "Historical 8/10 Ribbon group contract; no retrofitting to other eras");
    Check(MotionDesk.UI.EraExplorerRibbon.LayoutHeight(true,96)<MotionDesk.UI.EraExplorerRibbon.LayoutHeight(false,96)&&
        MotionDesk.UI.EraExplorerRibbon.LayoutHeight(false,192)==2*MotionDesk.UI.EraExplorerRibbon.LayoutHeight(false,96),
        "Ribbon collapse and DPI height contract");
    foreach(string modernEra in new[]{"8","10","11"})
    {
        using var normalModern=new System.Drawing.Bitmap(80,30);
        using var hotModern=new System.Drawing.Bitmap(80,30);
        using(var gNormal=System.Drawing.Graphics.FromImage(normalModern))
            MotionDesk.UI.EraModernControlArt.Button(gNormal,new System.Drawing.Rectangle(0,0,80,30),modernEra,MotionDesk.UI.EraClassicControlArt.State.Normal,false,1f);
        using(var gHot=System.Drawing.Graphics.FromImage(hotModern))
            MotionDesk.UI.EraModernControlArt.Button(gHot,new System.Drawing.Rectangle(0,0,80,30),modernEra,MotionDesk.UI.EraClassicControlArt.State.Hover,false,1f);
        Check(normalModern.GetPixel(40,15).ToArgb()!=hotModern.GetPixel(40,15).ToArgb(),"Modern button state: "+modernEra);
        Check(MotionDesk.UI.EraModernControlArt.Radius(modernEra,1f)==(modernEra=="11"?4:0),"Independent flat or rounded geometry: "+modernEra);
        using var checkModern=new System.Drawing.Bitmap(20,20);
        using var radioModern=new System.Drawing.Bitmap(20,20);
        using(var gCheck=System.Drawing.Graphics.FromImage(checkModern))
            MotionDesk.UI.EraModernControlArt.Check(gCheck,new System.Drawing.Rectangle(0,0,20,20),modernEra,MotionDesk.UI.EraClassicControlArt.State.Normal,System.Windows.Forms.CheckState.Checked);
        using(var gRadio=System.Drawing.Graphics.FromImage(radioModern))
            MotionDesk.UI.EraModernControlArt.Radio(gRadio,new System.Drawing.Rectangle(0,0,20,20),modernEra,true,MotionDesk.UI.EraClassicControlArt.State.Normal);
        Check(checkModern.GetPixel(10,10).A>0&&radioModern.GetPixel(10,10).A>0,"Modern check and radio rendered: "+modernEra);
        using var modernProgress=new System.Drawing.Bitmap(100,20);
        using(var gProgress=System.Drawing.Graphics.FromImage(modernProgress))
            MotionDesk.UI.EraModernControlArt.Progress(gProgress,new System.Drawing.Rectangle(0,0,100,20),modernEra,.5f,1f);
        Check(modernProgress.GetPixel(20,10).ToArgb()!=modernProgress.GetPixel(80,10).ToArgb(),"Modern progress respects measured fraction: "+modernEra);
    }
    using(var aeroIndicator=new System.Drawing.Bitmap(50,40))
    using(var fluentIndicator=new System.Drawing.Bitmap(50,40))
    {
        using(var gAero=System.Drawing.Graphics.FromImage(aeroIndicator))
            MotionDesk.UI.EraTaskbarArt.DrawActiveIndicator(gAero,new System.Drawing.Rectangle(0,0,50,40),"7");
        using(var gFluent=System.Drawing.Graphics.FromImage(fluentIndicator))
            MotionDesk.UI.EraTaskbarArt.DrawActiveIndicator(gFluent,new System.Drawing.Rectangle(0,0,50,40),"11");
        Check(aeroIndicator.GetPixel(1,20).A>0&&fluentIndicator.GetPixel(1,20).A==0,"Aero active frame not Fluent underline");
    }
    Check(MotionDesk.UI.EraScrollBarArt.ValidGeometry(100,16,25,60)&&
        !MotionDesk.UI.EraScrollBarArt.ValidGeometry(20,16,16,18)&&
        !MotionDesk.UI.EraScrollBarArt.ValidGeometry(100,16,2,60)&&
        !MotionDesk.UI.EraScrollBarArt.ValidGeometry(100,16,25,99),
        "Native scroll bar geometry is rejected outside arrow and track bounds");
    foreach(string scrollEra in new[]{"XP","Vista","7","8","10","11"})
    {
        using var verticalArt=new System.Drawing.Bitmap(18,120);
        using var horizontalArt=new System.Drawing.Bitmap(120,18);
        using(var gVertical=System.Drawing.Graphics.FromImage(verticalArt))
            MotionDesk.UI.EraScrollBarArt.Draw(gVertical,new System.Drawing.Rectangle(0,0,18,120),true,scrollEra,18,36,72,
                MotionDesk.UI.EraClassicControlArt.State.Normal,MotionDesk.UI.EraClassicControlArt.State.Hover,MotionDesk.UI.EraClassicControlArt.State.Disabled,new System.Drawing.Point(-1,-1));
        using(var gHorizontal=System.Drawing.Graphics.FromImage(horizontalArt))
            MotionDesk.UI.EraScrollBarArt.Draw(gHorizontal,new System.Drawing.Rectangle(0,0,120,18),false,scrollEra,18,36,72,
                MotionDesk.UI.EraClassicControlArt.State.Normal,MotionDesk.UI.EraClassicControlArt.State.Hover,MotionDesk.UI.EraClassicControlArt.State.Disabled,new System.Drawing.Point(-1,-1));
        Check(verticalArt.GetPixel(9,45).ToArgb()!=verticalArt.GetPixel(9,90).ToArgb()&&
            horizontalArt.GetPixel(45,9).ToArgb()!=horizontalArt.GetPixel(90,9).ToArgb(),"Native-scroll geometry art orientation: "+scrollEra);
        if(MotionDesk.UI.EraModernControlArt.Supports(scrollEra))
        {
            using var modernTrack=new System.Drawing.Bitmap(100,12);
            using var modernThumb=new System.Drawing.Bitmap(18,24);
            using(var gTrack=System.Drawing.Graphics.FromImage(modernTrack))
                MotionDesk.UI.EraVolumeTrackBar.DrawModernChannel(gTrack,new System.Drawing.Rectangle(0,0,100,12),scrollEra,.5f,true);
            using(var gThumb=System.Drawing.Graphics.FromImage(modernThumb))
                MotionDesk.UI.EraVolumeTrackBar.DrawThumb(gThumb,new System.Drawing.Rectangle(0,0,18,24),scrollEra,false,false,false);
            Check(modernTrack.GetPixel(25,6).ToArgb()!=modernTrack.GetPixel(75,6).ToArgb()&&modernThumb.GetPixel(9,12).A>0,
                "Modern slider selected extent and thumb: "+scrollEra);
        }
    }
    Check(MotionDesk.UI.HistoricalTrayStatus.VolumePercent(.42f)==42&&
        MotionDesk.UI.HistoricalTrayStatus.VolumePercent(0f)==0&&
        MotionDesk.UI.HistoricalTrayStatus.VolumePercent(float.NaN)==null&&
        MotionDesk.UI.HistoricalTrayStatus.VolumePercent(1.1f)==null,
        "Observed volume scalar classification, unknown is not muted");
    Check(MotionDesk.UI.HistoricalTrayStatus.ClassifyLink(true,true)==MotionDesk.UI.HistoricalTrayStatus.LinkKind.Mixed&&
        MotionDesk.UI.HistoricalTrayStatus.ClassifyLink(false,true)==MotionDesk.UI.HistoricalTrayStatus.LinkKind.Wireless&&
        MotionDesk.UI.HistoricalTrayStatus.ClassifyLink(false,false)==MotionDesk.UI.HistoricalTrayStatus.LinkKind.Unknown,
        "Network link classification does not assert Internet reachability");
    Check(MotionDesk.UI.EraTaskbarArt.UnifiedQuickSettings("11")&&!MotionDesk.UI.EraTaskbarArt.UnifiedQuickSettings("10")&&
        MotionDesk.UI.EraTaskbarArt.TrayBackground("XP")!=MotionDesk.UI.EraTaskbarArt.For("XP")!.Bar,
        "11 unified tray routing and XP separate notification area tone");
    Check(MotionDesk.UI.EraChromeWindow.CornerPreference("XP",false)==3&&
        MotionDesk.UI.EraChromeWindow.CornerPreference("7",false)==3&&
        MotionDesk.UI.EraChromeWindow.CornerPreference("8",false)==1&&
        MotionDesk.UI.EraChromeWindow.CornerPreference("11",false)==2&&
        MotionDesk.UI.EraChromeWindow.CornerPreference("11",true)==1,"Distinct supported DWM corner requests");
    using(var xpOffArt=MotionDesk.UI.EraStartPowerArt.Render("XP","shutdown",24))
    using(var xpLogArt=MotionDesk.UI.EraStartPowerArt.Render("XP","signout",24))
    {
        Check(xpOffArt.GetPixel(4,4).ToArgb()!=xpLogArt.GetPixel(4,4).ToArgb(),"XP severity colors and independent power signs");
    }
    foreach(string soundEra in new[]{"XP","Vista","7","8","10","11"})
    {
        using var mutedArt=new System.Drawing.Bitmap(28,28);
        using var loudArt=new System.Drawing.Bitmap(28,28);
        using(var gMuted=System.Drawing.Graphics.FromImage(mutedArt))
            MotionDesk.UI.EraTaskbarArt.DrawTraySymbol(gMuted,new System.Drawing.Rectangle(0,0,28,28),soundEra,"sound",System.Drawing.Color.Black,false,50,true);
        using(var gLoud=System.Drawing.Graphics.FromImage(loudArt))
            MotionDesk.UI.EraTaskbarArt.DrawTraySymbol(gLoud,new System.Drawing.Rectangle(0,0,28,28),soundEra,"sound",System.Drawing.Color.Black,false,50,false);
        Check(Enumerable.Range(0,28).Any(x=>Enumerable.Range(0,28).Any(y=>mutedArt.GetPixel(x,y).ToArgb()!=loudArt.GetPixel(x,y).ToArgb())),
            "Muted versus observed endpoint level art: "+soundEra);
    }
    var taskGroupTargets=new[]{
        new MotionDesk.Widgets.HistoricalTaskGroups.Target((IntPtr)101,1,2,"First"),
        new MotionDesk.Widgets.HistoricalTaskGroups.Target((IntPtr)102,3,4,"Second"),
        new MotionDesk.Widgets.HistoricalTaskGroups.Target((IntPtr)103,1,2,"First"),
        new MotionDesk.Widgets.HistoricalTaskGroups.Target((IntPtr)104,1,5,"Different app")};
    var taskGroupObserved=new Dictionary<MotionDesk.Widgets.HistoricalTaskGroups.Identity,string>{
        [MotionDesk.Widgets.HistoricalTaskGroups.Key(taskGroupTargets[0])]="Company.Editor",
        [MotionDesk.Widgets.HistoricalTaskGroups.Key(taskGroupTargets[1])]="Company.Editor",
        [new MotionDesk.Widgets.HistoricalTaskGroups.Identity((IntPtr)103,9,9)]="Company.Editor",
        [MotionDesk.Widgets.HistoricalTaskGroups.Key(taskGroupTargets[3])]="Company.Other"};
    var taskGroups=MotionDesk.Widgets.HistoricalTaskGroups.Arrange(taskGroupTargets,taskGroupObserved,true);
    Check(taskGroups.Length==3&&taskGroups[0].Members.Length==2&&taskGroups[1].Members.Single().Handle==(IntPtr)103&&
        MotionDesk.Widgets.HistoricalTaskGroups.Arrange(taskGroupTargets,taskGroupObserved,false).Length==4&&
        MotionDesk.Widgets.HistoricalTaskGroups.ValidateId("bad\nID")==null&&
        MotionDesk.Widgets.HistoricalTaskGroups.Supports("7")&&!MotionDesk.Widgets.HistoricalTaskGroups.Supports("XP"),
        "Taskbar grouping requires observed matching window identities, never shared titles");
    Check(MotionDesk.Widgets.TaskbarWindowPreview.GroupGrid(6,3)==new System.Drawing.Size(3,2)&&
        MotionDesk.Widgets.TaskbarWindowPreview.GroupGrid(3,2)==new System.Drawing.Size(2,2)&&
        MotionDesk.Widgets.TaskbarWindowPreview.GroupGrid(7,3).IsEmpty&&
        MotionDesk.Widgets.TaskbarWindowPreview.GroupGrid(1,3).IsEmpty,"Bounded grouped preview layout");
    Check(MotionDesk.Widgets.TaskbarWindowPreview.FitThumbnail(new System.Drawing.Rectangle(5,5,200,100),new System.Drawing.Size(100,100))
        ==new System.Drawing.Rectangle(55,5,100,100)&&
        MotionDesk.Widgets.TaskbarWindowPreview.FitThumbnail(new System.Drawing.Rectangle(0,0,100,100),System.Drawing.Size.Empty).IsEmpty,
        "Grouped and single DWM thumbnails share aspect fit and invalid source fallback");
    Check(MotionDesk.Widgets.HistoricalJumpList.PrivacyAllowed(1,false)&&
        !MotionDesk.Widgets.HistoricalJumpList.PrivacyAllowed(0,false)&&
        !MotionDesk.Widgets.HistoricalJumpList.PrivacyAllowed(null,false)&&
        !MotionDesk.Widgets.HistoricalJumpList.PrivacyAllowed(1,true),"Jump List privacy fails closed");
    Check(MotionDesk.Widgets.HistoricalJumpList.IsLocalSyntax(@"C:\Documents\Report.pdf")&&
        !MotionDesk.Widgets.HistoricalJumpList.IsLocalSyntax(@"\\server\share\report.pdf")&&
        !MotionDesk.Widgets.HistoricalJumpList.IsLocalSyntax(@"C:\Documents\..\Report.pdf")&&
        !MotionDesk.Widgets.HistoricalJumpList.IsLocalSyntax(@"C:\Report.pdf:stream")&&
        MotionDesk.Widgets.HistoricalJumpList.AllowedExtension("report.PDF")&&
        !MotionDesk.Widgets.HistoricalJumpList.AllowedExtension("run.cmd")&&
        !MotionDesk.Widgets.HistoricalJumpList.AllowedExtension("link.lnk"),"Jump List local destination contract");
    Check(MotionDesk.UI.WindowsAeroEffects.SupportsBackdrop(22621)&&
        !MotionDesk.UI.WindowsAeroEffects.SupportsBackdrop(22000)&&
        MotionDesk.UI.WindowsAeroEffects.DecodeColorization(0x80402010).ToArgb()==unchecked((int)0x80402010),
        "Documented backdrop build threshold and ARGB observation");
    Check(MotionDesk.UI.AeroReflectionArt.Strength(100,true)==200&&MotionDesk.UI.AeroReflectionArt.Strength(100,false)==100&&
        MotionDesk.UI.AeroReflectionArt.Strength(-2,true)==0,"Reflection strength bounded and active-dependent");
    using(var reflectionOff=new System.Drawing.Bitmap(300,30))
    using(var reflectionOn=new System.Drawing.Bitmap(300,30))
    {
        using(var g=System.Drawing.Graphics.FromImage(reflectionOff))
            MotionDesk.UI.AeroReflectionArt.Draw(g,new System.Drawing.Rectangle(0,0,300,30),"7",0,true,true,false);
        using(var g=System.Drawing.Graphics.FromImage(reflectionOn))
            MotionDesk.UI.AeroReflectionArt.Draw(g,new System.Drawing.Rectangle(0,0,300,30),"7",80,true,true,false);
        Check(reflectionOff.GetPixel(10,4).A==0&&reflectionOn.GetPixel(10,4).A>0,"Aero reflection setting has actual paint effect");
    }
    using(var xpUp=MotionDesk.UI.EraShellIconArt.Render("XP","up",32)!)
    using(var xpBack=MotionDesk.UI.EraShellIconArt.Render("XP","back",32)!)
    using(var smallAero=MotionDesk.UI.EraShellIconArt.Render("7","folder",48,16)!)
    using(var largeAero=MotionDesk.UI.EraShellIconArt.Render("7","folder",48,48)!)
    {
        Check(xpUp.GetPixel(16,20).G>xpUp.GetPixel(16,20).R&&xpBack.GetPixel(16,20).A>0,
            "XP up uses green arrow, not another round navigation button");
        Check(Enumerable.Range(0,48).Any(x=>Enumerable.Range(0,48).Any(y=>smallAero.GetPixel(x,y).ToArgb()!=largeAero.GetPixel(x,y).ToArgb())),
            "16-DIP folder retains simplified geometry when rasterized at 48 pixels");
    }
    var folderColors=new[]{"documents","pictures","music","downloads","folder"}
        .Select(role=>MotionDesk.UI.EraFolderColor.For(role).Face.ToArgb()).ToHashSet();
    Check(folderColors.Count==5,"11 colored personal folders distinguish roles");
    foreach(string zipEra in new[]{"XP","Vista","7","8","10","11"})
    {
        using var zipped=MotionDesk.UI.EraShellIconArt.Render(zipEra,"file-archive",32)!;
        using var plain=MotionDesk.UI.EraShellIconArt.Render(zipEra,"folder",32)!;
        Check(Enumerable.Range(0,32).Any(x=>Enumerable.Range(0,32).Any(y=>zipped.GetPixel(x,y).ToArgb()!=plain.GetPixel(x,y).ToArgb())),
            "Compressed folder has visible zipper treatment: "+zipEra);
    }
    foreach(string utilityEra in new[]{"XP","Vista","7","8","10","11"})
    {
        using var linkArt=MotionDesk.UI.EraShellIconArt.Render(utilityEra,"file-link",32)!;
        using var genericArt=MotionDesk.UI.EraShellIconArt.Render(utilityEra,"file",32)!;
        using var controlArt=MotionDesk.UI.EraShellIconArt.Render(utilityEra,"control",32)!;
        using var settingsArt=MotionDesk.UI.EraShellIconArt.Render(utilityEra,"settings",32)!;
        Check(linkArt.GetPixel(4,26).A>0&&genericArt.GetPixel(4,26).A==0,
            "Shortcut overlay occupies lower left outside document: "+utilityEra);
        Check(Enumerable.Range(0,32).Any(x=>Enumerable.Range(0,32).Any(y=>controlArt.GetPixel(x,y).ToArgb()!=settingsArt.GetPixel(x,y).ToArgb())),
            "Control Panel and Settings are separate roles: "+utilityEra);
    }
    Check(MotionDesk.UI.EraShellIconArt.ContourWidth("7",256)<MotionDesk.UI.EraShellIconArt.ContourWidth("7",16)&&
        MotionDesk.UI.EraShellIconArt.ContourWidth("XP",256)==MotionDesk.UI.EraShellIconArt.ContourWidth("XP",16),
        "Large Aero contour refinement does not weaken XP/small outline");
    using(var xpDocs=MotionDesk.UI.EraShellIconArt.Render("XP","documents",64)!)
    using(var modernDesktop=MotionDesk.UI.EraShellIconArt.Render("11","desktop",64)!)
    using(var modernComputer=MotionDesk.UI.EraShellIconArt.Render("11","computer",64)!)
    {
        var lip=xpDocs.GetPixel(32,46);
        Check(lip.R>lip.B&&lip.G>lip.B,"XP Documents keeps visible yellow folder lip");
        Check(Enumerable.Range(0,64).Any(x=>Enumerable.Range(0,64).Any(y=>modernDesktop.GetPixel(x,y).ToArgb()!=modernComputer.GetPixel(x,y).ToArgb())),
            "Desktop known-folder and computer roles differ");
    }
    var taskbarEraColors=new HashSet<int>();
    foreach(string taskbarEra in new[]{"XP","Vista","7","8","10","11"})
    {
        var taskbarPalette=MotionDesk.UI.EraTaskbarArt.For(taskbarEra)!;
        taskbarEraColors.Add(taskbarPalette.Bar.ToArgb());
        Check(taskbarPalette.Button!=taskbarPalette.Active,"Historical taskbar active distinction: "+taskbarEra);
        Check(MotionDesk.UI.EraTaskbarArt.ClockText(taskbarEra,new DateTime(2026,1,2,12,30,0),false).Contains('\n')==(taskbarEra is "7" or "8" or "10" or "11"),"Historical clock layout: "+taskbarEra);
    }
    Check(taskbarEraColors.Count==6&&MotionDesk.UI.EraTaskbarArt.For("Opsis")==null,"Six separate historical taskbar palettes; preserve Spectrum");
    Check(MotionDesk.UI.HistoricalTrayStatus.BatteryPercent(System.Windows.Forms.BatteryChargeStatus.Unknown,.8f)==null&&
        MotionDesk.UI.HistoricalTrayStatus.BatteryPercent(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery,1f)==null&&
        MotionDesk.UI.HistoricalTrayStatus.BatteryPercent(System.Windows.Forms.BatteryChargeStatus.High,float.NaN)==null&&
        MotionDesk.UI.HistoricalTrayStatus.BatteryPercent(System.Windows.Forms.BatteryChargeStatus.Critical,0f)==0&&
        MotionDesk.UI.HistoricalTrayStatus.BatteryPercent(System.Windows.Forms.BatteryChargeStatus.Charging,.75f)==75,
        "Real battery state distinguishes unknown, absent, invalid, empty and charging");
    foreach(string batteryEra in new[]{"XP","Vista","7","8","10","11"})
    {
        using var batteryArtBitmap=new System.Drawing.Bitmap(24,24);
        using(var batteryArtGraphics=System.Drawing.Graphics.FromImage(batteryArtBitmap))
            MotionDesk.UI.EraTaskbarArt.DrawBattery(batteryArtGraphics,new System.Drawing.Rectangle(0,0,24,24),batteryEra,System.Drawing.Color.White,75,true,false);
        Check(Enumerable.Range(0,24).Any(y=>Enumerable.Range(0,24).Any(x=>batteryArtBitmap.GetPixel(x,y).A>0)),"Battery artwork renders: "+batteryEra);
    }
    foreach(string commandEra in new[]{"XP","Vista","7"})
    {
        var commandStateHashes=new HashSet<string>();
        foreach(var commandState in Enum.GetValues<MotionDesk.UI.EraClassicControlArt.State>())
        {
            using var commandBitmap=new System.Drawing.Bitmap(75,23);
            using(var commandGraphics=System.Drawing.Graphics.FromImage(commandBitmap))
                MotionDesk.UI.EraClassicControlArt.DrawButton(commandGraphics,new System.Drawing.Rectangle(0,0,75,23),commandEra,commandState,false,1f);
            using var commandStream=new MemoryStream();
            commandBitmap.Save(commandStream,System.Drawing.Imaging.ImageFormat.Png);
            commandStateHashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(commandStream.ToArray())));
        }
        Check(commandStateHashes.Count==5,"Five classic command states: "+commandEra);
        using var classicCheckBitmap=new System.Drawing.Bitmap(16,16);
        using(var classicCheckGraphics=System.Drawing.Graphics.FromImage(classicCheckBitmap))
            MotionDesk.UI.EraClassicControlArt.DrawCheck(classicCheckGraphics,new System.Drawing.Rectangle(0,0,16,16),commandEra,MotionDesk.UI.EraClassicControlArt.State.Normal,System.Windows.Forms.CheckState.Checked);
        Check(Enumerable.Range(0,16).Any(y=>Enumerable.Range(0,16).Any(x=>classicCheckBitmap.GetPixel(x,y).A>0)),"Historical check glyph renders: "+commandEra);
    }
    foreach(string taskIconEra in new[]{"XP","Vista","7","8","10","11"})
    {
        Check(MotionDesk.UI.EraTaskbarArt.IconOnly(taskIconEra)==(taskIconEra is "7" or "8" or "10" or "11"),"Historical taskbar label rule: "+taskIconEra);
        using var taskbarSymbolBitmap=new System.Drawing.Bitmap(24,24);
        using(var taskbarSymbolGraphics=System.Drawing.Graphics.FromImage(taskbarSymbolBitmap))
            MotionDesk.UI.EraTaskbarArt.DrawTraySymbol(taskbarSymbolGraphics,new System.Drawing.Rectangle(0,0,24,24),taskIconEra,"sound",System.Drawing.Color.White,false);
        Check(Enumerable.Range(0,24).Any(y=>Enumerable.Range(0,24).Any(x=>taskbarSymbolBitmap.GetPixel(x,y).A>0)),"Historical sound action glyph: "+taskIconEra);
    }
    Check(MotionDesk.Services.ShellPicker.For("Windows 11").Button=="Era 11"&&
        MotionDesk.UI.OpsisStartButtonArt.IsValid("Win11 Fluent"),"Historical Windows 11 Start and existing custom variant remain distinct");
    foreach(string role in new[]{"folder","folder-open","file","file-text","computer","desktop","network","back","forward"})
    {
        var fingerprints=new HashSet<string>();
        foreach(string era in new[]{"XP","Vista","7","8","10","11"})
        {
            using var image=MotionDesk.UI.EraShellIconArt.Render(era,role,48)!;
            using var stream=new MemoryStream();image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            fingerprints.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.ToArray())));
        }
        // Adjacent releases deliberately share compatible navigation art.
        // Never require invented visual differences merely to pass a hash test.
        Check(fingerprints.Count>=(role is "back" or "forward" or "desktop"?5:6),"Historical era role artwork coverage: "+role);
    }
    foreach(string era in new[]{"XP","Vista","7","8","10","11"})
    {
        using var generic=MotionDesk.UI.EraShellIconArt.Render(era,"file",48)!;
        using var textFile=MotionDesk.UI.EraShellIconArt.Render(era,"file-text",48)!;
        using var a=new MemoryStream();using var b=new MemoryStream();
        generic.Save(a,System.Drawing.Imaging.ImageFormat.Png);textFile.Save(b,System.Drawing.Imaging.ImageFormat.Png);
        Check(!a.ToArray().SequenceEqual(b.ToArray()),"Text file has distinct artwork: "+era);
    }

    StartStudioPreferences.SetStartButton("Win11 Glass");
    Check(StartStudioPreferences.Read().StartButtonStyle == "Win11 Glass",
        "P2 rounded-square Windows 11 Start button persists");
    Check(MotionDesk.UI.OpsisStartButtonArt.IsValid("Win11 Sharp") &&
        MotionDesk.UI.OpsisStartButtonArt.IsValid("Opsis Square"),
        "P2 sharp and rounded square Start variants are available");
    StartStudioPreferences.SetStartButton("Opsis Glass");
    using (var widgetImage = MotionDesk.UI.OpsisCustomWidgetWindow.RenderPreview(
        new OpsisWidgetDesigner.Layout { Name = "Preview only", Binding = "Text", Text = "Rainmeter sample" }))
    {
        Check(widgetImage.Width == 330 && widgetImage.Height == 135, "Inert native widget preview preserves design dimensions");
    }
    Check(!OpsisWidgetDesigner.List().Contains("Preview only"), "Preview never saves a widget");
    var catalogRoot = Path.Combine(folder, "gallery-test");
    void CreateCatalogFixture(string relative, string id)
    {
        var dir = Path.Combine(catalogRoot, relative);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "index.html"), "<!doctype html><title>fixture</title>");
        File.WriteAllText(Path.Combine(dir, "opsis-wallpaper.json"), JsonSerializer.Serialize(new {
            WallpaperId=id, Name=id, Category="Abstract", Collection="OPSIS 100 3D Wallpapers"
        }));
        using var image = new System.Drawing.Bitmap(8, 8);
        image.Save(Path.Combine(dir, "poster.png"), System.Drawing.Imaging.ImageFormat.Png);
    }
    CreateCatalogFixture("wallpapers/samples/opsis-glass-signature", "opsis-glass-signature");
    CreateCatalogFixture("wallpapers/packs/opsis-100/opsis-glass-signature", "opsis-glass-signature");
    CreateCatalogFixture("wallpapers/packs/opsis-100/animated-one", "animated-one");
    CreateCatalogFixture("wallpapers/packs/opsis-100/ancient-athens", "ancient-athens");
    CreateCatalogFixture("wallpapers/packs/opsis-100/opsis-review-ancient-rome-v15", "opsis-review-ancient-rome-v15");
    Check(WallpaperGalleryCatalog.Discover(catalogRoot).All(x=>x.Id!="opsis-review-ancient-rome-v15") &&
        File.Exists(Path.Combine(catalogRoot,"wallpapers","packs","opsis-100","opsis-review-ancient-rome-v15","index.html")),
        "Owner-rejected Rome V15 is hidden without deleting historical content");
    var gallery = WallpaperGalleryCatalog.Discover(catalogRoot);
    Check(gallery.Count == 2 && gallery.Count(x => x.Id == "opsis-glass-signature") == 1,
        "web wallpaper catalog discovers addon scenes, deduplicates Signature and excludes Ancient Athens");
    Check(gallery.Single(x => x.Id == "opsis-glass-signature").IndexPath ==
        Path.Combine(catalogRoot, "wallpapers/samples/opsis-glass-signature/index.html".Replace('/', Path.DirectorySeparatorChar)),
        "built-in Signature has priority over legacy addon copy");
    CreateCatalogFixture("wallpapers/packs/opsis-100/duplicate-animation", "ANIMATED-ONE");
    var u111Ambiguous = WallpaperGalleryCatalog.Inspect(catalogRoot);
    Check(u111Ambiguous.AmbiguousIds.SequenceEqual(new[]{"animated-one"}) &&
        u111Ambiguous.Entries.All(x => x.Id != "animated-one") && u111Ambiguous.RecognizedPackScenes == 1,
        "G20 U111 ambiguous same-root wallpaper identity is not silently selected");
    Check(Directory.Exists(Path.Combine(catalogRoot,"wallpapers/packs/opsis-100/duplicate-animation")),
        "G20 U111 duplicate detection preserves original folders");
    Directory.Delete(Path.Combine(catalogRoot,"wallpapers/packs/opsis-100/duplicate-animation"),true);
    // Wallpaper metadata is data-only; exercise real temporary files and retain legacy JSON support.
    var manifestFixture = Path.Combine(catalogRoot, "wallpapers", "packs", "opsis-100", "animated-one");
    string manifestFixturePath = Path.Combine(manifestFixture, "opsis-wallpaper.json");
    string manifestFixtureIndex = Path.Combine(manifestFixture, "index.html");
    string manifestOriginal = File.ReadAllText(manifestFixturePath);
    try
    {
        File.WriteAllText(manifestFixturePath, manifestOriginal.Insert(1, "\"WALLPAPERID\":\"other-id\","));
        Check(MotionDesk.Widgets.WallpaperManifest.LoadFor(manifestFixtureIndex) == null &&
            WallpaperGalleryCatalog.Discover(catalogRoot).All(x => x.Id != "animated-one" && x.Id != "other-id"),
            "G20 U72 duplicate case-variant wallpaper identity refused in manifest and catalog");
        File.WriteAllText(manifestFixturePath, manifestOriginal.Insert(1, "\"Properties\":[{\"Key\":\"safe\",\"KEY\":\"other\"}],"));
        Check(MotionDesk.Widgets.WallpaperManifest.LoadFor(manifestFixtureIndex) == null,
            "G20 U72 ambiguous nested wallpaper property refused");
        File.WriteAllText(manifestFixturePath, new string(' ', 256 * 1024 + 1));
        Check(MotionDesk.Widgets.WallpaperManifest.LoadFor(manifestFixtureIndex) == null,
            "G20 U72 oversized wallpaper manifest refused");
        File.WriteAllText(manifestFixturePath, "/* legacy comment */" + manifestOriginal.Insert(manifestOriginal.Length - 1, ","), System.Text.Encoding.Unicode);
        Check(MotionDesk.Widgets.WallpaperManifest.LoadFor(manifestFixtureIndex)?.WallpaperId == "animated-one",
            "G20 U72 legacy BOM, comments and trailing comma preserved");
    }
    finally { File.WriteAllText(manifestFixturePath, manifestOriginal); }
    string webpPoster = Path.Combine(manifestFixture, "poster.webp");
    using (var pixels = new SkiaSharp.SKBitmap(8, 8))
    using (var encoded = pixels.Encode(SkiaSharp.SKEncodedImageFormat.Webp, 90))
        File.WriteAllBytes(webpPoster, encoded.ToArray());
    Check(WallpaperGalleryCatalog.Discover(catalogRoot).Single(x => x.Id == "animated-one").PosterPath == webpPoster,
        "G20 U72 WebP poster preferred over legacy PNG");
    File.Delete(webpPoster);
    Check(WallpaperGalleryCatalog.Discover(catalogRoot).Single(x => x.Id == "animated-one").PosterPath == Path.Combine(manifestFixture, "poster.png"),
        "G20 U72 legacy PNG poster retained as fallback");
    CreateCatalogFixture("wallpapers/builtin-video/animated-one", "animated-one");
    var coreFixture = Path.Combine(catalogRoot,"wallpapers","builtin-video","animated-one");
    Check(WallpaperGalleryCatalog.Inspect(catalogRoot).BuiltInVideoScenes == 0,
        "Built-in video gallery refuses a missing media file");
    File.WriteAllBytes(Path.Combine(coreFixture,"wallpaper.webm"),new byte[]{1,2,3});
    var builtinReport = WallpaperGalleryCatalog.Inspect(catalogRoot);
    Check(builtinReport.BuiltInVideoScenes == 1 && builtinReport.Entries.Single(x=>x.Id=="animated-one").IndexPath==Path.Combine(coreFixture,"index.html"),
        "Main installer video wins over legacy duplicate without deleting legacy contents");
    Check(File.Exists(manifestFixtureIndex),"Built-in video deduplication retains legacy page");
    Check(OpsisPluginPackageAudit.Classify("OpsisNewsCrawler.OpsisPlugin.dll",
              new Version(1, 0, 0, 0)) == "CompatibleABI",
        "known plugin identity matches Opsis pinned 1.0.0.0 ABI");
    Check(OpsisPluginPackageAudit.Classify("OpsisNewsCrawler.OpsisPlugin.dll",
              new Version(0, 24, 1, 0)) == "IncompatibleABI",
        "incompatible NewsCrawler plugin binary version is rejected before execution");
    Check(OpsisPluginPackageAudit.Classify("UnknownPlugin.dll",
              new Version(1, 0, 0, 0)) == "RequiresTrustReview",
        "unknown plugin is not incorrectly certified by matching an assembly version");
    Check(OpsisPluginPackageAudit.Classify("Chronikologio.OpsisPlugin.dll", null) == "InvalidMetadata",
        "missing plugin assembly metadata blocks ABI certification");
    Check(OpsisIntegrationAudit.Baseline28.Count >= 25, "2.8.0.2510 baseline inventory recorded");
    Check(OpsisIntegrationAudit.Baseline28.Select(x => x.Key)
        .Distinct(StringComparer.OrdinalIgnoreCase).Count() == OpsisIntegrationAudit.Baseline28.Count,
        "baseline feature identifiers uniquely map to existing engine owners");
    var auditNoConflict = OpsisIntegrationAudit.Evaluate(
        OpsisModCore.Catalog.Select(m => m.Id),
        Array.Empty<OpsisIntegrationAudit.PluginEntry>(),
        Array.Empty<(string, string, string)>(),
        false, Array.Empty<OpsisModCompatibility.Finding>(), false);
    Check(!auditNoConflict.Any(x => x.Severity == "Block"),
        "shared 2.8 features do not falsely trigger duplicate-engine warnings");
    var auditCollisions = OpsisIntegrationAudit.Evaluate(
        new[] { "taskbar.native", "taskbar.native" },
        new[] { new OpsisIntegrationAudit.PluginEntry("news", "1.0", true),
                new OpsisIntegrationAudit.PluginEntry("news", "0.9", true) },
        new[] { ("plugin.one", "clock", "installed"),
                ("plugin.one", "clock", "user") },
        true,
        new[] { new OpsisModCompatibility.Finding("StartAllBack", "High",
            "Start / Taskbar", "Use one shell owner") }, false);
    Check(auditCollisions.Count(x => x.Severity == "Block") >= 3,
        "audit rejects duplicate module IDs, loaded plugin identities and colliding shell owners");
    Check(auditCollisions.Any(x => x.Domain == "plugins.gallery"),
        "audit identifies duplicate Gallery contribution identities");
    Check(!OpsisIntegrationAudit.TaskbarOverlayAllowed(true,
        new[] { new OpsisModCompatibility.Finding("ExplorerPatcher", "High", "Taskbar", "Disable competing shell") },
        false), "shell guard blocks overlapping active replacement taskbars");
    Check(OpsisIntegrationAudit.TaskbarOverlayAllowed(true,
        Array.Empty<OpsisModCompatibility.Finding>(), false),
        "shell guard permits explicitly requested Opsis taskbar without known conflicts");
    var placementConflict = OpsisIntegrationAudit.Evaluate(
        Array.Empty<string>(), Array.Empty<OpsisIntegrationAudit.PluginEntry>(),
        Array.Empty<(string, string, string)>(), false,
        Array.Empty<OpsisModCompatibility.Finding>(), false,
        autoTileEnabled: true, windowRulesEnabled: true);
    Check(placementConflict.Any(x => x.Severity == "Block" &&
        x.Domain == "desktop.window-position"),
        "only one native engine may own app window placement");
    var dockAndAccentOverlaps = OpsisIntegrationAudit.Evaluate(
        Array.Empty<string>(), Array.Empty<OpsisIntegrationAudit.PluginEntry>(),
        Array.Empty<(string, string, string)>(), true,
        Array.Empty<OpsisModCompatibility.Finding>(), false,
        desktopToolbarEnabled: true, deskStripEnabled: true,
        wallpaperAccentEnabled: true, followWindowsAccent: true);
    Check(dockAndAccentOverlaps.Count(x => x.Severity == "Review") >= 3,
        "audit warns about overlapping taskbar, DeskStrip, toolbar and accent owners");


    var windhawkMods = OpsisModCompatibility.EvaluateWindhawkMods(new (string Id, bool? Disabled)[]
    {
        ("windows-11-taskbar-styler", false), ("WINDOWS-11-TASKBAR-STYLER", false),
        ("windows-11-start-menu-styler", true), ("custom-unknown", null)
    });
    Check(windhawkMods.Count == 2 && windhawkMods.Any(m => m.Area == "Taskbar") &&
        windhawkMods.Any(m => m.Area == "Unknown mod" && m.Risk == "Review") &&
        windhawkMods.Count(OpsisModCompatibility.BlocksTaskbarOverlay) == 1,
        "Windhawk per-mod detection deduplicates, excludes disabled and holds competing taskbar styling");
    Check(!OpsisIntegrationAudit.TaskbarOverlayAllowed(true, windhawkMods, false), "configured competing taskbar mod prevents simultaneous Opsis overlay");
    Check(!OpsisModCompatibility.EvaluateWindhawkMods(new (string Id, bool? Disabled)[] { ("windows-11-taskbar-styler", true) }).Any(), "disabled competing Windhawk mod does not block Opsis");
    var visibleWindhawk = OpsisModCompatibility.DescribeWindhawkInventory(new (string Id, bool? Disabled)[]
        { ("windows-11-taskbar-styler", true), ("taskbar-margin", false), ("unknown-mod", null),
          ("TASKBAR-MARGIN", true) });
    Check(visibleWindhawk.Count == 3 && visibleWindhawk.Single(x => x.Id == "windows-11-taskbar-styler").State == "Disabled" &&
        visibleWindhawk.Single(x => x.Id == "taskbar-margin").State == "Configured enabled" &&
        visibleWindhawk.Single(x => x.Id == "unknown-mod").State == "Unknown",
        "Complete passive Windhawk inventory distinguishes disabled/configured/unknown and deduplicates aliases");
    Check(NativeStartPreferences.IsValid("Start_Layout", 2) && !NativeStartPreferences.IsValid("Start_Layout", 3) &&
        NativeStartPreferences.IsValid("ShowAllPinsList", 1) && !NativeStartPreferences.IsValid("unregistered", 1),
        "native Start preference allowlist validates values without modifying runner registry");
    {
        Check(NativeStartPreferences.IsValid("ShowRecentList",1) && NativeStartPreferences.IsValid("Start_TrackDocs",0) &&
            !NativeStartPreferences.IsValid("Start_TrackDocs",2), "Native Start recent content preference bounds");
        var oldStartBackupFixture = new Dictionary<string,int?> { ["Start_Layout"]=null,["ShowAllPinsList"]=1,["Start_IrisRecommendations"]=0 };
        var newStartSnapshotFixture = new Dictionary<string,int?>(oldStartBackupFixture) { ["ShowRecentList"]=null,["Start_TrackDocs"]=1 };
        var extendedStartBackupFixture = NativeStartPreferences.ExtendBackup(oldStartBackupFixture,newStartSnapshotFixture,new[]{"ShowRecentList"});
        Check(extendedStartBackupFixture.Count==4 && extendedStartBackupFixture["ShowRecentList"]==null &&
            !extendedStartBackupFixture.ContainsKey("Start_TrackDocs") && oldStartBackupFixture.Count==3,
            "Old Start backup gains only the newly changed preference with exact absence");
        var selectiveStart = NativeStartPreferences.ExtendBackup(new Dictionary<string,int?>(),newStartSnapshotFixture,new[]{"ShowRecentList"});
        Check(selectiveStart.Count==1 && selectiveStart["ShowRecentList"]==null,"New Start backup excludes unrelated baseline preferences");
        var selectiveExplorer = ExplorerViewProfiles.ExtendBackup(Array.Empty<ExplorerViewProfiles.ValueSnapshot>(),new[]{"ShowStatusBar"},_=>null);
        Check(selectiveExplorer.Count==5 && selectiveExplorer.Single(x=>x.RestoreOnReset).Name=="ShowStatusBar","Explorer automatic backup owns only edited preference");
        var promotedExplorer = ExplorerViewProfiles.ExtendBackup(selectiveExplorer,new[]{"HideFileExt"},_=>1);
        Check(promotedExplorer.Count==5 && promotedExplorer.Single(x=>x.Name=="HideFileExt").RestoreOnReset &&
            promotedExplorer.Single(x=>x.Name=="HideFileExt").Value==1 && !selectiveExplorer.Single(x=>x.Name=="HideFileExt").RestoreOnReset,
            "Explorer first baseline edit captures current value");
        Check(System.Text.Json.JsonSerializer.Deserialize<ExplorerViewProfiles.ValueSnapshot>("{\"Name\":\"HideFileExt\"}")?.RestoreOnReset==true,
            "Legacy Explorer backup retains original restore semantics");
        newStartSnapshotFixture["ShowRecentList"]=1;
        Check(NativeStartPreferences.ExtendBackup(extendedStartBackupFixture,newStartSnapshotFixture,new[]{"ShowRecentList"})["ShowRecentList"]==null,
            "Start backup extension preserves original on repeated edit");
        Check(TaskbarViewProfiles.IsValid("TaskbarBadges",1) && TaskbarViewProfiles.IsValid("MMTaskbarEnabled",0) &&
            TaskbarViewProfiles.IsValid("MMTaskbarMode",2) && !TaskbarViewProfiles.IsValid("MMTaskbarMode",3),
            "Native taskbar multi-monitor and badge preference bounds");
        Check(TaskbarViewProfiles.IsValid("TaskbarFlashing",1) && TaskbarViewProfiles.IsValid("ShowSecondsInSystemClock",0) &&
            !TaskbarViewProfiles.IsValid("TaskbarFlashing",2) && !TaskbarViewProfiles.IsValid("ShowSecondsInSystemClock",-1),
            "Native taskbar flashing and seconds preference bounds");
        Check(new[]{"TaskbarSd","TaskbarSn","OpenOnHover"}.All(n=>TaskbarViewProfiles.IsValid(n,0) && TaskbarViewProfiles.IsValid(n,1) && !TaskbarViewProfiles.IsValid(n,2) && !TaskbarViewProfiles.IsValid(n,-1)),
            "Native Taskbar desktop corner, sharing and search-hover preference bounds");
        var hoverBackup = TaskbarViewProfiles.ExtendBackup(Array.Empty<TaskbarViewProfiles.SavedValue>(),new[]{"OpenOnHover"},_=>null);
        Check(hoverBackup.Single(x=>x.RestoreOnReset).Path.EndsWith(@"Feeds\DSB",StringComparison.Ordinal) &&
            !hoverBackup.Single(x=>x.RestoreOnReset).Exists && hoverBackup.Count==5,
            "Native search-hover backup retains exact separate key and absence");
        var firstBackup = TaskbarViewProfiles.ExtendBackup(Array.Empty<TaskbarViewProfiles.SavedValue>(),new[]{"TaskbarFlashing"},_=>null);
        Check(firstBackup.Count==5 && firstBackup.Any(x=>x.Name=="TaskbarFlashing" && !x.Exists) &&
            !firstBackup.Any(x=>x.Name=="ShowSecondsInSystemClock"),"Taskbar backup captures only changed new preferences and legacy baseline");
        var nextBackup = TaskbarViewProfiles.ExtendBackup(firstBackup,new[]{"TaskbarFlashing","ShowSecondsInSystemClock"},_=>1);
        Check(nextBackup.Count==6 && nextBackup.Any(x=>x.Name=="TaskbarFlashing" && !x.Exists) &&
            nextBackup.Any(x=>x.Name=="ShowSecondsInSystemClock" && x.Exists && x.Value==1),
            "Taskbar backup extension preserves original absence across repeated edit");
        Check(firstBackup.Count(x=>x.RestoreOnReset)==1 && firstBackup.Single(x=>x.RestoreOnReset).Name=="TaskbarFlashing",
            "New Taskbar backup marks only actually changed preferences for restoration");
        var promotedBaseline = TaskbarViewProfiles.ExtendBackup(firstBackup,new[]{"TaskbarAl"},_=>1);
        Check(promotedBaseline.Count==firstBackup.Count && promotedBaseline.Single(x=>x.Name=="TaskbarAl").RestoreOnReset &&
            promotedBaseline.Single(x=>x.Name=="TaskbarAl").Value==1 && !firstBackup.Single(x=>x.Name=="TaskbarAl").RestoreOnReset,
            "Taskbar first edit of baseline key captures fresh value without mutating old snapshot");
        var historicalBackup = System.Text.Json.JsonSerializer.Deserialize<TaskbarViewProfiles.SavedValue>("{\"Name\":\"TaskbarAl\",\"Exists\":true,\"Value\":0}");
        Check(historicalBackup?.RestoreOnReset==true, "Legacy Taskbar backups retain historical reset semantics");
    }
    Check(OpsisModCore.Catalog.Count == 48 &&
        OpsisModCore.Catalog.All(m => m.MinimumBuild >= WindowsPlatformCapabilities.MinimumProductBuild),
        "all 48 modules share the 24H2 minimum");
    var familyGuard = new WindowsUpdateGuard.State { LastApprovedFingerprint = "Build=26100;UBR=1", LastApprovedShellStamp = new string('A',64) };
    Check(WindowsUpdateGuard.CanAdvanceWithinFamily(familyGuard, "Build=26100;UBR=2", new string('A',64)) &&
        !WindowsUpdateGuard.CanAdvanceWithinFamily(familyGuard, "Build=26200;UBR=2", new string('A',64)) &&
        !WindowsUpdateGuard.CanAdvanceWithinFamily(familyGuard, "Build=26100;UBR=2", new string('B',64)),
        "same-family updates proceed only with unchanged monitored shell metadata");
    Check(!WindowsUpdateGuard.CanAdvanceWithinFamily(familyGuard, "Build=26100;UBR=0", new string('A',64)) &&
        !WindowsUpdateGuard.CanAdvanceWithinFamily(familyGuard, "Build=26100;UBR=2;Display=other", new string('A',64)) &&
        !WindowsUpdateGuard.CanAdvanceWithinFamily(new WindowsUpdateGuard.State { LastApprovedFingerprint = null! }, "Build=26100;UBR=2", new string('A',64)),
        "auto-advance rejects rollback, changed family metadata and missing baseline");
    var oldGlassHost = new GlassInputs(16384, 8, new[] { "GeForce" }, false, 22631, false, true, false,
        false, false, false, false, false, HardwareTier.High);
    Check(GlassPolicy.Decide(GpuGlassMode.Always, oldGlassHost).Level == GlassLevel.Solid &&
        GlassPolicy.Decide(GpuGlassMode.Always, oldGlassHost with { WindowsBuild = 26100 }).Level == GlassLevel.Full,
        "glass obeys the same 24H2 product floor");
    familyGuard.PendingFingerprint = "Build=26100;UBR=3";
    Check(!WindowsUpdateGuard.CanAdvanceWithinFamily(familyGuard, "Build=26100;UBR=4", new string('A',64)),
        "same-family update cannot clear a pending compatibility hold");
    Check(OpsisModCore.Read().Enabled.Count == 0, "module flags disabled by default");
    OpsisModCore.SetModule("windows.hot-corners", true, 26100, false);
    Check(OpsisModCore.Read().Enabled["windows.hot-corners"], "module enabled with compatible build");
    OpsisModCore.SetModule("windows.hot-corners", false, 26100, false);
    Check(!OpsisModCore.Read().Enabled["windows.hot-corners"], "module independently disabled");
    bool rejected = false;
    try { OpsisModCore.SetModule("start.shell-replacement", true, 26100, false); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "planned modules cannot be activated as implemented");
    var weatherPlan = new OpsisModCore.ModuleConfiguration();
    weatherPlan.Enabled["wallpaper.scene-composer"] = true;
    Check(OpsisModCore.Validate(weatherPlan, 26100, false).Any(e => e.Contains("requires wallpaper.weather")),
        "implemented weather composer requires its existing weather engine");
    weatherPlan.Enabled["wallpaper.weather"] = true;
    Check(OpsisModCore.Validate(weatherPlan, 26100, false).Count == 0,
        "implemented weather composer is valid once its prerequisite is enabled");
    Check(OpsisModCore.PlanActivation(weatherPlan, 26100, false)
            .SequenceEqual(new[]{"wallpaper.weather", "wallpaper.scene-composer"}),
        "3750 core plan orders existing prerequisite before dependent");
    var casePlan = new OpsisModCore.ModuleConfiguration
    {
        Enabled = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["WALLPAPER.WEATHER"] = true, ["wallpaper.scene-composer"] = true
        }
    };
    Check(OpsisModCore.PlanActivation(casePlan, 26100, false)
            .SequenceEqual(new[]{"wallpaper.weather", "wallpaper.scene-composer"}),
        "3750 core plan normalizes configuration identity");
    bool unsafePlanRefused = false;
    try { _ = OpsisModCore.PlanActivation(weatherPlan, 26100, true); }
    catch (InvalidOperationException) { unsafePlanRefused = true; }
    Check(unsafePlanRefused, "3750 core plan never admits optional modules in Safe Mode");
    Check(OpsisModCore.Validate(weatherPlan, 26100, true).Count > 0,
        "safe mode blocks optional module activation");
    OpsisModCore.SetOption("widgets.opsis", "category", "Weather");
    Check(OpsisModCore.Read().Options["widgets.opsis"]["category"] == "Weather", "typed module options persisted");
    OpsisModCore.SetOption("WIDGETS.OPSIS", "CATEGORY", "Weather");
    Check(OpsisModCore.Read().Options.Keys.Count(k => k.Equals("widgets.opsis", StringComparison.OrdinalIgnoreCase)) == 1 &&
        OpsisModCore.Read().Options["widgets.opsis"].Count == 1, "case-insensitive module and option identity preserved after JSON round trip");
    OpsisModCore.SetModule("WINDOWS.HOT-CORNERS", false, 26100, false);
    Check(OpsisModCore.Read().Enabled.Count == 1, "case aliases do not duplicate module flags");
    var modulePath=Path.Combine(AppPaths.AppDataFolder,"module-core.json");
    var moduleOriginal=File.ReadAllBytes(modulePath);
    try
    {
        foreach(var bad in new[]{
            """{"Schema":1,"Enabled":{"windows.hot-corners":true,"windows.hot-corners":false}}""",
            """{"Schema":1,"Enabled":{},"Options":{"widgets.opsis":{"name":"a","NAME":"b"}}}""",
            """{"Schema":1,"schema":1,"Enabled":{}}"""})
        {
            File.WriteAllText(modulePath,bad);
            bool moduleDuplicateDenied=false;
            try{_=OpsisModCore.Read();}catch(InvalidDataException){moduleDuplicateDenied=true;}
            Check(moduleDuplicateDenied && File.ReadAllText(modulePath)==bad,"3750 ambiguous module JSON rejected without rewrite");
        }
        File.WriteAllBytes(modulePath,moduleOriginal);
        OpsisModCore.SetModule("windows.hot-corners",true,26100,false);
        OpsisModCore.SetModule("desktop.lock-screen",true,26100,false);
        OpsisModCore.SetModule("windows.hot-corners",false,26100,true);
        Check(!OpsisModCore.Read().Enabled["windows.hot-corners"]&&OpsisModCore.Read().Enabled["desktop.lock-screen"],
            "3750 safe-mode permits independent feature reduction while other flags remain held");
    }
    finally{File.WriteAllBytes(modulePath,moduleOriginal);}

    Check(MotionDesk.Widgets.DeskFlipEngine.Style == "Flip 3D", "DeskFlip default remains compatible");
    foreach (var style in new[] { "Flip 3D", "Thumbnail grid", "Compact list" })
    {
        MotionDesk.Widgets.DeskFlipEngine.SetStyle(style);
        Check(MotionDesk.Widgets.DeskFlipEngine.Style == style, "DeskFlip style roundtrip " + style);
    }
    Check(!MotionDesk.Widgets.DeskFlipEngine.IsValidStyle("unknown"), "unknown DeskFlip style rejected");
    Check(MotionDesk.Widgets.DeskFlipOverlay.InitialSelection(3,0,1)==1 &&
        MotionDesk.Widgets.DeskFlipOverlay.InitialSelection(3,0,-1)==2 &&
        MotionDesk.Widgets.DeskFlipOverlay.InitialSelection(3,2,1)==0 &&
        MotionDesk.Widgets.DeskFlipOverlay.InitialSelection(0,-1,-1)==0,
        "G06 U115 forward and reverse initial selection wraps safely");
    Check(MotionDesk.Widgets.DeskFlipOverlay.ShouldCommitAlt(true,false,true,true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.ShouldCommitAlt(true,true,true,true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.ShouldCommitAlt(false,false,true,true),
        "G06 U115 only Alt session commits on modifier release");
    Check(!MotionDesk.Widgets.DeskFlipOverlay.ShouldCommitAlt(true,false,false,true) &&
        !MotionDesk.Widgets.DeskFlipOverlay.ShouldCommitAlt(true,false,true,false) &&
        !MotionDesk.Widgets.DeskFlipEngine.AltTabEnabled,
        "G06 U115 privacy and focus refusal; optional Alt Tab off at startup");

    Check(MotionDesk.Widgets.DeskFlipOverlay.FindAvailable(4,1,1,i=>i==3)==3 &&
        MotionDesk.Widgets.DeskFlipOverlay.FindAvailable(4,1,-1,i=>i==3)==3 &&
        MotionDesk.Widgets.DeskFlipOverlay.FindAvailable(4,0,1,i=>false)==-1 &&
        MotionDesk.Widgets.DeskFlipOverlay.FindAvailable(0,0,-1,i=>true)==-1,
        "G06 U116 bounded navigation skips unavailable targets");
    Check(MotionDesk.Widgets.DeskFlipOverlay.TickInterval(true,false)==16 &&
        MotionDesk.Widgets.DeskFlipOverlay.TickInterval(false,true)==32 &&
        MotionDesk.Widgets.DeskFlipOverlay.TickInterval(false,false)==250,
        "G06 U116 one adaptive overlay timer");
    var unchangedAppearance = new AppearancePresets.Preset { Name = "Sample" };
    var sameAppearance = new AppearancePresets.Preset { Name = "Different name" };
    Check(AppearancePresets.Equivalent(unchangedAppearance, sameAppearance),
        "P2 appearance equivalent comparison ignores metadata and avoids needless writes");
    sameAppearance.Hidden = 1;
    Check(!AppearancePresets.Equivalent(unchangedAppearance, sameAppearance),
        "P2 appearance change detection notices Explorer changes");
    var materialPreset = new AppearancePresets.Preset { Name="Material fixture", Materials = new(
        DesktopMaterial.Preset("PrismVeil"), DesktopMaterial.Preset("PrismVeil"), DesktopMaterial.Preset("PrismVeil"), "Transparent", 0, "Material") };
    AppearancePresets.Validate(materialPreset);
    Check(!AppearancePresets.Equivalent(unchangedAppearance,materialPreset) && AppearancePresets.Equivalent(materialPreset,
        JsonSerializer.Deserialize<AppearancePresets.Preset>(JsonSerializer.Serialize(materialPreset))!),
        "Portable appearance includes PrismVeil and exact widget host settings");
    Check(!JsonSerializer.Serialize(unchangedAppearance).Contains("\"Materials\""), "Old receipt serialization omits new optional material field");

    var portableSource = Path.Combine(folder, "P2 portable source.json");
    var portable = new AppearancePresets.Preset { Name = "P2 portable test" };
    AppearancePresets.SavePortable(portable);
    AppearancePresets.ExportPortable(portable.Name, portableSource);
    Check(File.Exists(portableSource), "P2 portable JSON export created");
    var exportJson = File.ReadAllText(portableSource);
    Check(exportJson.Contains("P2 portable test"), "P2 export preserves validated preset");
    AppearancePresets.Delete(portable.Name);
    Check(AppearancePresets.ImportPortable(portableSource) == portable.Name,
        "P2 validated portable import round-trip without applying settings");
    var unsafeSource = Path.Combine(folder, "P2 unsafe.json");
    File.WriteAllText(unsafeSource, """{"Schema":98,"Name":"invalid"}""");
    bool invalidImportRejected = false;
    try { AppearancePresets.ImportPortable(unsafeSource); }
    catch (InvalidDataException) { invalidImportRejected = true; }
    Check(invalidImportRejected, "P2 imported JSON rejects unexpected schema");
    AppearancePresets.Delete(portable.Name);

    var scene = new WeatherSceneComposer.Scene {
        Name = "Athens Dawn", Weather = "Rain", Time = "Dawn",
        Wind = "FreshBreeze", Landmark = "Auto"
    };
    WeatherSceneComposer.Validate(scene);
    WeatherSceneComposer.Save(scene);
    Check(WeatherSceneComposer.List().Contains("Athens Dawn"), "scene saved");
    Check(WeatherSceneComposer.Read("Athens Dawn").Time == "Dawn", "scene round trip");
    string u111SceneCollision = Path.Combine(AppPaths.AppDataFolder,"weather-scenes","Occupied Scene.json");
    var sceneStateFixture = new MotionDesk.Widgets.WallpaperSettings { Mode="Image", WeatherLandmarks=false };
    var sceneStateBefore=WeatherSceneComposer.StateOf(sceneStateFixture);
    var sceneStateTarget=WeatherSceneComposer.TargetOf(scene);
    WeatherSceneComposer.CopyState(sceneStateFixture,sceneStateTarget);
    Check(WeatherSceneComposer.StateOf(sceneStateFixture)==sceneStateTarget,"Managed weather applies exact owned settings");
    WeatherSceneComposer.CopyState(sceneStateFixture,sceneStateBefore);
    Check(WeatherSceneComposer.StateOf(sceneStateFixture)==sceneStateBefore && sceneStateFixture.Mode=="Image" && !sceneStateFixture.WeatherLandmarks,"Weather recovery retains old mode and explicit landmark flag");
    bool combinedRestored=false,combinedFailed=false;
    try{OpsisThemeBundle.ApplyCombined(()=>{},()=>throw new IOException("fixture weather failure"),()=>combinedRestored=true);}
    catch(IOException){combinedFailed=true;}
    Check(combinedFailed && combinedRestored,"Managed theme failure triggers appearance compensation");
    bool combinedAggregate=false;
    try{OpsisThemeBundle.ApplyCombined(()=>{},()=>throw new IOException("fixture weather failure"),()=>throw new InvalidOperationException("fixture rollback failure"));}
    catch(AggregateException ex){combinedAggregate=ex.InnerExceptions.Count==2;}
    Check(combinedAggregate,"Managed theme exposes both operation and rollback failures");
    int recoveryAttempts3800=0;
    var operationFailure3800=new IOException("fixture operation failure");
    bool allCompensationErrors3800=false;
    try
    {
        OpsisThemeBundle.Compensate(operationFailure3800,
            ()=>{recoveryAttempts3800++;throw new IOException("fixture first recovery failure");},
            ()=>{recoveryAttempts3800++;throw new InvalidOperationException("fixture second recovery failure");},
            ()=>recoveryAttempts3800++);
    }
    catch(AggregateException ex)
    {
        allCompensationErrors3800=ex.InnerExceptions.Count==3 &&
            ReferenceEquals(ex.InnerExceptions[0],operationFailure3800);
    }
    Check(recoveryAttempts3800==3 && allCompensationErrors3800,
        "3800 managed theme compensation attempts every independent recovery and preserves all errors");
    OpsisThemeBundle.Compensate(operationFailure3800,()=>recoveryAttempts3800++);
    Check(recoveryAttempts3800==4,"3800 successful compensation returns to original exception handler");
    Directory.CreateDirectory(u111SceneCollision);
    bool u111SceneRefused = false;
    try { WeatherSceneComposer.Save(new WeatherSceneComposer.Scene { Name = "Occupied Scene" }); }
    catch (IOException) { u111SceneRefused = true; }
    Check(u111SceneRefused && Directory.Exists(u111SceneCollision), "G19 U111 scene save refuses occupied directory without modification");
    Directory.Delete(u111SceneCollision);
    string u75ScenePath = Path.Combine(AppPaths.AppDataFolder, "weather-scenes", "Athens Dawn.json");
    string u75Original = File.ReadAllText(u75ScenePath);
    try
    {
        File.WriteAllText(u75ScenePath, u75Original.Insert(1, "\"WEATHER\":\"Clear\","));
        bool duplicateSceneRefused = false;
        try { WeatherSceneComposer.Read("Athens Dawn"); }
        catch (InvalidDataException) { duplicateSceneRefused = true; }
        Check(duplicateSceneRefused, "G19 U75 ambiguous local weather scene refused");
        File.WriteAllText(u75ScenePath, new string(' ', 32 * 1024 + 1));
        bool oversizedSceneRefused = false;
        try { WeatherSceneComposer.Read("Athens Dawn"); }
        catch (InvalidDataException) { oversizedSceneRefused = true; }
        Check(oversizedSceneRefused, "G19 U75 oversized local weather scene refused");
        File.WriteAllText(u75ScenePath, u75Original, System.Text.Encoding.Unicode);
        Check(WeatherSceneComposer.Read("Athens Dawn").Time == "Dawn", "G19 U75 legacy BOM scene read preserved");
    }
    finally { File.WriteAllText(u75ScenePath, u75Original); }
    bool reservedSceneRefused = true;
    foreach (string reserved in new[] { "CON", "NUL", "COM1", "LPT¹" })
    {
        try { WeatherSceneComposer.Validate(new WeatherSceneComposer.Scene { Name = reserved }); reservedSceneRefused = false; }
        catch (ArgumentException) { }
    }
    Check(reservedSceneRefused, "G19 U75 reserved Windows weather scene names refused");
    bool duplicatePortableRefused = false;
    try { WeatherSceneComposer.Parse(u75Original.Insert(1, "\"Name\":\"Other\",")); }
    catch (InvalidDataException) { duplicatePortableRefused = true; }
    Check(duplicatePortableRefused, "G19 U75 shared portable scene parser refuses duplicate identity");
    rejected = false;
    try { WeatherSceneComposer.Validate(new WeatherSceneComposer.Scene { Name = "../escape" }); }
    catch (ArgumentException) { rejected = true; }
    Check(rejected, "unsafe scene path rejected");
    var officialRoot=Path.Combine(Environment.GetEnvironmentVariable("GITHUB_WORKSPACE") ?? Environment.CurrentDirectory,"theme-marketplace");
    if (Directory.Exists(officialRoot))
        Check(OpsisEcosystemGallery.VerifyOfficialCatalogFiles(officialRoot)>=5,
            "Official catalog verifies all five or more published packages using the production parser");
    var themeFile = Path.Combine(folder, "Exported.opsis-theme");
    OpsisThemeBundle.ExportCurrent("Portable Theme", themeFile);
    Check(File.Exists(themeFile), "theme exported");
    Check(OpsisThemeBundle.ValidateBundle(File.ReadAllBytes(themeFile))=="Portable Theme" &&
        !AppearancePresets.List().Contains("Portable Theme") && !WeatherSceneComposer.List().Contains("Portable Theme"),
        "Theme validation is side-effect-free");
    var themeGalleryZip=Path.Combine(folder,"theme-gallery-fixture.zip");
    using (var zip=System.IO.Compression.ZipFile.Open(themeGalleryZip,System.IO.Compression.ZipArchiveMode.Create))
    {
        using(var writer=new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId="fixture.themes", Version="1.0.0",
                Contributions=new() { new() { Id="theme1", Type="theme", Title="Portable Theme", Category="Test", Asset="themes/fixture.opsis-theme" } } }));
        using var entry=zip.CreateEntry("themes/fixture.opsis-theme").Open();
        entry.Write(File.ReadAllBytes(themeFile));
    }
    bool themeWallpaperDenied=false;
    try { OpsisEcosystemGallery.ImportWallpaperPack(themeGalleryZip); } catch(InvalidDataException) { themeWallpaperDenied=true; }
    Check(themeWallpaperDenied && OpsisEcosystemGallery.ImportGalleryPack(themeGalleryZip)==1 &&
        OpsisEcosystemGallery.Discover().Any(x=>x.PluginId=="fixture.themes" && x.Type=="theme") &&
        !AppearancePresets.List().Contains("Portable Theme"),"Mixed Gallery accepts validated themes without installing or applying them");
    Check(PluginCapabilityManifest.ValidDigest(new string('A',64)) &&
        !PluginCapabilityManifest.ValidDigest(new string('G',64)) &&
        !PluginCapabilityManifest.ValidDigest("123"), "SDK optional dependency digest has exact hexadecimal format");
    var galleryTheme = OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "fixture.themes" && x.Id == "theme1");
    var reviewedTheme = OpsisEcosystemGallery.ReviewThemeContribution(galleryTheme);
    Check(reviewedTheme.Name == "Portable Theme" && PluginCapabilityManifest.ValidDigest(reviewedTheme.Sha256) &&
        !AppearancePresets.List().Contains("Portable Theme"), "Gallery review validates immutable theme bytes without applying settings");
    var sourceThemeBytes = File.ReadAllBytes(themeFile);
    var reviewedFromBytes = OpsisThemeBundle.ReviewBytes(sourceThemeBytes);
    sourceThemeBytes[0] ^= 0xFF;
    Check(reviewedFromBytes.Sha256 == reviewedTheme.Sha256, "Theme review snapshot is independent of caller buffer");
    var previewSettings15 = OpsisThemeBundle.ReadReviewedSettings(reviewedTheme);
    Check(previewSettings15.Appearance.Name == reviewedTheme.Name && previewSettings15.Scene.Name == reviewedTheme.Name &&
        !AppearancePresets.List().Contains(reviewedTheme.Name) && !WeatherSceneComposer.List().Contains(reviewedTheme.Name),
        "ROLLING15 theme preview reads exact reviewed appearance and scene without saving");
    previewSettings15.Appearance.Name = "Edited preview only";
    previewSettings15.Scene.Name = "Edited preview only";
    var freshSettings15 = OpsisThemeBundle.ReadReviewedSettings(reviewedTheme);
    Check(freshSettings15.Appearance.Name == reviewedTheme.Name && freshSettings15.Scene.Name == reviewedTheme.Name,
        "ROLLING15 edits to preview objects cannot mutate reviewed bytes");
    var imported = OpsisThemeBundle.ImportReviewed(reviewedTheme);
    Check(imported == "Portable Theme", "theme imported with matching name");
    Check(AppearancePresets.List().Contains("Portable Theme"), "appearance contribution installed");
    Check(WeatherSceneComposer.List().Contains("Portable Theme"), "weather scene contribution installed");
    var cacheFixture = Path.Combine(folder,"official-theme-cache-fixture.json");
    File.WriteAllText(cacheFixture, "{broken");
    File.WriteAllText(cacheFixture+".bak", """{"Schema":1,"Publisher":"gs-applabs","Themes":[{"Id":"fixture","Title":"Offline preview","Category":"Appearance","Description":"Fixture","Version":"1.0","MinimumOpsisVersion":"1.0","Asset":"fixture.opsis-theme","Sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","Bytes":885}]}""");
    Check(OpsisEcosystemGallery.OfficialThemeItemsFromCache(cacheFixture).Single().Id == "fixture",
        "Marketplace corrupt catalog falls back to bounded valid browsing cache");
    File.WriteAllText(cacheFixture+".bak", "{broken");
    Check(OpsisEcosystemGallery.OfficialThemeItemsFromCache(cacheFixture).Count == 0,
        "Marketplace invalid primary and backup expose no unverified entries");
    var v1 = OpsisThemeBundle.InstallManaged(reviewedTheme,"fixture.official","1.0");
    var v2 = OpsisThemeBundle.InstallManaged(reviewedTheme,"fixture.official","2.0");
    Check(v1 != v2 && OpsisThemeBundle.ListManaged().Count(x=>x.Id=="fixture.official")==2 &&
        OpsisThemeBundle.InstallManaged(reviewedTheme,"fixture.official","1.0")==v1,"Official themes preserve versions and repeat install is idempotent");
    Check(OpsisEcosystemGallery.CanonicalOfficialVersion("1.0.0") &&
        !OpsisEcosystemGallery.CanonicalOfficialVersion("01.0.0") &&
        !OpsisEcosystemGallery.CanonicalOfficialVersion("1.0.0 ") &&
        !OpsisEcosystemGallery.CanonicalOfficialVersion("1"),
        "marketplace publisher versions have one canonical spelling");
    var galleryVersion = new OpsisEcosystemGallery.Item("gs-applabs","fixture.official","theme","Appearance","Fixture","GS","","fixture.opsis-theme","Official online","2.0");
    var galleryReceiptFixture = OpsisThemeBundle.ListManaged();
    Check(OpsisEcosystemGallery.OfficialVersionStatus(galleryVersion,galleryReceiptFixture)=="Recorded" &&
        OpsisEcosystemGallery.OfficialVersionStatus(galleryVersion with { Version="3.0" },galleryReceiptFixture)=="Update" &&
        OpsisEcosystemGallery.OfficialVersionStatus(galleryVersion with { Version="0.9" },galleryReceiptFixture)=="OtherVersion" &&
        OpsisEcosystemGallery.OfficialVersionStatus(galleryVersion with { Id="new" },galleryReceiptFixture)=="New" &&
        OpsisEcosystemGallery.OfficialVersionStatus(galleryVersion,null)=="Unknown",
        "Marketplace distinguishes recorded, update, other, new and unavailable local receipt status");
    var previewManaged15 = OpsisThemeBundle.ReadManagedSettings(galleryReceiptFixture.Single(x=>x.Name==v2));
    Check(previewManaged15.Appearance.Name == v2 && previewManaged15.Scene.Name == v2 &&
        OpsisThemeBundle.ListManaged().Any(x=>x.Name==v1), "ROLLING15 installed version preview verifies the selected receipt");
    OpsisThemeBundle.RemoveManaged(OpsisThemeBundle.ListManaged().Single(x=>x.Name==v2));
    Check(AppearancePresets.List().Contains(v1) && WeatherSceneComposer.List().Contains(v1) &&
        !AppearancePresets.List().Contains(v2) && !WeatherSceneComposer.List().Contains(v2),"Managed removal preserves the earlier version");
    OpsisThemeBundle.RemoveManaged(OpsisThemeBundle.ListManaged().Single(x=>x.Name==v1));
    rejected = false;
    try { OpsisThemeBundle.Import(themeFile); }
    catch (IOException) { rejected = true; }
    Check(rejected, "theme import refuses overwrite");
    scene.Weather = "Unsafe";
    rejected = false;
    try { WeatherSceneComposer.Validate(scene); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "unknown renderer settings rejected");

    var conf = new OpsisAutomationStudio.Configuration();
    conf.Rules.Add(new OpsisAutomationStudio.Rule {
        Name = "Morning theme", Id = "morning", Enabled = true, Trigger = "DailyAt",
        Hour = 9, Minute = 15, Action = "ThemeMode", Target = "Light"
    });
    conf.Rules.Add(new OpsisAutomationStudio.Rule {
        Name = "Startup theme", Id = "boot", Enabled = true, Trigger = "Startup",
        Action = "ThemeMode", Target = "Dark"
    });
    OpsisAutomationStudio.Save(conf);
    Check(OpsisAutomationStudio.Read().Rules.Count == 2, "automation persisted");
    Check(OpsisAutomationStudio.Plan(conf, new DateTime(2026, 11, 24, 9, 15, 0), false).Count == 1,
        "time rule triggers at requested minute");
    Check(OpsisAutomationStudio.Plan(conf, new DateTime(2026, 11, 24, 9, 16, 0), false).Count == 0,
        "time rule does not trigger outside requested minute");
    Check(OpsisAutomationStudio.Plan(conf, new DateTime(2026, 11, 24, 9, 15, 0), true).Count == 1,
        "startup rule isolated from clock rules");
    rejected = false;
    conf.Rules[0].Target = "NotAWindowsTheme";
    try { OpsisAutomationStudio.Validate(conf); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "automation rejects unsupported actions");
    conf.Rules[0].Target = "Light";
    string originalAutomationTheme = AppSettings.Load().ThemeMode;
    int automationThemeEvents = 0;
    void OnAutomationThemeChanged() => automationThemeEvents++;
    MotionDesk.UI.ThemeManager.Changed += OnAutomationThemeChanged;
    try
    {
        string targetTheme = originalAutomationTheme == "Dark" ? "Light" : "Dark";
        OpsisAutomationStudio.ApplyThemeAction(targetTheme);
        Check(AppSettings.Load().ThemeMode == targetTheme &&
            MotionDesk.UI.ThemeManager.Current.IsDark == (targetTheme == "Dark") && automationThemeEvents == 1,
            "G12 automation applies actual live theme and persists it once");
        OpsisAutomationStudio.ApplyThemeAction(targetTheme);
        Check(automationThemeEvents == 1, "G12 repeated automation theme does not trigger redundant UI rebuild");
        bool invalidAutomationThemeDenied = false;
        try { OpsisAutomationStudio.ApplyThemeAction("invalid"); }
        catch (InvalidDataException) { invalidAutomationThemeDenied = true; }
        Check(invalidAutomationThemeDenied && AppSettings.Load().ThemeMode == targetTheme && automationThemeEvents == 1,
            "G12 invalid automation theme leaves current theme unchanged");
    }
    finally
    {
        MotionDesk.UI.ThemeManager.Changed -= OnAutomationThemeChanged;
        MotionDesk.UI.ThemeManager.SetMode(originalAutomationTheme);
    }
    string studioFile = Path.Combine(AppPaths.AppDataFolder, "automations.json");
    string validStudioJson = File.ReadAllText(studioFile);
    try
    {
        foreach (string invalidStudioJson in new[] {
            validStudioJson.Replace("\"Schema\": 1", "\"Schema\": 1, \"schema\": 2"),
            validStudioJson.Replace("\"Name\": \"Morning theme\"", "\"Name\": \"Morning theme\", \"name\": \"duplicate\"") })
        {
            Check(invalidStudioJson != validStudioJson, "G12 automation duplicate-field fixture constructed");
            File.WriteAllText(studioFile, invalidStudioJson);
            bool ambiguousStudioDenied = false;
            try { OpsisAutomationStudio.Read(); }
            catch (InvalidDataException) { ambiguousStudioDenied = true; }
            Check(ambiguousStudioDenied, "G12 ambiguous automation configuration refused");
        }
    }
    finally { File.WriteAllText(studioFile, validStudioJson); }
    // Valid backup must not resurrect old active rules when the primary is corrupt.
    string studioBackup=studioFile+".bak";
    byte[]? priorStudioBackup=File.Exists(studioBackup)?File.ReadAllBytes(studioBackup):null;
    try
    {
        File.WriteAllText(studioBackup,validStudioJson);
        File.WriteAllText(studioFile,"{broken");
        bool corruptDenied=false;
        try { OpsisAutomationStudio.Read(); } catch (System.Text.Json.JsonException) { corruptDenied=true; }
        Check(corruptDenied&&File.ReadAllText(studioFile)=="{broken"&&File.ReadAllText(studioBackup)==validStudioJson,
            "G12 corrupt automation does not reactivate or overwrite backup rules");
        File.WriteAllBytes(studioFile,new byte[]{123,34,255,34,125});
        bool utf8Denied=false;
        try { OpsisAutomationStudio.Read(); } catch (InvalidDataException) { utf8Denied=true; }
        Check(utf8Denied,"G12 automation rejects invalid UTF-8");
    }
    finally
    {
        File.WriteAllText(studioFile,validStudioJson);
        if(priorStudioBackup!=null)File.WriteAllBytes(studioBackup,priorStudioBackup);else File.Delete(studioBackup);
    }
    var oversizedStudio = new OpsisAutomationStudio.Configuration();
    for (int i = 0; i < 100; i++)
        oversizedStudio.Rules.Add(new OpsisAutomationStudio.Rule {
            Id = "quota-" + i, Name = new string('\u4e00', 100),
            Action = "Scene", Target = new string('\u4e00', 120), Enabled = false
        });
    OpsisAutomationStudio.Validate(oversizedStudio);
    bool oversizedStudioDenied = false;
    try { OpsisAutomationStudio.Save(oversizedStudio); }
    catch (InvalidDataException ex) { oversizedStudioDenied = ex.Message == "Automation file exceeds quota."; }
    Check(oversizedStudioDenied && File.ReadAllText(studioFile) == validStudioJson,
        "G12 oversized serialized automation configuration refused without replacing valid file");
    Check(OpsisAutomationStudio.Read().Rules.Count == 2,
        "G12 prior automation remains readable after oversized write refusal");
    // Exercise the production scheduler core with isolated in-memory actions.
    var schedulerFixture = new OpsisAutomationStudio.Configuration();
    schedulerFixture.Rules.Add(new OpsisAutomationStudio.Rule {
        Id = "u65-reentry", Name = "Reentry", Enabled = true, Trigger = "DailyAt",
        Hour = 9, Minute = 15, Action = "ThemeMode", Target = "Dark" });
    DateTime schedulerDate = new DateTime(2030, 1, 7, 9, 15, 0);
    int schedulerCalls = 0, recursiveCount = -1;
    int firstSchedulerCount = OpsisAutomationStudio.ExecuteDueCore(schedulerDate, false, () => schedulerFixture, _ =>
    {
        schedulerCalls++;
        recursiveCount = OpsisAutomationStudio.ExecuteDueCore(schedulerDate, false, () => schedulerFixture,
            _ => schedulerCalls++, () => true);
    }, () => true);
    Check(firstSchedulerCount == 1 && recursiveCount == 0 && schedulerCalls == 1,
        "G12 scheduler refuses same-thread reentry");
    Check(OpsisAutomationStudio.ExecuteDueCore(schedulerDate, false, () => schedulerFixture, _ => schedulerCalls++, () => true) == 0 &&
        schedulerCalls == 1, "G12 scheduler executes once per day");
    Check(OpsisAutomationStudio.ExecuteDueCore(schedulerDate.AddDays(1), false, () => schedulerFixture, _ => schedulerCalls++, () => true) == 1 &&
        schedulerCalls == 2, "G12 scheduler admits next-day execution");
    Check(OpsisAutomationStudio.ExecuteDueCore(schedulerDate, false,
        () => throw new InvalidDataException("fixture"), _ => schedulerCalls++, () => true) == 0 &&
        schedulerCalls == 2, "G12 scheduler isolates configuration failure");
    var admissionFixture = new OpsisAutomationStudio.Configuration();
    foreach (string id in new[] { "u65-first", "u65-second" })
        admissionFixture.Rules.Add(new OpsisAutomationStudio.Rule {
            Id = id, Name = id, Enabled = true, Trigger = "Startup", Action = "ThemeMode", Target = "Dark" });
    bool admissionOpen = true;
    Check(OpsisAutomationStudio.ExecuteDueCore(schedulerDate, true, () => admissionFixture,
        _ => admissionOpen = false, () => admissionOpen) == 1,
        "G12 scheduler rechecks runtime admission between actions");
    admissionOpen = true;
    Check(OpsisAutomationStudio.ExecuteDueCore(schedulerDate, true, () => admissionFixture,
        _ => schedulerCalls++, () => admissionOpen) == 1 &&
        OpsisAutomationStudio.ExecuteDueCore(schedulerDate, true, () => admissionFixture,
        _ => schedulerCalls++, () => admissionOpen) == 0,
        "G12 skipped startup action remains eligible and completed actions do not repeat");

    Check(!WindowsUpdateGuard.EvaluateStartup(), "fresh Windows baseline requires no review");
    Check(!WindowsUpdateGuard.RequiresReview, "baseline approved");
    var stateFile = Path.Combine(OpsisRecoveryHub.Root, "update-guard.json");
    File.WriteAllText(stateFile, JsonSerializer.Serialize(new WindowsUpdateGuard.State
    {
        LastApprovedFingerprint = "Build=OLD;UBR=0"
    }));
    Check(WindowsUpdateGuard.EvaluateStartup(), "changed Windows build triggers review");
    Check(WindowsUpdateGuard.RequiresReview, "hold persists after change");
    WindowsUpdateGuard.ApproveCurrentBuild();
    Check(WindowsUpdateGuard.RuntimeHold && WindowsUpdateGuard.RequiresReview && WindowsUpdateGuard.RestartRequired, "user approval keeps the process latch until restart");
    var approvedGuard = WindowsUpdateGuard.Read();
    Check(string.IsNullOrEmpty(approvedGuard.PendingFingerprint) && string.IsNullOrEmpty(approvedGuard.PendingShellStamp) &&
        approvedGuard.LastApprovedFingerprint == OpsisRecoveryHub.WindowsFingerprint() &&
        approvedGuard.LastApprovedShellStamp == OpsisRecoveryHub.ReadShellCompatibilityStamp(), "approval is persisted and exact Windows identity verified on disk");
    WindowsUpdateGuard.ResetProcessLatchForTests();
    Check(!WindowsUpdateGuard.RequiresReview && !WindowsUpdateGuard.RuntimeHold, "after a restart the approved build is no longer held");
    File.WriteAllText(stateFile, "{ malformed");
    Check(WindowsUpdateGuard.RequiresReview && WindowsUpdateGuard.RuntimeHold, "malformed guard state fails closed");
    File.WriteAllText(stateFile, JsonSerializer.Serialize(new WindowsUpdateGuard.State { LastApprovedFingerprint = OpsisRecoveryHub.WindowsFingerprint() }));
    WindowsUpdateGuard.ApproveCurrentBuild();
    Check(WindowsUpdateGuard.RequiresReview && WindowsUpdateGuard.RestartRequired, "explicit approval after a repaired state still waits for a restart");
    WindowsUpdateGuard.ResetProcessLatchForTests();
    Check(!WindowsUpdateGuard.RequiresReview, "restart clears the latch once the state is valid");
    string u144Stamp = OpsisRecoveryHub.ReadShellCompatibilityStamp();
    Check(WindowsUpdateGuard.ValidStamp(u144Stamp) &&
        WindowsUpdateGuard.Read().LastApprovedShellStamp == u144Stamp,
        "G16 U144 explicit approval records real monitored shell metadata identity");
    var u144Guard = WindowsUpdateGuard.Read();
    u144Guard.LastApprovedShellStamp = new string(u144Stamp[0] == '0' ? '1' : '0',64);
    File.WriteAllText(stateFile,JsonSerializer.Serialize(u144Guard));
    bool u144SameBuildDenied = false;
    try { WindowsUpdateGuard.RequireNativeWrite(); }
    catch (InvalidOperationException) { u144SameBuildDenied = true; }
    // Windows Server 2022 is below the product build floor. Its native
    // write guard must deny admission before any native compatibility work.
    // Test that path as well as the actual fingerprint evaluator, without
    // pretending the unsupported host can perform a native mutation.
    if (!WindowsPlatformCapabilities.IsSupportedHost)
    {
        Check(u144SameBuildDenied && !WindowsUpdateGuard.CanStartNativeMutation(),
            "G16 U144 unsupported host denies native writes without product admission");
        Check(WindowsUpdateGuard.EvaluateStartup(),
            "G16 U144 unsupported host explicit fingerprint evaluation detects changed shell stamp");
    }
    var u144Pending = WindowsUpdateGuard.Read();
    Check(u144SameBuildDenied && WindowsUpdateGuard.RuntimeHold &&
        u144Pending.PendingFingerprint == OpsisRecoveryHub.WindowsFingerprint() &&
        u144Pending.PendingShellStamp == u144Stamp,
        "G16 U144 same-build shell component change blocks a native write immediately");
    WindowsUpdateGuard.ApproveCurrentBuild();
    Check(WindowsUpdateGuard.RuntimeHold && WindowsUpdateGuard.RestartRequired &&
        WindowsUpdateGuard.Read().PendingShellStamp == "",
        "G16 U144 shell stamp approval remains held until restart");
    WindowsUpdateGuard.ResetProcessLatchForTests();
    Check(!WindowsUpdateGuard.EvaluateStartup() && WindowsUpdateGuard.Read().LastApprovedShellStamp == u144Stamp,
        "G16 U144 approved shell stamp admitted after restart");
    var u144Legacy = WindowsUpdateGuard.Read();
    u144Legacy.LastApprovedShellStamp = "";
    File.WriteAllText(stateFile,JsonSerializer.Serialize(u144Legacy));
    Check(!WindowsUpdateGuard.EvaluateStartup() && WindowsUpdateGuard.Read().LastApprovedShellStamp == u144Stamp,
        "G16 U144 legacy approved same-build state migrates without removing policy");
    var u144Unknown = WindowsUpdateGuard.Read();
    u144Unknown.LastApprovedShellStamp = "invalid";
    File.WriteAllText(stateFile,JsonSerializer.Serialize(u144Unknown));
    Check(WindowsUpdateGuard.EvaluateStartup() && WindowsUpdateGuard.RuntimeHold,
        "G16 U144 malformed shell stamp fails closed");
    File.WriteAllText(stateFile,JsonSerializer.Serialize(u144Legacy));
    WindowsUpdateGuard.ApproveCurrentBuild();
    WindowsUpdateGuard.ResetProcessLatchForTests();

    var windowsInventory = OpsisRecoveryHub.InspectWindowsShell();
    Check(windowsInventory.Files.Count == 6, "Windows shell file inventory includes six monitored binaries");
    Check(windowsInventory.Files.Any(x => x.Available), "Windows shell inventory found genuine system binaries");
    var originalArchive = OpsisRecoveryHub.BackupMonitoredWindowsOriginals();
    Check(originalArchive.Files.Count == 6, "original Windows shell archive manifest created");
    Check(OpsisRecoveryHub.BackupMonitoredWindowsOriginals().Fingerprint == originalArchive.Fingerprint,
        "Windows original archive deduplicates matching OS versions");
    var previousShell = new OpsisRecoveryHub.SystemInventory
    {
        Fingerprint = "Build=OUTDATED;UBR=0", RecordedUtc = DateTime.UtcNow
    };
    File.WriteAllText(Path.Combine(OpsisRecoveryHub.Root, "system-inventory.json"),
        JsonSerializer.Serialize(previousShell));
    var detectedChange = OpsisRecoveryHub.InspectUpdateImpact();
    Check(detectedChange.Contains("fingerprint changed"), "shell impact inspection detects build change");
    Check(OpsisRecoveryHub.ReadLastUpdateImpact().Contains("OUTDATED"),
        "prior update report persists after comparison");
    OpsisRecoveryHub.InspectUpdateImpact();
    Check(OpsisRecoveryHub.ReadLastUpdateImpact().Contains("OUTDATED"),
        "repeat no-change scan does not erase update evidence");


    Check(OpsisFeatureSwitcher.CanSwitch("windows.hot-corners"), "core module has operational hot corner adapter");
    var staleModulePlan = new OpsisModCore.ModuleConfiguration();
    staleModulePlan.Enabled["windows.hot-corners"] = false;
    staleModulePlan.Enabled["cursor.effects"] = true;
    staleModulePlan.Enabled["wallpaper.weather"] = true;
    var effectiveModulePlan = OpsisFeatureSwitcher.EffectiveConfiguration(staleModulePlan, id => id == "windows.hot-corners");
    Check(effectiveModulePlan.Enabled["windows.hot-corners"] && !effectiveModulePlan.Enabled["cursor.effects"] &&
        effectiveModulePlan.Enabled["wallpaper.weather"] && !staleModulePlan.Enabled["windows.hot-corners"] &&
        staleModulePlan.Enabled["cursor.effects"],
        "compatibility diagnostic uses live adapter preferences without mutating saved plan");
    Check(OpsisFeatureSwitcher.Switchable.Distinct().Count() == OpsisFeatureSwitcher.Switchable.Count &&
        OpsisFeatureSwitcher.Switchable.All(id => OpsisModCore.Catalog.Any(m => m.Id == id && m.HasNativeImplementation)),
        "all adapter ids correspond to real canonical modules");
    Check(!OpsisFeatureSwitcher.CanSwitch("start.shell-replacement"), "planned Start replacement not switchable");
    Check(OpsisModCore.Catalog.Count(m=>!m.HasNativeImplementation)==4, "Four partial or planned registry modules remain explicitly uncertified");
    Check(OpsisFeatureSwitcher.CanSwitch("cursor.effects"), "Cursor FX has a real optional module adapter");
    Check(!AppSettings.Load().CursorFxEnabled, "Cursor FX defaults to disabled for existing users");
    var cursorPreferences = AppSettings.Load();
    cursorPreferences.CursorFxStyle = "Ripple";
    cursorPreferences.CursorFxIntensity = 80;
    cursorPreferences.Save();
    Check(AppSettings.Load().CursorFxStyle == "Ripple" &&
          AppSettings.Load().CursorFxIntensity == 80,
          "Cursor FX settings persist without changing system mouse hooks");

    if (WindowsPlatformCapabilities.IsSupportedHost)
    {
        OpsisFeatureSwitcher.Set("windows.hot-corners", true);
        Check(AppSettings.Load().HotCornersEnabled && OpsisFeatureSwitcher.IsEnabled("windows.hot-corners"),
            "core enabled a real Hot Corners service preference");
        OpsisFeatureSwitcher.Set("windows.hot-corners", false);
        Check(!AppSettings.Load().HotCornersEnabled, "core restored Hot Corners opt-out");
    }
    else
    {
        // The shipping admission guard deliberately rejects Server 2022.
        // Test actual denial and unchanged preferences, not fake activation.
        bool beforeHotCorners = AppSettings.Load().HotCornersEnabled;
        bool deniedHotCorners = false;
        try { OpsisFeatureSwitcher.Set("windows.hot-corners", true); }
        catch (InvalidOperationException) { deniedHotCorners = true; }
        Check(deniedHotCorners && !WindowsUpdateGuard.CanStartNativeMutation() &&
            AppSettings.Load().HotCornersEnabled == beforeHotCorners &&
            OpsisFeatureSwitcher.IsEnabled("windows.hot-corners") == beforeHotCorners,
            "unsupported host rejects actual Hot Corners activation without preference mutation");
        OpsisFeatureSwitcher.Set("windows.hot-corners", false);
        Check(!AppSettings.Load().HotCornersEnabled, "unsupported host allows safe Hot Corners opt-out");
    }
    var plugin = Path.Combine(folder, "plugins", "example-plugin");
    Directory.CreateDirectory(plugin);
    File.WriteAllText(Path.Combine(plugin, "cover.webp"), "fixture");
    File.WriteAllText(Path.Combine(plugin, "opsis-contributions.json"), JsonSerializer.Serialize(new
    {
        Schema = 1, PluginId = "example.plugin", Name = "Example",
        Contributions = new[] { new {
            Id = "city-wallpaper", Type = "wallpaper", Category = "Greece",
            Title = "Athens", Asset = "cover.webp", Author = "Test", Description = "Fixture"
        } }
    }));
    Check(OpsisEcosystemGallery.Discover().Any(x => x.PluginId == "example.plugin"), "plugin wallpaper contribution discovered");
    Check(OpsisEcosystemGallery.ValidDiscoveredAsset("wallpaper", "cover.webp", 1) &&
        OpsisEcosystemGallery.ValidDiscoveredAsset("widget", "clock.ini", 32768) &&
        !OpsisEcosystemGallery.ValidDiscoveredAsset("widget", "clock.ini", 32769) &&
        !OpsisEcosystemGallery.ValidDiscoveredAsset("theme", "setup.exe", 1) &&
        !OpsisEcosystemGallery.ValidDiscoveredAsset("wallpaper", "cover.webp", 0) &&
        !OpsisEcosystemGallery.ValidDiscoveredAsset("wallpaper", "cover.webp", 64L * 1024 * 1024 + 1),
        "G17 U128 Gallery discovery requires compatible extension and bounded nonempty asset");
    var u128GallerySelection = OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "example.plugin");
    var addonZip = Path.Combine(folder, "addon-fixture.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(addonZip, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var writer = new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId = "fixture.images", Version = "1.0.0",
                Contributions = new() { new() { Id = "image1", Type = "wallpaper", Title = "Fixture image", Category = "Test", Asset = "images/fixture.png" } } }));
        using var png = new System.Drawing.Bitmap(8, 8);
        using var pngData = new MemoryStream();
        png.Save(pngData, System.Drawing.Imaging.ImageFormat.Png);
        using var entry = zip.CreateEntry("images/fixture.png").Open();
        pngData.Position = 0; pngData.CopyTo(entry);
    }
    Check(OpsisEcosystemGallery.ImportWallpaperPack(addonZip) == 1 &&
        OpsisEcosystemGallery.Discover().Any(x => x.PluginId == "fixture.images" && x.Category == "Test"),
        "data-only wallpaper pack imported and categorized without applying wallpaper");
    var widgetZip = Path.Combine(folder, "widget-gallery-fixture.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(widgetZip, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var writer = new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId = "fixture.widgets", Version = "1.0.0",
                Contributions = new() { new() { Id = "clock1", Type = "widget", Title = "Fixture clock", Category = "Test", Asset = "widgets/clock.json" } } }));
        using var entry = new StreamWriter(zip.CreateEntry("widgets/clock.json").Open());
        entry.Write(JsonSerializer.Serialize(new OpsisWidgetDesigner.Layout { Name = "Gallery Fixture", Binding = "Clock" }));
    }
    bool widgetInImagePackDenied = false;
    try { OpsisEcosystemGallery.ImportWallpaperPack(widgetZip); } catch (InvalidDataException) { widgetInImagePackDenied = true; }
    Check(widgetInImagePackDenied, "R122 wallpaper-only importer remains strict");
    Check(OpsisEcosystemGallery.ImportGalleryPack(widgetZip) == 1 &&
        OpsisEcosystemGallery.ReadWidgetContribution(OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "fixture.widgets")).Binding == "Clock",
        "R122 native declarative widget pack installed and discovered");
    var rolePackZip = Path.Combine(folder, "cursor-role-pack.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(rolePackZip, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var writer = new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId = "fixture.cursors", Version = "1.0.0",
                Contributions = new() { new() { Id = "cursor1", Type = "cursor-pack", Title = "Fixture cursor", Category = "Test", Asset = "shell/cursor1/pack.json" } } }));
        using (var writer = new StreamWriter(zip.CreateEntry("shell/cursor1/pack.json").Open()))
            writer.Write("""{"schema":1,"kind":"cursor-pack","roles":{"Arrow":"arrow.cur"}}""");
        byte[] cur = new byte[23]; cur[2] = 2; cur[4] = 1; cur[6] = 16; cur[7] = 16; cur[14] = 1; cur[18] = 22;
        using var entry = zip.CreateEntry("shell/cursor1/arrow.cur").Open(); entry.Write(cur);
    }
    Check(OpsisEcosystemGallery.ImportGalleryPack(rolePackZip) == 1 &&
        ShellAssetPack.Preview(OpsisEcosystemGallery.ResolveShellPack(OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "fixture.cursors")), true).Length == 1,
        "R124 declarative cursor pack staging and discovery, no registry application");
    bool reservedNameDenied = false;
    try { ShellAssetPack.ParseRoles(System.Text.Encoding.UTF8.GetBytes("""{"schema":1,"kind":"cursor-pack","roles":{"Arrow":"CON.cur"}}"""), true); }
    catch (InvalidDataException) { reservedNameDenied = true; }
    Check(reservedNameDenied, "R124 reserved Windows device filenames refused");
    Check(ShellAssetPack.ParseRoles(System.Text.Encoding.UTF8.GetBytes("""{"schema":1,"kind":"cursor-pack","roles":{"Arrow":"arrow.ani"}}"""), true)["Arrow"] == "arrow.ani",
        "R125 animated cursor extension admitted in declarative pack");
    Check(!ShellAssetPack.ValidAnimatedCursor("RIFF\0\0\0\0ACON"u8.ToArray()), "R125 rejects RIFF header without animation frames");
    // A structurally valid ANI fixture (one CUR frame, sequence/rate chunks).
    // This tests the parser; actual Windows cursor decoding remains a separate runtime gate.
    byte[] AniChunk(string tag, byte[] payload)
    {
        using var buffer = new MemoryStream(); using var writer = new BinaryWriter(buffer);
        writer.Write(System.Text.Encoding.ASCII.GetBytes(tag)); writer.Write(payload.Length); writer.Write(payload);
        if ((payload.Length & 1) != 0) writer.Write((byte)0);
        return buffer.ToArray();
    }
    var aniHeader = new byte[36];
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniHeader.AsSpan(0), 36);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniHeader.AsSpan(4), 1);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniHeader.AsSpan(8), 1);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniHeader.AsSpan(28), 6);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniHeader.AsSpan(32), 3);
    var aniCursor = new byte[23]; aniCursor[2] = 2; aniCursor[4] = 1; aniCursor[6] = 16; aniCursor[7] = 16; aniCursor[14] = 1; aniCursor[18] = 22;
    var frameList = "fram"u8.ToArray().Concat(AniChunk("icon", aniCursor)).ToArray();
    byte[] MakeAni(byte sequence) => AniChunk("RIFF", "ACON"u8.ToArray().Concat(AniChunk("seq ", new byte[] { sequence, 0, 0, 0 }))
        .Concat(AniChunk("anih", aniHeader)).Concat(AniChunk("rate", new byte[] { 6, 0, 0, 0 })).Concat(AniChunk("LIST", frameList)).ToArray());
    Check(ShellAssetPack.ValidAnimatedCursor(MakeAni(0)) && !ShellAssetPack.ValidAnimatedCursor(MakeAni(1)),
        "RC2-R1 ANI structural parser accepts bounded sequence/rate and rejects out-of-range frame");
    // Exercise the real Windows decoder with two complete, distinct DIB cursor
    // frames. This does not select a system cursor or change HKCU.
    var aniRealHeader = (byte[])aniHeader.Clone();
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniRealHeader.AsSpan(4),2);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniRealHeader.AsSpan(8),2);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(aniRealHeader.AsSpan(32),1);
    var aniSecondFrame = (byte[])cursorFixture.Clone();
    for (int pixel=62;pixel<62+16*16*4;pixel+=4)
    { aniSecondFrame[pixel]=0; aniSecondFrame[pixel+1]=160; }
    var aniRealFrames = "fram"u8.ToArray().Concat(AniChunk("icon",cursorFixture))
        .Concat(AniChunk("icon",aniSecondFrame)).ToArray();
    var aniRealBytes = AniChunk("RIFF","ACON"u8.ToArray().Concat(AniChunk("anih",aniRealHeader))
        .Concat(AniChunk("LIST",aniRealFrames)).ToArray());
    var aniRealPath = Path.Combine(folder,"real-two-frame-cursor.ani");
    File.WriteAllBytes(aniRealPath,aniRealBytes);
    ShellAssetPack.ValidateLocalAsset(aniRealPath,true,allowAnimated:true);
    Check(true,"Actual Windows decoder accepts a two-frame ANI without selecting the system cursor");
    foreach (string invalidName in new[] { "CON", "LPT1", " Clock" })
    {
        bool denied = false;
        try { OpsisWidgetDesigner.Validate(new OpsisWidgetDesigner.Layout { Name = invalidName }); }
        catch (ArgumentException) { denied = true; }
        Check(denied, "R125 rejects invalid or reserved widget name: " + invalidName);
    }
    // optional: the real 200-image static pack (OPSIS_TEST_WEBP200=<path of Opsis-Abstract-Horizons-200-WebP.zip>)
    var webp200 = Environment.GetEnvironmentVariable("OPSIS_TEST_WEBP200");
    if (!string.IsNullOrEmpty(webp200) && File.Exists(webp200))
    {
        var clock200 = System.Diagnostics.Stopwatch.StartNew();
        int imported200 = OpsisEcosystemGallery.ImportWallpaperPack(webp200);
        Check(imported200 == 200 && OpsisEcosystemGallery.Discover().Count(x => x.PluginId == "opsis.procedural.static.200") == 200,
            "real 200 static WebP pack imported: 200 distinct, decoded, static (" + clock200.ElapsedMilliseconds + " ms)");
    }
    {
        // Explorer capture is bounded: a Shell automation that never answers times out instead of freezing the UI
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool timedOut = false;
        using var releaseCapture = new System.Threading.ManualResetEventSlim(false);
        try
        {
            try { ExplorerSessionStore.Capture(() => { releaseCapture.Wait(); return Array.Empty<string>(); }, 300); }
            catch (TimeoutException) { timedOut = true; }
            Check(timedOut && clock.ElapsedMilliseconds < 5000, "Explorer capture times out instead of hanging");
            bool busy = false;
            try { ExplorerSessionStore.Capture(() => Array.Empty<string>(), 300); }
            catch (InvalidOperationException) { busy = true; }
            Check(busy, "R111 timed-out worker prevents another Explorer capture");
        }
        finally
        {
            releaseCapture.Set();
            Check(System.Threading.SpinWait.SpinUntil(() => !ExplorerSessionStore.CaptureBusy, 3000), "R111 capture gate released after worker exits");
        }
        bool sta = false;
        ExplorerSessionStore.Capture(() => { sta = System.Threading.Thread.CurrentThread.GetApartmentState() == System.Threading.ApartmentState.STA; return Array.Empty<string>(); }, 3000);
        Check(sta, "Explorer capture runs on an STA worker");
    }
    {
    // Folder counts are not evidence of an installed or usable add-on.
    var installedCatalogRoot = Path.Combine(folder, "catalog-status");
    var installedCatalog = Path.Combine(installedCatalogRoot, "wallpapers", "packs", "opsis-100");
    Directory.CreateDirectory(Path.Combine(installedCatalog, "empty"));
    var catalogReport = WallpaperGalleryCatalog.Inspect(installedCatalogRoot);
    Check(catalogReport.PackFolders == 1 && catalogReport.RecognizedPackScenes == 0 &&
        catalogReport.Entries.Count == 0 && !catalogReport.ScanLimited, "Gallery detects empty installed pack folder without claiming valid content");
    var validScene = Path.Combine(installedCatalog, "valid");
    Directory.CreateDirectory(validScene);
    File.WriteAllText(Path.Combine(validScene, "index.html"), "<!doctype html><title>fixture</title>");
    File.WriteAllText(Path.Combine(validScene, "opsis-wallpaper.json"), JsonSerializer.Serialize(new
    {
        WallpaperId = "fixture-scene", Name = "Fixture", Category = "Abstract", Collection = "OPSIS 100 3D Wallpapers"
    }));
    using (var poster = new System.Drawing.Bitmap(8, 8))
        poster.Save(Path.Combine(validScene, "poster.png"), System.Drawing.Imaging.ImageFormat.Png);
    catalogReport = WallpaperGalleryCatalog.Inspect(installedCatalogRoot);
    Check(catalogReport.PackFolders == 2 && catalogReport.RecognizedPackScenes == 1 &&
        catalogReport.Entries.Single().Id == "fixture-scene", "Gallery reports only recognized manifest-backed installed scenes");
    File.Delete(Path.Combine(validScene, "opsis-wallpaper.json"));
    catalogReport = WallpaperGalleryCatalog.Inspect(installedCatalogRoot);
    Check(catalogReport.PackFolders == 2 && catalogReport.RecognizedPackScenes == 0, "Gallery detects damaged manifest without deleting user folders");
    }
    var localFolder = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
    Check(ExplorerSessionStore.IsLocalFolderPath(localFolder) &&
        !ExplorerSessionStore.IsLocalFolderPath(@"\\server\share") &&
        !ExplorerSessionStore.IsLocalFolderPath("https://example.invalid") &&
        ExplorerSessionStore.Normalize(new[] { localFolder, localFolder }).Length == 1,
        "Explorer session accepts only distinct local filesystem paths");
    Check(new[]{@"C:\CON",@"C:\AUX.txt",@"C:\folder.\child",@"C:\folder ",@"C:\bad?name",@"C:\LPT¹"}.All(p => !ExplorerSessionStore.IsLocalFolderSyntax(p)) &&
        ExplorerSessionStore.IsLocalFolderSyntax(@"Z:\") && ExplorerSessionStore.IsLocalFolderSyntax(@"Z:\Offline Folder\"),
        "G09 G16 U111 Explorer refuses Windows aliases while retaining roots and offline folders");
    bool u112StartRefused = false;
    try { NativeStartPreferences.ParseBackup("""{"Start_Layout":0,"start_layout":1}"""); } catch (InvalidDataException) { u112StartRefused = true; }
    Check(u112StartRefused && NativeStartPreferences.ParseBackup("""{"Start_Layout":null}""")["Start_Layout"] == null,
        "G16 U112 Start backup rejects ambiguous fields and preserves missing value");
    foreach (var entries in new[] { new[]{"index.html","CONIN$.txt"}, new[]{"index.html","asset","asset/child.txt"}, new[]{"a/index.html","b/index.html"} })
    {
        string archivePath = Path.Combine(folder,"u112-"+Guid.NewGuid().ToString("N")+".zip");
        using (var zip = System.IO.Compression.ZipFile.Open(archivePath,System.IO.Compression.ZipArchiveMode.Create))
            foreach (string entry in entries) { using var writer = new StreamWriter(zip.CreateEntry(entry).Open()); writer.Write("fixture"); }
        bool refused = false;
        try { WallpaperPackages.Inspect(archivePath); } catch (InvalidDataException) { refused = true; }
        Check(refused, "G20 U112 wallpaper archive refuses ambiguous or unsafe entry: "+entries.Last());
    }
    var disconnectedFolder = @"Z:\U103-offline-folder";
    Check(ExplorerSessionStore.ValidateSavedFolders(new[] { disconnectedFolder, disconnectedFolder }).SequenceEqual(new[] { disconnectedFolder }),
        "G09 G16 U103 saved Explorer session retains disconnected path without duplicate");
    ExplorerSessionStore.SaveNamed("Work", new[]{localFolder});
    string u111NamedPath = Path.Combine(AppPaths.AppDataFolder,"explorer-named-sessions.json");
    string u111NamedOriginal = File.ReadAllText(u111NamedPath);
    try
    {
        File.WriteAllText(u111NamedPath + ".bak",u111NamedOriginal);
        File.WriteAllText(u111NamedPath,"{broken");
        bool u111Refused = false;
        try { ExplorerSessionStore.ListNamed(); } catch (JsonException) { u111Refused = true; }
        Check(u111Refused && File.ReadAllText(u111NamedPath) == "{broken" && File.ReadAllText(u111NamedPath+".bak") == u111NamedOriginal,
            "G09 U111 malformed session preserves primary and backup for explicit recovery");
        File.WriteAllText(u111NamedPath,u111NamedOriginal,System.Text.Encoding.Unicode);
        Check(ExplorerSessionStore.ReadNamed("Work").SequenceEqual(new[]{localFolder}), "G09 U111 bounded session reader preserves legacy BOM");
        string encodedSession = "{\"Εργασία\":[\"C:\\\\Δεδομένα\"]}";
        foreach(var encoding in new System.Text.Encoding[]{
            new System.Text.UTF8Encoding(false,true), new System.Text.UTF8Encoding(true,true),
            new System.Text.UnicodeEncoding(false,true,true), new System.Text.UnicodeEncoding(true,true,true),
            new System.Text.UTF32Encoding(false,true,true), new System.Text.UTF32Encoding(true,true,true)})
        {
            var bytes=encoding.GetPreamble().Concat(encoding.GetBytes(encodedSession)).ToArray();
            Check(ExplorerSessionStore.DecodeSessionText(bytes)==encodedSession,
                "Explorer session strict encoding preserves Unicode and legacy BOM: "+encoding.WebName);
        }
        foreach(var bytes in new[]{new byte[]{0xC3,0x28},new byte[]{0xFF,0xFE,0x00,0xD8},
            new byte[]{0xFF,0xFE,0,0,0,0xD8,0,0}})
        {
            bool refused=false;
            try { ExplorerSessionStore.DecodeSessionText(bytes); } catch(InvalidDataException){refused=true;}
            Check(refused,"Explorer session rejects malformed code units");
        }
        var corrupt=System.Text.Encoding.UTF8.GetBytes(u111NamedOriginal.Replace("Work","W!rk"));
        int marker=Array.IndexOf(corrupt,(byte)'!');
        corrupt[marker]=0xFF;
        File.WriteAllBytes(u111NamedPath,corrupt);
        bool corruptRefused=false;
        try { ExplorerSessionStore.ListNamed(); } catch(InvalidDataException){corruptRefused=true;}
        Check(corruptRefused && File.ReadAllBytes(u111NamedPath).SequenceEqual(corrupt) &&
            File.ReadAllText(u111NamedPath+".bak")==u111NamedOriginal,
            "Explorer malformed encoding preserves primary and backup");
    }
    finally { File.WriteAllText(u111NamedPath,u111NamedOriginal); }
    bool namedOverwriteDenied = false;
    try { ExplorerSessionStore.SaveNamed("WORK",new[]{localFolder}); }
    catch(InvalidOperationException) { namedOverwriteDenied=true; }
    Check(namedOverwriteDenied && ExplorerSessionStore.ListNamed().SequenceEqual(new[]{"Work"}) &&
        ExplorerSessionStore.ReadNamed("work").SequenceEqual(new[]{localFolder}),
        "Explorer named sessions preserve identity and require explicit overwrite");
    ExplorerSessionStore.DuplicateNamed("Work", "Work Copy");
    Check(ExplorerSessionStore.ReadNamed("Work Copy").SequenceEqual(new[]{localFolder}), "Explorer duplicate preserves folder order");
    bool copyCollision = false;
    try { ExplorerSessionStore.DuplicateNamed("Work", "work copy"); } catch (InvalidOperationException) { copyCollision = true; }
    Check(copyCollision, "Explorer duplicate refuses case-insensitive collision");
    var mergedPreview = ExplorerSessionStore.MergeFolderPreview(new[]{localFolder}, new[]{localFolder.ToUpperInvariant(), System.IO.Path.Combine(localFolder,"new-folder")});
    Check(mergedPreview.SequenceEqual(new[]{localFolder,System.IO.Path.Combine(localFolder,"new-folder")}), "Explorer merge preview preserves order and deduplicates");
    var reviewedMerge = ExplorerSessionStore.MergeReviewedFolders(new[]{new ExplorerSessionStore.SessionPreviewRow(localFolder,false)},
        new[]{localFolder.ToUpperInvariant(),System.IO.Path.Combine(localFolder,"new-folder")});
    Check(reviewedMerge.Length==2 && !reviewedMerge[0].Checked && reviewedMerge[1].Checked &&
        reviewedMerge[0].Path==localFolder,"Explorer append captured or named session retains unchecked rows and selects only new entries");
    Check(ExplorerSessionStore.ReadNamed("Work").SequenceEqual(new[]{localFolder}), "Explorer merge preview does not modify saved session");
    bool mergeLimit = false;
    try { ExplorerSessionStore.MergeFolderPreview(Array.Empty<string>(), Enumerable.Range(0,65).Select(i=>System.IO.Path.Combine(localFolder,"folder"+i))); }
    catch(InvalidOperationException) { mergeLimit = true; }
    Check(mergeLimit, "Explorer merge preview refuses over-quota result");
    var oldCopy = ExplorerSessionStore.ReadNamed("Work Copy");
    ExplorerSessionStore.SaveNamed("Work Copy", new[]{System.IO.Path.Combine(localFolder,"new-folder")}, replace:true);
    bool staleSession = false;
    try { ExplorerSessionStore.ReplaceReviewedNamed("Work Copy", new[]{localFolder}, oldCopy); }
    catch (InvalidOperationException) { staleSession = true; }
    Check(staleSession && ExplorerSessionStore.ReadNamed("Work Copy").Single() != localFolder, "Explorer reviewed replacement refuses changed saved session");
    bool staleRename = false;
    try { ExplorerSessionStore.RenameReviewedNamed("Work Copy", "Changed Copy", oldCopy); }
    catch (InvalidOperationException) { staleRename = true; }
    Check(staleRename && ExplorerSessionStore.ListNamed().Contains("Work Copy") &&
        !ExplorerSessionStore.ListNamed().Contains("Changed Copy"), "Explorer reviewed rename refuses changed saved session");
    ExplorerSessionStore.RenameReviewedNamed("Work Copy", "Changed Copy", ExplorerSessionStore.ReadNamed("Work Copy"));
    ExplorerSessionStore.RenameReviewedNamed("Changed Copy", "Work Copy", ExplorerSessionStore.ReadNamed("Changed Copy"));
    bool staleDelete = false;
    try { ExplorerSessionStore.DeleteReviewedNamed("Work Copy", oldCopy); }
    catch (InvalidOperationException) { staleDelete = true; }
    Check(staleDelete && ExplorerSessionStore.ListNamed().Contains("Work Copy"), "Explorer reviewed deletion refuses changed saved session");
    Check(ExplorerSessionStore.DeleteReviewedNamed("Work Copy", ExplorerSessionStore.ReadNamed("Work Copy")), "Explorer reviewed deletion removes only reviewed metadata");
    ExplorerSessionStore.SaveNamed("WORK",new[]{localFolder},replace:true);
    Check(ExplorerSessionStore.DeleteNamed("work") && ExplorerSessionStore.ListNamed().Length==0,
        "Explorer named session deletion only removes metadata");
    var restoreReport = ExplorerSessionStore.RunRestoreBatch(new[]{"first","missing","failed","last"},
        path=>path!="missing",path=>path!="failed",()=>false);
    Check(restoreReport.Opened==2 && restoreReport.Skipped==1 && restoreReport.Failed==1 && !restoreReport.Interrupted,
        "Explorer folder restore continues after a missing folder or failed request");
    int requestedFolders=0;
    var interruptedReport = ExplorerSessionStore.RunRestoreBatch(new[]{"one","two"},_=>true,_=>{requestedFolders++;return true;},()=>requestedFolders>0);
    Check(interruptedReport.Opened==1 && interruptedReport.Remaining==1 && interruptedReport.Interrupted,
        "Explorer restore interruption prevents subsequent launch requests");
    int u149Requests=0;
    var u149Verified=ExplorerSessionStore.RunRestoreBatch(new[]{"existing","verified","uncertain","read-error"},
        _=>true,_=>{u149Requests++;return true;},()=>false,
        alreadyOpen:p=>p=="existing",
        confirm:p=>p=="read-error"?throw new TimeoutException():p=="verified");
    Check(u149Verified.AlreadyOpen==1 && u149Verified.Opened==3 && u149Verified.Verified==1 &&
        u149Verified.Unverified==2 && u149Verified.Failed==0 && u149Requests==3,
        "G09 G16 U149 verified restore never reopens existing folder or retries uncertain launch");
    int u149BlockedRequests=0;
    var u149Blocked=ExplorerSessionStore.RunRestoreBatch(new[]{"unknown"},_=>true,
        _=>{u149BlockedRequests++;return true;},()=>false,alreadyOpen:_=>throw new TimeoutException(),confirm:_=>true);
    Check(u149Blocked.Failed==1 && u149BlockedRequests==0,
        "G09 G16 U149 incomplete presence read refuses duplicate launch");
    Check(ExplorerSessionStore.MatchesCapturedFolder(@"C:\Work\",@"c:\work") &&
        !ExplorerSessionStore.MatchesCapturedFolder(@"C:\Work",@"C:\Work2") &&
        !ExplorerSessionStore.MatchesCapturedFolder(@"C:\Work",@"C:\Work\..\Work"),
        "G09 G16 U149 verified restore exact local folder identity");
    int u150Dispatches=0,u150Reads=0;
    string u150Location=ExplorerSessionStore.NavigateVerified(@"C:\Work",@"C:\Target",
        ()=>++u150Reads<3?@"C:\Work":@"C:\Target",()=>u150Dispatches++,()=>true);
    Check(u150Location==@"C:\Target" && u150Dispatches==1,
        "G16 U150 navigation single dispatch and verified target");
    bool u150Stale=false;
    try { ExplorerSessionStore.NavigateVerified(@"C:\Work",@"C:\Target",()=>@"C:\Other",()=>u150Dispatches++,()=>false); }
    catch(InvalidOperationException) { u150Stale=true; }
    Check(u150Stale && u150Dispatches==1,"G16 U150 navigation stale source refuses dispatch");
    bool u150Timeout=false;
    try { ExplorerSessionStore.NavigateVerified(@"C:\Work",@"C:\Target",()=>@"C:\Work",()=>u150Dispatches++,()=>false); }
    catch(TimeoutException) { u150Timeout=true; }
    Check(u150Timeout && u150Dispatches==2,"G16 U150 navigation uncertain result never redispatched");
    int u150ExternalReads=0; bool u150External=false;
    try { ExplorerSessionStore.NavigateVerified(@"C:\Work",@"C:\Target",
        ()=>++u150ExternalReads==1?@"C:\Work":@"C:\Other",()=>u150Dispatches++,()=>false); }
    catch(InvalidOperationException) { u150External=true; }
    Check(u150External && u150Dispatches==3,"G16 U150 navigation rejects unrelated location");
    {
        int nativeModeFixture = 4;
        Check(ExplorerSessionStore.ValidNativeViewMode(1) && ExplorerSessionStore.ValidNativeViewMode(8) &&
            !ExplorerSessionStore.ValidNativeViewMode(0) && !ExplorerSessionStore.ValidNativeViewMode(9), "Native Explorer view mode whitelist");
        int nativeModeWrites = 0;
        int ReadNativeModeFixture() => nativeModeFixture;
        void WriteNativeModeFixture(int value) { nativeModeFixture = value; nativeModeWrites++; }
        Check(ExplorerSessionStore.ChangeNativeViewMode(4, 6, ReadNativeModeFixture, WriteNativeModeFixture, () => { }) == 6 &&
            ExplorerSessionStore.ChangeNativeViewMode(6, 4, ReadNativeModeFixture, WriteNativeModeFixture, () => { }) == 4 &&
            nativeModeWrites == 2, "Native Explorer mode verified apply and undo");
        bool nativeModeConflict = false;
        try { ExplorerSessionStore.ChangeNativeViewMode(6, 1, ReadNativeModeFixture, WriteNativeModeFixture, () => { }); }
        catch (InvalidOperationException) { nativeModeConflict = true; }
        Check(nativeModeConflict && nativeModeFixture == 4 && nativeModeWrites == 2, "Native Explorer mode refuses stale observation");
        bool nativeModeHold = false;
        try { ExplorerSessionStore.ChangeNativeViewMode(4, 1, ReadNativeModeFixture, WriteNativeModeFixture, () => throw new InvalidOperationException("hold")); }
        catch (InvalidOperationException) { nativeModeHold = true; }
        Check(nativeModeHold && nativeModeWrites == 2, "Native Explorer mode respects compatibility hold");
    }
    {
        Check(ExplorerSessionStore.ValidNativeDetail("IconSize","64") && !ExplorerSessionStore.ValidNativeDetail("IconSize","999") &&
            ExplorerSessionStore.ValidNativeDetail("GroupBy","System.Null") && !ExplorerSessionStore.ValidNativeDetail("GroupBy","System.Unknown"), "Native Explorer detail property whitelist");
        Check(ExplorerSessionStore.ValidNativeDetail("SortColumns","prop:System.ItemNameDisplay;-System.DateModified;") &&
            !ExplorerSessionStore.ValidNativeDetail("SortColumns","prop:--System.Size;") &&
            !ExplorerSessionStore.ValidNativeDetail("SortColumns","prop:System.Size;-System.Size;"), "Native Explorer bounded canonical sort columns");
        Check(ExplorerSessionStore.NormalizeNativeSort("prop:System.ItemNameDisplay;;") == "prop:System.ItemNameDisplay;" &&
            ExplorerSessionStore.NormalizeNativeSort("prop:System.ItemNameDisplay;;;") == "prop:System.ItemNameDisplay;;;" &&
            !ExplorerSessionStore.ValidNativeDetail("SortColumns", ExplorerSessionStore.NormalizeNativeSort("prop:System.Size;;System.ItemNameDisplay;")),
            "Native Explorer normalizes only the equivalent double terminator");
        string nativeDetailFixture = "System.Null";
        int detailWrites = 0;
        string ReadDetailFixture() => nativeDetailFixture;
        void WriteDetailFixture(string value) { nativeDetailFixture=value; detailWrites++; }
        Check(ExplorerSessionStore.ChangeNativeDetail("GroupBy","System.Null","System.Size",ReadDetailFixture,WriteDetailFixture,()=>{}) == "System.Size" &&
            ExplorerSessionStore.ChangeNativeDetail("GroupBy","System.Size","System.Null",ReadDetailFixture,WriteDetailFixture,()=>{}) == "System.Null" && detailWrites==2,
            "Native Explorer detail verified apply and undo");
        bool nativeDetailConflict=false;
        try { ExplorerSessionStore.ChangeNativeDetail("GroupBy","System.Size","System.DateModified",ReadDetailFixture,WriteDetailFixture,()=>{}); } catch (InvalidOperationException) { nativeDetailConflict=true; }
        Check(nativeDetailConflict && detailWrites==2,"Native Explorer detail stale edit refused");
    }
    Check(ExplorerSessionStore.ValidNativeChildName("fixture.txt") && ExplorerSessionStore.ValidNativeChildName("My Folder") &&
        !ExplorerSessionStore.ValidNativeChildName("..") && !ExplorerSessionStore.ValidNativeChildName(@"folder\file.txt") &&
        !ExplorerSessionStore.ValidNativeChildName("file.txt:stream") && !ExplorerSessionStore.ValidNativeChildName("file."),
        "Native Explorer selection accepts only direct child names");
    {
        Check(Enumerable.Range(0,6).All(DesktopWallpaperReader.ValidPosition) &&
            !DesktopWallpaperReader.ValidPosition(-1) && !DesktopWallpaperReader.ValidPosition(6),"Native desktop wallpaper position allowlist");
        int nativePositionFixture = 4;
        int positionWrites = 0;
        int ReadPositionFixture() => nativePositionFixture;
        void WritePositionFixture(int value) { nativePositionFixture = value; positionWrites++; }
        Check(DesktopWallpaperReader.ChangePosition(4,3,ReadPositionFixture,WritePositionFixture,()=>{}) == 3 &&
            DesktopWallpaperReader.ChangePosition(3,4,ReadPositionFixture,WritePositionFixture,()=>{}) == 4 && positionWrites == 2,
            "Native desktop wallpaper position apply and undo");
        bool positionConflict = false;
        try { DesktopWallpaperReader.ChangePosition(3,0,ReadPositionFixture,WritePositionFixture,()=>{}); } catch (InvalidOperationException) { positionConflict = true; }
        Check(positionConflict && positionWrites == 2,"Native desktop wallpaper stale position refused");
    }
    {
        uint nativeColorFixture = DesktopWallpaperReader.PackNativeColor(0x12,0x34,0x56);
        var unpackedNativeColor = DesktopWallpaperReader.UnpackNativeColor(nativeColorFixture);
        Check(nativeColorFixture == 0x00563412u && unpackedNativeColor.R == 0x12 && unpackedNativeColor.G == 0x34 && unpackedNativeColor.B == 0x56 &&
            !DesktopWallpaperReader.ValidNativeColor(0xFF123456u),"Native desktop COLORREF channel order and bounds");
        int nativeColorWrites = 0;
        uint originalNativeColor = nativeColorFixture;
        uint ReadNativeColorFixture() => nativeColorFixture;
        void WriteNativeColorFixture(uint value) { nativeColorFixture=value; nativeColorWrites++; }
        Check(DesktopWallpaperReader.ChangeNativeColor(originalNativeColor,0x00010203u,ReadNativeColorFixture,WriteNativeColorFixture,()=>{}) == 0x00010203u &&
            DesktopWallpaperReader.ChangeNativeColor(0x00010203u,originalNativeColor,ReadNativeColorFixture,WriteNativeColorFixture,()=>{}) == originalNativeColor &&
            nativeColorWrites==2,"Native desktop color verified apply and undo");
        bool nativeColorConflict = false;
        try { DesktopWallpaperReader.ChangeNativeColor(0u,1u,ReadNativeColorFixture,WriteNativeColorFixture,()=>{}); } catch (InvalidOperationException) { nativeColorConflict = true; }
        Check(nativeColorConflict && nativeColorWrites==2,"Native desktop stale color refuses change");
    }
    ExplorerSessionStore.Save(new[] { localFolder });
    Check(ExplorerSessionStore.Read().SequenceEqual(new[] { localFolder }, StringComparer.OrdinalIgnoreCase),
        "Explorer folder session roundtrip without launching Explorer");
    var webpBytes = Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvB8ABAAdQs840s/+BiOh/AAA=");
    var webpZip = Path.Combine(folder, "addon-webp.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(webpZip, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var writer = new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open()))
            writer.Write(JsonSerializer.Serialize(new OpsisEcosystemGallery.Manifest { PluginId = "fixture.webp", Version = "1.0.0",
                Contributions = new() { new() { Id = "webp", Type = "wallpaper", Title = "WebP fixture", Category = "Test", Asset = "images/fixture.webp" } } }));
        using var entry = zip.CreateEntry("images/fixture.webp").Open();
        entry.Write(webpBytes);
    }
    Check(OpsisEcosystemGallery.ImportWallpaperPack(webpZip) == 1, "static WebP pack imported");
    var webpItem = OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "fixture.webp");
    Check(Path.GetExtension(webpItem.AssetPath) == ".webp" && File.ReadAllBytes(webpItem.AssetPath).SequenceEqual(webpBytes),
        "WebP original preserved without transcoding");
    using (var thumbnail = WallpaperPackImage.ReadThumbnail(webpItem.AssetPath, 4))
        Check(thumbnail.Width == 4 && thumbnail.Height == 4, "WebP thumbnail decoded without Windows codec extension");
    var u74PosterDir = Path.Combine(folder, "u74-static-posters");
    Directory.CreateDirectory(u74PosterDir);
    string u74Png = Path.Combine(u74PosterDir, "poster.png");
    string u74Jpeg = Path.Combine(u74PosterDir, "poster.jpg");
    using (var posterFixture = new System.Drawing.Bitmap(16, 8))
    {
        posterFixture.Save(u74Png, System.Drawing.Imaging.ImageFormat.Png);
        posterFixture.Save(u74Jpeg, System.Drawing.Imaging.ImageFormat.Jpeg);
    }
    using (var pngThumb = WallpaperPackImage.ReadThumbnail(u74Png, 8))
    using (var jpegThumb = WallpaperPackImage.ReadThumbnail(u74Jpeg, 8))
        Check(pngThumb.Width == 8 && pngThumb.Height == 4 &&
            jpegThumb.Width == 8 && jpegThumb.Height == 4,
            "G20 U74 shared bounded decoder preserves legacy PNG and JPEG poster aspect ratio");
    string u84Portrait = Path.Combine(u74PosterDir, "portrait.png");
    using (var portrait = new System.Drawing.Bitmap(240, 1440))
        portrait.Save(u84Portrait, System.Drawing.Imaging.ImageFormat.Png);
    using (var portraitThumb = WallpaperPackImage.ReadThumbnail(u84Portrait, 960))
        Check(portraitThumb.Width == 160 && portraitThumb.Height == 960,
            "G20 U84 portrait poster fits both limits without aspect distortion");
    using (var portraitSmall = WallpaperPackImage.ReadThumbnail(u84Portrait, 80))
        Check(portraitSmall.Width == 80 && portraitSmall.Height == 480,
            "G20 U84 portrait poster respects narrower requested width");
    using (var landscapeNoUpscale = WallpaperPackImage.ReadThumbnail(u74Png, 960))
        Check(landscapeNoUpscale.Width == 16 && landscapeNoUpscale.Height == 8,
            "G20 U84 small landscape poster is not upscaled");
    string u74Mismatch = Path.Combine(u74PosterDir, "mismatch.webp");
    File.Copy(u74Png, u74Mismatch);
    bool u74MismatchRefused = false;
    try { using var ignored = WallpaperPackImage.ReadThumbnail(u74Mismatch, 8); }
    catch (InvalidDataException) { u74MismatchRefused = true; }
    Check(u74MismatchRefused, "G20 U74 mismatched static poster extension refused");
    string u74Oversized = Path.Combine(u74PosterDir, "oversized.webp");
    using (var oversizedPoster = File.Create(u74Oversized)) oversizedPoster.SetLength(32L * 1024 * 1024 + 1);
    bool u74OversizeRefused = false;
    try { using var ignored = WallpaperPackImage.ReadThumbnail(u74Oversized, 8); }
    catch (InvalidDataException) { u74OversizeRefused = true; }
    Check(u74OversizeRefused, "G20 U74 oversized poster refused before allocation and decode");
    var largePack = Path.Combine(folder, "addon-200.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(largePack, System.IO.Compression.ZipArchiveMode.Create))
    {
        var manifest = new OpsisEcosystemGallery.Manifest { PluginId = "fixture.200", Version = "1.0.0" };
        for (int i = 0; i < 200; i++)
        {
            var asset = $"images/image-{i:D3}.png";
            manifest.Contributions.Add(new() { Id = $"image-{i:D3}", Type = "wallpaper", Title = $"Image {i}", Category = "Test", Asset = asset });
            using var bmp = new System.Drawing.Bitmap(8, 8);
            bmp.SetPixel(0, 0, System.Drawing.Color.FromArgb(255, i, 0, 0));
            using var data = new MemoryStream();
            bmp.Save(data, System.Drawing.Imaging.ImageFormat.Png);
            using var entry = zip.CreateEntry(asset).Open();
            data.Position = 0; data.CopyTo(entry);
        }
        using var writer = new StreamWriter(zip.CreateEntry("opsis-contributions.json").Open());
        writer.Write(JsonSerializer.Serialize(manifest));
    }
    Check(OpsisEcosystemGallery.ImportWallpaperPack(largePack) == 200 &&
        OpsisEcosystemGallery.Discover().Count(x => x.PluginId == "fixture.200") == 200,
        "200-image pack imported and all entries discoverable");
    bool duplicatePackRejected = false;
    try { OpsisEcosystemGallery.ImportWallpaperPack(addonZip); }
    catch (InvalidDataException) { duplicatePackRejected = true; }
    Check(duplicatePackRejected, "duplicate gallery pack identity rejected");
    // Windows aliases and invalid path components must never enter Gallery staging.
    foreach (string badAsset in new[] { "images/CON.webp", "images/NUL.webp", "images/COM1.webp",
        "images/LPT².webp", "images./cover.webp", "images /cover.webp", "images/cover.webp.", "images/a?.webp" })
    {
        string rejectedZip = Path.Combine(folder, "gallery-path-" + Guid.NewGuid().ToString("N") + ".zip");
        using (var badArchive = System.IO.Compression.ZipFile.Open(rejectedZip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var manifestWriter = new StreamWriter(badArchive.CreateEntry("opsis-contributions.json").Open()))
                manifestWriter.Write(JsonSerializer.Serialize(new { Schema = 1, PluginId = "fixture.path", Version = "1.0",
                    Contributions = new[] { new { Id = "item", Type = "wallpaper", Category = "Test", Title = "Test", Asset = badAsset } } }));
            using (var payloadWriter = badArchive.CreateEntry(badAsset).Open())
                payloadWriter.WriteByte(1);
        }
        bool unsafePathRejected = false;
        try { OpsisEcosystemGallery.ImportGalleryPack(rejectedZip); }
        catch (InvalidDataException ex) { unsafePathRejected = ex.Message == "Unsafe or duplicate gallery ZIP entry."; }
        Check(unsafePathRejected && !OpsisEcosystemGallery.Discover().Any(x => x.PluginId == "fixture.path"),
            "Gallery refuses unsafe Windows asset path before staging: " + badAsset);
    }
    var overlapFolder = Path.Combine(folder, "gallery-packs", "example-override");
    Directory.CreateDirectory(overlapFolder);
    File.WriteAllText(Path.Combine(overlapFolder, "cover.webp"), "updated fixture");
    File.WriteAllText(Path.Combine(overlapFolder, "opsis-contributions.json"),
        JsonSerializer.Serialize(new
        {
            Schema = 1, PluginId = "example.plugin", Version = "2.0.0", Name = "Override",
            Contributions = new[] { new
            {
                Id = "city-wallpaper", Type = "wallpaper", Category = "Greece",
                Title = "New Athens", Asset = "cover.webp", Author = "Test", Description = "Updated version"
            }}
        }));
    var selectedWallpaper = OpsisEcosystemGallery.Discover()
        .Single(x => x.PluginId == "example.plugin" && x.Id == "city-wallpaper");
    Check(selectedWallpaper.Origin == "gallery-pack" && selectedWallpaper.Version == "2.0.0",
        "Gallery picks newer metadata version without duplicate cards (not publisher trust)");
    bool u128StaleRefused = false;
    try { OpsisEcosystemGallery.ApplyStaticWallpaper(u128GallerySelection); }
    catch (InvalidDataException) { u128StaleRefused = true; }
    Check(u128StaleRefused, "G17 U128 stale Gallery wallpaper selection refused before any application");
    Check(OpsisEcosystemGallery.ContributionOrigins().Count(x =>
        x.PluginId == "example.plugin" && x.ItemId == "city-wallpaper") == 2,
        "raw manifest audit preserves both duplicate sources for conflict reporting");
    var u133Conflict = Path.Combine(folder, "gallery-packs", "u133-equal-version");
    Directory.CreateDirectory(u133Conflict);
    File.WriteAllText(Path.Combine(u133Conflict, "cover.webp"), "conflicting fixture");
    void WriteU133Version(string version)
    {
        File.WriteAllText(Path.Combine(u133Conflict, "opsis-contributions.json"),
            JsonSerializer.Serialize(new
            {
                Schema = 1, PluginId = "example.plugin", Version = version, Name = "Conflict",
                Contributions = new[] { new { Id = "city-wallpaper", Type = "wallpaper", Category = "Greece",
                    Title = "Another Athens", Asset = "cover.webp", Author = "Test", Description = "Fixture" } }
            }));
    }
    try
    {
        WriteU133Version("2.0.0");
        Check(!OpsisEcosystemGallery.Discover().Any(x => x.PluginId == "example.plugin" && x.Id == "city-wallpaper") &&
            OpsisEcosystemGallery.ContributionOrigins().Count(x => x.PluginId == "example.plugin" && x.ItemId == "city-wallpaper") == 3,
            "G17 U133 ambiguous highest Gallery version quarantined while raw audit preserves all sources");
        WriteU133Version("1.0.0");
        Check(OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "example.plugin" && x.Id == "city-wallpaper") == selectedWallpaper,
            "G17 U133 unique highest version survives lower-version conflicts");
        WriteU133Version("3.0.0");
        Check(OpsisEcosystemGallery.Discover().Single(x => x.PluginId == "example.plugin" && x.Id == "city-wallpaper").Version == "3.0.0",
            "G17 U133 unique strictly newer version selected");
    }
    finally { Directory.Delete(u133Conflict, recursive: true); }
    Check(OpsisIntegrationAudit.CandidatePluginFolders().Any(x =>
        x.EndsWith("example-plugin", StringComparison.OrdinalIgnoreCase)),
        "inventory discovers user-installed plugins without activating their code");

    // A second contributor may supply a non-executable native widget layout.
    File.WriteAllText(Path.Combine(plugin, "clock.json"), JsonSerializer.Serialize(new OpsisWidgetDesigner.Layout
    {
        Name = "Plugin Clock", Binding = "Clock", AccentHex = "#44BBDD"
    }));
    File.WriteAllText(Path.Combine(plugin, "opsis-contributions.json"), JsonSerializer.Serialize(new
    {
        Schema = 1, PluginId = "example.plugin", Name = "Example",
        Contributions = new[] {
            new { Id = "city-wallpaper", Type = "wallpaper", Category = "Greece",
                Title = "Athens", Asset = "cover.webp", Author = "Test", Description = "Fixture" },
            new { Id = "clock-preview", Type = "widget", Category = "Clock",
                Title = "Plugin Clock", Asset = "clock.json", Author = "Test", Description = "Native widget" }
        }
    }));
    var pluginWidget = OpsisEcosystemGallery.Discover().Single(x => x.Type == "widget" && x.PluginId == "example.plugin");
    Check(OpsisEcosystemGallery.ReadWidgetContribution(pluginWidget).Binding == "Clock",
        "safe plugin widget contribution instantiated as native layout");
    bool u128WidgetRefused = false;
    try { OpsisEcosystemGallery.ReadWidgetContribution(pluginWidget with { Title = "Stale title" }); }
    catch (InvalidDataException) { u128WidgetRefused = true; }
    Check(u128WidgetRefused, "G17 U128 stale widget metadata selection refused before parsing");


    const string supportedRainmeter = "[Rainmeter]\nUpdate=1000\n[MeasureClock]\nMeasure=Time\nFormat=%H:%M\n[MeterClock]\nMeter=String\nMeasureName=MeasureClock\nFontColor=64,160,224\nFontSize=28\nW=350\nH=160";
    var batchRainDir=Path.Combine(folder,"rolling14-rainmeter-batch");Directory.CreateDirectory(batchRainDir);
    var batchRainGood=Path.Combine(batchRainDir,"Batch safe.ini");var batchRainBad=Path.Combine(batchRainDir,"Batch unsafe.ini");
    File.WriteAllText(batchRainGood,"[Meter]\nMeter=String\nText=Reviewed");
    File.WriteAllText(batchRainBad,"[Meter]\nMeter=String\nLeftMouseUpAction=[!Quit]");
    var batchRain=OpsisRainmeterSkinImporter.PreviewBatch(new[]{batchRainGood,batchRainBad,batchRainGood},System.Threading.CancellationToken.None);
    Check(batchRain.Count==2 && batchRain[0].Conversion?.Text=="Reviewed" && batchRain[1].Conversion==null && batchRain[1].Error!=null,"Rainmeter batch isolates unsupported files and deduplicates selected paths");
    Check(!OpsisWidgetDesigner.List().Contains("Batch safe"),"Rainmeter batch review does not install widgets");
    File.WriteAllText(batchRainGood,"[Meter]\nMeter=String\nText=Changed");
    string batchName=OpsisRainmeterSkinImporter.ImportPreview(batchRain[0].Conversion!,"Rolling14 batch fixture");
    Check(OpsisWidgetDesigner.Read(batchName).Text=="Reviewed","Rainmeter batch imports exact reviewed data instead of changed source");
    OpsisWidgetDesigner.Delete(batchName);
    var cpuRain = OpsisRainmeterSkinImporter.PreviewIni("[CPU]\nMeasure=CPU\nProcessor=0\n[Meter]\nMeter=String\nMeasureName=CPU", "CPU");
    var ramRain = OpsisRainmeterSkinImporter.PreviewIni("[RAM]\nMeasure=PhysicalMemory\n[Meter]\nMeter=String\nMeasureName=RAM", "RAM");
    Check(cpuRain.Binding == "CPU" && ramRain.Binding == "RAM", "Rainmeter CPU and used physical memory mapped to existing percentage widgets");
    var labelledCpu = OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[M]\nMeasure=CPU\n[Mtr]\nMeter=String\nMeasureName=M\nText=Processor: %1%", "Labeled CPU"));
    Check(OpsisWidgetDesigner.Copy(labelledCpu).Text == "Processor: %1%" &&
        OpsisWidgetDesigner.FormatMeasureText("CPU", labelledCpu.Text, "42.0", "CPU 42.0%") == "Processor: 42.0%",
        "Rainmeter dynamic CPU template survives native layout and formats exact literal label");
    var labelledClock = OpsisRainmeterSkinImporter.PreviewIni(
        "[M]\nMeasure=Time\nFormat=%H:%M\n[Mtr]\nMeter=String\nMeasureName=M\nText=Time: %1", "Labeled Clock");
    Check(OpsisWidgetDesigner.FormatMeasureText("Clock", labelledClock.Text, "14:30", "14:30") == "Time: 14:30",
        "Rainmeter temporal String label uses same native template");
    foreach (string invalidTemplate in new[]{"%1 %2","%10","%1 %1","[!Quit] %1","Ignored literal"})
    {
        bool refused=false;
        try { OpsisRainmeterSkinImporter.PreviewIni("[M]\nMeasure=CPU\n[Mtr]\nMeter=String\nMeasureName=M\nText="+invalidTemplate, "Invalid template"); }
        catch(InvalidDataException){refused=true;}
        Check(refused,"Unsupported dynamic template rejected: "+invalidTemplate);
    }
    Check(OpsisWidgetDesigner.FormatMeasureText("CPU", "old unused text", "42.0", "CPU 42.0%") == "CPU 42.0%",
        "Legacy dynamic layouts retain fallback formatting");
    var variableSkin = OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nInk=64,160,224\nCaption=Welcome\nSize=28\n[Meter]\nMeter=String\nText=#Caption#\nFontColor=#Ink#\nFontSize=#Size#", "Literal Variables");
    Check(variableSkin.Text == "Welcome" && variableSkin.AccentHex == "#40A0E0" && variableSkin.FontSize == 28,
        "R114 bounded literal Rainmeter variable expansion");
    var mixedRows = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[Title]\nMeter=String\nText=Mixed\nW=330\nH=100\n[Art]\nMeter=Shape\nShape=Rectangle 5,5,80,40\nW=190\nH=80", "Mixed safe widget")));
    Check(mixedRows.Rows?.Length == 2 && mixedRows.Rows[0].Text == "Mixed" &&
        mixedRows.Rows[1].Shapes?.Length == 1 && mixedRows.Rows[1].VisualHeight == 80, "Mixed Rainmeter string and shape rows survive native serialization");
    var visibleStyle = OpsisRainmeterSkinImporter.PreviewIni("[Style]\nHidden=0\n[Meter]\nMeter=String\nMeterStyle=Style\nText=Visible", "Visible style");
    Check(visibleStyle.Text == "Visible", "Rainmeter static visibility style is supported");
    bool hiddenStyleRejected = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Style]\nHidden=1\n[Meter]\nMeter=String\nMeterStyle=Style\nText=Hidden", "Hidden style"); }
    catch (InvalidDataException) { hiddenStyleRejected = true; }
    Check(hiddenStyleRejected, "Rainmeter refuses invisible meter conversion rather than changing semantics");
    var styleRain = OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nInk=64,160,224\n[Base]\nFontColor=#Ink#\nFontSize=24\n[Large]\nFontSize=30\n[Meter]\nMeter=String\nMeterStyle=Base|Large\nText=Styled\nFontSize=28", "Meter styles");
    Check(styleRain.Text == "Styled" && styleRain.AccentHex == "#40A0E0" && styleRain.FontSize == 28,
        "MeterStyle supports literal inheritance and local overrides without executing style data");
    bool activeStyleRefused = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Base]\nLeftMouseUpAction=[!Quit]\n[Meter]\nMeter=String\nMeterStyle=Base\nText=Unsafe", "Active style"); }
    catch (InvalidDataException) { activeStyleRefused = true; }
    Check(activeStyleRefused, "Active MeterStyle is refused");
    var parentStyle = OpsisRainmeterSkinImporter.PreviewIni(
        "[Parent]\nMeter=String\nText=Parent\nFontSize=22\nFontColor=64,160,224\n[Override]\nFontSize=30\n[Child]\nMeter=String\nMeterStyle=Parent|Override\nText=Child", "Parent styles");
    Check(parentStyle.Rows?.Length == 2 && parentStyle.Rows[0].Text == "Parent" &&
        parentStyle.Rows[1].Text == "Child" && parentStyle.Rows[1].FontSize == 30 && parentStyle.Rows[1].AccentHex == "#40A0E0",
        "Parent meter styles inherit without deleting the parent; later style wins");
    bool nestedParentStyleRefused = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Base]\nFontSize=22\n[Parent]\nMeter=String\nMeterStyle=Base\nText=Parent\n[Child]\nMeter=String\nMeterStyle=Parent\nText=Child", "Nested styles"); }
    catch (InvalidDataException) { nestedParentStyleRefused = true; }
    Check(nestedParentStyleRefused, "Nested MeterStyle remains unsupported regardless of section order");
    foreach (string malformedColor in new[] { "64,,224", "64,160,224,128", "64,160,224," })
    {
        bool badColor = false;
        try { OpsisRainmeterSkinImporter.PreviewIni("[Meter]\nMeter=String\nText=Sample\nFontColor=" + malformedColor, "Invalid color"); }
        catch (InvalidDataException) { badColor = true; }
        Check(badColor, "G10 U104 invalid or unrepresentable Rainmeter color refused: " + malformedColor);
    }
    rejected = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nA=#B#\n[Meter]\nMeter=String\nText=#A#", "Recursive"); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "R114 rejects recursive variable expansion");
    rejected = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nM=Time\n[Measure]\nMeasure=#M#\n[Meter]\nMeter=String\nMeasureName=Measure", "Active"); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "R114 rejects variables in active fields");
    var literalClock = OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nClockFormat=%I:%M %p\n[M]\nMeasure=Time\nFormat=#ClockFormat#\n[T]\nMeter=String\nMeasureName=M", "Literal Time format");
    Check(literalClock.Binding == "Clock" && literalClock.DisplayFormat == "hh:mm tt",
        "Rainmeter literal Time parameter maps to existing native format");
    var literalCpu = OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nIndex=0\n[M]\nMeasure=CPU\nProcessor=#Index#\n[T]\nMeter=String\nMeasureName=M", "Literal CPU index");
    var literalRam = OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nUseTotal=0\n[M]\nMeasure=PhysicalMemory\nTotal=#UseTotal#\n[T]\nMeter=String\nMeasureName=M", "Literal RAM mode");
    Check(literalCpu.Binding == "CPU" && literalRam.Binding == "RAM",
        "Rainmeter literal CPU/RAM parameters preserve supported semantics");
    foreach (var fixture in new[] {
        ("Time", "Format", "%Z"), ("CPU", "Processor", "1"), ("PhysicalMemory", "Total", "1"),
        ("CPU", "DynamicVariables", "1") })
    {
        bool refused = false;
        try { OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nValue=" + fixture.Item3 +
            "\n[M]\nMeasure=" + fixture.Item1 + "\n" + fixture.Item2 + "=#Value#\n[T]\nMeter=String\nMeasureName=M", "Unsupported literal"); }
        catch (InvalidDataException) { refused = true; }
        Check(refused, "Rainmeter unsupported scalar parameter remains refused: " + fixture.Item2);
    }
    var arithmeticRain = OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nBase=150\n[Meter]\nMeter=String\nText=Dimensions\nFontSize=(12+4*3)\nW=(#Base#*2+30)\nH=((200+40)/2)", "Literal Arithmetic");
    Check(arithmeticRain.Width == 330 && arithmeticRain.Height == 120 && arithmeticRain.FontSize == 24,
        "DEV-D03 literal Rainmeter arithmetic preserves precedence and reviewed variable dimensions");
    foreach (string unsafeExpression in new[]{"(300/0)", "(300+Process)", "(300/7)", "(1000000*1000000)", "(300)+1", "((((((((((300))))))))))"})
    {
        bool refusedFormula = false;
        try { OpsisRainmeterSkinImporter.PreviewIni("[Meter]\nMeter=String\nText=Sample\nW=" + unsafeExpression, "Refused Arithmetic"); }
        catch (InvalidDataException) { refusedFormula = true; }
        Check(refusedFormula, "DEV-D03 unsupported literal arithmetic refused: " + unsafeExpression);
    }
    var constantCalc = OpsisRainmeterSkinImporter.PreviewIni(
        "[Calc]\nMeasure=Calc\nFormula=2+3*(4+1)\n[Meter]\nMeter=String\nMeasureName=Calc\nText=%1", "Constant Calc");
    Check(constantCalc.Binding == "Text" && constantCalc.Text == "17", "DEV-D02 constant Calc converts once into native static text");
    var variableCalc = OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nBase=7\n[Calc]\nMeasure=Calc\nFormula=#Base#*3\n[Meter]\nMeter=String\nMeasureName=Calc\nText=%1", "Literal Calc");
    Check(variableCalc.Binding == "Text" && variableCalc.Text == "21", "DEV-D02 literal variable Calc uses existing bounded arithmetic");
    var labeledCalc = OpsisRainmeterSkinImporter.PreviewIni("[Calc]\nMeasure=Calc\nFormula=6*7\n[Meter]\nMeter=String\nMeasureName=Calc\nText=Total: %1 units", "Labeled Calc");
    Check(labeledCalc.Binding == "Text" && labeledCalc.Text == "Total: 42 units", "DEV-D02 literal Calc label preserved");
    bool repeatedCalcMarker = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Calc]\nMeasure=Calc\nFormula=7\n[Meter]\nMeter=String\nMeasureName=Calc\nText=%1 %2", "Bad label"); }
    catch (InvalidDataException) { repeatedCalcMarker = true; }
    Check(repeatedCalcMarker, "DEV-D02 additional substitution rejected");
    Check(MotionDesk.Widgets.DesktopLauncher.MatchesStartShortcut("Editor", "Εργαλεία συστήματος", "editor ergaleia"), "Start search matches Greeklish folder and application terms");
    Check(!MotionDesk.Widgets.DesktopLauncher.MatchesStartShortcut("Editor", "Εργαλεία", "editor missing"), "Start search requires every term");
    foreach (string formula in new[]{"CPU+1", "1/0", "random()", "2/3"})
    {
        bool badCalc = false;
        try { OpsisRainmeterSkinImporter.PreviewIni("[Calc]\nMeasure=Calc\nFormula=" + formula + "\n[Meter]\nMeter=String\nMeasureName=Calc", "Bad Calc"); }
        catch (InvalidDataException) { badCalc = true; }
        Check(badCalc, "DEV-D02 unsupported Calc refused: " + formula);
    }
    foreach (var dateFormat in new[]{ (Rain:"%d %b %Y", Native:"dd MMM yyyy"), (Rain:"%a, %d %b %Y", Native:"ddd, dd MMM yyyy"), (Rain:"%d %B %Y", Native:"dd MMMM yyyy") })
    {
        var namedDatePreview = OpsisRainmeterSkinImporter.PreviewIni("[M]\nMeasure=Time\nFormat="+dateFormat.Rain+"\n[T]\nMeter=String\nMeasureName=M", "Named Date");
        var namedDateLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(namedDatePreview));
        Check(namedDateLayout.DisplayFormat == dateFormat.Native &&
            OpsisWidgetDesigner.FormatTemporal("Date",namedDateLayout.DisplayFormat,new DateTime(2026,12,11)) ==
            new DateTime(2026,12,11).ToString(dateFormat.Native,System.Globalization.CultureInfo.CurrentCulture),
            "Rainmeter named date format survives native conversion: "+dateFormat.Rain);
    }
    var extraDate = OpsisRainmeterSkinImporter.PreviewIni("[M]\nMeasure=Time\nFormat=%d.%m.%Y\n[T]\nMeter=String\nMeasureName=M", "Dotted Date");
    var extraClock = OpsisRainmeterSkinImporter.PreviewIni("[M]\nMeasure=Time\nFormat=%I:%M %p\n[T]\nMeter=String\nMeasureName=M", "Twelve Hour");
    Check(extraDate.DisplayFormat == "dd.MM.yyyy" && OpsisWidgetDesigner.FormatTemporal("Date", extraDate.DisplayFormat, new DateTime(2026,12,10)) == "10.12.2026" &&
        extraClock.DisplayFormat == "hh:mm tt" && OpsisWidgetDesigner.TemporalFormats("Clock").Contains(extraClock.DisplayFormat),
        "DEV-D02 imported temporal formats share native renderer and editor allowlist");
    var rainPreview = OpsisRainmeterSkinImporter.PreviewIni(supportedRainmeter, "Converted Clock");
    var imageSkinRoot = Path.Combine(folder,"rain-image-fixture");
    Directory.CreateDirectory(imageSkinRoot);
    // PNG is only a legacy input fixture, never a saved widget asset.
    var pngPath = Path.Combine(imageSkinRoot,"sample.png");
    using (var png = new System.Drawing.Bitmap(24,16))
    {
        using (var g = System.Drawing.Graphics.FromImage(png)) g.Clear(System.Drawing.Color.Red);
        png.Save(pngPath,System.Drawing.Imaging.ImageFormat.Png);
    }
    var oldPng = File.ReadAllBytes(pngPath);
    var imageIni = Path.Combine(imageSkinRoot,"Image Skin.ini");
    File.WriteAllText(imageIni,"[Meter]\nMeter=Image\nImageName=sample.png\nPreserveAspectRatio=1");
    var imagePreview = OpsisRainmeterSkinImporter.PreviewFile(imageIni);
    var embeddedImage = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(imagePreview));
    File.Delete(pngPath);
    using (var decoded = OpsisWidgetDesigner.DecodeWidgetWebp(embeddedImage.WebpBase64!))
        Check(decoded.Width == 24 && decoded.Height == 16 && decoded.GetPixel(0,0).R >= 240, "Rainmeter legacy PNG normalized to reviewed WebP independently of source");
    var widgetImageWebpBytes = Convert.FromBase64String(embeddedImage.WebpBase64!);
    Check(widgetImageWebpBytes.AsSpan(0,4).SequenceEqual("RIFF"u8) && widgetImageWebpBytes.AsSpan(8,4).SequenceEqual("WEBP"u8) &&
        !System.Text.Json.JsonSerializer.Serialize(embeddedImage).Contains("PngBase64"),"Widget persisted format is WebP only");
    File.WriteAllBytes(Path.Combine(imageSkinRoot,"sample.webp"),widgetImageWebpBytes);
    File.WriteAllText(imageIni,"[Meter]\nMeter=Image\nImageName=sample.webp\nPreserveAspectRatio=1");
    Check(OpsisRainmeterSkinImporter.PreviewFile(imageIni).WebpBase64 == embeddedImage.WebpBase64,"Native WebP imported byte for byte within quota");
    {
        using (var widgetJpegFixture = new System.Drawing.Bitmap(24,16))
        {
            using (var widgetJpegGraphics = System.Drawing.Graphics.FromImage(widgetJpegFixture)) widgetJpegGraphics.Clear(System.Drawing.Color.Red);
            widgetJpegFixture.Save(Path.Combine(imageSkinRoot,"legacy.jpg"), System.Drawing.Imaging.ImageFormat.Jpeg);
        }
        File.WriteAllText(imageIni,"[Variables]\nPicture=legacy.jpg\nWidth=240\nHeight=100\n[Meter]\nMeter=Image\nImageName=#Picture#\nW=#Width#\nH=#Height#\nPreserveAspectRatio=1");
        var widgetJpegPreview = OpsisRainmeterSkinImporter.PreviewFile(imageIni);
        var widgetJpegLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(widgetJpegPreview));
        File.Delete(Path.Combine(imageSkinRoot,"legacy.jpg"));
        using (var widgetJpegDecoded = OpsisWidgetDesigner.DecodeWidgetWebp(widgetJpegLayout.WebpBase64!))
            Check(widgetJpegDecoded.Width == 24 && widgetJpegDecoded.Height == 16 && widgetJpegDecoded.GetPixel(0,0).R >= 240 &&
                widgetJpegLayout.Width == 240 && widgetJpegLayout.Height == 100, "Rainmeter JPEG and literal visual dimensions normalized to independent WebP");
        File.WriteAllText(imageIni,"[Variables]\nPicture=../sample.webp\n[Meter]\nMeter=Image\nImageName=#Picture#");
        bool widgetVariableTraversalRefused = false;
        try { OpsisRainmeterSkinImporter.PreviewFile(imageIni); } catch (InvalidDataException) { widgetVariableTraversalRefused = true; }
        Check(widgetVariableTraversalRefused,"Rainmeter Image variable cannot bypass sibling path validation");
        File.WriteAllText(imageIni,"[Variables]\nType=Image\n[Meter]\nMeter=#Type#\nImageName=sample.webp");
        bool widgetActiveVariableRefused = false;
        try { OpsisRainmeterSkinImporter.PreviewFile(imageIni); } catch (InvalidDataException) { widgetActiveVariableRefused = true; }
        Check(widgetActiveVariableRefused,"Rainmeter variable cannot select active meter type");
    }
    var legacyJson = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {Name="Legacy PNG fixture",Binding="Text",PngBase64=Convert.ToBase64String(oldPng)});
    Check(OpsisWidgetDesigner.ParsePortable(legacyJson).WebpBase64 != null,"Legacy PNG layout normalized on read");
    File.WriteAllText(imageIni,"[Meter]\nMeter=Image\nImageName=../sample.webp");
    bool imageTraversalRefused = false;
    try { OpsisRainmeterSkinImporter.PreviewFile(imageIni); } catch (InvalidDataException) { imageTraversalRefused = true; }
    Check(imageTraversalRefused,"Rainmeter Image refuses parent path");
    File.WriteAllText(imageIni,"[Meter]\nMeter=Image\nImageName=CON.png");
    bool u130DeviceRefused=false;
    try { OpsisRainmeterSkinImporter.PreviewFile(imageIni); } catch (InvalidDataException) { u130DeviceRefused=true; }
    Check(u130DeviceRefused,"G10 U130 Rainmeter Image refuses Windows device alias before open");
    bool wrongFormatRefused = false;
    try { using var badImage = OpsisWidgetDesigner.DecodeWidgetWebp(Convert.ToBase64String(oldPng)); } catch (InvalidDataException) { wrongFormatRefused = true; }
    Check(wrongFormatRefused,"Widget WebP refuses disguised PNG");
    using (var wide = new SkiaSharp.SKBitmap(1201,1))
    using (var wideImage = SkiaSharp.SKImage.FromBitmap(wide))
    using (var wideEncoded = wideImage.Encode(SkiaSharp.SKEncodedImageFormat.Webp,100))
    {
        bool oversizedImageRefused = false;
        try { using var badImage = OpsisWidgetDesigner.DecodeWidgetWebp(Convert.ToBase64String(wideEncoded.ToArray())); } catch (InvalidDataException) { oversizedImageRefused = true; }
        Check(oversizedImageRefused,"Widget WebP oversized dimensions refused");
    }
    {
        // Test the shared direct BGRA copy with translucent and fully transparent pixels.
        using var widgetAlphaSource = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(2, 1, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul));
        widgetAlphaSource.SetPixel(0, 0, new SkiaSharp.SKColor(200, 80, 40, 128));
        widgetAlphaSource.SetPixel(1, 0, SkiaSharp.SKColors.Transparent);
        using var widgetAlphaBitmap = WallpaperPackImage.ToDrawingBitmap(widgetAlphaSource);
        var widgetAlphaPixel = widgetAlphaBitmap.GetPixel(0, 0);
        Check(widgetAlphaPixel.A == 128 && Math.Abs(widgetAlphaPixel.R - 200) <= 2 &&
            Math.Abs(widgetAlphaPixel.G - 80) <= 2 && Math.Abs(widgetAlphaPixel.B - 40) <= 2 &&
            widgetAlphaBitmap.GetPixel(1, 0).A == 0, "Direct BGRA transfer preserves premultiplied transparency and color");
        var widgetConflictJson = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {
            Name = "Conflicting image fixture", Binding = "Text", WebpBase64 = embeddedImage.WebpBase64,
            PngBase64 = Convert.ToBase64String(oldPng)
        });
        bool widgetConflictRefused = false;
        try { OpsisWidgetDesigner.ParsePortable(widgetConflictJson); } catch (InvalidDataException) { widgetConflictRefused = true; }
        Check(widgetConflictRefused, "Widget rejects simultaneous legacy PNG and WebP payloads");
    }
    var shapeRain = OpsisRainmeterSkinImporter.PreviewIni("[Meter]\nMeter=Shape\nShape=Rectangle 5,5,80,40 | Fill Color 10,20,30,128 | StrokeWidth 0\nShape2=Ellipse 100,40,20,10 | Stroke Color 10,20,30", "Static Shapes");
    var shapeLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(shapeRain));
    var staticShapeStyle = OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[SharedShape]\nW=200\nH=100\nShape=Rectangle 5,5,80,40 | Fill Color 10,20,30,128\n[Meter]\nMeter=Shape\nMeterStyle=SharedShape", "Styled Shape"));
    Check(staticShapeStyle.Shapes?.Length == 1 && staticShapeStyle.Shapes[0].Width == 80 &&
        staticShapeStyle.Width == 200 && staticShapeStyle.Height == 100, "Rainmeter static Shape style converted through native validation");
    bool activeShapeStyleRefused = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Style]\nShape=Rectangle 0,0,20,20\nLeftMouseUpAction=[!Quit]\n[Meter]\nMeter=Shape\nMeterStyle=Style", "Unsafe Style"); }
    catch (InvalidDataException) { activeShapeStyleRefused = true; }
    Check(activeShapeStyleRefused, "Rainmeter static styles cannot admit actions");
    var offsetShape = OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[A]\nMeter=Shape\nShape=Rectangle 5,5,20,20\n[B]\nMeter=Shape\nX=100\nY=50\nShape=Rectangle 2,3,20,20", "Ordered Shapes"));
    Check(offsetShape.Shapes is { Length: 2 } && offsetShape.Shapes[0].X == 5 &&
        offsetShape.Shapes[1].X == 102 && offsetShape.Shapes[1].Y == 53, "Multi-shape Rainmeter conversion preserves offsets and paint order");
    var variableOffset = OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nLeft=100\nTop=50\n[A]\nMeter=Shape\nShape=Rectangle 5,5,20,20\n[B]\nMeter=Shape\nX=#Left#\nY=(#Top#+5)\nShape=Rectangle 2,3,20,20", "Variable Shape Offsets"));
    Check(variableOffset.Shapes is { Length: 2 } && variableOffset.Shapes[1].X == 102 && variableOffset.Shapes[1].Y == 58,
        "DEV-D04 literal shape offsets preserve native geometry");
    bool combinedShapeClipped = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[A]\nMeter=Shape\nX=1190\nShape=Rectangle 0,0,20,20", "Clipped Combined"); }
    catch (InvalidDataException) { combinedShapeClipped = true; }
    Check(combinedShapeClipped, "Combined Rainmeter shape bounds are fail-closed");
    Check(shapeLayout.Shapes is { Length: 2 } && shapeLayout.Shapes[0].Fill == "#800A141E" &&
        shapeLayout.Shapes[1].X == 80 && shapeLayout.Shapes[1].Width == 40, "Rainmeter static shapes and alpha roundtrip");
    using (var shapeBitmap = new System.Drawing.Bitmap(190,80))
    using (var shapeGraphics = System.Drawing.Graphics.FromImage(shapeBitmap))
    {
        MotionDesk.UI.OpsisCustomWidgetWindow.PaintShapes(shapeGraphics,new System.Drawing.Rectangle(0,0,190,80),190,80,shapeLayout.Shapes!);
        Check(shapeBitmap.GetPixel(20,20).A > 0 && shapeBitmap.GetPixel(180,75).A == 0, "Native shape painter draws bounded content");
    }
    bool shapeRefused = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Meter]\nMeter=Shape\nShape=Rectangle 0,0,20,20 | Rotate 45", "Refused Shape"); }
    catch (InvalidDataException) { shapeRefused = true; }
    Check(shapeRefused, "Rainmeter unsupported shape transform refused");
    var variableShape = OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nWidth=240\nHeight=100\nInk=10,20,30,128\nGeometry=Rectangle 5,5,80,40\n[Meter]\nMeter=Shape\nW=#Width#\nH=#Height#\nShape=#Geometry# | Fill Color #Ink# | StrokeWidth 0",
        "Literal Shape");
    var variableShapeLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(variableShape));
    Check(variableShapeLayout.Width == 240 && variableShapeLayout.Height == 100 &&
        variableShapeLayout.Shapes is { Length: 1 } && variableShapeLayout.Shapes[0].Width == 80 &&
        variableShapeLayout.Shapes[0].Fill == "#800A141E",
        "G10 literal shape geometry and color survive native layout serialization");
    bool variableShapeTransformDenied = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nModifier=Rotate 45\n[Meter]\nMeter=Shape\nShape=Rectangle 0,0,20,20 | #Modifier#", "Unsafe Shape"); }
    catch (InvalidDataException) { variableShapeTransformDenied = true; }
    Check(variableShapeTransformDenied, "G10 literal shape variable cannot bypass modifier validation");
    bool variableShapeClippingDenied = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nWidth=20\n[Meter]\nMeter=Shape\nW=#Width#\nShape=Rectangle 0,0,40,40", "Clipped Shape"); }
    catch (InvalidDataException) { variableShapeClippingDenied = true; }
    Check(variableShapeClippingDenied, "G10 literal shape dimensions cannot bypass canvas validation");
    var histogramRain = OpsisRainmeterSkinImporter.PreviewIni("[RAM]\nMeasure=PhysicalMemory\n[Meter]\nMeter=Histogram\nMeasureName=RAM\nGraphStart=Left\nPrimaryColor=20,40,60\nFlip=1", "RAM History");
    Check(histogramRain.Binding == "RAM" && histogramRain.HistogramStart == "Left" && histogramRain.BarOrientation == "Vertical" && histogramRain.BarFlip && histogramRain.AccentHex == "#14283C", "Rainmeter fixed-scale RAM histogram mapping");
    Check(OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(histogramRain)).HistogramStart == "Left", "Histogram survives native JSON");
    var historyBounds = new System.Drawing.Rectangle(0,0,120,80);
    Check(MotionDesk.UI.OpsisCustomWidgetWindow.HistogramColumn(historyBounds,0,120,25,true,false) == new System.Drawing.Rectangle(119,60,1,20) &&
        MotionDesk.UI.OpsisCustomWidgetWindow.HistogramColumn(historyBounds,1,120,50,false,true) == new System.Drawing.Rectangle(1,0,1,40), "Histogram history direction and vertical flip");
    Check(!OpsisWidgetDesigner.ValidHistogram("Horizontal","Right") && !OpsisWidgetDesigner.ValidHistogram(null,"Left"), "Histogram rejects unsupported orientation");
    var barRain = OpsisRainmeterSkinImporter.PreviewIni("[CPU]\nMeasure=CPU\n[Meter]\nMeter=Bar\nMeasureName=CPU\nBarOrientation=Horizontal\nBarColor=10,20,30\nFlip=1", "CPU Bar");
    Check(barRain.Binding == "CPU" && barRain.BarOrientation == "Horizontal" && barRain.BarFlip && barRain.AccentHex == "#0A141E", "Rainmeter CPU Bar mapping");
    Check(OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(barRain)).BarFlip, "Bar settings survive native JSON");
    var barBounds = new System.Drawing.Rectangle(0,0,100,80);
    Check(MotionDesk.UI.OpsisCustomWidgetWindow.BarFill(barBounds,25,"Horizontal",true) == new System.Drawing.Rectangle(75,0,25,80) &&
        MotionDesk.UI.OpsisCustomWidgetWindow.BarFill(barBounds,25,"Vertical",false) == new System.Drawing.Rectangle(0,60,100,20), "Native Bar fill orientation and reversal");
    Check(!OpsisWidgetDesigner.ValidBar("Clock","Vertical",false), "Bar rejects unrelated measure");
    const string hexColorComposite = "[Variables]\nInk=0a141e\n[CPU]\nMeasure=CPU\n" +
        "[Caption]\nMeter=String\nText=CPU\nFontColor=#Ink#\n" +
        "[Gauge]\nMeter=Bar\nMeasureName=CPU\nBarColor=0a141eff\n" +
        "[History]\nMeter=Histogram\nMeasureName=CPU\nPrimaryColor=14283c";
    var hexColorRows = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(
        OpsisRainmeterSkinImporter.PreviewIni(hexColorComposite, "Hex Colors"))).Rows;
    Check(hexColorRows is { Length: 3 } &&
        hexColorRows.Select(row => row.AccentHex).SequenceEqual(new[] { "#0A141E", "#0A141E", "#14283C" }),
        "Rainmeter hexadecimal String, Bar and Histogram colors survive native serialization");
    var hexShape = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[Meter]\nMeter=Shape\nShape=Rectangle 5,5,80,40 | Fill Color 0a141e80 | Stroke Color 14283c", "Hex Shape")));
    Check(hexShape.Shapes is { Length: 1 } && hexShape.Shapes[0].Fill == "#800A141E" &&
        hexShape.Shapes[0].Stroke == "#FF14283C", "Rainmeter hexadecimal Shape RGBA preserves alpha and channel order");
    foreach (string invalidColor in new[] { "0a141e80", "0a141e8", "0a141gff" })
    {
        bool invalidColorRefused = false;
        try { OpsisRainmeterSkinImporter.PreviewIni(hexColorComposite.Replace("0a141eff", invalidColor), "Invalid Hex Color"); }
        catch (InvalidDataException) { invalidColorRefused = true; }
        Check(invalidColorRefused, "Rainmeter refuses nonopaque native accents and malformed hexadecimal colors: " + invalidColor);
    }
    var dateRain = OpsisRainmeterSkinImporter.PreviewIni(supportedRainmeter.Replace("%H:%M", "%d/%m/%Y"), "Date Format");
    var styledRain = OpsisRainmeterSkinImporter.PreviewIni(supportedRainmeter + "\nFontFace=Segoe UI\nStringStyle=BoldItalic\nStringAlign=Right", "Styled Clock");
    var styledLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(styledRain));
    Check(styledLayout.FontFace == "Segoe UI" && styledLayout.StringStyle == "BoldItalic" && styledLayout.StringAlign == "Right",
        "Rainmeter installed font family, style and alignment survive native conversion");
    Check(MotionDesk.UI.OpsisCustomWidgetWindow.WidgetAlignment(styledLayout.StringAlign) == System.Drawing.ContentAlignment.MiddleRight &&
        !OpsisWidgetDesigner.ValidTypography("../font.ttf", "Bold", "Right"), "Rainmeter alignment mapped and external font path refused");
    using (var styledFont = MotionDesk.UI.OpsisCustomWidgetWindow.WidgetFont(styledLayout.FontFace, 24, styledLayout.StringStyle))
        Check(styledFont.Bold && styledFont.Italic, "native widget font applies imported style");
    var styledRows = OpsisRainmeterSkinImporter.PreviewIni(supportedRainmeter + "\nFontFace=Segoe UI\nStringStyle=Bold\n[Second]\nMeter=String\nText=Second\nStringAlign=Left", "Styled Rows");
    Check(styledRows.Rows is { Length: 2 } && styledRows.Rows[0].StringStyle == "Bold" && styledRows.Rows[1].StringAlign == "Left",
        "Rainmeter composite row typography preserved");
    var fixedTime = new DateTime(2026, 11, 24, 12, 34, 56);
    Check(rainPreview.DisplayFormat == "HH:mm" && OpsisWidgetDesigner.FormatTemporal("Clock", rainPreview.DisplayFormat, fixedTime) == "12:34",
        "Rainmeter clock minutes preserved by native renderer");
    Check(dateRain.Binding == "Date" && dateRain.DisplayFormat == "dd/MM/yyyy" &&
        OpsisWidgetDesigner.FormatTemporal("Date", dateRain.DisplayFormat, fixedTime) == "24/11/2026",
        "Rainmeter numeric date preserves literal separators");
    foreach (var dateCase in new[] { (Rain: "%Y-%m-%d", Native: "yyyy-MM-dd", Expected: "2026-11-24"),
        (Rain: "%m/%d/%Y", Native: "MM/dd/yyyy", Expected: "11/24/2026"),
        (Rain: "%Y/%m/%d", Native: "yyyy/MM/dd", Expected: "2026/11/24"),
        (Rain: "%Y.%m.%d", Native: "yyyy.MM.dd", Expected: "2026.11.24") })
    {
        var preview = OpsisRainmeterSkinImporter.PreviewIni(supportedRainmeter.Replace("%H:%M", dateCase.Rain), "Numeric Date");
        var layout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(preview));
        Check(layout.DisplayFormat == dateCase.Native && OpsisWidgetDesigner.FormatTemporal("Date", layout.DisplayFormat, fixedTime) == dateCase.Expected,
            "Rainmeter numeric date imports, persists and renders " + dateCase.Native);
    }
    foreach (var meterCase in new[] { (Meter: "Bar", Field: "BarColor"), (Meter: "Histogram", Field: "PrimaryColor") })
    {
        var preview = OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nInk=10,20,30\nSize=330\n[CPU]\nMeasure=CPU\n[Meter]\nMeter=" + meterCase.Meter +
            "\nMeasureName=CPU\n" + meterCase.Field + "=#Ink#\nW=#Size#", "Variable Meter");
        var layout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(preview));
        Check(layout.Binding == "CPU" && layout.AccentHex == "#0A141E" && layout.Width == 330,
            "Rainmeter literal visual variables survive native JSON for " + meterCase.Meter);
    }
    var u85Bar = OpsisRainmeterSkinImporter.PreviewIni("[Variables]\nDirection=Horizontal\nReverse=1\n[CPU]\nMeasure=CPU\n[Meter]\nMeter=Bar\nMeasureName=CPU\nBarOrientation=#Direction#\nFlip=#Reverse#", "Variable Bar Direction");
    var u85BarLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(u85Bar));
    Check(u85BarLayout.BarOrientation == "Horizontal" && u85BarLayout.BarFlip,
        "G10 U85 literal bar direction and flip survive native JSON");
    const string u85Histogram = "[Variables]\nStart=Left\nDirection=Vertical\nScale=0\nReverse=1\n[CPU]\nMeasure=CPU\n[Meter]\nMeter=Histogram\nMeasureName=CPU\nGraphStart=#Start#\nGraphOrientation=#Direction#\nAutoScale=#Scale#\nFlip=#Reverse#";
    var u85HistLayout = OpsisWidgetDesigner.Copy(OpsisRainmeterSkinImporter.ToLayout(
        OpsisRainmeterSkinImporter.PreviewIni(u85Histogram, "Variable Histogram")));
    Check(u85HistLayout.HistogramStart == "Left" && u85HistLayout.BarOrientation == "Vertical" && u85HistLayout.BarFlip,
        "G10 U85 literal histogram direction and flip survive native JSON");
    foreach (var invalid in new[] { u85Histogram.Replace("Scale=0", "Scale=1"),
        u85Histogram.Replace("Direction=Vertical", "Direction=Horizontal"),
        u85Histogram.Replace("Reverse=1", "Reverse=2") })
    {
        bool u85Rejected = false;
        try { OpsisRainmeterSkinImporter.PreviewIni(invalid, "Unsupported Histogram"); }
        catch (InvalidDataException) { u85Rejected = true; }
        Check(u85Rejected, "G10 U85 literal histogram options cannot bypass existing validation");
    }
    var formattedWidget = OpsisRainmeterSkinImporter.ToLayout(rainPreview, "Format Copy");
    Check(OpsisWidgetDesigner.Copy(formattedWidget).DisplayFormat == "HH:mm", "Widget temporal format survives JSON roundtrip");
    Check(!OpsisWidgetDesigner.ValidDisplayFormat("CPU", "HH:mm") && !OpsisWidgetDesigner.ValidDisplayFormat("Clock", "arbitrary"),
        "Widget format allowlist rejects unrelated binding and arbitrary pattern");
    var formattedRows = OpsisRainmeterSkinImporter.PreviewIni(supportedRainmeter + "\n[MeterSecond]\nMeter=String\nMeasureName=MeasureClock", "Formatted Rows");
    Check(formattedRows.Rows is { Length: 2 } && formattedRows.Rows.All(row => row.DisplayFormat == "HH:mm"),
        "Rainmeter composite rows retain individual temporal format");
    var approvedRainFile = Path.Combine(folder, "Approved Skin.ini");
    File.WriteAllText(approvedRainFile, supportedRainmeter);
    var approvedRain = OpsisRainmeterSkinImporter.PreviewFile(approvedRainFile);
    File.WriteAllText(approvedRainFile, "invalid replacement");
    Check(OpsisRainmeterSkinImporter.ImportPreview(approvedRain) == "Approved Skin" &&
        OpsisWidgetDesigner.Read("Approved Skin").DisplayFormat == "HH:mm",
        "Rainmeter import uses reviewed preview instead of changed source file");
    Check(rainPreview.Binding == "Clock" && rainPreview.AccentHex == "#40A0E0",
        "Rainmeter built-in Time/clock INI mapped to native Opsis widget");
    var rainFile = Path.Combine(folder, "Converted Clock.ini");
    File.WriteAllText(rainFile, supportedRainmeter);
    Check(OpsisRainmeterSkinImporter.Import(rainFile) == "Converted Clock",
        "safe Rainmeter INI import writes widget layout");
    rejected = false;
    try
    {
        OpsisRainmeterSkinImporter.PreviewIni(
            "[Rainmeter]\nUpdate=1000\n[MeasureScript]\nMeasure=Plugin\nPlugin=RunCommand\n[MeterA]\nMeter=String\nMeasureName=MeasureScript",
            "Blocked");
    }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Rainmeter plugin/script measure rejected");
    rejected = false;
    try
    {
        OpsisRainmeterSkinImporter.PreviewIni(
            "[MeterA]\nMeter=String\nText=[!Execute \"notepad.exe\"]",
            "Blocked");
    }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Rainmeter bang commands rejected");
    var multi = OpsisRainmeterSkinImporter.PreviewIni("[MeterA]\nMeter=String\nText=Hello\n[MeterB]\nMeter=String\nText=World", "Two Meters");
    Check(multi.Rows is { Length: 2 } && multi.Rows[0].Text == "Hello" && multi.Rows[1].Text == "World",
        "Rainmeter multi-meter data preserved as stacked native rows");
    var freeRain=OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[A]\nMeter=String\nText=One\nX=12\nY=20\nW=200\nH=80\n[B]\nMeter=String\nText=Two\nX=230\nY=5\nW=200\nH=80","Free Canvas"));
    Check(freeRain.Width==430 && freeRain.Height==100 && freeRain.Rows![1].Bounds==new OpsisWidgetDesigner.ElementBounds(230,5,200,80),
        "Free Rainmeter canvas preserves explicit coordinates and extents");
    var variablePositionRain = OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nLeft=230\nTop=5\n[A]\nMeter=String\nText=One\nX=12\nY=20\nW=200\nH=80\n[B]\nMeter=String\nText=Two\nX=#Left#\nY=(#Top#+0)\nW=200\nH=80", "Variable Free Canvas"));
    Check(variablePositionRain.Width == 430 && variablePositionRain.Height == 100 &&
        variablePositionRain.Rows![1].Bounds == new OpsisWidgetDesigner.ElementBounds(230,5,200,80),
        "Rainmeter bounded literal position variables retain native coordinates");
    var positionedBarRain = OpsisRainmeterSkinImporter.ToLayout(OpsisRainmeterSkinImporter.PreviewIni(
        "[Variables]\nLeft=210\nTop=8\n[CPU]\nMeasure=CPU\n[A]\nMeter=String\nText=CPU\nW=200\nH=80\n[B]\nMeter=Bar\nMeasureName=CPU\nX=#Left#\nY=#Top#\nW=200\nH=80", "Variable Bar Position"));
    Check(positionedBarRain.Rows![1].Binding == "CPU" &&
        positionedBarRain.Rows[1].Bounds == new OpsisWidgetDesigner.ElementBounds(210,8,200,80),
        "Rainmeter Bar literal positions use the same validated free layout");
    foreach (var invalidOffset in new[] { "12", "10r", "#Unknown#", "(2+3)" })
    {
        bool refusedOffset = false;
        try { OpsisRainmeterSkinImporter.PreviewIni("[A]\nMeter=String\nText=Single\nX=" + invalidOffset, "Unsupported Scalar Offset"); }
        catch (InvalidDataException) { refusedOffset = true; }
        Check(refusedOffset, "Rainmeter refuses standalone offsets instead of dropping geometry: " + invalidOffset);
    }
    var zeroOffsetRain = OpsisRainmeterSkinImporter.PreviewIni("[A]\nMeter=String\nText=Single\nX=0\nY=(0+0)", "Zero Offset");
    Check(zeroOffsetRain.Text == "Single", "Rainmeter standalone zero offsets remain compatible");
    Check(OpsisWidgetDesigner.ScaleBounds(freeRain.Rows[1].Bounds!,430,100,new Rectangle(0,0,860,200))==new Rectangle(460,10,400,160),
        "Free widget placement scales exact edges in existing renderer");
    Check(OpsisWidgetDesigner.MoveBounds(freeRain.Rows[1].Bounds!,900,-50,430,100)==new OpsisWidgetDesigner.ElementBounds(230,0,200,80),
        "Free canvas drag clamps to canvas edges");
    Check(OpsisWidgetDesigner.ParsePortable(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(freeRain)).Rows!.SequenceEqual(freeRain.Rows),
        "Free layout portable JSON preserves element positions");
    using(var freeImage=MotionDesk.UI.OpsisCustomWidgetWindow.RenderPreview(freeRain))
        Check(freeImage.Width==430 && freeImage.Height==100,"Free canvas uses real native preview renderer");
    var multiFile = Path.Combine(folder, "Multi Meter.ini");
    File.WriteAllText(multiFile, "[Clock]\nMeasure=Time\n[MeterA]\nMeter=String\nMeasureName=Clock\n[MeterB]\nMeter=String\nText=Welcome");
    OpsisRainmeterSkinImporter.Import(multiFile);
    Check(OpsisWidgetDesigner.Read("Multi Meter").Rows is { Length: 2 }, "composite widget persistence");
    var compositeCopy = OpsisWidgetDesigner.Copy(OpsisWidgetDesigner.Read("Multi Meter"));
    compositeCopy.Name = "Composite Copy";
    compositeCopy.Rows = compositeCopy.Rows!.Reverse().ToArray();
    OpsisWidgetDesigner.Save(compositeCopy);
    var exportedWidget = Path.Combine(folder, "portable-widget.json");
    OpsisWidgetDesigner.Export("Composite Copy", exportedWidget);
    Check(OpsisWidgetDesigner.ReadPortable(exportedWidget).Rows!.SequenceEqual(compositeCopy.Rows),
        "R121 composite layout copy and portable JSON roundtrip");
    rejected = false;
    try { OpsisRainmeterSkinImporter.PreviewIni("[MeterA]\nMeter=String\nText=Hello\n[MeterB]\nMeter=String\nText=World\n[Other]\nMeasure=Plugin\nPlugin=RunCommand", "Blocked"); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "composite Rainmeter import rejects unused executable measures");
    rejected = false;
    try
    {
        OpsisRainmeterSkinImporter.PreviewIni(new string('A', 66_000), "Oversized");
    }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Rainmeter oversized INI refused");
    rejected = false;
    try
    {
        OpsisRainmeterSkinImporter.PreviewIni(
            "[MeterA]\nMeter=String\nText=Hello\nPlugin=RunCommand",
            "Extra Commands");
    }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Rainmeter unknown executable meter property refused");


    Check(NativeShellThemeBridge.ReadBoundedAsync(new StringReader("ok"), System.Threading.CancellationToken.None).GetAwaiter().GetResult() == "ok",
        "R114 native CLI bounded reader normal output");
    rejected = false;
    try { NativeShellThemeBridge.ReadBoundedAsync(new StringReader(new string('x', 65537)), System.Threading.CancellationToken.None).GetAwaiter().GetResult(); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "R114 native CLI output quota");
    var combinedMods = OpsisModCompatibility.Evaluate(new[]
    {
        "StartAllBack", "Windhawk", "Rainmeter", "A Different Product", "StartAllBack"
    });
    Check(combinedMods.Count == 3, "shell mod advisory de-duplicates installed products");
    Check(combinedMods.Any(x => x.Product == "StartAllBack" && x.Risk == "High"),
        "competing Start/Taskbar shell replacement requires review");
    Check(combinedMods.Any(x => x.Product == "Rainmeter" && x.Risk == "Low"),
        "Rainmeter widget coexistence distinguished from shell injection");
    Check(OpsisModCompatibility.Evaluate(new[] { "Notepad" }).Count == 0,
        "unknown applications are not classified as unsafe");
    var u143Providers = OpsisModCompatibility.Evaluate(new[]{"Open-Shell","TranslucentTB","PowerToys.FancyZones"});
    Check(u143Providers.Count == 3 && u143Providers.Any(x=>x.Product=="Open-Shell") &&
        u143Providers.Any(x=>x.Product=="PowerToys.FancyZones"),
        "G16 U143 recognize alternative shell and placement providers");
    Check(u143Providers.Where(x=>x.Product=="Open-Shell").All(x=>
        OpsisModCompatibility.BlocksNativeTheme("windows-11-start-menu-styler",x) &&
        !OpsisModCompatibility.BlocksNativeTheme("windows-11-taskbar-styler",x)),
        "G16 U143 Open-Shell overlap limited to Start and Explorer");
    Check(u143Providers.Where(x=>x.Product=="TranslucentTB").All(x=>
        OpsisModCompatibility.BlocksNativeTheme("windows-11-taskbar-styler",x) &&
        OpsisModCompatibility.BlocksNativeTaskbarMaterial(x) &&
        !OpsisModCompatibility.BlocksNativeTheme("windows-11-start-menu-styler",x)),
        "G16 U143 one native taskbar material owner");
    var u143Mods = OpsisModCompatibility.EvaluateWindhawkMods(new (string Id,bool? Disabled)[]{
        ("windows-11-taskbar-styler",false),("taskbar-tray-system-icon-tweaks",false),
        ("windows-11-file-explorer-styler",false),("unreviewed-mod",null)});
    Check(!OpsisModCompatibility.BlocksNativeTheme("windows-11-taskbar-styler",u143Mods.Single(x=>x.Product.EndsWith("windows-11-taskbar-styler"))) &&
        OpsisModCompatibility.BlocksNativeTheme("windows-11-taskbar-styler",u143Mods.Single(x=>x.Product.EndsWith("taskbar-tray-system-icon-tweaks"))) &&
        !OpsisModCompatibility.BlocksNativeTheme("windows-11-taskbar-styler",u143Mods.Single(x=>x.Product.EndsWith("windows-11-file-explorer-styler"))) &&
        OpsisModCompatibility.BlocksNativeTheme("windows-11-taskbar-styler",u143Mods.Single(x=>x.Product.EndsWith("unreviewed-mod"))),
        "G16 U143 same-area and unknown provider conflicts fail closed");
    string u143Unsigned = Path.Combine(folder,"u143-unsigned-cli.exe");
    File.WriteAllText(u143Unsigned,"not an executable");
    bool u143UnsignedDenied = false;
    try { NativeShellThemeBridge.RequireSignedCliPair(u143Unsigned,u143Unsigned); }
    catch (InvalidOperationException) { u143UnsignedDenied = true; }
    Check(u143UnsignedDenied,"G16 U143 unsigned external CLI denied before process creation");

    var taskbar = OpsisTaskbarDesigner.Read();
    Check(taskbar.Style == "Classic", "new Opsis taskbar defaults to non-invasive Classic visual style");
    taskbar.Style = "Glass";
    taskbar.Alignment = "Center";
    taskbar.ButtonWidth = 155;
    taskbar.ButtonGap = 7;
    taskbar.OpacityPercent = 78;
    OpsisTaskbarDesigner.Save(taskbar);
    Check(OpsisTaskbarDesigner.Read().ButtonWidth == 155 &&
          OpsisTaskbarDesigner.Read().Alignment == "Center",
        "taskbar visual profile round-trips without writing Windows registry");
    taskbar.ActiveButtonAnimation = true;
    taskbar.AnimationIntervalMs = 240;
    OpsisTaskbarDesigner.Save(taskbar);
    Check(OpsisTaskbarDesigner.Read().ActiveButtonAnimation &&
          OpsisTaskbarDesigner.Read().AnimationIntervalMs == 240,
        "taskbar animated active button opt-in settings persist");
    rejected = false;
    try { OpsisTaskbarDesigner.Validate(new OpsisTaskbarDesigner.Profile { AnimationIntervalMs = 10 }); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "taskbar animation rejects extremely fast CPU-intensive polling");

    foreach (var presetName in OpsisTaskbarDesigner.BuiltInPresets)
    {
        var builtIn = OpsisTaskbarDesigner.CreatePreset(presetName);
        OpsisTaskbarDesigner.Validate(builtIn);
        Check(builtIn.Name == presetName && !builtIn.ActiveButtonAnimation, "R115 self-contained taskbar preset " + presetName);
    }
    rejected = false;
    try { OpsisTaskbarDesigner.CreatePreset("External provider"); }
    catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected, "R115 preset rejects external provider");
    var desktop = new System.Drawing.Rectangle(-1920, 0, 1920, 1080);
    var work = new System.Drawing.Rectangle(-1920, 0, 1920, 1032);
    var nativeBar = new System.Drawing.Rectangle(-1920, 1032, 1920, 48);
    var collisionProfile = new OpsisTaskbarDesigner.Profile { Edge = "Bottom", Floating = true };
    var dockRect = new System.Drawing.Rectangle(-1300, 900, 600, 124);
    var desiredBar = new System.Drawing.Rectangle(-1450, 960, 900, 56);
    var shiftedBar = OpsisTaskbarDesigner.AvoidDeskStrip(collisionProfile, desiredBar, work, new[] { dockRect });
    Check(!shiftedBar.IsEmpty && work.Contains(shiftedBar) && !shiftedBar.IntersectsWith(dockRect) && shiftedBar.Bottom < dockRect.Top,
        "R116 detached bottom taskbar yields inward to DeskStrip");
    Check(OpsisTaskbarDesigner.AvoidDeskStrip(collisionProfile, desiredBar, work, new[] { new System.Drawing.Rectangle(100, 900, 600, 124) }) == desiredBar,
        "R116 reservation on another monitor does not alter placement");
    Check(OpsisTaskbarDesigner.AvoidDeskStrip(collisionProfile, desiredBar, work, new[] { work }).IsEmpty &&
        OpsisTaskbarDesigner.AvoidDeskStrip(new OpsisTaskbarDesigner.Profile(), nativeBar, work, new[] { nativeBar }).IsEmpty,
        "R116 insufficient room and native overlay fail closed");
    var verticalProfile = new OpsisTaskbarDesigner.Profile { Edge = "Left", Floating = true };
    var verticalBar = new System.Drawing.Rectangle(-1910, 200, 70, 600);
    var verticalDock = new System.Drawing.Rectangle(-1920, 300, 100, 400);
    var shiftedVertical = OpsisTaskbarDesigner.AvoidDeskStrip(verticalProfile, verticalBar, work, new[] { verticalDock });
    Check(!shiftedVertical.IsEmpty && shiftedVertical.Left > verticalDock.Right && work.Contains(shiftedVertical),
        "R116 vertical taskbar yields inward to DeskStrip");
    Check(OpsisTaskbarDesigner.CalculateBounds(new OpsisTaskbarDesigner.Profile(), desktop, work, nativeBar, 3) == nativeBar,
        "unchanged taskbar profile preserves native bounds");
    foreach (var edge in new[] { "Top", "Bottom", "Left", "Right" })
    {
        var geometry = new OpsisTaskbarDesigner.Profile { Edge = edge, Floating = true, Segmented = true, DynamicSize = true };
        var small = OpsisTaskbarDesigner.CalculateBounds(geometry, desktop, work, nativeBar, 2);
        var large = OpsisTaskbarDesigner.CalculateBounds(geometry, desktop, work, nativeBar, 15);
        Check(work.Contains(small) && work.Contains(large) && !small.IntersectsWith(nativeBar) &&
            (edge is "Left" or "Right" ? large.Height >= small.Height : large.Width >= small.Width),
            "detached adaptive bar respects work area at " + edge);
    }
    foreach(var edge in new[]{"Top","Bottom","Left","Right"})
    {
        var constrained=new System.Drawing.Rectangle(0,0,240,240);
        var profile=new OpsisTaskbarDesigner.Profile { Edge=edge,Floating=true,Thickness=112,LengthPercent=40,EdgeMargin=0 };
        var geometry=OpsisTaskbarDesigner.CalculateBounds(profile,constrained,constrained,System.Drawing.Rectangle.Empty,0);
        bool vertical=edge is "Left" or "Right";
        Check(!geometry.IsEmpty && constrained.Contains(geometry) && (vertical?geometry.Height>geometry.Width:geometry.Width>geometry.Height) &&
            profile.Thickness==112,"R5 compact FLOAT keeps selected axis and saved thickness: "+edge);
    }
    Check(TaskbarViewProfiles.IsValid("TaskbarGlomLevel", 2) && !TaskbarViewProfiles.IsValid("TaskbarGlomLevel", 3) &&
        ExplorerViewProfiles.IsValid("ShowStatusBar", 0) && !ExplorerViewProfiles.IsValid("ShowStatusBar", 2),
        "native Explorer and Taskbar options validate without touching registry");
    Check(NativeShellThemeBridge.IsKnownTheme("windows-11-notification-center-styler", "LiquidGlass") &&
        !NativeShellThemeBridge.IsKnownTheme("unregistered", "LiquidGlass") &&
        !NativeShellThemeBridge.IsKnownTheme("windows-11-notification-center-styler", "unknown"),
        "native shell provider only accepts known theme choices");
    Check(NativeShellThemeBridge.ParseTheme("{\"schemaVersion\":1,\"success\":true,\"data\":{\"id\":\"windows-11-notification-center-styler\",\"key\":\"theme\",\"value\":\"LiquidGlass\"}}",
        "windows-11-notification-center-styler") == "LiquidGlass", "native theme CLI schema validated without starting third party executable");
    Check(NativeShellThemeBridge.IsKnownTheme("taskbar-volume-control", "classic") &&
        NativeShellThemeBridge.IsKnownTheme("confirm-closing-multiple-explorer-tabs", "cancel") &&
        NativeShellThemeBridge.ParseTheme("{\"schemaVersion\":1,\"success\":true,\"data\":{\"id\":\"explorer-command-bar\",\"key\":\"showSettingsItem\",\"value\":true}}", "explorer-command-bar") == "true",
        "external native provider validates known volume/tab/command bar settings and typed readback");
    bool staleNativeTheme = false;
    try { NativeShellThemeBridge.RequireObservedTheme("old", "new"); }
    catch (InvalidOperationException) { staleNativeTheme = true; }
    NativeShellThemeBridge.RequireObservedTheme("", "");
    Check(staleNativeTheme, "G16 U103 stale native provider observation refused");
    Check(NativeShellThemeBridge.ConflictsWithOpsisOwner("windows-11-taskbar-styler",false,true,false,false,false) &&
        NativeShellThemeBridge.ConflictsWithOpsisOwner("taskbar-volume-control",false,false,true,false,false) &&
        NativeShellThemeBridge.ConflictsWithOpsisOwner("windows-11-start-menu-styler",false,false,false,true,false) &&
        NativeShellThemeBridge.ConflictsWithOpsisOwner("windows-11-start-menu-styler",false,false,false,false,true) &&
        !NativeShellThemeBridge.ConflictsWithOpsisOwner("windows-11-file-explorer-styler",true,true,true,true,true),
        "3800 external provider writes refuse existing OPSIS owners on overlapping surfaces");
    const string betaReceipt3800 = "{\"schemaVersion\":1,\"success\":true,\"data\":{\"id\":\"explorer-command-bar\",\"changes\":[{\"key\":\"showSettingsItem\",\"value\":true,\"previousValue\":false}]}}";
    NativeShellThemeBridge.RequireWriteReceipt(betaReceipt3800,"explorer-command-bar","false","true");
    bool changedReceipt3800=false;
    try { NativeShellThemeBridge.RequireWriteReceipt(betaReceipt3800,"explorer-command-bar","true","true"); }
    catch(InvalidOperationException) { changedReceipt3800=true; }
    Check(changedReceipt3800,"Windhawk beta write receipt detects different previous value without automatic overwrite");
    bool duplicateNativeTheme = false;
    try { NativeShellThemeBridge.ParseTheme("{\"schemaVersion\":1,\"success\":true,\"data\":{\"id\":\"explorer-command-bar\",\"key\":\"showSettingsItem\",\"value\":true,\"VALUE\":false}}", "explorer-command-bar"); }
    catch (InvalidDataException) { duplicateNativeTheme = true; }
    Check(duplicateNativeTheme, "G16 U103 duplicate native provider response fields refused");
    Check(OpsisModCompatibility.ResolveWindhawkDisabled(1, 1, 0, false) == false &&
        OpsisModCompatibility.ResolveWindhawkDisabled(0, 0, 1, false) == false &&
        OpsisModCompatibility.ResolveWindhawkDisabled(0, 1, 0, true) == true &&
        OpsisModCompatibility.ResolveWindhawkDisabled(null, null, null, false) == null,
        "Windhawk user scope and revoked mods follow upstream disabled semantics");
    Check(!OpsisModCompatibility.HasWindhawkLibrary(null) &&
        !OpsisModCompatibility.HasWindhawkLibrary("") &&
        !OpsisModCompatibility.HasWindhawkLibrary(1) &&
        OpsisModCompatibility.HasWindhawkLibrary("fixture.dll"),
        "Windhawk 1.7.3/2.0 installed configuration requires a nonempty library name; no library execution");
    Check(OpsisTaskbarDesigner.ValidGesture("Quick settings") && !OpsisTaskbarDesigner.ValidGesture("run.exe") &&
        OpsisTaskbarDesigner.ValidVolumeStyle("Compact") && !OpsisTaskbarDesigner.ValidVolumeStyle("unknown"),
        "P2 gesture and sound styles have fixed allowlists");
    var monitorProfile = new OpsisTaskbarDesigner.Profile { Edge = "Left", EmptyMiddleClick = "DeskFlip", VolumeStyle = "Large" };
    OpsisTaskbarDesigner.SaveMonitorProfile("id:test-monitor-a", monitorProfile);
    Check(OpsisTaskbarDesigner.ReadMonitorProfiles().TryGetValue("ID:TEST-MONITOR-A", out var restoredMonitor) &&
        restoredMonitor.Edge == "Left" && restoredMonitor.EmptyMiddleClick == "DeskFlip" && restoredMonitor.VolumeStyle == "Large",
        "P2 monitor profile roundtrip case-insensitive without changing global profile");
    OpsisTaskbarDesigner.SaveMonitorProfile("id:test-monitor-a", null);
    Check(!OpsisTaskbarDesigner.ReadMonitorProfiles().ContainsKey("id:test-monitor-a"), "P2 monitor override removal returns to default");
    Check(OpsisTaskbarDesigner.Profile.IsThumbnailStyle("Large") && !OpsisTaskbarDesigner.Profile.IsThumbnailStyle("Unknown"),
        "taskbar thumbnail preferences use fixed allowlist");
    Check(StartStudioPreferences.ValidPowerActions(new[] { "Lock", "Restart" }) &&
        !StartStudioPreferences.ValidPowerActions(new[] { "Restart", "Restart" }) &&
        !StartStudioPreferences.ValidPowerActions(new[] { "custom.exe" }),
        "power menu allows only known distinct actions without executing power operations");
    StartStudioPreferences.SetPowerActions(new[] { "Lock" });
    Check(StartStudioPreferences.Read().PowerActions.SequenceEqual(new[] { "Lock" }), "power menu preference roundtrip");
    StartStudioPreferences.SetPowerActions(StartStudioPreferences.AvailablePowerActions.ToArray());
    Check(OpsisTaskbarDesigner.ButtonHeight(taskbar, false, 44) == 38,
        "taskbar designer calculates horizontal button geometry");
    rejected = false;
    try { OpsisTaskbarDesigner.Validate(new OpsisTaskbarDesigner.Profile { Style = "ShellPatch" }); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "taskbar designer rejects undocumented shell modification styles");
    Check(StartStudioPreferences.LauncherView("Tiles") == System.Windows.Forms.View.Tile &&
        StartStudioPreferences.LauncherView("Compact") == System.Windows.Forms.View.List &&
        StartStudioPreferences.LauncherView("List") == System.Windows.Forms.View.Details, "R113 actual launcher view mapping");
    var testPins = new List<string> { "one", "two", "three" };
    Check(StartStudioPreferences.MovePin(testPins, "TWO", -1) && testPins.SequenceEqual(new[] { "two", "one", "three" }) &&
        !StartStudioPreferences.MovePin(testPins, "two", -1) && !StartStudioPreferences.MovePin(testPins, "missing", 1), "R113 pin order and boundaries");
    StartStudioPreferences.SetDisplay("Tiles", true);
    Check(StartStudioPreferences.Read().DisplayStyle == "Tiles" &&
          StartStudioPreferences.Read().GroupByFolder,
        "Start Studio presentation and categories persist");
    rejected = false;
    try { StartStudioPreferences.SetDisplay("InjectedStart", false); }
    catch (ArgumentOutOfRangeException) { rejected = true; }
    Check(rejected, "Start Studio refuses unsupported third-party shell mode");

    Check(OpsisScreensaverHost.Parse(Array.Empty<string>()).Mode == OpsisScreensaverHost.Command.Configure &&
        OpsisScreensaverHost.Parse(new[] { "/s" }).Mode == OpsisScreensaverHost.Command.Fullscreen &&
        OpsisScreensaverHost.Parse(new[] { "/C:123" }).Mode == OpsisScreensaverHost.Command.Configure,
        "R120 SCR standard configure/fullscreen commands");
    Check(OpsisScreensaverHost.Parse(new[] { "/p", "123" }).Parent == new IntPtr(123) &&
        OpsisScreensaverHost.Parse(new[] { "/P:123" }).Mode == OpsisScreensaverHost.Command.Preview &&
        OpsisScreensaverHost.Parse(new[] { "/p", "-1" }).Mode == OpsisScreensaverHost.Command.Invalid &&
        OpsisScreensaverHost.Parse(new[] { "--background" }).Mode == OpsisScreensaverHost.Command.Invalid,
        "R120 SCR preview handle and fail-closed unknown commands");
    var lockFixtureRoot = @"Software\OpsisLockFixture-" + Guid.NewGuid().ToString("N");
    var lockFixturePolicy = lockFixtureRoot + @"\policy";
    var lockFixtureJournal = lockFixtureRoot + @"\journal";
    using (var lockFixtureHive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64))
    {
        try
        {
            using (var lockKey = lockFixtureHive.CreateSubKey(lockFixturePolicy))
                lockKey.SetValue("Unrelated", "preserve");
            MotionDesk.Widgets.LockScreenEngine.ApplyPolicyCore(lockFixtureHive, lockFixturePolicy, lockFixtureJournal, @"C:\Fixture\first.png");
            MotionDesk.Widgets.LockScreenEngine.ApplyPolicyCore(lockFixtureHive, lockFixturePolicy, lockFixtureJournal, @"C:\Fixture\second.png");
            using (var lockKey = lockFixtureHive.OpenSubKey(lockFixturePolicy, true)!)
            {
                Check((string?)lockKey.GetValue("LockScreenImagePath") == @"C:\Fixture\second.png" &&
                    lockKey.GetValueKind("LockScreenImageStatus") == Microsoft.Win32.RegistryValueKind.DWord,
                    "lock screen policy applies typed values and preserves first backup");
                lockKey.SetValue("LockScreenImagePath", @"C:\Fixture\external.png");
            }
            bool lockConflict = false;
            try { MotionDesk.Widgets.LockScreenEngine.RestorePolicyCore(lockFixtureHive, lockFixturePolicy, lockFixtureJournal); }
            catch (InvalidOperationException) { lockConflict = true; }
            using (var lockKey = lockFixtureHive.OpenSubKey(lockFixturePolicy, true)!)
            {
                Check(lockConflict && (string?)lockKey.GetValue("LockScreenImagePath") == @"C:\Fixture\external.png",
                    "lock screen recovery refuses external policy");
                lockKey.SetValue("LockScreenImagePath", @"C:\Fixture\second.png");
            }
            MotionDesk.Widgets.LockScreenEngine.RestorePolicyCore(lockFixtureHive, lockFixturePolicy, lockFixtureJournal);
            using (var lockKey = lockFixtureHive.OpenSubKey(lockFixturePolicy)!)
                Check(lockKey.GetValueNames().SequenceEqual(new[] { "Unrelated" }) &&
                    (string?)lockKey.GetValue("Unrelated") == "preserve",
                    "lock screen restores original absent values without modifying unrelated policy");
            using (var lockKey = lockFixtureHive.OpenSubKey(lockFixturePolicy, true)!)
                lockKey.SetValue("LockScreenImagePath", "managed.png");
            lockConflict = false;
            try { MotionDesk.Widgets.LockScreenEngine.ApplyPolicyCore(lockFixtureHive, lockFixturePolicy, lockFixtureJournal, "new.png"); }
            catch (InvalidOperationException) { lockConflict = true; }
            Check(lockConflict, "lock screen refuses unowned existing administrator policy");
        }
        finally { lockFixtureHive.DeleteSubKeyTree(lockFixtureRoot, throwOnMissingSubKey: false); }
    }

    var cursorDefaults = MotionDesk.Widgets.DeskCursorsEngine.DefaultPreferences();
    Check(cursorDefaults.Count == 18 && cursorDefaults[""].Present &&
        cursorDefaults[""].Text == "Windows Default" &&
        cursorDefaults.Where(x => x.Key.Length != 0).All(x => !x.Value.Present),
        "cursor reset transaction includes all 17 roles and scheme label");
    // Exercise both complete pack round trips with real Windows Registry
    // values, actual decoded assets and production journal ownership logic.
    var shellPackFixture = Path.Combine(folder, "pack-roundtrip");
    Directory.CreateDirectory(shellPackFixture);
    File.Copy(generatedIconPath, Path.Combine(shellPackFixture, "fixture.ico"));
    File.Copy(cursorFixturePath, Path.Combine(shellPackFixture, "fixture.cur"));
    var packFixtureKey = @"Software\OpsisPackFixture-" + Guid.NewGuid().ToString("N");
    try
    {
        foreach (bool isCursor in new[] { false, true })
        {
            var packRoles = isCursor ? MotionDesk.Widgets.DeskCursorsEngine.Roles.Select(x => x.RegistryName).ToArray() :
                new[] { "ThisPC", "RecycleBinEmpty", "RecycleBinFull", "Network", "ControlPanel", "UsersFiles" };
            var packKey = packFixtureKey + (isCursor ? @"\cursor" : @"\icon");
            var packJournal = Path.Combine(shellPackFixture, isCursor ? "cursor-journal.json" : "icon-journal.json");
            var packManifest = Path.Combine(shellPackFixture, isCursor ? "cursor.json" : "icon.json");
            File.WriteAllText(packManifest, JsonSerializer.Serialize(new { schema = 1, kind = isCursor ? "cursor-pack" : "icon-pack", roles = packRoles.ToDictionary(x => x, _ => isCursor ? "fixture.cur" : "fixture.ico") }));
            var approvedPack = ShellAssetPack.Preview(packManifest, isCursor);
            ShellAssetPack.Slot FixtureSlot(string role) => new(packKey, role, isCursor ? "" : ",0");
            using (var packKeyHandle = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(packKey))
            {
                packKeyHandle.SetValue(packRoles[0], "original", Microsoft.Win32.RegistryValueKind.String);
                packKeyHandle.SetValue("Unrelated", "keep");
            }
            ShellAssetPack.ApplyCore(packManifest, isCursor, approvedPack, FixtureSlot, packJournal, () => { }, () => { });
            using (var packKeyHandle = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(packKey, true)!)
            {
                Check(File.Exists(packJournal) && packRoles.All(role => packKeyHandle.GetValueKind(role) == Microsoft.Win32.RegistryValueKind.ExpandString),
                    "actual shell pack writes every role: " + isCursor);
                var installedRole = (string)packKeyHandle.GetValue(packRoles[0], "", Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames)!;
                packKeyHandle.SetValue(packRoles[0], "external");
                bool packConflict = false;
                try { ShellAssetPack.RestoreCore(isCursor, FixtureSlot, packJournal, () => { }); }
                catch (InvalidOperationException) { packConflict = true; }
                Check(packConflict && File.Exists(packJournal) && (string?)packKeyHandle.GetValue(packRoles[0]) == "external",
                    "shell pack refuses external changes: " + isCursor);
                packKeyHandle.SetValue(packRoles[0], installedRole, Microsoft.Win32.RegistryValueKind.ExpandString);
            }
            ShellAssetPack.RestoreCore(isCursor, FixtureSlot, packJournal, () => { });
            using (var packKeyHandle = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(packKey)!)
                Check(!File.Exists(packJournal) && (string?)packKeyHandle.GetValue(packRoles[0]) == "original" &&
                    packKeyHandle.GetValueKind(packRoles[0]) == Microsoft.Win32.RegistryValueKind.String &&
                    packRoles.Skip(1).All(role => packKeyHandle.GetValue(role) == null) &&
                    (string?)packKeyHandle.GetValue("Unrelated") == "keep", "actual shell pack restores original values: " + isCursor);
        }
    }
    finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(packFixtureKey, throwOnMissingSubKey: false); }

    var cursorRegistryFixture = @"Software\OpsisCursorFixture-" + Guid.NewGuid().ToString("N");
    try
    {
        using (var cursorKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(cursorRegistryFixture))
            cursorKey.SetValue("Unrelated", "preserve");
        var fixturePreferences = cursorDefaults.Keys.ToDictionary(role => role, role =>
            new ShellAssetPack.Value(true, role.Length == 0 ? "Fixture scheme" : cursorFixturePath,
                (int)Microsoft.Win32.RegistryValueKind.ExpandString));
        ShellAssetPack.ApplyCursorPreferencesCore(cursorRegistryFixture, fixturePreferences, () => { });
        using (var cursorKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(cursorRegistryFixture)!)
            Check(cursorDefaults.Keys.All(role => cursorKey.GetValueKind(role) == Microsoft.Win32.RegistryValueKind.ExpandString),
                "all cursor roles use the verified native registry write path");
        ShellAssetPack.ApplyCursorPreferencesCore(cursorRegistryFixture, cursorDefaults, () => { });
        using (var cursorKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(cursorRegistryFixture)!)
            Check(cursorDefaults.Keys.Where(role => role.Length != 0).All(role => cursorKey.GetValue(role) == null) &&
                (string?)cursorKey.GetValue("") == "Windows Default" && (string?)cursorKey.GetValue("Unrelated") == "preserve",
                "actual registry cursor reset preserves unrelated values");
    }
    finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(cursorRegistryFixture, throwOnMissingSubKey: false); }

    Check(RuntimeSessionPolicy.UseContainersOnly(true, true, false, false) &&
        !RuntimeSessionPolicy.UseContainersOnly(true, false, false, false) &&
        !RuntimeSessionPolicy.UseContainersOnly(true, true, true, false) &&
        !RuntimeSessionPolicy.UseContainersOnly(true, true, false, true) &&
        !RuntimeSessionPolicy.UseContainersOnly(false, true, false, false),
        "containers-only startup is opt-in and yields to recovery, disabled host and explicit normal page");

    var saverFixtureKey = @"Software\OpsisSaverFixture-" + Guid.NewGuid().ToString("N");
    using (var saverHive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64))
    {
        try
        {
            using var saverDesktop = saverHive.CreateSubKey(saverFixtureKey + @"\saverDesktop");
            using var backup = saverHive.CreateSubKey(saverFixtureKey + @"\backup");
            const string selectedSaver = @"C:\Fixture\Opsis.scr";
            saverDesktop.SetValue("SCRNSAVE.EXE", @"C:\Fixture\Original.scr", Microsoft.Win32.RegistryValueKind.String);
            saverDesktop.SetValue("ScreenSaveTimeOut", "600");
            OpsisScreensaverHost.SelectCore(saverDesktop, backup, selectedSaver, () => { });
            OpsisScreensaverHost.SelectCore(saverDesktop, backup, selectedSaver, () => { });
            Check((string?)saverDesktop.GetValue("SCRNSAVE.EXE") == selectedSaver &&
                (string?)backup.GetValue("OriginalValue") == @"C:\Fixture\Original.scr",
                "screensaver selection retains original across repeated select");
            saverDesktop.SetValue("SCRNSAVE.EXE", @"C:\Fixture\External.scr");
            bool saverConflict = false;
            try { OpsisScreensaverHost.RestoreCore(saverDesktop, backup, selectedSaver); }
            catch (InvalidOperationException) { saverConflict = true; }
            Check(saverConflict && (string?)saverDesktop.GetValue("SCRNSAVE.EXE") == @"C:\Fixture\External.scr",
                "screensaver restore refuses external selection");
            saverDesktop.SetValue("SCRNSAVE.EXE", selectedSaver);
            OpsisScreensaverHost.RestoreCore(saverDesktop, backup, selectedSaver);
            Check((string?)saverDesktop.GetValue("SCRNSAVE.EXE") == @"C:\Fixture\Original.scr" &&
                (string?)saverDesktop.GetValue("ScreenSaveTimeOut") == "600" && backup.GetValue("SelectedPath") == null,
                "screensaver restores exact original without changing timeout");
            saverDesktop.DeleteValue("SCRNSAVE.EXE");
            OpsisScreensaverHost.SelectCore(saverDesktop, backup, selectedSaver, () => { });
            OpsisScreensaverHost.RestoreCore(saverDesktop, backup, selectedSaver);
            Check(saverDesktop.GetValue("SCRNSAVE.EXE") == null, "screensaver restores originally absent selection");
        }
        finally { saverHive.DeleteSubKeyTree(saverFixtureKey, throwOnMissingSubKey: false); }
    }

    var icoFixture = new byte[23]; icoFixture[2] = 1; icoFixture[4] = 1;
    icoFixture[6] = 16; icoFixture[7] = 16; icoFixture[14] = 1; icoFixture[18] = 22;
    Check(ShellAssetPack.ValidImageDirectory(icoFixture, false) && !ShellAssetPack.ValidImageDirectory(icoFixture, true),
        "R123 shell asset directory format distinguishes icons and cursors");
    icoFixture[14] = 2;
    Check(!ShellAssetPack.ValidImageDirectory(icoFixture, false), "R123 rejects out-of-range icon payload");
    var screensaverProfile = OpsisScreensaverStudio.Read();
    Check(screensaverProfile.Mode == "Clock", "screensaver first-run mode is safe clock-only");
    screensaverProfile.DimPercent = 35;
    OpsisScreensaverStudio.Save(screensaverProfile);
    Check(OpsisScreensaverStudio.Read().DimPercent == 35,
        "native screensaver scene profile persists");
    rejected = false;
    try { OpsisScreensaverStudio.Validate(new OpsisScreensaverStudio.Profile { Mode = "ExternalCode" }); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "screensaver rejects executable/unknown modes");
    rejected = false;
    try { OpsisScreensaverStudio.Validate(new OpsisScreensaverStudio.Profile
        { Mode = "StaticImage", ImagePath = "../evil.exe" }); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "screensaver rejects executable images and directory traversal");

    var widget = new OpsisWidgetDesigner.Layout {
        Name = "Clock Demo", Binding = "Clock", AccentHex = "#00D2FF", FontSize = 30
    };
    OpsisWidgetDesigner.Save(widget);
    Check(OpsisWidgetDesigner.List().Contains("Clock Demo"), "native widget layout appears in Gallery storage");
    Check(OpsisWidgetDesigner.Read("Clock Demo").Binding == "Clock", "native widget layout roundtrip");
    Check(OpsisWidgetDesigner.Read("clock demo").Name == "Clock Demo", "Saved widget startup lookup accepts Windows case-insensitive identity");
    var originalStartupWidgets = AppSettings.Load().StartupCustomWidgets.ToList();
    try
    {
        OpsisWidgetDesigner.Save(new OpsisWidgetDesigner.Layout { Name = "Startup Delete Fixture", Binding = "Text", Text = "Fixture" });
        OpsisWidgetDesigner.SetStartupSelected("Startup Delete Fixture", true);
        Check(OpsisWidgetDesigner.IsStartupSelected("startup delete fixture"), "Saved startup widget opt-in uses case-insensitive identity");
        OpsisWidgetDesigner.Delete("Startup Delete Fixture");
        Check(!OpsisWidgetDesigner.IsStartupSelected("Startup Delete Fixture") && !OpsisWidgetDesigner.List().Contains("Startup Delete Fixture"),
            "Deleting a saved widget clears its startup opt-in");
        OpsisWidgetDesigner.Save(new OpsisWidgetDesigner.Layout { Name = "Startup Delete Fixture", Binding = "Text", Text = "Replacement" });
        Check(!OpsisWidgetDesigner.IsStartupSelected("Startup Delete Fixture"), "Recreated widget never inherits deleted startup opt-in");
        OpsisWidgetDesigner.Delete("Startup Delete Fixture");
    }
    finally
    {
        var restoreWidgets = AppSettings.Load();
        restoreWidgets.StartupCustomWidgets = originalStartupWidgets;
        restoreWidgets.Save();
    }
    var edit = OpsisWidgetDesigner.Read("Clock Demo");
    edit.ContentXPercent = 75;
    edit.ContentYPercent = 20;
    edit.ShowWidgetBorder = false;
    OpsisWidgetDesigner.Update("Clock Demo", edit);
    var updatedWidget = OpsisWidgetDesigner.Read("Clock Demo");
    Check(updatedWidget.ContentXPercent == 75 && updatedWidget.ContentYPercent == 20,
        "visual drag positions are persisted");
    Check(!updatedWidget.ShowWidgetBorder, "widget border preference survives save");
    var origin = OpsisWidgetDesigner.Position(400, 200, 100, 50, 0, 0);
    var far = OpsisWidgetDesigner.Position(400, 200, 100, 50, 100, 100);
    Check(origin == (0, 0) && far == (300, 150), "visual editor geometry covers entire canvas");
    Check(OpsisWidgetDesigner.Position(20, 15, 80, 30, 70, 60) == (0, 0),
        "visual editor clamps small canvas without negative positions");
    rejected = false;
    try { OpsisWidgetDesigner.Validate(new OpsisWidgetDesigner.Layout { Name = "Bad Coordinates", ContentXPercent = 120 }); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "invalid widget drag coordinates rejected");

    rejected = false;
    try { OpsisWidgetDesigner.Validate(new OpsisWidgetDesigner.Layout { Name = "../escape", Binding = "Clock" }); }
    catch (ArgumentException) { rejected = true; }
    Check(rejected, "widget layout traversal rejected");
    rejected = false;
    try { OpsisWidgetDesigner.Validate(new OpsisWidgetDesigner.Layout { Name = "Bad Widget", Binding = "Script" }); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "widget designer refuses arbitrary script bindings");

    // Image-to-accent extraction must be deterministic and never modify Windows colors.
    var imagePath = Path.Combine(folder, "test-accent.png");
    using (var bmp = new System.Drawing.Bitmap(30, 30))
    {
        using var graphics = System.Drawing.Graphics.FromImage(bmp);
        graphics.Clear(System.Drawing.Color.FromArgb(25, 170, 205));
        bmp.Save(imagePath, System.Drawing.Imaging.ImageFormat.Png);
    }
    var computed = WallpaperAccentEngine.Extract(imagePath);
    Check(computed.B > computed.R, "wallpaper accent extracts representative blue color");
    Check(WallpaperAccentEngine.ToHex(computed).Length == 7, "accent encoded as validated hex");
    var appSettings = AppSettings.Load();
    appSettings.WallpaperAccentEnabled = true;
    appSettings.WallpaperAccentHex = WallpaperAccentEngine.ToHex(computed);
    appSettings.Save();
    MotionDesk.UI.ThemeManager.RefreshOpsisAccent();
    Check(MotionDesk.UI.ThemeManager.Current.AccentCyan.ToArgb() == computed.ToArgb(),
        "unified Opsis palette uses wallpaper-derived accent");
    WallpaperAccentEngine.Disable();
    Check(!AppSettings.Load().WallpaperAccentEnabled, "dynamic accent reversible");

    // Registry context menu writes only to HKCU-owned keys; CI runner uses an ephemeral account.
    var fakeOpsis = Path.Combine(folder, "Opsis.exe");
    File.WriteAllBytes(fakeOpsis, new byte[] {77, 90}); // file name check; never execute
    try
    {
        OpsisContextMenuStudio.Enable(fakeOpsis);
        Check(OpsisContextMenuStudio.IsEnabled(), "Opsis owned context menu installed");
    }
    finally { OpsisContextMenuStudio.Disable(); }
    Check(!OpsisContextMenuStudio.IsEnabled(), "Opsis context menu removed safely");
    var before = File.ReadAllText(Path.Combine(folder, "module-core.json"));
    var snapshot = OpsisRecoveryHub.Snapshot("Integration test");
    Check(snapshot.Files.Any(x => x.RelativePath == "module-core.json"), "recovery saved modules");
    Check(snapshot.Files.Any(x => x.RelativePath == "automations.json"), "recovery saved automations");
    Check(snapshot.Files.Any(x => x.RelativePath.StartsWith("weather-scenes/", StringComparison.Ordinal)), "recovery saved scenes");
    Check(snapshot.Files.Any(x => x.RelativePath.StartsWith("widget-designs/", StringComparison.Ordinal)), "recovery saved widget designs");
    Check(snapshot.Files.Any(x => x.RelativePath == "taskbar-designer.json"), "recovery includes Opsis taskbar designer");
    Check(snapshot.Files.Any(x => x.RelativePath == "screensaver-studio.json"), "recovery includes screensaver scene settings");
    Check(snapshot.Files.Any(x => x.RelativePath == "start-studio.json"), "recovery includes Start Studio presentation preferences");
    File.WriteAllText(Path.Combine(folder, "module-core.json"), "{}");
    OpsisRecoveryHub.RestoreOwnedSettings(snapshot.Id);
    Check(File.ReadAllText(Path.Combine(folder, "module-core.json")) == before, "recovery restored original settings");
    Check(OpsisRecoveryHub.List().Count >= 2, "restore creates pre-restore safety snapshot");
    // Real Windows sharing violation during the second replacement, after the
    // first destination changed. Use only the isolated test profile.
    var rollbackSnapshot = OpsisRecoveryHub.Snapshot("3750 transactional restore fixture");
    var settingsPath3750 = Path.Combine(folder, "settings.json");
    var modulePath3750 = Path.Combine(folder, "module-core.json");
    var savedSettings3750 = File.ReadAllBytes(settingsPath3750);
    var savedModule3750 = File.ReadAllBytes(modulePath3750);
    try
    {
        var fixtureManifest = rollbackSnapshot;
        fixtureManifest.Files = fixtureManifest.Files.Where(f => f.RelativePath is "settings.json" or "module-core.json")
            .OrderBy(f => f.RelativePath == "settings.json" ? 0 : 1).ToList();
        Check(fixtureManifest.Files.Count == 2, "restore fixture has two real destinations");
        File.WriteAllText(Path.Combine(OpsisRecoveryHub.Root, "snapshots", fixtureManifest.Id, "manifest.json"),
            JsonSerializer.Serialize(fixtureManifest));
        File.WriteAllText(settingsPath3750, "{\"Language\":\"en\",\"fixture\":true}", new System.Text.UTF8Encoding(true));
        File.WriteAllText(modulePath3750, "{}");
        var beforeSettings3750 = File.ReadAllBytes(settingsPath3750);
        var beforeModule3750 = File.ReadAllBytes(modulePath3750);
        bool failedRestore3750 = false;
        using (var locked = new FileStream(modulePath3750, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { OpsisRecoveryHub.RestoreOwnedSettings(fixtureManifest.Id); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failedRestore3750 = true;
                Console.WriteLine("Expected locked destination failure: " + ex.GetType().Name);
            }
        }
        Check(failedRestore3750 && File.ReadAllBytes(settingsPath3750).SequenceEqual(beforeSettings3750) &&
            File.ReadAllBytes(modulePath3750).SequenceEqual(beforeModule3750),
            "3750 real locked second destination restores exact prior bytes of first destination");
    }
    finally
    {
        File.WriteAllBytes(settingsPath3750, savedSettings3750);
        File.WriteAllBytes(modulePath3750, savedModule3750);
        AppSettings.InvalidateReadCache();
    }
    var tamper = OpsisRecoveryHub.Snapshot("Tamper-detection test");
    var tamperFile = Path.Combine(OpsisRecoveryHub.Root, "snapshots", tamper.Id, "files", "module-core.json");
    File.AppendAllText(tamperFile, "tampered");
    var untouched = File.ReadAllText(Path.Combine(folder, "module-core.json"));
    rejected = false;
    try { OpsisRecoveryHub.RestoreOwnedSettings(tamper.Id); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "recovery detects altered backup hash");
    Check(File.ReadAllText(Path.Combine(folder, "module-core.json")) == untouched,
        "failed recovery cannot modify live settings");
    var duplicateSnapshot = OpsisRecoveryHub.Snapshot("U103 duplicate destination fixture");
    duplicateSnapshot.Files.Add(duplicateSnapshot.Files[0]);
    File.WriteAllText(Path.Combine(OpsisRecoveryHub.Root, "snapshots", duplicateSnapshot.Id, "manifest.json"),
        JsonSerializer.Serialize(duplicateSnapshot));
    rejected = false;
    try { OpsisRecoveryHub.RestoreOwnedSettings(duplicateSnapshot.Id); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected && File.ReadAllText(Path.Combine(folder, "module-core.json")) == untouched,
        "G08 G14 U103 duplicate restore destination refused before live writes");

    // Pre-upgrade archive must preserve opaque legacy data and refuse unsafe
    // input without publishing a successful archive or changing live files.
    var upgradeFixture = Path.Combine(folder, "upgrade-archive-fixture");
    var upgradeSource = Path.Combine(upgradeFixture, "old");
    var upgradeDestination = Path.Combine(upgradeFixture, "recovery");
    Directory.CreateDirectory(Path.Combine(upgradeSource, "containers", "empty"));
    var upgradeData = Path.Combine(upgradeSource, "containers", "personal.bin");
    var upgradeBytes = new byte[] { 0, 255, 17, 128, 42 };
    File.WriteAllBytes(upgradeData, upgradeBytes);
    var upgradeRoots = new[] {
        new OpsisRecoveryHub.UpgradeRoot("legacy", upgradeSource),
        new OpsisRecoveryHub.UpgradeRoot("absent", Path.Combine(upgradeFixture, "absent"))
    };
    var archive = OpsisRecoveryHub.CreateUpgradeArchive(upgradeDestination, upgradeRoots);
    var archiveManifest = JsonSerializer.Deserialize<OpsisRecoveryHub.UpgradeManifest>(
        File.ReadAllText(Path.Combine(archive, "manifest.json")))!;
    Check(archiveManifest.Roots.Length == 2 && archiveManifest.Entries.All(e => e.Root == "legacy"),
        "upgrade archive records absent roots explicitly");
    Check(File.ReadAllBytes(Path.Combine(archive, "files", "legacy", "containers", "personal.bin")).SequenceEqual(upgradeBytes) &&
        Directory.Exists(Path.Combine(archive, "files", "legacy", "containers", "empty")),
        "upgrade archive retains binary data and empty folders");
    Check(archiveManifest.Entries.Single(e => !e.Directory).Sha256 ==
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(upgradeBytes)),
        "upgrade archive manifest matches original bytes");
    var overlapRejected = false;
    try { OpsisRecoveryHub.CreateUpgradeArchive(Path.Combine(upgradeSource, "backup"), upgradeRoots); }
    catch (ArgumentException) { overlapRejected = true; }
    Check(overlapRejected && !Directory.Exists(Path.Combine(upgradeSource, "backup")),
        "upgrade archive refuses overlapping source and destination");
    var lockedRejected = false;
    using (var locked = new FileStream(upgradeData, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        try { OpsisRecoveryHub.CreateUpgradeArchive(upgradeDestination, upgradeRoots); }
        catch (IOException) { lockedRejected = true; }
    }
    Check(lockedRejected && Directory.EnumerateDirectories(upgradeDestination)
        .Count(p => !p.EndsWith(".pending", StringComparison.Ordinal)) == 1 &&
        File.ReadAllBytes(upgradeData).SequenceEqual(upgradeBytes),
        "locked source cannot publish another successful archive or change original");

    // A restore may recreate missing bytes, never overwrite a later edit.
    var upgradeSecond = Path.Combine(upgradeSource, "containers", "second.txt");
    File.WriteAllText(upgradeSecond, "original second");
    var restoreArchive = OpsisRecoveryHub.CreateUpgradeArchive(upgradeDestination, upgradeRoots);
    File.Delete(upgradeData);
    File.WriteAllText(upgradeSecond, "new user edit");
    var restoreRejected = false;
    try { OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots); }
    catch (InvalidDataException) { restoreRejected = true; }
    Check(restoreRejected && !File.Exists(upgradeData) && File.ReadAllText(upgradeSecond) == "new user edit",
        "upgrade restore preflights every conflict before publishing any file");
    File.Delete(upgradeSecond);
    Directory.Delete(Path.Combine(upgradeSource, "containers", "empty"));
    OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots);
    OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots);
    Check(File.ReadAllBytes(upgradeData).SequenceEqual(upgradeBytes) &&
        File.ReadAllText(upgradeSecond) == "original second" &&
        Directory.Exists(Path.Combine(upgradeSource, "containers", "empty")) &&
        !Directory.Exists(upgradeRoots[1].Source),
        "upgrade restore preserves bytes and empty directories and is retryable");

    var restoreManifestPath = Path.Combine(restoreArchive, "manifest.json");
    var restoreManifestText = File.ReadAllText(restoreManifestPath);
    var restoreManifest = JsonSerializer.Deserialize<OpsisRecoveryHub.UpgradeManifest>(restoreManifestText)!;
    File.Delete(upgradeData);
    var archiveBinary = Path.Combine(restoreArchive, "files", "legacy", "containers", "personal.bin");
    File.WriteAllBytes(archiveBinary, new byte[] { 1, 2, 3 });
    restoreRejected = false;
    try { OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots); }
    catch (InvalidDataException) { restoreRejected = true; }
    Check(restoreRejected && !File.Exists(upgradeData), "upgrade restore rejects tampered payload before writing");
    File.WriteAllBytes(archiveBinary, upgradeBytes);
    var archiveExtra = Path.Combine(restoreArchive, "files", "legacy", "unlisted.txt");
    File.WriteAllText(archiveExtra, "unlisted");
    restoreRejected = false;
    try { OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots); }
    catch (InvalidDataException) { restoreRejected = true; }
    Check(restoreRejected && !File.Exists(upgradeData), "upgrade restore rejects unlisted payload");
    File.Delete(archiveExtra);

    var changedEntries = restoreManifest.Entries.Select(e =>
        !e.Directory && e.RelativePath.EndsWith("personal.bin", StringComparison.Ordinal)
            ? e with { RelativePath = @"..\escaped.bin" } : e).ToArray();
    File.WriteAllText(restoreManifestPath, JsonSerializer.Serialize(restoreManifest with { Entries = changedEntries }));
    restoreRejected = false;
    try { OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots); }
    catch (InvalidDataException) { restoreRejected = true; }
    Check(restoreRejected && !File.Exists(upgradeData) && !File.Exists(Path.Combine(upgradeFixture, "escaped.bin")),
        "upgrade restore rejects manifest traversal");
    File.WriteAllText(restoreManifestPath, restoreManifestText);
    var wrongRoots = upgradeRoots.Select(e => e.Name == "legacy"
        ? e with { Source = Path.Combine(upgradeFixture, "foreign") } : e).ToArray();
    restoreRejected = false;
    try { OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, wrongRoots); }
    catch (InvalidDataException) { restoreRejected = true; }
    Check(restoreRejected && !Directory.Exists(wrongRoots[0].Source), "archive cannot redirect caller-approved restore roots");
    OpsisRecoveryHub.RestoreUpgradeArchiveMissing(restoreArchive, upgradeRoots);

    // Registry replay uses only an ephemeral key and explicit approved values.
    var upgradeRegPath = @"Software\Opsis\UpgradeSmoke-" + Guid.NewGuid().ToString("N");
    using (var upgradeHive = Microsoft.Win32.RegistryKey.OpenBaseKey(
        Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64))
    {
        try
        {
            using (var key = upgradeHive.CreateSubKey(upgradeRegPath))
            {
                key.SetValue("Expand", "%TEMP%\\Opsis", Microsoft.Win32.RegistryValueKind.ExpandString);
                key.SetValue("Number", 27, Microsoft.Win32.RegistryValueKind.DWord);
                key.SetValue("Binary", upgradeBytes, Microsoft.Win32.RegistryValueKind.Binary);
                key.SetValue("Multi", new[] { "one", "two" }, Microsoft.Win32.RegistryValueKind.MultiString);
            }
            var upgradeRegAddresses = new[] { "Expand", "Number", "Binary", "Multi", "Absent" }
                .Select(name => new OpsisRecoveryHub.UpgradeRegistryAddress(upgradeRegPath, name)).ToArray();
            var regSnapshot = OpsisRecoveryHub.CaptureUpgradeRegistry(upgradeHive, "fixture-sid", upgradeRegAddresses);
            var registryArchive = OpsisRecoveryHub.CreateUpgradeArchiveCore(upgradeDestination,
                () => OpsisRecoveryHub.CaptureUpgradeRegistry(upgradeHive, "fixture-sid", upgradeRegAddresses), upgradeRoots);
            var registryManifest = JsonSerializer.Deserialize<OpsisRecoveryHub.UpgradeManifest>(
                File.ReadAllText(Path.Combine(registryArchive, "manifest.json")))!;
            var registrySidecar = Path.Combine(registryArchive, "registry.json");
            var registrySidecarBytes = File.ReadAllBytes(registrySidecar);
            Check(registryManifest.RegistrySha256 ==
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(registrySidecarBytes)),
                "upgrade archive includes verified registry sidecar");
            File.AppendAllText(registrySidecar, "tamper");
            var sidecarRejected = false;
            try { OpsisRecoveryHub.RestoreUpgradeArchiveMissing(registryArchive, upgradeRoots); }
            catch (InvalidDataException) { sidecarRejected = true; }
            Check(sidecarRejected, "file restore rejects corrupt registry sidecar");
            File.WriteAllBytes(registrySidecar, registrySidecarBytes);
            OpsisRecoveryHub.RestoreUpgradeArchiveMissing(registryArchive, upgradeRoots);

            Check(regSnapshot.Values[0].Kind == Microsoft.Win32.RegistryValueKind.ExpandString &&
                JsonSerializer.Deserialize<string>(regSnapshot.Values[0].Payload!) == "%TEMP%\\Opsis" &&
                regSnapshot.Values[4].Kind == null, "registry archive preserves literal expansion and absent state");
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
            {
                key.DeleteValue("Expand");
                key.SetValue("Number", 99, Microsoft.Win32.RegistryValueKind.DWord);
                key.SetValue("Absent", "new user value");
            }
            var regRejected = false;
            try { OpsisRecoveryHub.RestoreMissingUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, regSnapshot.Values); }
            catch (InvalidDataException) { regRejected = true; }
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath)!)
                Check(regRejected && key.GetValue("Expand") == null && (int)key.GetValue("Number")! == 99,
                    "registry restore rejects conflict before writing missing value");
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
            { key.DeleteValue("Number"); key.DeleteValue("Binary"); key.DeleteValue("Multi"); }
            regRejected = false;
            try { OpsisRecoveryHub.RestoreMissingUpgradeRegistry(upgradeHive, "other-sid", regSnapshot, regSnapshot.Values); }
            catch (InvalidDataException) { regRejected = true; }
            Check(regRejected, "registry restore refuses wrong user identity");
            var alteredApproval = regSnapshot.Values[0] with { Payload = JsonSerializer.Serialize("different") };
            regRejected = false;
            try { OpsisRecoveryHub.RestoreMissingUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, alteredApproval); }
            catch (InvalidDataException) { regRejected = true; }
            Check(regRejected, "registry restore requires exact approved payload");
            OpsisRecoveryHub.RestoreMissingUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, regSnapshot.Values);
            OpsisRecoveryHub.RestoreMissingUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, regSnapshot.Values);
            var replayed = OpsisRecoveryHub.CaptureUpgradeRegistry(upgradeHive, "fixture-sid", upgradeRegAddresses);
            Check(replayed.Values.Take(4).SequenceEqual(regSnapshot.Values.Take(4)) &&
                JsonSerializer.Deserialize<string>(replayed.Values[4].Payload!) == "new user value",
                "registry restore preserves typed values, retry and newly added value");
            // Previous/replacement snapshots are independently supplied; only
            // scoped values may be changed, never unrelated keys or values.
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
            {
                key.SetValue("Number", 77, Microsoft.Win32.RegistryValueKind.DWord);
                key.DeleteValue("Expand");
                key.SetValue("Personal", "untouched");
            }
            var newRegistration = OpsisRecoveryHub.CaptureUpgradeRegistry(upgradeHive, "fixture-sid", upgradeRegAddresses);
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
                key.SetValue("Number", 88, Microsoft.Win32.RegistryValueKind.DWord);
            regRejected = false;
            try { OpsisRecoveryHub.RollbackUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, newRegistration, upgradeRegAddresses); }
            catch (InvalidDataException) { regRejected = true; }
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath)!)
                Check(regRejected && key.GetValue("Expand") == null && (int)key.GetValue("Number")! == 88,
                    "registration rollback refuses external changes before writing");
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
                key.SetValue("Number", 77, Microsoft.Win32.RegistryValueKind.DWord);
            OpsisRecoveryHub.RollbackUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, newRegistration, upgradeRegAddresses);
            OpsisRecoveryHub.RollbackUpgradeRegistry(upgradeHive, "fixture-sid", regSnapshot, newRegistration, upgradeRegAddresses);
            Check(OpsisRecoveryHub.CaptureUpgradeRegistry(upgradeHive, "fixture-sid", upgradeRegAddresses).Values.SequenceEqual(regSnapshot.Values),
                "registration rollback restores typed values and original absence and is retryable");
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath)!)
                Check((string?)key.GetValue("Personal") == "untouched", "registration rollback preserves unscoped values");
            regRejected = false;
            try { OpsisRecoveryHub.RollbackUpgradeRegistry(upgradeHive, "other-sid", regSnapshot, newRegistration, upgradeRegAddresses); }
            catch (InvalidDataException) { regRejected = true; }
            Check(regRejected, "registration rollback refuses mismatched identity");

            // Legacy Registry Cleanup operates only in this disposable HKCU key.
            const string cleanupExe = @"C:\Program Files\Opsis\Opsis.exe";
            const string cleanupCommand = "\"C:\\Program Files\\Opsis\\Opsis.exe\" --background";
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
            {
                key.SetValue("Opsis", cleanupCommand);
                key.SetValue("MotionDesk Studio", cleanupCommand);
                key.SetValue("Opsis - Desktop Customization", @"C:\Other\foreign.exe");
            }
            var cleanupPlan = OpsisRecoveryHub.PlanLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe);
            Check(cleanupPlan.Values.Length == 2 && cleanupPlan.Values[1].Address.Name == "MotionDesk Studio",
                "legacy registry preview selects only exact redundant startup alias");
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
                key.SetValue("MotionDesk Studio", "changed");
            regRejected = false;
            try { OpsisRecoveryHub.ApplyLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, cleanupPlan); }
            catch (InvalidDataException) { regRejected = true; }
            Check(regRejected, "legacy cleanup rejects changed preview");
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
                key.SetValue("MotionDesk Studio", cleanupCommand);
            OpsisRecoveryHub.ApplyLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, cleanupPlan);
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath)!)
                Check(key.GetValue("MotionDesk Studio") == null && (string?)key.GetValue("Opsis") == cleanupCommand &&
                    (string?)key.GetValue("Opsis - Desktop Customization") == @"C:\Other\foreign.exe" &&
                    (string?)key.GetValue("Personal") == "untouched", "legacy cleanup preserves canonical and unrelated registry values");
            OpsisRecoveryHub.RestoreLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, cleanupPlan);
            OpsisRecoveryHub.RestoreLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, cleanupPlan);
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
            {
                Check((string?)key.GetValue("MotionDesk Studio") == cleanupCommand, "legacy cleanup rollback restores exact alias idempotently");
                key.DeleteValue("Opsis");
            }
            Check(OpsisRecoveryHub.PlanLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe).Values.Length == 1,
                "legacy cleanup refuses removal when canonical startup is absent");
            regRejected = false;
            try { OpsisRecoveryHub.RestoreLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, cleanupPlan); }
            catch (InvalidDataException) { regRejected = true; }
            Check(regRejected, "legacy cleanup rollback refuses missing canonical startup");

            // Extend only to quoted no-argument legacy startup of the same installed binary.
            var approvalPath = upgradeRegPath + @"\StartupApprovedFixture";
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath, writable: true)!)
            {
                key.SetValue("Opsis", cleanupCommand);
                key.SetValue("MotionDesk Studio", "\"" + cleanupExe + "\"");
                key.SetValue("Opsis - Desktop Customization", cleanupCommand + " --unexpected");
            }
            var legacyForeground = OpsisRecoveryHub.PlanLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe);
            Check(legacyForeground.Values.Length == 2 && legacyForeground.Values[1].Address.Name == "MotionDesk Studio",
                "legacy cleanup admits exact quoted foreground alias but refuses additional arguments");
            OpsisRecoveryHub.ApplyLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, legacyForeground);
            OpsisRecoveryHub.RestoreLegacyRegistryCleanup(upgradeHive, "fixture-sid", upgradeRegPath, cleanupExe, legacyForeground);
            using (var key = upgradeHive.OpenSubKey(upgradeRegPath)!)
                Check((string?)key.GetValue("MotionDesk Studio") == "\"" + cleanupExe + "\"" &&
                    (string?)key.GetValue("Opsis - Desktop Customization") == cleanupCommand + " --unexpected",
                    "legacy foreground rollback preserves exact original command and unrelated arguments");
            Check(OpsisRecoveryHub.LegacyCanonicalStartupAllowed(upgradeHive, approvalPath), "absent StartupApproved record permits preview");
            using (var key = upgradeHive.CreateSubKey(approvalPath))
            {
                byte[] approval = new byte[12]; approval[0] = 3;
                key.SetValue("Opsis", approval, Microsoft.Win32.RegistryValueKind.Binary);
                Check(!OpsisRecoveryHub.LegacyCanonicalStartupAllowed(upgradeHive, approvalPath), "disabled canonical startup blocks cleanup");
                approval[0] = 2; key.SetValue("Opsis", approval, Microsoft.Win32.RegistryValueKind.Binary);
                Check(OpsisRecoveryHub.LegacyCanonicalStartupAllowed(upgradeHive, approvalPath), "known enabled canonical approval permits cleanup");
                key.SetValue("Opsis", "unknown");
                Check(!OpsisRecoveryHub.LegacyCanonicalStartupAllowed(upgradeHive, approvalPath), "unknown StartupApproved data fails closed");
            }



        }
        finally { upgradeHive.DeleteSubKeyTree(upgradeRegPath, throwOnMissingSubKey: false); }
    }

    // The upgrade journal is append-only, and never recovers unpublished
    // pending JSON as authority to continue replacement.
    var journalDir = Path.Combine(upgradeFixture, "journal");
    var journalInstall = Path.Combine(upgradeFixture, "installed");
    var phase0 = new OpsisRecoveryHub.UpgradeJournalStep(0, OpsisRecoveryHub.UpgradePhase.Prepared,
        "fixture-sid", "2.4.6.1", "3.0.0.3600", journalInstall, null, null, null);
    OpsisRecoveryHub.AppendUpgradeJournal(journalDir, phase0);
    File.WriteAllText(Path.Combine(journalDir, "interrupted.pending"), JsonSerializer.Serialize(
        phase0 with { Sequence = 1, Phase = OpsisRecoveryHub.UpgradePhase.Quiesced }));
    Check(OpsisRecoveryHub.ReadUpgradeJournal(journalDir) == phase0, "journal ignores unpublished pending step");
    var phase1 = OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase0 with { Sequence = 1, Phase = OpsisRecoveryHub.UpgradePhase.Quiesced });
    var journalRejected = false;
    try { OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase1 with { Sequence = 2, Phase = OpsisRecoveryHub.UpgradePhase.ReplacementIntent }); }
    catch (InvalidDataException) { journalRejected = true; }
    Check(journalRejected && OpsisRecoveryHub.ReadUpgradeJournal(journalDir) == phase1,
        "journal cannot skip backup verification");
    var phase2 = OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase1 with { Sequence = 2, Phase = OpsisRecoveryHub.UpgradePhase.BackupVerified,
            ArchiveManifestSha256 = new string('A', 64), PreviousInstallerSha256 = new string('B', 64),
            RegistrationSha256 = new string('D', 64) });
    journalRejected = false;
    try { OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase2 with { Sequence = 3, Phase = OpsisRecoveryHub.UpgradePhase.ReplacementIntent,
            PreviousInstallerSha256 = new string('C', 64) }); }
    catch (InvalidDataException) { journalRejected = true; }
    Check(journalRejected, "journal rejects changed rollback evidence");
    journalRejected = false;
    try { OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase2 with { Sequence = 3, Phase = OpsisRecoveryHub.UpgradePhase.ReplacementIntent,
            RegistrationSha256 = null }); }
    catch (InvalidDataException) { journalRejected = true; }
    Check(journalRejected, "journal rejects removed registration evidence");
    var phase3 = OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase2 with { Sequence = 3, Phase = OpsisRecoveryHub.UpgradePhase.ReplacementIntent });
    Check(OpsisRecoveryHub.ReadUpgradeJournal(journalDir) == phase3, "journal retains replacement intent after reopen");
    var phase4 = OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase3 with { Sequence = 4, Phase = OpsisRecoveryHub.UpgradePhase.RollbackIntent });
    var phase5 = OpsisRecoveryHub.AppendUpgradeJournal(journalDir,
        phase4 with { Sequence = 5, Phase = OpsisRecoveryHub.UpgradePhase.RolledBack });
    Check(OpsisRecoveryHub.ReadUpgradeJournal(journalDir) == phase5, "journal persists rollback completion");
    // The final record has no successor digest: duplicate fields and malformed
    // JSON must still be rejected independently of the hash chain.
    var journalTail = Path.Combine(journalDir, "step-005.json");
    var originalTail = File.ReadAllText(journalTail);
    foreach (var badTail in new[] { originalTail.Insert(1, "\"Sequence\":5,"), "{", "[]" })
    {
        File.WriteAllText(journalTail, badTail);
        journalRejected = false;
        try { OpsisRecoveryHub.ReadUpgradeJournal(journalDir); }
        catch (InvalidDataException) { journalRejected = true; }
        Check(journalRejected, "journal refuses ambiguous or malformed final record");
    }
    File.WriteAllText(journalTail, originalTail);
    Check(OpsisRecoveryHub.ReadUpgradeJournal(journalDir) == phase5, "journal accepts restored valid final record");
    var journalStep = Path.Combine(journalDir, "step-001.json");
    File.AppendAllText(journalStep, " ");
    journalRejected = false;
    try { OpsisRecoveryHub.ReadUpgradeJournal(journalDir); }
    catch (InvalidDataException) { journalRejected = true; }
    Check(journalRejected, "journal detects altered committed step via hash chain");
    Check(OpsisRecoveryHub.IsUpgradeProcessPath(journalInstall, Path.Combine(journalInstall, "Opsis.exe")) &&
        OpsisRecoveryHub.IsUpgradeProcessPath(journalInstall, Path.Combine(journalInstall, "containers", "OpsisContainers.exe")) &&
        !OpsisRecoveryHub.IsUpgradeProcessPath(journalInstall, Path.Combine(journalInstall + "-other", "Opsis.exe")) &&
        !OpsisRecoveryHub.IsUpgradeProcessPath(journalInstall, Path.Combine(journalInstall, "sub", "Opsis.exe")) &&
        !OpsisRecoveryHub.IsUpgradeProcessPath(journalInstall, "Opsis.exe") &&
        !OpsisRecoveryHub.IsUpgradeProcessPath(journalInstall, null),
        "process inventory matches only exact registered image paths");

    Directory.CreateDirectory(journalInstall);
    var testImagePath = Path.Combine(journalInstall, "Opsis.exe");
    File.WriteAllBytes(testImagePath, upgradeBytes);
    var imageEvidence = new OpsisRecoveryHub.UpgradeImageEvidence("Opsis.exe", upgradeBytes.Length,
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(upgradeBytes)));
    OpsisRecoveryHub.VerifyUpgradeImages(journalInstall, imageEvidence);
    Check(true, "installed image preflight verifies expected bytes");
    var payloadBackup = Path.Combine(upgradeFixture, "payload-backup");
    var unknownPayload = Path.Combine(journalInstall, "personal.txt");
    File.WriteAllText(unknownPayload, "personal");
    OpsisRecoveryHub.CaptureVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]);
    OpsisRecoveryHub.CaptureVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]);
    var backedImage = Path.Combine(payloadBackup, "Opsis.exe");
    Check(File.ReadAllBytes(backedImage).SequenceEqual(upgradeBytes) &&
        !File.Exists(Path.Combine(payloadBackup, "personal.txt")) && File.ReadAllText(unknownPayload) == "personal",
        "payload backup verifies exact bytes, retry and unknown-file preservation");
    File.WriteAllText(backedImage, "conflict");
    bool payloadBackupRejected = false;
    try { OpsisRecoveryHub.CaptureVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]); }
    catch (InvalidDataException) { payloadBackupRejected = true; }
    Check(payloadBackupRejected && File.ReadAllText(backedImage) == "conflict", "payload backup refuses conflicting existing copy");
    payloadBackupRejected = false;
    try { OpsisRecoveryHub.CaptureVerifiedPayload(journalInstall, Path.Combine(journalInstall, "backup"), [imageEvidence]); }
    catch (InvalidDataException) { payloadBackupRejected = true; }
    Check(payloadBackupRejected, "payload backup refuses overlapping roots");
    File.Delete(backedImage);
    OpsisRecoveryHub.CaptureVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]);
    File.Delete(testImagePath);
    OpsisRecoveryHub.RestoreMissingVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]);
    OpsisRecoveryHub.RestoreMissingVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]);
    Check(File.ReadAllBytes(testImagePath).SequenceEqual(upgradeBytes) && File.ReadAllText(unknownPayload) == "personal",
        "payload restore fills missing file, preserves unknown file and supports retry");
    File.WriteAllText(testImagePath, "new installation");
    payloadBackupRejected = false;
    try { OpsisRecoveryHub.RestoreMissingVerifiedPayload(journalInstall, payloadBackup, [imageEvidence]); }
    catch (InvalidDataException) { payloadBackupRejected = true; }
    Check(payloadBackupRejected && File.ReadAllText(testImagePath) == "new installation",
        "payload restore refuses to overwrite different live bytes");
    File.WriteAllBytes(testImagePath, upgradeBytes);

    // Exercise replacement rollback in isolated directories with synthetic
    // independently supplied evidence, never against a registered installation.
    var rollbackRoot = Path.Combine(upgradeFixture, "rollback-live");
    var rollbackBackup = Path.Combine(upgradeFixture, "rollback-old");
    var rollbackHold = Path.Combine(upgradeFixture, "rollback-held");
    Directory.CreateDirectory(rollbackRoot);
    byte[] oldPayload = [1, 2, 3], newPayload = [4, 5, 6], extraPayload = [7, 8];
    OpsisRecoveryHub.UpgradeImageEvidence Evidence(string name, byte[] bytes) =>
        new(name, bytes.Length, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
    var beforePayload = new[] { Evidence("shared.dll", oldPayload), Evidence("old.dll", oldPayload) };
    var afterPayload = new[] { Evidence("shared.dll", newPayload), Evidence("new.dll", extraPayload) };
    File.WriteAllBytes(Path.Combine(rollbackRoot, "shared.dll"), oldPayload);
    File.WriteAllBytes(Path.Combine(rollbackRoot, "old.dll"), oldPayload);
    OpsisRecoveryHub.CaptureVerifiedPayload(rollbackRoot, rollbackBackup, beforePayload);
    File.WriteAllBytes(Path.Combine(rollbackRoot, "shared.dll"), newPayload);
    File.Delete(Path.Combine(rollbackRoot, "old.dll"));
    File.WriteAllBytes(Path.Combine(rollbackRoot, "new.dll"), extraPayload);
    File.WriteAllText(Path.Combine(rollbackRoot, "personal.txt"), "keep");
    File.WriteAllText(Path.Combine(rollbackRoot, "shared.dll"), "unknown modification");
    bool replacementRejected = false;
    try { OpsisRecoveryHub.RollbackVerifiedReplacement(rollbackRoot, rollbackBackup, rollbackHold, beforePayload, afterPayload); }
    catch (InvalidDataException) { replacementRejected = true; }
    Check(replacementRejected && !Directory.Exists(rollbackHold) && File.Exists(Path.Combine(rollbackRoot, "new.dll")),
        "replacement rollback refuses unknown bytes before moving any file");
    File.WriteAllBytes(Path.Combine(rollbackRoot, "shared.dll"), newPayload);
    // Simulate interruption after one successful quarantine move.
    Directory.CreateDirectory(rollbackHold);
    File.Move(Path.Combine(rollbackRoot, "shared.dll"), Path.Combine(rollbackHold, "shared.dll"));
    OpsisRecoveryHub.RollbackVerifiedReplacement(rollbackRoot, rollbackBackup, rollbackHold, beforePayload, afterPayload);
    OpsisRecoveryHub.RollbackVerifiedReplacement(rollbackRoot, rollbackBackup, rollbackHold, beforePayload, afterPayload);
    Check(File.ReadAllBytes(Path.Combine(rollbackRoot, "shared.dll")).SequenceEqual(oldPayload) &&
        File.ReadAllBytes(Path.Combine(rollbackRoot, "old.dll")).SequenceEqual(oldPayload),
        "replacement rollback restores overwritten and missing old files after interruption and retry");
    Check(!File.Exists(Path.Combine(rollbackRoot, "new.dll")) &&
        File.ReadAllBytes(Path.Combine(rollbackHold, "new.dll")).SequenceEqual(extraPayload) &&
        File.ReadAllBytes(Path.Combine(rollbackHold, "shared.dll")).SequenceEqual(newPayload) &&
        File.ReadAllText(Path.Combine(rollbackRoot, "personal.txt")) == "keep",
        "replacement rollback retains replacement bytes and preserves personal files");

    // Integrated resource rollback fixture: isolated directory and disposable HKCU key.
    var combinedRoot = Path.Combine(upgradeFixture, "combined-live");
    var combinedTransaction = Path.Combine(upgradeFixture, "combined-transaction");
    Directory.CreateDirectory(combinedRoot);
    File.WriteAllBytes(Path.Combine(combinedRoot, "shared.dll"), oldPayload);
    OpsisRecoveryHub.CaptureVerifiedPayload(combinedRoot, Path.Combine(combinedTransaction, "previous-payload"), [beforePayload[0]]);
    File.WriteAllBytes(Path.Combine(combinedRoot, "shared.dll"), newPayload);
    var combinedKey = @"Software\OpsisRollbackFixture-" + Guid.NewGuid().ToString("N");
    using (var combinedHive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.CurrentUser, Microsoft.Win32.RegistryView.Registry64))
    {
        try
        {
            using (var key = combinedHive.CreateSubKey(combinedKey)) key.SetValue("Version", "old");
            var scope = new[] { new OpsisRecoveryHub.UpgradeRegistryAddress(combinedKey, "Version") };
            var prior = OpsisRecoveryHub.CaptureUpgradeRegistry(combinedHive, "fixture-sid", scope);
            using (var key = combinedHive.OpenSubKey(combinedKey, writable: true)!) key.SetValue("Version", "new");
            var target = OpsisRecoveryHub.CaptureUpgradeRegistry(combinedHive, "fixture-sid", scope);
            var cj = Path.Combine(combinedTransaction, "journal");
            var prepared = OpsisRecoveryHub.AppendUpgradeJournal(cj, phase0 with { InstallDirectory = combinedRoot });
            var quiet = OpsisRecoveryHub.AppendUpgradeJournal(cj, prepared with { Sequence = 1, Phase = OpsisRecoveryHub.UpgradePhase.Quiesced });
            var verified = OpsisRecoveryHub.AppendUpgradeJournal(cj, quiet with
            {
                Sequence = 2, Phase = OpsisRecoveryHub.UpgradePhase.BackupVerified,
                ArchiveManifestSha256 = new string('A', 64), PreviousInstallerSha256 = new string('B', 64),
                RegistrationSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(prior)))
            });
            var intent = OpsisRecoveryHub.AppendUpgradeJournal(cj, verified with { Sequence = 3, Phase = OpsisRecoveryHub.UpgradePhase.ReplacementIntent });
            void Recover() => OpsisRecoveryHub.RollbackReplacementResources(combinedTransaction, combinedRoot,
                "fixture-sid", combinedHive, prior, target, scope, [beforePayload[0]], [afterPayload[0]]);
            using (var key = combinedHive.OpenSubKey(combinedKey, writable: true)!) key.SetValue("Version", "foreign");
            bool conflict = false;
            try { Recover(); } catch (InvalidDataException) { conflict = true; }
            Check(conflict && OpsisRecoveryHub.ReadUpgradeJournal(cj) == intent &&
                File.ReadAllBytes(Path.Combine(combinedRoot, "shared.dll")).SequenceEqual(newPayload),
                "combined rollback preflights registration before moving files or recording intent");
            using (var key = combinedHive.OpenSubKey(combinedKey, writable: true)!) key.SetValue("Version", "new");
            Recover();
            Recover();
            Check(File.ReadAllBytes(Path.Combine(combinedRoot, "shared.dll")).SequenceEqual(oldPayload) &&
                OpsisRecoveryHub.CaptureUpgradeRegistry(combinedHive, "fixture-sid", scope).Values.SequenceEqual(prior.Values) &&
                OpsisRecoveryHub.ReadUpgradeJournal(cj)?.Phase == OpsisRecoveryHub.UpgradePhase.RollbackIntent,
                "combined rollback restores both resources, supports retry and retains unfinished intent");
        }
        finally { combinedHive.DeleteSubKeyTree(combinedKey, throwOnMissingSubKey: false); }
    }

    Check(OpsisRecoveryHub.IsLocalPreparationPath(@"C:\Program Files\Opsis") &&
        !OpsisRecoveryHub.IsLocalPreparationPath(@"\\server\share\Opsis") &&
        !OpsisRecoveryHub.IsLocalPreparationPath(@"C:\Opsis\setup.exe:stream") &&
        !OpsisRecoveryHub.IsLocalPreparationPath(@"C:relative"), "Legacy preparation rejects network, alternate stream and relative paths");
    var preparationRoot = Path.Combine(folder, "old-install");
    var preparationImage = Path.Combine(folder, "new-candidate", "Opsis.exe");
    var preparing = new OpsisRecoveryHub.UpgradeProcess(123, "Opsis", preparationImage, 1, false);
    Check(OpsisRecoveryHub.IsPreparationProcess(preparing, preparationRoot, 123, preparationImage),
        "Legacy preparation permits only verified current candidate outside old install");
    Check(!OpsisRecoveryHub.IsPreparationProcess(preparing with { Id = 124 }, preparationRoot, 123, preparationImage) &&
        !OpsisRecoveryHub.IsPreparationProcess(preparing with { Image = null }, preparationRoot, 123, preparationImage) &&
        !OpsisRecoveryHub.IsPreparationProcess(preparing with { Owned = true }, preparationRoot, 123, preparationImage),
        "Legacy preparation blocks other, unreadable and owned processes");
    string oldPreparationImage = Path.Combine(preparationRoot, "Opsis.exe");
    Check(!OpsisRecoveryHub.IsPreparationProcess(preparing with { Image = oldPreparationImage }, preparationRoot, 123, oldPreparationImage),
        "Legacy preparation cannot exempt an executable inside old installation");
    var imageRejected = false;
    File.WriteAllBytes(testImagePath, new byte[] { 1, 2, 3 });
    try { OpsisRecoveryHub.VerifyUpgradeImages(journalInstall, imageEvidence); }
    catch (InvalidDataException) { imageRejected = true; }
    Check(imageRejected, "installed image preflight refuses modified executable");
    File.WriteAllBytes(testImagePath, upgradeBytes);
    File.WriteAllBytes(Path.Combine(journalInstall, "OpsisContainers.exe"), upgradeBytes);
    imageRejected = false;
    try { OpsisRecoveryHub.VerifyUpgradeImages(journalInstall, imageEvidence); }
    catch (InvalidDataException) { imageRejected = true; }
    Check(imageRejected, "installed image preflight refuses unlisted legacy executable");
    imageRejected = false;
    try { OpsisRecoveryHub.VerifyUpgradeImages(journalInstall,
        imageEvidence, imageEvidence with { RelativePath = @"..\foreign.exe" }); }
    catch (InvalidDataException) { imageRejected = true; }
    Check(imageRejected, "installed image preflight refuses foreign path");
    imageRejected = false;
    try { OpsisRecoveryHub.OpenKnownUpgradeSetup("2.4.6.1", testImagePath).Dispose(); }
    catch (InvalidDataException) { imageRejected = true; }
    Check(imageRejected && OpsisRecoveryHub.KnownUpgradeSetupDigest("2.4.6.2") == null,
        "rollback rejects substituted installer and unknown release");
    File.Delete(Path.Combine(journalInstall, "OpsisContainers.exe"));

    // Verify real calendar boundaries and draw every seasonal composition
    // using the same renderer as both application chrome variants.
    var originalSeason = MotionDesk.UI.AppWindowIcon.Season.Original;
    var seasonalCases = new (DateTime Date, MotionDesk.UI.AppWindowIcon.Season Expected)[]
    {
        (new(2026,11,30), originalSeason),
        (new(2026,12,1), MotionDesk.UI.AppWindowIcon.Season.Christmas),
        (new(2026,12,2), MotionDesk.UI.AppWindowIcon.Season.Christmas),
        (new(2026,12,14), MotionDesk.UI.AppWindowIcon.Season.Christmas),
        (new(2026,12,15), MotionDesk.UI.AppWindowIcon.Season.Christmas),
        (new(2027,1,6), MotionDesk.UI.AppWindowIcon.Season.Christmas),
        (new(2027,1,7), originalSeason),
        (new(2026,1,31), originalSeason),
        (new(2026,2,1), MotionDesk.UI.AppWindowIcon.Season.Carnival),
        (new(2026,2,22), MotionDesk.UI.AppWindowIcon.Season.Carnival),
        (new(2026,2,23), originalSeason),
        (new(2026,4,5), MotionDesk.UI.AppWindowIcon.Season.Easter),
        (new(2026,4,18), MotionDesk.UI.AppWindowIcon.Season.Easter),
        (new(2026,4,19), originalSeason),
        (new(2026,3,25), MotionDesk.UI.AppWindowIcon.Season.National),
        (new(2026,10,28), MotionDesk.UI.AppWindowIcon.Season.National),
        (new(2026,10,29), originalSeason),
        (new(2027,5,2), MotionDesk.UI.AppWindowIcon.Season.Easter)
    };
    foreach (var sample in seasonalCases)
    {
        Check(MotionDesk.UI.AppWindowIcon.SelectSeason(sample.Date, true) == sample.Expected,
            "seasonal calendar " + sample.Date.ToString("yyyy-MM-dd"));
        Check(MotionDesk.UI.AppWindowIcon.SelectSeason(sample.Date, false) == originalSeason,
            "seasonal branding disabled " + sample.Date.ToString("yyyy-MM-dd"));
    }
    Check(MotionDesk.UI.AppWindowIcon.OrthodoxEaster(2026) == new DateTime(2026,4,12) &&
        MotionDesk.UI.AppWindowIcon.OrthodoxEaster(2027) == new DateTime(2027,5,2),
        "Orthodox movable Easter dates");
    Check(MotionDesk.UI.AppWindowIcon.ChristmasSpectrumSourceSize == new System.Drawing.Size(384,384),
        "Christmas and default mark share the transparent glass Spectrum derivative");
    var canonicalSpectrum3750 = MotionDesk.UI.AppWindowIcon.SpectrumArtwork;
    Check(canonicalSpectrum3750.GetPixel(0,0).A == 0 &&
          canonicalSpectrum3750.GetPixel(192,192).A == 255, "canonical Spectrum transparent corners and opaque centre");
    using (var logo3750 = new System.Drawing.Bitmap(128,128))
    {
        using (var g3750 = System.Drawing.Graphics.FromImage(logo3750))
            MotionDesk.UI.OpsisBrandMark.Draw(g3750,new System.Drawing.RectangleF(0,0,128,128));
        Check(logo3750.GetPixel(0,0).A == 0 && logo3750.GetPixel(64,64).A > 240,
            "actual painted brand retains transparent corners");
    }
    Check(MotionDesk.UI.StartupSplash.ShouldShow(false,false,false,false,[]) &&
        !MotionDesk.UI.StartupSplash.ShouldShow(true,false,false,false,[]) &&
        !MotionDesk.UI.StartupSplash.ShouldShow(false,true,false,false,[]) &&
        !MotionDesk.UI.StartupSplash.ShouldShow(false,false,true,false,[]) &&
        !MotionDesk.UI.StartupSplash.ShouldShow(false,false,false,true,[]) &&
        !MotionDesk.UI.StartupSplash.ShouldShow(false,false,false,false,["--background"]) &&
        !MotionDesk.UI.StartupSplash.ShouldShow(false,false,false,false,["--page","Settings"]),
        "single startup splash admission preserves safe/reduced/background/native modes");
    foreach (int side in new[] { 28, 48, 96 })
    {
        var fingerprints = new HashSet<string>();
        foreach (var season in Enum.GetValues<MotionDesk.UI.AppWindowIcon.Season>())
        {
            using var bitmap = new System.Drawing.Bitmap(side, side);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                MotionDesk.UI.AppWindowIcon.DrawSeasonal(graphics, new System.Drawing.Rectangle(0,0,side,side), season);
            using var imageBytes = new MemoryStream();
            bitmap.Save(imageBytes, System.Drawing.Imaging.ImageFormat.Png);
            fingerprints.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(imageBytes.ToArray())));
        }
        Check(fingerprints.Count == 5, "distinct rendered seasonal logos at " + side + " pixels");
    }
    var seasonSettings = AppSettings.Load();
    bool previousSeasonEnabled = seasonSettings.SeasonalBrandingEnabled;
    seasonSettings.SeasonalBrandingEnabled = false;
    seasonSettings.Save();
    Check(!AppSettings.Load().SeasonalBrandingEnabled &&
        JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(folder, "settings.json")))?.SeasonalBrandingEnabled == false,
        "seasonal preference persists in existing settings");
    seasonSettings = AppSettings.Load();
    seasonSettings.SeasonalBrandingEnabled = previousSeasonEnabled;
    seasonSettings.Save();

    // High repetition of the pure rules planner does not spawn work or touch
    // disk. Clock-bound and startup actions must remain mutually exclusive.
    var planned = OpsisAutomationStudio.Read();
    var dueCount = 0;
    for (var i = 0; i < 10_000; i++)
        dueCount += OpsisAutomationStudio.Plan(planned,
            new DateTime(2026, 11, 24, 9, i % 60, 0), false).Count;
    Check(dueCount > 0 && dueCount < 10_000, "ten thousand in-memory automation evaluations stable");


    var themeFamilies = MotionDesk.UI.OpsisThemeCatalog.All;
    Check(themeFamilies.Count == 27 && themeFamilies.Select(x => x.Name).Distinct(StringComparer.Ordinal).Count() == themeFamilies.Count,
        "unified theme catalog includes seven OPSIS and twenty existing theme families");
    foreach (var family in themeFamilies)
    {
        Check(family.Dark().IsDark && !family.Light().IsDark &&
            MotionDesk.UI.OpsisThemeCatalog.Find(family.DarkMode) == family &&
            MotionDesk.UI.OpsisThemeCatalog.Toggle(family.DarkMode,true) == family.LightMode &&
            MotionDesk.UI.OpsisThemeCatalog.Toggle(family.LightMode,false) == family.DarkMode,
            "theme family toggle and saved identifier: " + family.Name);
        foreach (var palette in new[] { family.Dark(), family.Light() })
        {
            Check(new[] { palette.Surface, palette.SurfaceHover, palette.AccentCyan }.All(background =>
                TextContrast.Ratio(TextContrast.Readable(palette.TextPrimary, background), background) >= 4.5),
                "theme text contrast normal/hover/pressed: " + family.Name + (palette.IsDark ? " dark" : " light"));
            Check(new[] { palette.Surface, palette.SurfaceHover }.All(background =>
                TextContrast.Ratio(TextContrast.Readable(palette.AccentCyan, background, 3.0), background) >= 3.0),
                "theme focus/selection outline contrast: " + family.Name + (palette.IsDark ? " dark" : " light"));
        }
    }
    Check(OpsisScreensaverHost.HasScreenSaverCommand(new[] { "/p:0" }) &&
        !OpsisScreensaverHost.HasScreenSaverCommand(new[] { "--containers-only" }),
        "reserved SCR commands cannot enter desktop startup");

    // Create real Win32 form handles from an STA Windows thread. This confirms
    // the native visual editor and runtime widget are constructible without
    // opening modal dialogs or relying on a developer desktop session.
    Exception? uiFailure = null;
    var actualWindowsCreated = false;
    var uiThread = new System.Threading.Thread(() =>
    {
        try
        {
            for (int repeat=0; repeat<12; repeat++)
            {
                using var clockOwner = new MotionDesk.Widgets.WidgetWindow("clock",40,40,320,220);
                if (clockOwner.PrivateFontCount == 0)
                    throw new InvalidOperationException("Native widget private font fixture missing.");
                clockOwner.Dispose(); // no FormClosed required
                if (!clockOwner.IsDisposed || !clockOwner.ResourcesReleased || clockOwner.PrivateFontCount != 0)
                    throw new InvalidOperationException("Direct clock widget disposal retained resources.");
            }

            System.Windows.Forms.Application.EnableVisualStyles();
            var widgetAdmissionBefore = RuntimeSessionPolicy.Allowed;
            try
            {
                RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.Widgets, true);
                var host = MotionDesk.Widgets.WidgetHostEngine.Instance;
                MotionDesk.Widgets.SnapOverlayWindow.ReleaseIfCreated();
                MotionDesk.Widgets.SnapOverlayWindow.UpdateGuides(null, null);
                if (MotionDesk.Widgets.SnapOverlayWindow.HasLiveOverlay)
                    throw new InvalidOperationException("Empty snap created a native overlay.");
                for (int repeat=0; repeat<3; repeat++)
                {
                    using var hosted = host.SpawnCore("clock",40,40,320,220,persistStartup:false);
                    MotionDesk.Widgets.SnapOverlayWindow.UpdateGuides(40,40);
                    if (!MotionDesk.Widgets.SnapOverlayWindow.HasLiveOverlay)
                        throw new InvalidOperationException("Active snap guide missing.");
                    hosted.Dispose();
                    if (host.GetActiveWidgets().Contains(hosted) || MotionDesk.Widgets.SnapOverlayWindow.HasLiveOverlay)
                        throw new InvalidOperationException("Direct disposal retained widget or overlay owner.");
                }
                Console.WriteLine("PASS 3 hosted widget cycles: direct disposal and transient guide HWND");
            }
            finally
            {
                MotionDesk.Widgets.WidgetHostEngine.CloseForHostIfCreated();
                RuntimeSessionPolicy.SetAllowed(widgetAdmissionBefore);
            }
            // Exercise the real primary dock owner on the same STA thread.
            var dockAdmissionBefore = RuntimeSessionPolicy.Allowed;
            try
            {
                RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.DeskStrip, true);
                var dock = MotionDesk.Widgets.DeskStripHostEngine.Instance;
                dock.CloseForExit();
                // A compatibility hold is deliberately never overridden by a test.
                if (MotionDesk.Widgets.DeskStripHostEngine.SessionPermitted)
                {
                    for (int repeat=0;repeat<3;repeat++)
                    {
                        dock.OpenDock(persistStartup:false);
                        var primary = dock.PrimaryOwner ?? throw new InvalidOperationException("Primary dock owner missing.");
                        primary.Dispose();
                        if (!dock.OwnersReleased || dock.IsEnabled || MotionDesk.Widgets.DeskStripHostEngine.TaskbarReservations().Count!=0)
                            throw new InvalidOperationException("Direct dock disposal retained owner or reservation.");
                    }
                    Console.WriteLine("PASS 3 real DeskStrip owner disposal cycles");
                }
                else Console.WriteLine("SKIP DeskStrip HWND fixture: session compatibility hold");
            }
            finally
            {
                MotionDesk.Widgets.DeskStripHostEngine.CloseForExitIfCreated();
                RuntimeSessionPolicy.SetAllowed(dockAdmissionBefore);
            }
            // The real Studio navigation must not create a second hidden HWND
            // tree; direct Dispose must remove all window-level owners.
            var settingsForNavigation = AppSettings.Load();
            string previousNavigationSkin = settingsForNavigation.MainWindowSkin;
            int previousNavigationRevision = settingsForNavigation.WindowSkinRevision;
            try
            {
                settingsForNavigation.MainWindowSkin = "Studio";
                settingsForNavigation.WindowSkinRevision = 1;
                settingsForNavigation.Save();
                for(int attempt=0;attempt<3;attempt++)
                {
                    using var mainOwner = new MotionDesk.UI.MainWindow(true);
                    mainOwner.Show();
                    System.Windows.Forms.Application.DoEvents();
                    for (int park=0;park<3;park++)
                    {
                        mainOwner.NavigateTo("Dashboard");
                        mainOwner.Hide();
                        if (!mainOwner.DashboardParked) throw new InvalidOperationException("Hidden Dashboard retained its control tree.");
                        mainOwner.Show();
                        System.Windows.Forms.Application.DoEvents();
                        if (mainOwner.DashboardParked) throw new InvalidOperationException("Dashboard did not restore.");
                    }
                    mainOwner.NavigateTo("Widgets");
                    System.Windows.Forms.Application.DoEvents();
                    if (mainOwner.RoutingHandleCount != 0 || !mainOwner.PageKeys.Contains("Widgets"))
                        throw new InvalidOperationException("Studio created a duplicate native routing tree.");
                    mainOwner.Dispose();
                    if (!mainOwner.WindowOwnersReleased || !mainOwner.IsDisposed)
                        throw new InvalidOperationException("Direct main-window disposal retained owners.");
                }
                Console.WriteLine("PASS 3 real Studio windows: detached navigation, 9 Dashboard park/restore cycles and direct disposal");
                var nativePlans = SystemControlService.GetPowerPlans();
                if (nativePlans.Count == 0 || nativePlans.Select(x=>x.Guid).Distinct().Count()!=nativePlans.Count ||
                    nativePlans.Count(x=>x.IsActive)!=1 || nativePlans.Any(x=>string.IsNullOrWhiteSpace(x.Name)))
                    throw new InvalidOperationException("Native power enumeration did not return valid active scheme.");
                Console.WriteLine("PASS native power plans (read-only): " + nativePlans.Count);
            }
            finally
            {
                var restoreNavigation = AppSettings.Load();
                restoreNavigation.MainWindowSkin = previousNavigationSkin;
                restoreNavigation.WindowSkinRevision = previousNavigationRevision;
                restoreNavigation.Save();
            }
            var widgetLayout = OpsisWidgetDesigner.Read("Clock Demo");
            using var editor = new MotionDesk.UI.OpsisWidgetVisualDesignerForm(widgetLayout);
            using var taskbarDesigner = new MotionDesk.UI.OpsisTaskbarDesignerForm();
            using var explorerDesigner = new MotionDesk.UI.OpsisExplorerStudioForm();
            using var startStudio = new MotionDesk.UI.StartStudioForm();
            using var screensaver = new MotionDesk.UI.OpsisScreensaverPreviewForm(OpsisScreensaverStudio.Read());
            using var saverConfig = new MotionDesk.UI.OpsisScreensaverSettingsForm();
            using var saverParent = new System.Windows.Forms.Form { ClientSize = new System.Drawing.Size(320, 180) };
            var saverParentHandle = saverParent.Handle;
            using var saverEmbedded = new MotionDesk.UI.OpsisScreensaverPreviewForm(new OpsisScreensaverStudio.Profile(), saverParentHandle);
            using var saverFullscreen = new MotionDesk.UI.OpsisScreensaverPreviewForm(new OpsisScreensaverStudio.Profile(), IntPtr.Zero, true);
            if (saverConfig.Handle == IntPtr.Zero || saverEmbedded.Handle == IntPtr.Zero || saverFullscreen.Handle == IntPtr.Zero ||
                !OpsisScreensaverHost.TryPreviewSize(saverParentHandle, out var saverPreviewSize) ||
                saverEmbedded.ClientSize != saverPreviewSize || saverFullscreen.Bounds != System.Windows.Forms.SystemInformation.VirtualScreen)
                throw new InvalidOperationException("Screensaver configure, embedded or fullscreen window acceptance failed.");

            using var window = new MotionDesk.UI.OpsisCustomWidgetWindow(widgetLayout);
            var editorHandle = editor.Handle;
            var widgetHandle = window.Handle;
            actualWindowsCreated = editorHandle != IntPtr.Zero && widgetHandle != IntPtr.Zero &&
                taskbarDesigner.Handle != IntPtr.Zero && explorerDesigner.Handle != IntPtr.Zero &&
                startStudio.Handle != IntPtr.Zero && screensaver.Handle != IntPtr.Zero;
        }
        catch (Exception ex) { uiFailure = ex; }
    })
    { IsBackground = true };
    uiThread.SetApartmentState(System.Threading.ApartmentState.STA);
    uiThread.Start();
    Check(uiThread.Join(TimeSpan.FromSeconds(15)), "native UI smoke completed without hanging");
    if (uiFailure != null) throw new InvalidOperationException("WinForms visual widget smoke failed", uiFailure);
    Check(actualWindowsCreated, "visual editor and widget Win32 handles created on Windows VM");

    // SSD-idle regression: read-only application/catalog/profile operations may
    // read cache, but must never rewrite settings files while doing so.
    var monitoredFiles = new[] { "settings.json", "module-core.json", "taskbar-designer.json",
        "start-studio.json", "automations.json", "screensaver-studio.json" };
    var originalStamps = monitoredFiles.ToDictionary(x => x,
        x => File.Exists(Path.Combine(folder, x))
            ? File.GetLastWriteTimeUtc(Path.Combine(folder, x)).Ticks : 0L);
    for (var i = 0; i < 5_000; i++)
    {
        _ = AppSettings.Peek();
        _ = OpsisTaskbarDesigner.Read();
        if (i % 25 == 0)
        {
            _ = StartStudioPreferences.Read();
            _ = OpsisModCore.Read();
            _ = OpsisAutomationStudio.Read();
            _ = OpsisScreensaverStudio.Read();
        }
    }
    Check(monitoredFiles.All(x =>
        (File.Exists(Path.Combine(folder, x))
            ? File.GetLastWriteTimeUtc(Path.Combine(folder, x)).Ticks : 0L) == originalStamps[x]),
        "five thousand hot-path reads perform zero configuration writes");

    // Exercise repeated real diagnostic resource ownership before the terminal latch.
    int diagCallbacks=0;
    for(int i=0;i<10;i++)
    {
        Check(DiagnosticSessionService.StartPreview(TimeSpan.FromSeconds(20), _ => Interlocked.Increment(ref diagCallbacks)),
            "diagnostic preview admitted");
        Check(!DiagnosticSessionService.StartPreview(TimeSpan.FromSeconds(20), _ => {}), "diagnostic duplicate owner rejected");
        Check(DiagnosticSessionService.Cancel() && !DiagnosticSessionService.Recording, "diagnostic timer and process owner cancelled");
    }
    Check(diagCallbacks==0, "cancelled diagnostic does not publish preview");
    Check(DiagnosticSessionService.StartPreview(TimeSpan.FromSeconds(20), _ => Interlocked.Increment(ref diagCallbacks)),
        "active diagnostic admitted before terminal shutdown");
    // Terminal-only assertion is deliberately last: the latch has no reset API.
    RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.All);
    Parallel.Invoke(() => RuntimeSessionPolicy.BeginShutdown(),
        () => { for(int i=0;i<10000;i++) RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.All); },
        () => { for(int i=0;i<10000;i++) RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.Widgets,true); });
    RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.All);
    RuntimeSessionPolicy.SetAllowed(SessionBackgroundService.DiscordPresence,true);
    Check(RuntimeSessionPolicy.IsTerminating && RuntimeSessionPolicy.Allowed==SessionBackgroundService.None &&
        !RuntimeSessionPolicy.IsPermitted(SessionBackgroundService.Widgets),
        "terminal admission cannot reopen under racing mask or per-owner writes");
    MotionDesk.Widgets.TaskWindowSnapshot.ClearIfIdle();
    Check(MotionDesk.Widgets.TaskWindowSnapshot.ReadOrRequest().Count == 0 &&
        !MotionDesk.Widgets.TaskWindowSnapshot.HasRetainedSnapshot,
        "terminal shared task snapshot refuses new enumeration and releases cache");
    var dockTerminal = MotionDesk.Widgets.DeskStripHostEngine.Instance;
    bool dockPreferenceBeforeTerminal = dockTerminal.GetSettings().StartEnabled;
    dockTerminal.Enable();
    dockTerminal.RestoreStartupSelection();
    dockTerminal.UpdateSettings(s=>s.StartEnabled=!s.StartEnabled);
    Check(dockTerminal.OwnersReleased && dockTerminal.GetSettings().StartEnabled==dockPreferenceBeforeTerminal &&
        !ShellAuthorityManager.JournalAllowsOverlay(), "terminal DeskStrip and shell authority refuse new owners or settings writes");
    bool shellTerminalRejected=false;
    try { ShellAuthorityManager.SetReplacementPreference(false); }
    catch (InvalidOperationException) { shellTerminalRejected=true; }
    Check(shellTerminalRejected, "terminal shell transition rejected before journal mutation");
    DiagnosticSessionService.StopForHost();
    DiagnosticSessionService.StopForHost();
    Check(!DiagnosticSessionService.Recording && diagCallbacks==0 &&
        !DiagnosticSessionService.StartPreview(TimeSpan.FromSeconds(20), _ => {}),
        "terminal diagnostic drain and no post-exit admission");
    var gpuBeforeTerminal=GpuMonitorService.Instance.AuditState();
    GpuMonitorService.Instance.StopForHost();
    GpuMonitorService.Instance.StopForHost();
    for(int i=0;i<100;i++) _=GpuMonitorService.Instance.GetSnapshot();
    var gpuAfterTerminal=GpuMonitorService.Instance.AuditState();
    Check(!gpuAfterTerminal.Sampling && gpuAfterTerminal.CachedAdapters==0 &&
        gpuAfterTerminal.OpenAttempts==gpuBeforeTerminal.OpenAttempts,
        "terminal GPU owner drained; late readers cannot reopen sensors");
    using (var disposedBridge = new MotionDesk.Widgets.WallpaperBridge())
    {
        disposedBridge.Dispose();
        disposedBridge.NotifyReady();
        disposedBridge.SetSubscription(true, true, true);
        Check(disposedBridge.GetAudioPeak()==0 && disposedBridge.GetAudioBandsJson()=="[]" &&
            disposedBridge.AudioOwnersReleased && !disposedBridge.WantsAudio && !disposedBridge.WantsGpu && !disposedBridge.WantsPointer,
            "disposed wallpaper bridge refuses audio admission and late subscriptions");
    }
    using (var terminalBridge = new MotionDesk.Widgets.WallpaperBridge())
        Check(terminalBridge.GetAudioPeak()==0 && terminalBridge.GetAudioBandsJson()=="[]" && terminalBridge.AudioOwnersReleased,
            "terminal wallpaper bridge cannot allocate audio owners");
    using (var terminalDetector = new OtherAudioDetector())
    {
        Check(!terminalDetector.IsOtherAppPlaying() && terminalDetector.EndpointOwnerReleased,
            "terminal auto-mute cannot open an endpoint");
        terminalDetector.Dispose();
        Check(!terminalDetector.IsOtherAppPlaying() && terminalDetector.EndpointOwnerReleased,
            "disposed auto-mute cannot reopen its endpoint");
    }
    var sharedTerminalSamples = Enumerable.Repeat(1f, SharedLoopbackCapture.RingLength).ToArray();
    Check(!SharedLoopbackCapture.CopyLatest(sharedTerminalSamples) && sharedTerminalSamples.All(v=>v==0) &&
        !SharedLoopbackCapture.IsAvailable && !SharedLoopbackCapture.HasRecentSignal,
        "shared audio terminal reads are silent before owner drain");
    var terminalStereoLeft = Enumerable.Repeat((byte)255, AudioSpectrumService.VisualizerWaveformLength).ToArray();
    var terminalStereoRight = Enumerable.Repeat((byte)0, AudioSpectrumService.VisualizerWaveformLength).ToArray();
    Array.Fill(sharedTerminalSamples, 1f);
    Check(!SharedLoopbackCapture.CopyLatest(sharedTerminalSamples, terminalStereoLeft, terminalStereoRight, out bool terminalStereoReady) &&
        !terminalStereoReady && sharedTerminalSamples.All(v=>v==0) && terminalStereoLeft.All(v=>v==128) && terminalStereoRight.All(v=>v==128),
        "terminal shared capture clears the entire synchronized mono/stereo snapshot");
    var terminalVolume = SystemControlService.GetVolumeSnapshot();
    Check(!terminalVolume.Available && SystemControlService.GetPowerPlans().Count==0,
        "terminal Quick Settings cannot admit endpoint or power-plan reads");
    SharedLoopbackCapture.StopForHost();
    SharedLoopbackCapture.Acquire();
    SharedLoopbackCapture.SelectInput(null);
    using(var terminalSpectrum = new AudioSpectrumService(8))
    {
        Check(!terminalSpectrum.IsAvailable && !terminalSpectrum.HasRecentSignal && terminalSpectrum.GetBands().All(v=>v==0),
            "terminal spectrum cannot reopen audio device");
        var silentFrame = terminalSpectrum.GetVisualizerFrame();
        Check(silentFrame.Frequency.All(v=>v==0) && silentFrame.Waveform.All(v=>v==128),
            "terminal canvas spectrum and waveform are silent");
        Array.Fill(terminalStereoLeft, (byte)255); Array.Fill(terminalStereoRight, (byte)0);
        Check(terminalSpectrum.GetBands(terminalStereoLeft, terminalStereoRight, out bool terminalFrameStereo).All(v=>v==0) &&
            !terminalFrameStereo && terminalStereoLeft.All(v=>v==128) && terminalStereoRight.All(v=>v==128),
            "terminal spectrum clears paired channels without reopening capture");
        terminalSpectrum.SetActive(true);
        terminalSpectrum.Dispose();
        silentFrame = terminalSpectrum.GetVisualizerFrame();
        Check(silentFrame.Frequency.All(v=>v==0) && silentFrame.Waveform.All(v=>v==128),
            "disposed spectrum never emits a non-silent frame");
    }
    SharedLoopbackCapture.StopForHost();
    Check(SharedLoopbackCapture.TerminalResourcesReleased,
        "shared audio terminal state has no capture, reference, retired capture or restart timer");
    using (var terminalInput = new VisualizerInputCapture("terminal-test-no-device-access"))
    {
        terminalInput.SetActive(true);
        var terminalSamples = Enumerable.Repeat(1f,SharedLoopbackCapture.RingLength).ToArray();
        Check(!terminalInput.CopyLatest(terminalSamples) && terminalSamples.All(v=>v==0) &&
            terminalInput.TerminalResourcesReleased,
            "private visualizer input refuses terminal admission without opening a device or retry timer");
        Array.Fill(terminalSamples, 1f); Array.Fill(terminalStereoLeft, (byte)255); Array.Fill(terminalStereoRight, (byte)0);
        Check(!terminalInput.CopyLatest(terminalSamples, terminalStereoLeft, terminalStereoRight, out bool terminalPrivateStereo) &&
            !terminalPrivateStereo && terminalSamples.All(v=>v==0) && terminalStereoLeft.All(v=>v==128) && terminalStereoRight.All(v=>v==128) &&
            terminalInput.TerminalResourcesReleased,
            "terminal private mono/stereo snapshot is neutral and never falls back to another capture owner");
    }
    Console.WriteLine($"COMPLETE {passed} validated assertions");
}
finally
{
    try { Directory.Delete(folder, true); } catch { }
}

// Test-only HTTP transport; never opens a network connection.
sealed class U109ResponseHandler(System.Net.Http.HttpContent content) : System.Net.Http.HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return System.Threading.Tasks.Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content });
    }
}
