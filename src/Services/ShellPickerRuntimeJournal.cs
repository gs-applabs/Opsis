using System.Text.Json;

namespace MotionDesk.Services;

// Cross-stage intent for ShellPicker. The existing settings and authority
// journals still own their individual transactions. Never replay a native
// mutation or automatically restore stale preferences after interruption.
internal static class ShellPickerRuntimeJournal
{
    internal sealed record Intent(int Schema, string Profile, string SnapshotId, string Phase, DateTime Utc);
    private static string PathName => Path.Combine(OpsisRecoveryHub.Root,"shell-picker-runtime.json");
    private static string? _activePath, _cachedPath;
    private static bool _cachedClear;
    private static readonly object Gate=new();
    private static long _checkedAt;
    private static int _activeThread;
    private static Intent? _intent;
    private static bool Terminal(string phase)=>phase is "Completed" or "NativeFallback";

    internal static Intent? Read(string? path=null)
    {
        path??=PathName;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        FileStream input;
        try { input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read); }
        catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
        using var stream=input;
        if(stream.Length is <=0 or >4096)throw new InvalidDataException("Invalid shell picker runtime journal size.");
        using var doc=JsonDocument.Parse(stream);
        PluginCapabilityManifest.RequireUniqueFields(doc.RootElement);
        foreach(var key in new[]{"Schema","Profile","SnapshotId","Phase","Utc"})
            if(!doc.RootElement.TryGetProperty(key,out _))throw new InvalidDataException("Missing runtime journal field: "+key);
        var value=doc.RootElement.Deserialize<Intent>()??throw new InvalidDataException("Invalid runtime intent.");
        if(value.Schema!=1||value.Utc==default||
            !ShellPicker.Names.Skip(1).Contains(value.Profile,StringComparer.Ordinal)||
            value.SnapshotId==null||!System.Text.RegularExpressions.Regex.IsMatch(value.SnapshotId,@"\A[0-9]{14}-[a-f0-9]{10}\z")||
            value.Phase is not ("Preparing" or "ApplyingFiles" or "FilesCommitted" or "ActivatingOwner" or "Completed" or "NativeFallback"))
            throw new InvalidDataException("Unknown shell picker runtime intent.");
        return value;
    }

    private static void Write(string path,Intent? expected,Intent value)
    {
        if(PathName!=path)throw new IOException("Shell picker profile changed.");
        _cachedPath=path;_cachedClear=false;_checkedAt=Environment.TickCount64;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path+".bak");
        Directory.CreateDirectory(OpsisRecoveryHub.Root);
        // Compare the observed intent immediately before the existing atomic
        // publish. The in-process lock is not a cross-process file lease.
        AtomicFile.WriteRecoveryBytes(path,JsonSerializer.SerializeToUtf8Bytes(value),()=>
        {
            if(PathName!=path||Read(path)!=expected)
                throw new IOException("Shell picker runtime journal changed before publish.");
        });
        if(PathName!=path||Read(path)!=value)throw new IOException("Shell picker runtime journal readback failed.");
        _checkedAt=Environment.TickCount64;_cachedClear=Terminal(value.Phase);
    }

    // Only the synchronous picker operation may pass its own pending intent.
    // Outside it, admission fails closed until an explicit native fallback.
    internal static bool AllowsRuntime
    {
        get
        {
            lock(Gate)
            {
                string path=PathName;
                if(_activePath!=null)return ShellTransitionAdmission.AllowsActive(_activePath,_activeThread,path,Environment.CurrentManagedThreadId);
                long now=Environment.TickCount64;
                // Recheck periodically even if the profile path did not change.
                // A failed read is never treated as permission to activate.
                if(_cachedPath==path&&now-_checkedAt<1000)return _cachedClear;
                _cachedPath=path;_checkedAt=now;
                try { var current=Read(path);_cachedClear=PathName==path&&(current==null||Terminal(current.Phase)); }
                catch(Exception ex)
                {
                    if(_cachedClear)RotatingLogger.Write("Shell picker runtime recovery: "+ex.Message);
                    _cachedClear=false;
                }
                return _cachedClear;
            }
        }
    }

    internal static void RequireClear()
    {
        lock(Gate)
        {
            if(_activePath!=null)throw new InvalidOperationException("Shell transition already active.");
            string path=PathName;
            var current=Read(path);
            if(PathName!=path)throw new IOException("Shell picker profile changed.");
            if(current!=null&&!Terminal(current.Phase))
                throw new InvalidOperationException("Interrupted shell transition ("+current.Phase+"). Select Windows (native) first. Recovery Hub snapshot: "+current.SnapshotId);
        }
    }

    internal static void Begin(string profile,string snapshotId)
    {
        lock(Gate)
        {
            if(_activePath!=null)throw new InvalidOperationException("Shell picker runtime transition already active.");
            string path=PathName;
            var prior=Read(path);
            if(prior!=null&&!Terminal(prior.Phase))
                throw new InvalidOperationException("Interrupted shell transition. Select Windows (native) first.");
            var next=new Intent(1,profile,snapshotId,"Preparing",DateTime.UtcNow);
            Write(path,prior,next);
            _intent=next;_activeThread=Environment.CurrentManagedThreadId;_activePath=path;
        }
    }

    internal static void Advance(string phase)
    {
        lock(Gate)
        {
            if(_activePath!=PathName||_activeThread!=Environment.CurrentManagedThreadId||_intent==null)
                throw new InvalidOperationException("Shell picker runtime intent is not active.");
            string? required=ShellTransitionAdmission.Next(_intent.Phase);
            if(required!=phase)throw new InvalidOperationException("Invalid shell picker phase transition.");
            var next=_intent with {Phase=phase};
            Write(_activePath!,_intent,next);_intent=next;
        }
    }

    internal static void End()
    {
        lock(Gate)
        {
            if(_activePath!=null&&_activeThread!=Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("Only the owning thread may end a shell transition.");
            _activePath=null;_activeThread=0;_intent=null;_cachedPath=null;_cachedClear=false;
        }
    }

    internal static void AcknowledgeNativeFallback()
    {
        if(AppSettings.Load().ReplaceWindowsTaskbar||MotionDesk.Widgets.ReplacementTaskbar.ActivityDemand)
            throw new IOException("Native fallback preference/service readback failed.");
        lock(Gate)
        {
            if(_activePath!=null)throw new InvalidOperationException("Runtime transition still active.");
            string path=PathName;
            var current=Read(path);
            if(PathName!=path)throw new IOException("Shell picker profile changed.");
            if(current!=null&&!Terminal(current.Phase))Write(path,current,current with {Phase="NativeFallback"});
            _cachedPath=null;_cachedClear=false;
        }
    }

    internal sealed record Review(bool Clear,bool Active,string Detail);
    internal static Review Inspect()
    {
        lock(Gate)
        {
            if(_activePath!=null)return new(false,true,"Shell transition active / Μετάβαση σε εξέλιξη.");
            try
            {
                string path=PathName;
                var current=Read(path);
                if(PathName!=path)return new(false,false,"Shell profile changed; refresh / Ανανέωση προφίλ.");
                if(current==null||Terminal(current.Phase))return new(true,false,"");
                return new(false,false,"Interrupted / Διακοπή: "+current.Phase+" · Snapshot: "+current.SnapshotId+" · Select Windows (native) first.");
            }
            catch(Exception ex){return new(false,false,"Runtime recovery journal unavailable / Μη διαθέσιμο: "+ex.Message+" · Native fallback remains available; companion activation is blocked. Review Recovery Hub before retrying.");}
        }
    }
    internal static string Describe()=>Inspect().Detail;
}
