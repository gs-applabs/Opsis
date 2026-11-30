using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OpsisNewsCrawler.Plugin.Abstractions;

namespace MotionDesk.Services;

// Fault containment for explicitly approved headless SDK2 plugins.
// This is NOT a security sandbox: worker uses the same Windows account.
internal sealed class IsolatedPluginWorker : IOpsisNewsCrawlerPlugin, IDisposable
{
    private readonly PluginCapabilityManifest.WorkerDeclaration _manifest;
    private readonly string _folder, _hash, _exe;
    private readonly object _gate = new();
    private Process? _process;
    private NamedPipeServerStream? _pipe;
    private SafeFileHandle? _job;
    public string Id => _manifest.Id;
    public string Name => _manifest.Name;
    public string Version => _manifest.Version;
    public event Action<string>? NavigationRequested { add { } remove { } }
    private int _workerPid;
    internal int WorkerPid => Volatile.Read(ref _workerPid);
    internal IsolatedPluginWorker(string folder, PluginCapabilityManifest.WorkerDeclaration manifest, string hash, string? exe=null)
    {
        _folder=folder; _manifest=manifest; _hash=hash;
        _exe=exe ?? Path.Combine(AppContext.BaseDirectory,"Opsis.exe");
    }

    private static async Task Send(Stream stream, byte command, CancellationToken token)
    {
        await stream.WriteAsync(new byte[]{command},token);
        await stream.FlushAsync(token);
    }
    private static async Task<byte> Receive(Stream stream, CancellationToken token)
    {
        var b=new byte[1]; await stream.ReadExactlyAsync(b,token); return b[0];
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_process != null) throw new InvalidOperationException("Worker already exists.");
            if (!string.Equals(PluginTrust.HashFolder(_folder),_hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Approved worker package changed.");
            try
            {
                string pipeName="Opsis.SDK2."+Guid.NewGuid().ToString("N");
                _pipe=new NamedPipeServerStream(pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                _job=CreateJobObject(IntPtr.Zero,null);
                if (_job.IsInvalid) throw new System.ComponentModel.Win32Exception();
                var limits=new ExtendedLimits();
                limits.Basic.LimitFlags=0x2000 | 0x8; // kill on job close, one active process
                limits.Basic.ActiveProcessLimit=1;
                if (!SetInformationJobObject(_job,9,ref limits,(uint)Marshal.SizeOf<ExtendedLimits>()))
                    throw new System.ComponentModel.Win32Exception();
                var start=new ProcessStartInfo(_exe) { UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=AppContext.BaseDirectory };
                foreach(var arg in new[]{"--sdk2-worker",pipeName,_folder,_hash}) start.ArgumentList.Add(arg);
                _process=Process.Start(start) ?? throw new IOException("Worker did not start.");
                if (!AssignProcessToJobObject(_job,_process.SafeHandle)) throw new System.ComponentModel.Win32Exception();
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(8));
                _pipe.WaitForConnectionAsync(deadline.Token).GetAwaiter().GetResult();
                if (!GetNamedPipeClientProcessId(_pipe.SafePipeHandle,out uint pid) || pid!=(uint)_process.Id)
                    throw new IOException("Unexpected worker pipe client.");
                Exchange(1,deadline.Token); // only now can the worker load plugin code
                var child = _process;
                int childPid = child.Id;
                Volatile.Write(ref _workerPid, childPid);
                child.Exited += (_, _) => Interlocked.CompareExchange(ref _workerPid, 0, childPid);
                child.EnableRaisingEvents = true;
                if (child.HasExited) throw new IOException("Worker exited during activation.");
            }
            catch { Release(); throw; }
        }
    }

    private void Exchange(byte command,CancellationToken token)
    {
        var pipe=_pipe ?? throw new InvalidOperationException("Worker not running.");
        Send(pipe,command,token).GetAwaiter().GetResult();
        if (Receive(pipe,token).GetAwaiter().GetResult()!=0)
            throw new IOException("Worker command failed.");
    }

    private void Command(byte command)
    {
        lock(_gate)
        {
            if (_process==null) return;
            try { using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(3)); Exchange(command,deadline.Token); }
            catch { Release(); throw; }
        }
    }
    public void Stop()
    {
        lock(_gate)
        {
            if (_process==null) return;
            try { if (!_process.HasExited) { using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(3)); Exchange(2,deadline.Token); } }
            finally { Release(); }
        }
    }
    private void Release()
    {
        Volatile.Write(ref _workerPid, 0);
        _pipe?.Dispose(); _pipe=null;
        _job?.Dispose(); _job=null; // OS terminates the worker even if Stop hung
        var process=_process; _process=null;
        if(process!=null)
        {
            try { if(!process.HasExited) { process.Kill(entireProcessTree:true); process.WaitForExit(2000); } }
            catch(InvalidOperationException) { }
            catch(System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }
    }
    public void Dispose()=>Stop();
    public void Pause()=>Command(3);
    public void Resume()=>Command(4);
    public void Refresh()=>Command(5);
    // Headless preview intentionally exposes no remote WinForms objects.
    public void SetMode(string mode) { }
    public void SetPosition(string position) { }
    public void SetLanguage(string code) { }
    public void SetTheme(bool dark,int background,int surface,int border,int text,int textMuted,int accent,double opacity) { }
    public PluginAboutInfo GetAboutInfo()=>new(Name,Version,"Απομονωμένη διεργασία SDK2","SDK2 headless worker (same-user process isolation)","","",Array.Empty<PluginAboutSection>());
    public IReadOnlyList<PluginMenuItem> GetTrayMenuItems()=>Array.Empty<PluginMenuItem>();
    public IReadOnlyList<PluginNavigationItem> GetNavigationItems()=>Array.Empty<PluginNavigationItem>();

    internal static int RunChild(string pipeName,string folder,string hash)
    {
        if (!pipeName.StartsWith("Opsis.SDK2.",StringComparison.Ordinal) || pipeName.Length!=43) return 2;
        try
        {
            using var pipe=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut,PipeOptions.Asynchronous);
            using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            {
                pipe.ConnectAsync(timeout.Token).GetAwaiter().GetResult();
                if(Receive(pipe,timeout.Token).GetAwaiter().GetResult()!=1) return 2;
            }
            // No plugin code runs before the parent confirms job attachment.
            var declaration=PluginCapabilityManifest.ReadWorker(folder) ?? throw new InvalidDataException("Missing SDK2 declaration.");
            if(!string.Equals(PluginTrust.HashFolder(folder),hash,StringComparison.OrdinalIgnoreCase)) return 3;
            var plugin=PluginHost.CreateWorkerEntrypoint(folder,declaration);
            plugin.Start();
            Send(pipe,0,CancellationToken.None).GetAwaiter().GetResult();
            while(true)
            {
                byte command=Receive(pipe,CancellationToken.None).GetAwaiter().GetResult();
                switch(command)
                {
                    case 2: plugin.Stop(); Send(pipe,0,CancellationToken.None).GetAwaiter().GetResult(); return 0;
                    case 3: plugin.Pause(); break;
                    case 4: plugin.Resume(); break;
                    case 5: plugin.Refresh(); break;
                    default: return 2;
                }
                Send(pipe,0,CancellationToken.None).GetAwaiter().GetResult();
            }
        }
        catch { return 1; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit,PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize,MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass,SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { public ulong ReadOperationCount,WriteOperationCount,OtherOperationCount,ReadTransferCount,WriteTransferCount,OtherTransferCount; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemoryLimit,JobMemoryLimit,PeakProcessMemoryUsed,PeakJobMemoryUsed;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes,string? name);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeFileHandle job,int info,ref ExtendedLimits limits,uint size);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeProcessHandle process);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint processId);
}
