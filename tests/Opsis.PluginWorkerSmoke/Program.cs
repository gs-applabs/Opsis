using System.Diagnostics;
using System.Text.Json;
using MotionDesk.Services;
if(args.Length!=3) return 2;
string exe=Path.GetFullPath(args[0]), fixture=Path.GetFullPath(args[1]), report=Path.GetFullPath(args[2]);
string root=Path.Combine(Path.GetTempPath(),"opsis-worker-vm-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var results=new List<object>();
try
{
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
        int pid=worker.WorkerPid;
        if(pid==0 || pid==Environment.ProcessId || File.ReadAllText(Path.Combine(folder,"started.txt"))!=pid.ToString())
            throw new Exception("Worker did not execute in separate process.");
        using var child=Process.GetProcessById(pid);
        if(AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="Opsis.WorkerFixturePlugin")) throw new Exception("Fixture loaded into test host.");
        var clock=Stopwatch.StartNew();
        if(mode=="normal")
        {
            worker.Pause(); worker.Resume(); worker.Refresh(); worker.Stop();
            if(!File.Exists(Path.Combine(folder,"stopped.txt"))) throw new Exception("Graceful stop not received.");
        }
        else
        {
            bool failed=false;
            try { worker.Refresh(); } catch { failed=true; }
            if(!failed) throw new Exception("Crash/hang not detected.");
        }
        if(!child.WaitForExit(5000) || worker.WorkerPid!=0 || clock.Elapsed>TimeSpan.FromSeconds(15))
            throw new Exception("Worker did not terminate in bounded time.");
        results.Add(new {mode,pid,hostPid=Environment.ProcessId,elapsedMs=clock.ElapsedMilliseconds,passed=true});
    }
    File.WriteAllText(report,JsonSerializer.Serialize(new {passed=true,results},new JsonSerializerOptions{WriteIndented=true}));
    return 0;
}
catch(Exception ex)
{
    File.WriteAllText(report,JsonSerializer.Serialize(new {passed=false,error=ex.ToString(),results}));
    return 1;
}
finally { try { Directory.Delete(root,true); } catch { } }
