using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OpsisNewsCrawler.Plugin.Abstractions;

namespace MotionDesk.Services;

// Fault containment for explicitly approved headless SDK2 plugins.
// This is NOT a security sandbox: worker uses the same Windows account.
internal sealed class IsolatedPluginWorker : IOpsisNewsCrawlerPlugin, IPluginProfileAware, IDisposable
{
    private readonly PluginCapabilityManifest.WorkerDeclaration _manifest;
    private readonly string _folder, _hash, _exe;
    private readonly SemaphoreSlim _gate = new(1,1);
    private int _acceptCommands, _pendingCommands, _generation;
    private readonly object _queueGate = new();
    private Task _commandTail = Task.CompletedTask;
    internal const int MaximumPendingCommands = 8;
    // Headless candidate ceiling: committed virtual memory, not RAM or sandbox.
    internal const ulong MaximumCommittedBytes = 1024UL * 1024 * 1024;
    private const uint RequiredJobFlags = 0x2000 | 0x8 | 0x100;

    internal (uint Flags, uint ProcessCount, ulong CommitBytes) ReadJobLimits()
    {
        _gate.Wait();
        try { return ReadJobLimitsCore(); }
        finally { _gate.Release(); }
    }

    private (uint Flags, uint ProcessCount, ulong CommitBytes) ReadJobLimitsCore()
    {
        if (_job == null || _job.IsInvalid ||
            !QueryInformationJobObject(_job, 9, out var actual, (uint)Marshal.SizeOf<ExtendedLimits>(), out _))
            throw new System.ComponentModel.Win32Exception();
        return (actual.Basic.LimitFlags, actual.Basic.ActiveProcessLimit, actual.ProcessMemoryLimit.ToUInt64());
    }
    private const int MaximumEventBytes = 4096;
    private const int MaximumFeedBytes = 64 * 1024;
    internal const int MaximumFeedItems = 32;
    internal string? DeclaredFeedKey => _manifest.FeedKey;
    internal static bool ValidFeedItem(PluginFeedItem? item) =>
        item != null && item.Text is { Length: >0 and <=512 } &&
        !item.Text.Any(char.IsControl) &&
        (item.Url == null || item.Url.Length <=1024 &&
            Uri.TryCreate(item.Url,UriKind.Absolute,out var uri) &&
            (uri.Scheme=="http" || uri.Scheme=="https") && string.IsNullOrEmpty(uri.UserInfo));
    internal sealed record HostEvent(string Kind, string? Value = null, bool Dark = false,
        int Background = 0, int Surface = 0, int Border = 0, int Text = 0,
        int TextMuted = 0, int Accent = 0, double Opacity = 1);
    internal static void ValidateHostEvent(HostEvent e)
    {
        if (e.Kind == "theme")
        {
            if (e.Value != null || !double.IsFinite(e.Opacity) || e.Opacity is <0.3 or >1)
                throw new InvalidDataException("Invalid SDK2 theme event.");
            return;
        }
        if (e.Kind is not ("language" or "hardware") || string.IsNullOrWhiteSpace(e.Value) ||
            e.Value.Length > 32 || !e.Value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("Invalid SDK2 host event.");
        if (e.Kind=="hardware" && e.Value is not ("Low" or "Balanced" or "High"))
            throw new InvalidDataException("Invalid SDK2 hardware tier.");
    }
    private Process? _process;
    private NamedPipeServerStream? _pipe;
    private SafeFileHandle? _job;
    public string Id => _manifest.Id;
    public string Name => _manifest.Name;
    public string Version => _manifest.Version;
    public event Action<string>? NavigationRequested { add { } remove { } }
    // Internal pipe protocol, independent of the public plugin ABI and manifest schema.
    internal const byte ProtocolVersion = 1;
    private const byte ProtocolHello = 8;
    private string? _diagnosticSession;
    internal string? DiagnosticSessionId => Volatile.Read(ref _diagnosticSession);

    private static void Record(string? session, string stage, Exception? error = null)
    {
        if (session == null) return;
        RotatingLogger.WritePlugin("SDK2 session=" + session + " stage=" + stage +
            (error == null ? "" : " error=" + error.GetType().Name));
    }
    private void Record(string stage, Exception? error = null) =>
        Record(DiagnosticSessionId, stage, error);

    private int _workerPid;
    internal int WorkerPid => Volatile.Read(ref _workerPid);
    internal IsolatedPluginWorker(string folder, PluginCapabilityManifest.WorkerDeclaration manifest, string hash, string? exe=null)
    {
        _folder=folder; _manifest=manifest; _hash=hash;
        _exe=exe ?? Path.Combine(AppContext.BaseDirectory,"Opsis.exe");
    }

    private static async Task Send(Stream stream, byte command, CancellationToken token)
    {
        await stream.WriteAsync(new byte[]{command},token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }
    private static async Task<byte> Receive(Stream stream, CancellationToken token)
    {
        var b=new byte[1]; await stream.ReadExactlyAsync(b,token).ConfigureAwait(false); return b[0];
    }

    internal static async Task NegotiateHostProtocolAsync(Stream stream, CancellationToken token)
    {
        await Send(stream, ProtocolHello, token).ConfigureAwait(false);
        await Send(stream, ProtocolVersion, token).ConfigureAwait(false);
        if (await Receive(stream, token).ConfigureAwait(false) != ProtocolVersion)
            throw new InvalidDataException("Incompatible SDK2 worker protocol.");
    }

    internal static async Task NegotiateChildProtocolAsync(Stream stream, CancellationToken token)
    {
        if (await Receive(stream, token).ConfigureAwait(false) != ProtocolHello ||
            await Receive(stream, token).ConfigureAwait(false) != ProtocolVersion)
            throw new InvalidDataException("Incompatible SDK2 host protocol.");
        await Send(stream, ProtocolVersion, token).ConfigureAwait(false);
    }

    public void Start()
    {
        _gate.Wait();
        try
        {
            if (_process != null) throw new InvalidOperationException("Worker already exists.");
            Volatile.Write(ref _diagnosticSession,
                Environment.GetEnvironmentVariable("OPSIS_SDK2_DIAGNOSTICS") == "1"
                    ? Guid.NewGuid().ToString("N") : null);
            Record("starting");
            try
            {
                if (!string.Equals(PluginTrust.HashFolder(_folder),_hash,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Approved worker package changed.");
                string pipeName="Opsis.SDK2."+Guid.NewGuid().ToString("N");
                _pipe=new NamedPipeServerStream(pipeName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                _job=CreateJobObject(IntPtr.Zero,null);
                if (_job.IsInvalid) throw new System.ComponentModel.Win32Exception();
                var limits=new ExtendedLimits();
                limits.Basic.LimitFlags=RequiredJobFlags;
                limits.Basic.ActiveProcessLimit=1;
                limits.ProcessMemoryLimit=new UIntPtr(MaximumCommittedBytes);
                if (!SetInformationJobObject(_job,9,ref limits,(uint)Marshal.SizeOf<ExtendedLimits>()))
                    throw new System.ComponentModel.Win32Exception();
                var actual=ReadJobLimitsCore();
                if ((actual.Flags & RequiredJobFlags)!=RequiredJobFlags || actual.ProcessCount!=1 ||
                    actual.CommitBytes!=MaximumCommittedBytes)
                    throw new IOException("SDK2 job resource limit readback failed.");
                var start=new ProcessStartInfo(_exe) { UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=AppContext.BaseDirectory };
                foreach(var arg in new[]{"--sdk2-worker",pipeName,_folder,_hash}) start.ArgumentList.Add(arg);
                _process=Process.Start(start) ?? throw new IOException("Worker did not start.");
                if (!AssignProcessToJobObject(_job,_process.SafeHandle)) throw new System.ComponentModel.Win32Exception();
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(8));
                _pipe.WaitForConnectionAsync(deadline.Token).GetAwaiter().GetResult();
                if (!GetNamedPipeClientProcessId(_pipe.SafePipeHandle,out uint pid) || pid!=(uint)_process.Id)
                    throw new IOException("Unexpected worker pipe client.");
                NegotiateHostProtocolAsync(_pipe, deadline.Token).GetAwaiter().GetResult();
                Record("protocol-agreed");
                Exchange(1,deadline.Token); // only now can the worker load plugin code
                var child = _process;
                int childPid = child.Id;
                Volatile.Write(ref _workerPid, childPid);
                child.Exited += (_, _) =>
                {
                    Interlocked.CompareExchange(ref _workerPid, 0, childPid);
                    _ = CleanupExitedAsync(child);
                };
                child.EnableRaisingEvents = true;
                if (child.HasExited) throw new IOException("Worker exited during activation.");
                Interlocked.Increment(ref _generation);
                Volatile.Write(ref _acceptCommands,1);
                Record("ready");
            }
            catch (Exception ex) { Record(ex is OperationCanceledException ? "startup-timeout" : "startup-failed", ex); Release(); throw; }
        }
        finally { _gate.Release(); }
    }

    private async Task CleanupExitedAsync(Process child)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { if (ReferenceEquals(_process,child)) { Record("worker-exited"); Release(); } }
        catch (Exception ex) { RotatingLogger.Write("SDK2 exit cleanup: "+ex.GetType().Name); }
        finally { _gate.Release(); }
    }

    private void Exchange(byte command,CancellationToken token) => ExchangeAsync(command,token).GetAwaiter().GetResult();

    private async Task ExchangeAsync(byte command,CancellationToken token,byte[]? payload=null,Action<PluginFeedItem[]>? response=null)
    {
        var pipe=_pipe ?? throw new InvalidOperationException("Worker not running.");
        await Send(pipe,command,token).ConfigureAwait(false);
        if (payload!=null)
        {
            var length=new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length,payload.Length);
            await pipe.WriteAsync(length,token).ConfigureAwait(false);
            await pipe.WriteAsync(payload,token).ConfigureAwait(false);
            await pipe.FlushAsync(token).ConfigureAwait(false);
        }
        if (await Receive(pipe,token).ConfigureAwait(false)!=0)
            throw new IOException("Worker command failed.");
        if(response!=null)
        {
            var length=new byte[4];
            await pipe.ReadExactlyAsync(length,token).ConfigureAwait(false);
            int size=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(length);
            if(size is <2 or >MaximumFeedBytes) throw new InvalidDataException("Invalid SDK2 feed frame length.");
            var bytes=new byte[size];
            await pipe.ReadExactlyAsync(bytes,token).ConfigureAwait(false);
            response(ParseFeedSnapshot(bytes));
        }
    }

    internal static PluginFeedItem[] ParseFeedSnapshot(byte[] bytes)
    {
        if (bytes.Length is <2 or >MaximumFeedBytes) throw new InvalidDataException("Invalid SDK2 feed frame length.");
        using var doc = System.Text.Json.JsonDocument.Parse(bytes);
        if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array ||
            doc.RootElement.GetArrayLength() > MaximumFeedItems)
            throw new InvalidDataException("Invalid SDK2 feed snapshot.");
        foreach (var item in doc.RootElement.EnumerateArray())
            PluginCapabilityManifest.RequireUniqueFields(item);
        var items = System.Text.Json.JsonSerializer.Deserialize<PluginFeedItem[]>(bytes)
            ?? throw new InvalidDataException("Missing SDK2 feed snapshot.");
        if (items.Any(x => !ValidFeedItem(x))) throw new InvalidDataException("Invalid SDK2 feed snapshot.");
        return items;
    }

    internal Task CommandAsync(byte command)
    {
        if (command is <3 or >5) return Task.FromException(new ArgumentOutOfRangeException(nameof(command)));
        return QueueAsync(command,null);
    }

    internal Task PublishHostEventAsync(HostEvent e)
    {
        try
        {
            ValidateHostEvent(e);
            byte[] data=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(e);
            if(data.Length>MaximumEventBytes) throw new InvalidDataException("SDK2 host event exceeds quota.");
            return QueueAsync(6,data);
        }
        catch(Exception ex) { return Task.FromException(ex); }
    }

    internal async Task<IReadOnlyList<PluginFeedItem>> ReadFeedAsync()
    {
        if(_manifest.FeedKey==null) throw new InvalidOperationException("Worker does not declare a feed.");
        PluginFeedItem[]? items=null;
        await QueueAsync(7,null,value=>items=value).ConfigureAwait(false);
        return Array.AsReadOnly(items ?? throw new InvalidDataException("Missing worker feed response."));
    }

    internal static bool CommandExpired(TimeSpan age) => age < TimeSpan.Zero || age >= TimeSpan.FromSeconds(6);

    private Task QueueAsync(byte command,byte[]? payload,Action<PluginFeedItem[]>? response=null)
    {
        lock (_queueGate)
        {
            int generation=Volatile.Read(ref _generation);
            if (Volatile.Read(ref _acceptCommands)==0)
                return Task.FromException(new InvalidOperationException("Worker is not accepting commands."));
            if (_pendingCommands>=MaximumPendingCommands)
                return Task.FromException(new InvalidOperationException("Worker command queue is full."));
            _pendingCommands++;
            var previous=_commandTail;
            var session=DiagnosticSessionId;
            long submitted=Stopwatch.GetTimestamp();
            var next=Task.Run(async () =>
            {
                try
                {
                    try { await previous.ConfigureAwait(false); } catch { /* each caller observes its own result */ }
                    if (CommandExpired(Stopwatch.GetElapsedTime(submitted)))
                        throw new TimeoutException("Worker command expired before execution.");
                    using var queueDeadline=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    try { await _gate.WaitAsync(queueDeadline.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException ex) when (queueDeadline.IsCancellationRequested)
                    { throw new TimeoutException("Worker command admission timed out.",ex); }
                    try
                    {
                        if (_process==null || Volatile.Read(ref _acceptCommands)==0 || generation!=Volatile.Read(ref _generation))
                            throw new InvalidOperationException("Worker session ended before command execution.");
                        // The command may have expired while waiting for the
                        // lifecycle gate. Do not execute it or kill a healthy worker.
                        if (CommandExpired(Stopwatch.GetElapsedTime(submitted)))
                            throw new TimeoutException("Worker command expired while awaiting admission.");
                        try
                        {
                            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(3));
                            await ExchangeAsync(command,deadline.Token,payload,response).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException ex)
                        {
                            Record(session, "command-response-timeout", ex);
                            Release();
                            throw new TimeoutException("Worker command response timed out.",ex);
                        }
                        catch (Exception ex) { Record(session, "command-failed", ex); Release(); throw; }
                    }
                    finally { _gate.Release(); }
                }
                catch (Exception ex)
                {
                    if (ex is TimeoutException) Record(session, "command-timeout", ex);
                    throw;
                }
                finally { lock (_queueGate) _pendingCommands--; }
            });
            _commandTail=next;
            return next;
        }
    }

    private async Task ObserveCommand(byte command)
    {
        try { await CommandAsync(command).ConfigureAwait(false); }
        catch (Exception ex) { RotatingLogger.Write("SDK2 command "+Id+": "+ex.GetType().Name); }
    }

    public void Stop()
    {
        Volatile.Write(ref _acceptCommands,0);
        Interlocked.Increment(ref _generation);
        _gate.Wait();
        try
        {
            if (_process==null) return;
            Record("stop-requested");
            try { if (!_process.HasExited) { using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(3)); Exchange(2,deadline.Token); Record("stopped"); } }
            catch (Exception ex) { Record(ex is OperationCanceledException ? "stop-timeout" : "stop-failed", ex); throw; }
            finally { Release(); }
        }
        finally { _gate.Release(); }
    }
    private void Release()
    {
        Volatile.Write(ref _acceptCommands,0);
        Interlocked.Increment(ref _generation);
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
        Record("released");
        Volatile.Write(ref _diagnosticSession, null);
    }
    public void Dispose()=>Stop();
    public void Pause()=>_ = ObserveCommand(3);
    public void Resume()=>_ = ObserveCommand(4);
    public void Refresh()=>_ = ObserveCommand(5);
    // Headless preview intentionally exposes no remote WinForms objects.
    public void SetMode(string mode) { }
    public void SetPosition(string position) { }
    private async Task ObserveEvent(HostEvent e)
    {
        try { await PublishHostEventAsync(e).ConfigureAwait(false); }
        catch (Exception ex) { RotatingLogger.Write("SDK2 host event "+Id+": "+ex.GetType().Name); }
    }
    public void SetLanguage(string code) => _ = ObserveEvent(new("language",code));
    public void SetTheme(bool dark,int background,int surface,int border,int text,int textMuted,int accent,double opacity) =>
        _ = ObserveEvent(new("theme",null,dark,background,surface,border,text,textMuted,accent,opacity));
    public void SetHardwareProfile(string tier) => _ = ObserveEvent(new("hardware",tier));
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
                NegotiateChildProtocolAsync(pipe, timeout.Token).GetAwaiter().GetResult();
                if(Receive(pipe,timeout.Token).GetAwaiter().GetResult()!=1) return 2;
            }
            // No plugin code runs before the parent confirms job attachment.
            var declaration=PluginCapabilityManifest.ReadWorker(folder) ?? throw new InvalidDataException("Missing SDK2 declaration.");
            _ = PluginCapabilityManifest.Read(folder); // independently validate consent metadata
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
                    case 6:
                        var length=new byte[4]; pipe.ReadExactly(length);
                        int size=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(length);
                        if(size is <1 or >MaximumEventBytes) return 2;
                        var payload=new byte[size]; pipe.ReadExactly(payload);
                        var e=System.Text.Json.JsonSerializer.Deserialize<HostEvent>(payload) ?? throw new InvalidDataException("Missing SDK2 host event.");
                        ValidateHostEvent(e);
                        switch(e.Kind)
                        {
                            case "language": plugin.SetLanguage(e.Value!); break;
                            case "theme": plugin.SetTheme(e.Dark,e.Background,e.Surface,e.Border,e.Text,e.TextMuted,e.Accent,e.Opacity); break;
                            case "hardware": if(plugin is IPluginProfileAware aware) aware.SetHardwareProfile(e.Value!); break;
                        }
                        break;
                    case 7:
                        if(declaration.FeedKey==null) return 2;
                        // Use the existing SDK1 feed registry inside the isolated process.
                        var feed=PluginFeeds.All().FirstOrDefault(x=>string.Equals(x.Key,declaration.FeedKey,StringComparison.Ordinal));
                        var items=feed?.GetItems()?.Take(MaximumFeedItems).Where(ValidFeedItem).ToArray() ?? Array.Empty<PluginFeedItem>();
                        var bytes=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(items);
                        if(bytes.Length>MaximumFeedBytes) return 2;
                        Send(pipe,0,CancellationToken.None).GetAwaiter().GetResult();
                        var frame=new byte[4];
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(frame,bytes.Length);
                        pipe.Write(frame); pipe.Write(bytes); pipe.Flush();
                        continue;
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
    private static extern bool QueryInformationJobObject(SafeFileHandle job,int info,out ExtendedLimits limits,uint size,out uint returned);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job,SafeProcessHandle process);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint processId);
}
