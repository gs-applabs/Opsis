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
    private static int _activeThread;
    private static Intent? _intent;
    private static bool Terminal(string phase)=>phase is "Completed" or "NativeFallback";

    internal static Intent? Read()
    {
        string path=PathName;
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

    private static void Write(Intent value)
    {
        string path=PathName;
        _cachedPath=path;_cachedClear=false;
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path+".bak");
        Directory.CreateDirectory(OpsisRecoveryHub.Root);
        AtomicFile.WriteAllText(path,JsonSerializer.Serialize(value));
        if(Read()!=value)throw new IOException("Shell picker runtime journal readback failed.");
        _cachedClear=Terminal(value.Phase);
    }

    // Only the synchronous picker operation may pass its own pending intent.
    // Outside it, admission fails closed until an explicit native fallback.
    internal static bool AllowsRuntime
    {
        get
        {
            string path=PathName;
            if(_activePath==path&&_activeThread==Environment.CurrentManagedThreadId)return true;
            if(_cachedPath==path)return _cachedClear;
            _cachedPath=path;
            try { var current=Read();_cachedClear=current==null||Terminal(current.Phase); }
            catch(Exception ex){_cachedClear=false;RotatingLogger.Write("Shell picker runtime recovery: "+ex.Message);}
            return _cachedClear;
        }
    }

    internal static void RequireClear()
    {
        var current=Read();
        if(current!=null&&!Terminal(current.Phase))
            throw new InvalidOperationException("Interrupted shell transition ("+current.Phase+"). Select Windows (native) first. Recovery Hub snapshot: "+current.SnapshotId);
    }

    internal static void Begin(string profile,string snapshotId)
    {
        if(_activePath!=null)throw new InvalidOperationException("Shell picker runtime transition already active.");
        RequireClear();
        var next=new Intent(1,profile,snapshotId,"Preparing",DateTime.UtcNow);
        Write(next);
        _intent=next;_activeThread=Environment.CurrentManagedThreadId;_activePath=PathName;
    }

    internal static void Advance(string phase)
    {
        if(_activePath!=PathName||_activeThread!=Environment.CurrentManagedThreadId||_intent==null)throw new InvalidOperationException("Shell picker runtime intent is not active.");
        if(Read()!=_intent)throw new IOException("Shell picker runtime intent changed.");
        var next=_intent with {Phase=phase};
        Write(next);_intent=next;
    }

    internal static void End()
    {
        _activePath=null;_activeThread=0;_intent=null;_cachedPath=null;
    }

    internal static void AcknowledgeNativeFallback()
    {
        if(_activePath!=null)throw new InvalidOperationException("Runtime transition still active.");
        if(AppSettings.Load().ReplaceWindowsTaskbar||MotionDesk.Widgets.ReplacementTaskbar.ActivityDemand)
            throw new IOException("Native fallback preference/service readback failed.");
        var current=Read();
        if(current!=null&&!Terminal(current.Phase))Write(current with {Phase="NativeFallback"});
        _cachedPath=null;
    }

    internal static string Describe()
    {
        try
        {
            var current=Read();
            return current!=null&&!Terminal(current.Phase)
                ?"Interrupted / Διακοπή: "+current.Phase+" · Snapshot: "+current.SnapshotId+" · Select Windows (native) first."
                :"";
        }
        catch(Exception ex){return "Runtime recovery journal unavailable / Μη διαθέσιμο: "+ex.Message;}
    }
}
