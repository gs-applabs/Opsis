using System.Diagnostics;
using System.Text.Json;
using MotionDesk.Services;
// Subprocess deliberately exits without Stop/Dispose to prove job-handle cleanup.
if(args.Length==4 && args[0]=="--abandon")
{
    string app=Path.GetFullPath(args[1]), package=Path.GetFullPath(args[2]);
    var manifest=PluginCapabilityManifest.ReadWorker(package)!;
    var orphan=new IsolatedPluginWorker(package,manifest,PluginTrust.HashFolder(package),app);
    orphan.Start();
    File.WriteAllText(args[3],orphan.WorkerPid.ToString());
    _ = Task.Run(() => { try { orphan.Refresh(); } catch { } });
    if(!SpinWait.SpinUntil(()=>File.Exists(Path.Combine(package,"hung.txt")),1500))
        Environment.Exit(74);
    Environment.Exit(73);
}
if(args.Length!=3) return 2;
string exe=Path.GetFullPath(args[0]), fixture=Path.GetFullPath(args[1]), report=Path.GetFullPath(args[2]);
string root=Path.Combine(Path.GetTempPath(),"opsis-worker-vm-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var results=new List<object>();
object? admissionIdle=null; // outside the 11 workflow-counted worker scenarios; any failure fails the run
try
{
    // MemoryStream fixtures exercise the production negotiation code; the real
    // worker scenarios below additionally exercise both ends over named pipes.
    using (var host = new MemoryStream(new byte[] {0,0,IsolatedPluginWorker.ProtocolVersion}))
    {
        await IsolatedPluginWorker.NegotiateHostProtocolAsync(host, CancellationToken.None);
        if (!host.ToArray().SequenceEqual(new byte[] {8,IsolatedPluginWorker.ProtocolVersion,IsolatedPluginWorker.ProtocolVersion}))
            throw new Exception("Unexpected SDK2 host negotiation frame.");
    }
    using (var child = new MemoryStream(new byte[] {8,IsolatedPluginWorker.ProtocolVersion,0}))
    {
        await IsolatedPluginWorker.NegotiateChildProtocolAsync(child, CancellationToken.None);
        if (child.ToArray()[2] != IsolatedPluginWorker.ProtocolVersion)
            throw new Exception("Missing SDK2 child version acknowledgement.");
    }
    foreach (byte response in new byte[] {0, 2, 255})
    {
        using var badHost = new MemoryStream(new byte[] {0,0,response});
        bool denied = false;
        try { await IsolatedPluginWorker.NegotiateHostProtocolAsync(badHost, CancellationToken.None); }
        catch (InvalidDataException) { denied = true; }
        if (!denied) throw new Exception("Host accepted mismatched SDK2 worker protocol.");
    }
    foreach (var frame in new byte[][] {new byte[] {1,1,0}, new byte[] {8,2,0}, new byte[] {8,255,0}})
    {
        using var badChild = new MemoryStream(frame);
        bool denied = false;
        try { await IsolatedPluginWorker.NegotiateChildProtocolAsync(badChild, CancellationToken.None); }
        catch (InvalidDataException) { denied = true; }
        if (!denied || badChild.ToArray()[2] != 0)
            throw new Exception("Child acknowledged incompatible SDK2 host protocol.");
    }
    Environment.SetEnvironmentVariable("OPSIS_SDK2_DIAGNOSTICS", "1");
    var sessionIds = new HashSet<string>();
    foreach(string mode in new[]{"normal","crash","hang"})
    {
        string folder=Path.Combine(root,mode); Directory.CreateDirectory(folder);
        string entry="Opsis.WorkerFixturePlugin.dll";
        File.Copy(fixture,Path.Combine(folder,entry));
        File.WriteAllText(Path.Combine(folder,"opsis-sdk.json"),JsonSerializer.Serialize(new {schemaVersion=2,minApi=2,maxApi=2,execution="isolated-worker",surface="headless",id="fixture.sdk2",name="SDK2 VM fixture",version="1.0.0",entrypoint=entry}));
        File.WriteAllText(Path.Combine(folder,"mode.txt"),mode);
        var declaration=PluginCapabilityManifest.ReadWorker(folder)!;
        using var worker=new IsolatedPluginWorker(folder,declaration,PluginTrust.HashFolder(folder),exe);
        worker.Start();
        string session=worker.DiagnosticSessionId ?? throw new Exception("Missing SDK2 diagnostic session.");
        if(!sessionIds.Add(session)) throw new Exception("SDK2 diagnostic session was reused.");
        int pid=worker.WorkerPid;
        if(pid==0 || pid==Environment.ProcessId || File.ReadAllText(Path.Combine(folder,"started.txt"))!=pid.ToString())
            throw new Exception("Worker did not execute in separate process.");
        using var child=Process.GetProcessById(pid);
        if(AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Opsis.WorkerFixturePlugin")) throw new Exception("Fixture loaded into test host.");
        var clock=Stopwatch.StartNew();
        if(mode=="normal")
        {
            await worker.CommandAsync(3); await worker.CommandAsync(4); await worker.CommandAsync(5); worker.Stop();
            if(!File.Exists(Path.Combine(folder,"stopped.txt"))) throw new Exception("Graceful stop not received.");
        }
        else
        {
            bool failed=false;
            try { await worker.CommandAsync(5); } catch { failed=true; }
            if(!failed) throw new Exception("Crash/hang not detected.");
        }
        if(!child.WaitForExit(5000) || worker.WorkerPid!=0 || clock.Elapsed>TimeSpan.FromSeconds(15))
            throw new Exception("Worker did not terminate in bounded time.");
        string[] entries=File.ReadAllLines(Path.Combine(AppPaths.AppDataFolder,"plugins.log"));
        bool Stage(string stage) => entries.Any(line=>line.Contains("SDK2 session="+session+" stage="+stage, StringComparison.Ordinal));
        if(!Stage("starting") || !Stage("protocol-agreed") || !Stage("ready") ||
            !Stage("released") || worker.DiagnosticSessionId!=null ||
            (mode=="normal" && (!Stage("stop-requested") || !Stage("stopped"))) ||
            (mode=="hang" && !Stage("command-response-timeout")) ||
            (mode=="crash" && !Stage("command-failed") && !Stage("worker-exited")))
            throw new Exception("Incomplete correlated SDK2 lifecycle diagnostics: "+mode);
        results.Add(new {mode,pid,hostPid=Environment.ProcessId,elapsedMs=clock.ElapsedMilliseconds,protocol=IsolatedPluginWorker.ProtocolVersion,diagnostics=true,passed=true});
    }
    Environment.SetEnvironmentVariable("OPSIS_SDK2_DIAGNOSTICS", null);
    // Read back kernel limits on a live independent worker, without stress allocation.
    string limitsFolder=Path.Combine(root,"resource-limits"); Directory.CreateDirectory(limitsFolder);
    File.Copy(fixture,Path.Combine(limitsFolder,"Opsis.WorkerFixturePlugin.dll"));
    File.Copy(Path.Combine(root,"normal","opsis-sdk.json"),Path.Combine(limitsFolder,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(limitsFolder,"mode.txt"),"normal");
    var limitsManifest=PluginCapabilityManifest.ReadWorker(limitsFolder)!;
    using(var limitedWorker=new IsolatedPluginWorker(limitsFolder,limitsManifest,PluginTrust.HashFolder(limitsFolder),exe))
    {
        limitedWorker.Start();
        if(limitedWorker.DiagnosticSessionId!=null) throw new Exception("SDK2 diagnostics were not disabled by default.");
        int pid=limitedWorker.WorkerPid;
        var limits=limitedWorker.ReadJobLimits();
        if(pid==0 || (limits.Flags & 0x2108)!=0x2108 || limits.ProcessCount!=1 ||
            limits.CommitBytes!=IsolatedPluginWorker.MaximumCommittedBytes)
            throw new Exception("Worker Job Object resource limits not enforced in configuration.");
        await limitedWorker.CommandAsync(5);
        limitedWorker.Stop();
        results.Add(new {mode="resource-limits",pid,commitBytes=limits.CommitBytes,activeProcessLimit=limits.ProcessCount,passed=true});
    }
    // Parent process exits abruptly. Windows must close the worker Job Object.
    string abandon=Path.Combine(root,"abandon"); Directory.CreateDirectory(abandon);
    File.Copy(fixture,Path.Combine(abandon,"Opsis.WorkerFixturePlugin.dll"));
    File.Copy(Path.Combine(root,"normal","opsis-sdk.json"),Path.Combine(abandon,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(abandon,"mode.txt"),"hang");
    string pidFile=Path.Combine(abandon,"pid.txt");
    var launch=new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute=false,CreateNoWindow=true };
    if(Path.GetFileNameWithoutExtension(launch.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
        launch.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
    foreach(var arg in new[]{"--abandon",exe,abandon,pidFile}) launch.ArgumentList.Add(arg);
    using(var parent=Process.Start(launch) ?? throw new Exception("Abandon harness did not start."))
    {
        if(!parent.WaitForExit(20000)) { parent.Kill(true); throw new Exception("Abandon harness timeout."); }
        if(parent.ExitCode!=73 || !File.Exists(pidFile)) throw new Exception("Abandon harness failed.");
    }
    int abandonedPid=int.Parse(File.ReadAllText(pidFile));
    try
    {
        using var abandoned=Process.GetProcessById(abandonedPid);
        if(!abandoned.WaitForExit(5000)) { abandoned.Kill(true); throw new Exception("Worker survived host exit."); }
    }
    catch(ArgumentException) { } // PID already gone
    results.Add(new {mode="host-exit",pid=abandonedPid,passed=true});
    // Real PluginHost lifecycle, not only direct proxy calls.
    string asyncFolder=Path.Combine(root,"async-host"); Directory.CreateDirectory(asyncFolder);
    File.Copy(fixture,Path.Combine(asyncFolder,"Opsis.WorkerFixturePlugin.dll"));
    File.Copy(Path.Combine(root,"normal","opsis-sdk.json"),Path.Combine(asyncFolder,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(asyncFolder,"mode.txt"),"slow-start");
    var asyncManifest=PluginCapabilityManifest.ReadWorker(asyncFolder)!;
    using(var asyncWorker=new IsolatedPluginWorker(asyncFolder,asyncManifest,PluginTrust.HashFolder(asyncFolder),exe))
    {
        var host=new PluginHost();
        host.AddForTest(asyncWorker,false);
        var uiClock=Stopwatch.StartNew();
        host.StartAllForTest();
        if(uiClock.ElapsedMilliseconds>=1000) throw new Exception("Worker startup blocked the caller.");
        if(!SpinWait.SpinUntil(()=>asyncWorker.WorkerPid!=0,15000)) throw new Exception("Async worker failed to start.");
        int asyncPid=asyncWorker.WorkerPid;
        using var child=Process.GetProcessById(asyncPid);
        uiClock.Restart();
        host.StopAll();
        if(uiClock.ElapsedMilliseconds>=1000) throw new Exception("Worker stop blocked the caller.");
        if(!child.WaitForExit(10000) || !SpinWait.SpinUntil(()=>asyncWorker.WorkerPid==0,5000))
            throw new Exception("Async worker did not stop.");
        results.Add(new {mode="async-host",pid=asyncPid,passed=true});
    }
    // A hung worker cannot create unbounded queued work or block the caller.
    string queueFolder=Path.Combine(root,"command-queue"); Directory.CreateDirectory(queueFolder);
    File.Copy(fixture,Path.Combine(queueFolder,"Opsis.WorkerFixturePlugin.dll"));
    File.Copy(Path.Combine(root,"normal","opsis-sdk.json"),Path.Combine(queueFolder,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(queueFolder,"mode.txt"),"hang");
    var queueManifest=PluginCapabilityManifest.ReadWorker(queueFolder)!;
    using(var queuedWorker=new IsolatedPluginWorker(queueFolder,queueManifest,PluginTrust.HashFolder(queueFolder),exe))
    {
        queuedWorker.Start();
        int pid=queuedWorker.WorkerPid;
        using var child=Process.GetProcessById(pid);
        var clock=Stopwatch.StartNew();
        var pending=Enumerable.Range(0,IsolatedPluginWorker.MaximumPendingCommands).Select(_=>queuedWorker.CommandAsync(5)).ToArray();
        var rejected=queuedWorker.CommandAsync(5);
        if(clock.ElapsedMilliseconds>=1000 || !rejected.IsFaulted || !rejected.Exception!.GetBaseException().Message.Contains("queue is full"))
            throw new Exception("Worker command queue did not reject overflow immediately.");
        bool failed=false;
        try { await Task.WhenAll(pending); } catch { failed=true; }
        bool exited=child.WaitForExit(5000);
        if(!failed || pending.Any(t=>!t.IsFaulted) || !exited || queuedWorker.WorkerPid!=0)
            throw new Exception("Hung worker queue was not cleared: exited="+exited+
                ", pid="+queuedWorker.WorkerPid+", tasks="+string.Join(",",pending.Select(t=>t.Status+":"+
                (t.Exception?.GetBaseException().GetType().Name ?? "-"))));
        results.Add(new {mode="async-command-queue",pid,passed=true});
    }
    string eventsFolder=Path.Combine(root,"host-events"); Directory.CreateDirectory(eventsFolder);
    File.Copy(fixture,Path.Combine(eventsFolder,"Opsis.WorkerFixturePlugin.dll"));
    File.Copy(Path.Combine(root,"normal","opsis-sdk.json"),Path.Combine(eventsFolder,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(eventsFolder,"mode.txt"),"normal");
    var eventManifest=PluginCapabilityManifest.ReadWorker(eventsFolder)!;
    using(var eventWorker=new IsolatedPluginWorker(eventsFolder,eventManifest,PluginTrust.HashFolder(eventsFolder),exe))
    {
        eventWorker.Start();
        int pid=eventWorker.WorkerPid;
        var language=eventWorker.PublishHostEventAsync(new("language","el-GR"));
        var theme=eventWorker.PublishHostEventAsync(new("theme",null,true,Accent:123,Opacity:0.8));
        var hardware=eventWorker.PublishHostEventAsync(new("hardware","Balanced"));
        await Task.WhenAll(language,theme,hardware);
        if(!File.ReadAllLines(Path.Combine(eventsFolder,"events.txt")).SequenceEqual(new[]{"language:el-GR","theme:True:123","hardware:Balanced"}))
            throw new Exception("SDK2 host events did not arrive in FIFO order.");
        var invalid=eventWorker.PublishHostEventAsync(new("hardware","Unknown"));
        if(!invalid.IsFaulted || eventWorker.WorkerPid!=pid) throw new Exception("Invalid event was not rejected locally.");
        _=invalid.Exception;
        eventWorker.Stop();
        results.Add(new {mode="host-events",pid,passed=true});
    }
    string feedFolder=Path.Combine(root,"return-feed"); Directory.CreateDirectory(feedFolder);
    File.Copy(fixture,Path.Combine(feedFolder,"Opsis.WorkerFixturePlugin.dll"));
    File.WriteAllText(Path.Combine(feedFolder,"opsis-sdk.json"),JsonSerializer.Serialize(new {schemaVersion=2,minApi=2,maxApi=2,execution="isolated-worker",surface="headless",id="fixture.sdk2",name="SDK2 VM fixture",version="1.0.0",entrypoint="Opsis.WorkerFixturePlugin.dll",feedKey="fixture.news"}));
    File.WriteAllText(Path.Combine(feedFolder,"mode.txt"),"feed");
    var feedManifest=PluginCapabilityManifest.ReadWorker(feedFolder)!;
    using(var feedWorker=new IsolatedPluginWorker(feedFolder,feedManifest,PluginTrust.HashFolder(feedFolder),exe))
    {
        feedWorker.Start();
        int pid=feedWorker.WorkerPid;
        var items=await feedWorker.ReadFeedAsync();
        if(items.Count!=2 || items[0].Text!="First item" || items[0].Url!="https://example.com/news" ||
            items[1].Text!="Second item" || items[1].Url!=null || feedWorker.WorkerPid!=pid)
            throw new Exception("SDK2 data-only return feed failed validation.");
        feedWorker.Stop();
        bool denied=false;
        try { await feedWorker.ReadFeedAsync(); } catch(InvalidOperationException) { denied=true; }
        if(!denied) throw new Exception("Stopped worker accepted feed request.");
        results.Add(new {mode="return-feed",pid,passed=true});
    }
    // Same-session round trip through the real host consumer, not merely two independent proxy tests.
    string roundFolder=Path.Combine(root,"host-roundtrip"); Directory.CreateDirectory(roundFolder);
    File.Copy(fixture,Path.Combine(roundFolder,"Opsis.WorkerFixturePlugin.dll"));
    File.Copy(Path.Combine(feedFolder,"opsis-sdk.json"),Path.Combine(roundFolder,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(roundFolder,"mode.txt"),"roundtrip");
    var roundManifest=PluginCapabilityManifest.ReadWorker(roundFolder)!;
    using(var roundWorker=new IsolatedPluginWorker(roundFolder,roundManifest,PluginTrust.HashFolder(roundFolder),exe))
    {
        if(WindowsUpdateGuard.EvaluateStartup()) throw new Exception("Fresh isolated VM settings unexpectedly held.");
        var host=new PluginHost();
        roundWorker.Start();
        int pid=roundWorker.WorkerPid;
        host.AddForTest(roundWorker,true);
        if(!host.HasIsolatedFeed(roundWorker.Id) || !host.IsPluginActive(roundWorker.Id))
            throw new Exception("Host did not expose the active feed owner.");
        var initial=await host.ReadIsolatedFeedAsync(roundWorker.Id);
        if(initial.Count!=1 || initial[0].Text!="language:unset") throw new Exception("Unexpected initial state.");
        await roundWorker.PublishHostEventAsync(new("language","el-GR"));
        var result=await host.ReadIsolatedFeedAsync(roundWorker.Id);
        if(result.Count!=1 || result[0].Text!="language:el-GR" || roundWorker.WorkerPid!=pid)
            throw new Exception("Same-session host round trip failed.");
        using var child=Process.GetProcessById(pid);
        var terminalClock=Stopwatch.StartNew();
        host.StopAllForHost();
        if(terminalClock.ElapsedMilliseconds>9000 || roundWorker.WorkerPid!=0 || !child.HasExited)
            throw new Exception("Terminal plugin host did not drain its worker within the bounded wait.");
        host.StopAllForHost(); // repeated final shutdown is safe
        bool denied=false;
        try { await host.ReadIsolatedFeedAsync(roundWorker.Id); } catch(InvalidOperationException) { denied=true; }
        if(!denied || !child.WaitForExit(10000)) throw new Exception("Host did not revoke feed access at stop.");
        results.Add(new {mode="host-roundtrip",pid,hostPid=Environment.ProcessId,passed=true});
    }
    // A real private managed dependency must execute in the child, not merely
    // appear in manifest metadata. Tampering after approval must fail before launch.
    string dependencyFolder=Path.Combine(root,"verified-dependency"); Directory.CreateDirectory(dependencyFolder);
    const string dependencyName="Opsis.WorkerFixture.Dependency.dll";
    const string dependencyEntry="Opsis.WorkerFixturePlugin.dll";
    File.Copy(fixture,Path.Combine(dependencyFolder,dependencyEntry));
    string dependencyPath=Path.Combine(dependencyFolder,dependencyName);
    File.Copy(Path.Combine(Path.GetDirectoryName(fixture)!,dependencyName),dependencyPath);
    string dependencyVersion=System.Reflection.AssemblyName.GetAssemblyName(dependencyPath).Version!.ToString();
    string dependencyHash;
    using(var input=File.OpenRead(dependencyPath))
        dependencyHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
    File.WriteAllText(Path.Combine(dependencyFolder,"mode.txt"),"dependency");
    File.WriteAllText(Path.Combine(dependencyFolder,"opsis-sdk.json"),JsonSerializer.Serialize(new {
        schemaVersion=2,minApi=2,maxApi=2,execution="isolated-worker",surface="headless",
        id="fixture.sdk2",name="SDK2 dependency VM fixture",version="1.0.0",entrypoint=dependencyEntry,
        dependencies=new[]{new {file=dependencyName,minAssemblyVersion=dependencyVersion,
            maxAssemblyVersion=dependencyVersion,sha256=dependencyHash,requires=Array.Empty<string>()}}
    }));
    var dependencyManifest=PluginCapabilityManifest.ReadWorker(dependencyFolder)!;
    string approvedHash=PluginTrust.HashFolder(dependencyFolder);
    using(var dependencyWorker=new IsolatedPluginWorker(dependencyFolder,dependencyManifest,approvedHash,exe))
    {
        File.AppendAllText(dependencyPath,"tamper");
        bool denied=false;
        try { dependencyWorker.Start(); } catch(InvalidDataException) { denied=true; }
        if(!denied || dependencyWorker.WorkerPid!=0 || File.Exists(Path.Combine(dependencyFolder,"started.txt")))
            throw new Exception("Changed dependency was not rejected before worker activation.");
        File.Copy(Path.Combine(Path.GetDirectoryName(fixture)!,dependencyName),dependencyPath,true);
        dependencyWorker.Start();
        int pid=dependencyWorker.WorkerPid;
        string expected=pid.ToString()+"|"+Path.GetFullPath(dependencyPath);
        if(pid==0 || !string.Equals(File.ReadAllText(Path.Combine(dependencyFolder,"dependency-proof.txt")),expected,StringComparison.OrdinalIgnoreCase) ||
            AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Opsis.WorkerFixture.Dependency"))
            throw new Exception("Declared managed dependency did not execute from the worker package.");
        dependencyWorker.Stop();
        results.Add(new {mode="verified-dependency",pid,hostPid=Environment.ProcessId,tamperRejected=true,passed=true});
    }
    // Real admission path: nothing is loaded before approval, an approved but
    // disabled package stays idle, and changed bytes need a new approval.
    if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPSIS_APPDATA")))
        throw new Exception("Admission scenario requires an isolated OPSIS_APPDATA.");
    string admitFolder=Path.Combine(root,"admission"); Directory.CreateDirectory(admitFolder);
    string admitEntry=Path.Combine(admitFolder,"Opsis.WorkerFixturePlugin.dll");
    File.Copy(fixture,admitEntry);
    File.Copy(Path.Combine(root,"normal","opsis-sdk.json"),Path.Combine(admitFolder,"opsis-sdk.json"));
    File.WriteAllText(Path.Combine(admitFolder,"mode.txt"),"normal");
    string started=Path.Combine(admitFolder,"started.txt");
    bool Idle(PluginHost candidate) => !candidate.IsPluginActive("fixture.sdk2") && !File.Exists(started) &&
        candidate.Plugins.OfType<IsolatedPluginWorker>().All(w=>w.WorkerPid==0) &&
        !AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Opsis.WorkerFixturePlugin");
    var trust=new PluginTrust.Store(Path.Combine(root,"admission-trust.json"));
    var settings=AppSettings.Load();
    PluginHost.SetDisabledId(settings.DisabledPluginIds,"fixture.sdk2",true);
    settings.Save();
    var admitHost=new PluginHost { TrustStoreOverride=trust };
    if(admitHost.ConsiderFolder(admitFolder,false) || admitHost.Plugins.Count!=0 ||
        admitHost.PendingApprovals.Count!=1 || !Idle(admitHost))
        throw new Exception("Unapproved SDK2 package was not held for approval.");
    if(admitHost.ResolvePending(_=>true)!=1 || admitHost.Plugins.SingleOrDefault() is not IsolatedPluginWorker admitted)
        throw new Exception("Approved SDK2 package was not admitted as an isolated proxy.");
    await Task.Delay(1000);
    if(!Idle(admitHost)) throw new Exception("Disabled SDK2 package was loaded or started while idle.");
    admitHost.SetPluginEnabled(admitted.Id,true);
    if(!SpinWait.SpinUntil(()=>admitHost.IsPluginActive(admitted.Id),15000))
        throw new Exception("Enabled SDK2 package did not start.");
    int admittedPid=admitted.WorkerPid;
    using(var child=Process.GetProcessById(admittedPid))
    {
        admitHost.SetPluginEnabled(admitted.Id,false);
        if(!child.WaitForExit(10000) || !SpinWait.SpinUntil(()=>admitted.WorkerPid==0,5000))
            throw new Exception("Disabled SDK2 worker did not exit.");
    }
    admitHost.StopAll();
    File.Delete(started);
    File.AppendAllText(admitEntry,"tamper");
    var changedHost=new PluginHost { TrustStoreOverride=trust };
    if(changedHost.ConsiderFolder(admitFolder,false) || changedHost.Plugins.Count!=0 ||
        changedHost.PendingApprovals.Count!=1 || !Idle(changedHost))
        throw new Exception("Changed SDK2 package kept its earlier approval.");
    admissionIdle=new {pid=admittedPid,hostPid=Environment.ProcessId,passed=true};
    File.WriteAllText(report,JsonSerializer.Serialize(new {passed=true,results,admissionIdle},new JsonSerializerOptions{WriteIndented=true}));
    return 0;
}
catch(Exception ex)
{
    Console.Error.WriteLine(ex);
    File.WriteAllText(report,JsonSerializer.Serialize(new {passed=false,error=ex.ToString(),results}));
    return 1;
}
finally { try { Directory.Delete(root,true); } catch { } }
