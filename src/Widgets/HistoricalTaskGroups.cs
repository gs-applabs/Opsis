using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MotionDesk.Services;

namespace MotionDesk.Widgets;

// A deliberately conservative companion grouping policy. Explicit window
// AppUserModelID only, never titles or guessed executable names. One bounded
// demand-driven worker, no persistent COM store, writes or extra timer.
internal static class HistoricalTaskGroups
{
    internal sealed record Target(IntPtr Handle,uint Pid,uint Thread,string Title);
    internal sealed record Identity(IntPtr Handle,uint Pid,uint Thread);
    internal sealed record Group(string? AppId,Target[] Members);
    private sealed record Observation(long Started,int Generation,Dictionary<Identity,string> Ids);
    private const int MaxRead=64;
    private static readonly object Gate=new();
    private static Task<Observation>? _pending;
    private static Observation? _last;
    private static int _generation;
    private static long _requested=-1;
    internal static bool Supports(string era)=>era is "7" or "8" or "10" or "11";
    internal static Identity Key(Target target)=>new(target.Handle,target.Pid,target.Thread);
    internal static bool HasIdentity(Target target)=>target.Handle!=IntPtr.Zero&&target.Pid!=0&&target.Thread!=0;
    internal static string? ValidateId(string? id)=>string.IsNullOrWhiteSpace(id)||id.Length>128||id.Any(char.IsControl)?null:id;
    internal static Group[] Arrange(IEnumerable<Target> targets,IReadOnlyDictionary<Identity,string> observed,bool combine)
    {
        var groups=new List<(string? Id,List<Target> Items)>();
        var byId=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var target in targets)
        {
            string? id=combine&&HasIdentity(target)&&observed.TryGetValue(Key(target),out var value)?ValidateId(value):null;
            if(id!=null&&byId.TryGetValue(id,out int index)){groups[index].Items.Add(target);continue;}
            if(id!=null)byId[id]=groups.Count;
            groups.Add((id,new List<Target>{target}));
        }
        return groups.Select(group=>new Group(group.Id,group.Items.ToArray())).ToArray();
    }
    internal static IReadOnlyDictionary<Identity,string> ReadOrRequest(Target[] targets)
    {
        lock(Gate)
        {
            long now=Environment.TickCount64;
            if(_pending is {IsCompleted:true} finished)
            {
                if(finished.IsCompletedSuccessfully&&finished.Result.Generation==_generation)_last=finished.Result;
                else if(finished.IsFaulted)_=finished.Exception;
                _pending=null;
            }
            if(RuntimeSessionPolicy.IsTerminating)return new Dictionary<Identity,string>();
            if(_pending==null&&(_requested<0||now-_requested>=5000))
            {
                _requested=now;
                var requested=targets.Where(HasIdentity).Take(MaxRead).ToArray();
                int generation=_generation;
                _pending=Task.Run(()=>Capture(requested,now,generation));
            }
            return _last is { } result&&result.Generation==_generation&&now-result.Started<15000
                ?result.Ids:new Dictionary<Identity,string>();
        }
    }
    internal static void Invalidate()
    {
        lock(Gate){_generation++;_last=null;_requested=-1;}
        // Keep the worker gate until the actual COM operation finishes.
    }
    private static Observation Capture(Target[] targets,long started,int generation)
    {
        var ids=new Dictionary<Identity,string>();
        foreach(var target in targets)
        {
            if(RuntimeSessionPolicy.IsTerminating)break;
            if(!TaskbarWindowPreview.MatchesWindow(target.Handle,target.Pid,target.Thread))continue;
            string? id=ReadWindowId(target.Handle);
            if(id!=null&&TaskbarWindowPreview.MatchesWindow(target.Handle,target.Pid,target.Thread))ids[Key(target)]=id;
        }
        return new(started,generation,ids);
    }

    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey
    {
        public Guid Format;
        public uint Id;
    }
    // PROPVARIANT is 24 bytes on x64, 16 on x86; union starts at offset 8.
    [StructLayout(LayoutKind.Sequential)] private struct PropertyVariant
    {
        public ushort Type,Reserved1,Reserved2,Reserved3;
        public IntPtr Pointer,Extra;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,out PropertyKey key);
        [PreserveSig]int GetValue(ref PropertyKey key,out PropertyVariant value);
    }
    [DllImport("shell32.dll")]private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore? store);
    [DllImport("ole32.dll")]private static extern int PropVariantClear(ref PropertyVariant value);
    internal static string? ReadWindowId(IntPtr hwnd)
    {
        IPropertyStore? store=null;
        PropertyVariant value=default;
        try
        {
            var iid=typeof(IPropertyStore).GUID;
            if(SHGetPropertyStoreForWindow(hwnd,ref iid,out store)<0||store==null)return null;
            var key=new PropertyKey{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5};
            if(store.GetValue(ref key,out value)<0||value.Type!=31||value.Pointer==IntPtr.Zero)return null;
            return ValidateId(Marshal.PtrToStringUni(value.Pointer));
        }
        catch(Exception ex) when(ex is COMException or InvalidCastException or ArgumentException or NotSupportedException or EntryPointNotFoundException or DllNotFoundException){return null;}
        finally
        {
            if(value.Type!=0)PropVariantClear(ref value);
            if(store!=null&&Marshal.IsComObject(store))Marshal.ReleaseComObject(store);
        }
    }
}
