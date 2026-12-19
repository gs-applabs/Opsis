using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using MotionDesk.Services;

namespace MotionDesk.Widgets;

// Demand-only view of the OS's own automatic destinations. No custom history,
// registry writes, ShellLink execution or logging of document names.
internal static class HistoricalJumpList
{
    internal enum Category:uint { Recent=0, Frequent=1 }
    internal sealed record Destination(string Name,string Path);
    internal sealed record Result(string Status,Destination[] Items);
    private static int _busy;
    private static readonly HashSet<string> DocumentExtensions=new(StringComparer.OrdinalIgnoreCase)
    {".txt",".pdf",".docx",".xlsx",".pptx",".odt",".ods",".odp",".png",".jpg",".jpeg",".bmp",".gif",".webp",".mp3",".wav",".mp4",".mkv"};
    internal static bool PrivacyAllowed(int? trackDocs,bool restricted)=>trackDocs==1&&!restricted;
    internal static bool AllowedExtension(string path)=>DocumentExtensions.Contains(Path.GetExtension(path));
    private static bool Permitted=>!RuntimeSessionPolicy.IsTerminating&&!SafeModeService.IsSafeMode&&
        !WindowsUpdateGuard.RequiresReview&&!WindowsUpdateGuard.RuntimeHold&&!AppActivity.Snapshot.Locked&&!AppActivity.Snapshot.Remote;
    private static bool PrivacyEnabled()
    {
        try
        {
            using var advanced=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
            int? track=advanced?.GetValue("Start_TrackDocs") as int?;
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})
            foreach(string policyPath in new[]{@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",@"Software\Policies\Microsoft\Windows\Explorer"})
            {
                using var policy=hive.OpenSubKey(policyPath);
                if(policy?.GetValue("NoRecentDocsHistory") is int history&&history!=0)return false;
                if(policy?.GetValue("NoRecentDocsMenu") is int menu&&menu!=0)return false;
                if(policy?.GetValue("HideRecentJumplists") is int hidden&&hidden!=0)return false;
            }
            return PrivacyAllowed(track,false);
        }
        catch(System.Security.SecurityException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(IOException){return false;}
    }
    internal static bool IsLocalSyntax(string? path)
    {
        if(string.IsNullOrWhiteSpace(path)||path.Length<3||!char.IsAsciiLetter(path[0])||path[1]!=':'||
            path[2]!='\\'||path.IndexOf(':',2)>=0||path.Any(char.IsControl))return false;
        try
        {
            return Path.IsPathFullyQualified(path)&&string.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase)&&
                !path.Split('\\').Any(part=>part=="."||part==".."||part.EndsWith(' ')||part.EndsWith('.'));
        }
        catch(ArgumentException){return false;}catch(NotSupportedException){return false;}catch(IOException){return false;}
    }
    private static bool ExistingLocal(string path)
    {
        if(!IsLocalSyntax(path))return false;
        try
        {
            var root=Path.GetPathRoot(path)!;
            if(new DriveInfo(root).DriveType!=DriveType.Fixed)return false;
            string current=root;
            foreach(string part in path[root.Length..].Split('\\',StringSplitOptions.RemoveEmptyEntries))
            {
                current=Path.Combine(current,part);
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return false;
            }
            var attributes=File.GetAttributes(path);
            if((attributes&FileAttributes.ReparsePoint)!=0)return false;
            return ((attributes&FileAttributes.Directory)!=0||AllowedExtension(path))&&SafeLaunch.IsAllowed(path);
        }
        catch(ArgumentException){return false;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}catch(System.Security.SecurityException){return false;}
    }
    private static Result Empty(string status)=>new(status,Array.Empty<Destination>());
    private static bool IdentityCurrent(HistoricalTaskGroups.Target target,string id)
        =>TaskbarWindowPreview.MatchesWindow(target.Handle,target.Pid,target.Thread)&&
          string.Equals(HistoricalTaskGroups.ReadWindowId(target.Handle),id,StringComparison.Ordinal)&&
          TaskbarWindowPreview.MatchesWindow(target.Handle,target.Pid,target.Thread);
    private static Task<T> RunSta<T>(Func<T> action,T unavailable)
    {
        if(Interlocked.CompareExchange(ref _busy,1,0)!=0)return Task.FromResult(unavailable);
        var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var worker=new Thread(()=>{
                T result=unavailable;
                try{result=action();}
                catch(Exception ex) when(ex is COMException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException){}
                finally{Interlocked.Exchange(ref _busy,0);completion.TrySetResult(result);}
            }){IsBackground=true,Name="OPSIS document list reader"};
            worker.SetApartmentState(ApartmentState.STA);worker.Start();
        }
        catch{Interlocked.Exchange(ref _busy,0);completion.TrySetResult(unavailable);}
        return completion.Task;
    }
    private static Task<Result> Read(HistoricalTaskGroups.Target target,string id,Category category)
        =>RunSta(()=>ReadLocal(target,id,category),Empty("List unavailable / Μη διαθέσιμη λίστα"));
    private static Result ReadLocal(HistoricalTaskGroups.Target target,string id,Category category)
    {
        if(!Permitted||!PrivacyEnabled())return Empty("Disabled or unknown Windows privacy setting / Ρύθμιση απορρήτου ανενεργή ή άγνωστη");
        if(!IdentityCurrent(target,id))return Empty("Window identity changed / Άλλαξε το παράθυρο");
        object? owner=null;
        IObjectArray? array=null;
        try
        {
            var type=Type.GetTypeFromCLSID(new Guid("86BEC222-30F2-47E0-9F25-60D11CD75C28"));
            owner=type==null?null:Activator.CreateInstance(type);
            if(owner is not IApplicationDocumentLists lists||lists.SetAppID(id)<0)return Empty("Windows list unavailable");
            var iid=typeof(IObjectArray).GUID;
            if(lists.GetList(category,12,ref iid,out array)<0||array==null||array.GetCount(out uint count)<0)return Empty("Windows list unavailable");
            var result=new List<Destination>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(uint i=0;i<Math.Min(count,12u);i++)
            {
                if(!Permitted||!PrivacyEnabled())return Empty("Windows privacy setting changed");
                IShellItem? item=null;IntPtr name=IntPtr.Zero;
                try
                {
                    var itemId=typeof(IShellItem).GUID;
                    // Request IShellItem directly. ShellLink objects, verbs and
                    // custom application commands are deliberately not resolved.
                    if(array.GetAt(i,ref itemId,out item)<0||item==null||
                        item.GetDisplayName(0x80058000,out name)<0||name==IntPtr.Zero)continue;
                    string? path=Marshal.PtrToStringUni(name);
                    if(path==null||!IsLocalSyntax(path)||!ExistingLocal(path)||!seen.Add(path))continue;
                    string title=Path.GetFileName(path.TrimEnd('\\'));
                    if(string.IsNullOrWhiteSpace(title))title=path;
                    result.Add(new(title,path));
                }
                finally{if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name);Release(item);}
            }
            if(!Permitted||!PrivacyEnabled()||!IdentityCurrent(target,id))return Empty("List no longer admitted");
            return new(result.Count==0?"No supported local items / Δεν υπάρχουν υποστηριζόμενα τοπικά στοιχεία":"Available",result.ToArray());
        }
        finally{Release(array);Release(owner);}
    }
    internal static void Attach(ContextMenuStrip menu,HistoricalTaskGroups.Target target,string? id,Func<bool> admitted)
    {
        if(HistoricalTaskGroups.ValidateId(id) is not string appId)return;
        var destinations=new ToolStripMenuItem("Jump List / Πρόσφατα και συχνά");
        foreach(var category in new[]{Category.Recent,Category.Frequent})
        {
            var section=new ToolStripMenuItem(category==Category.Recent?"Recent / Πρόσφατα":"Frequent / Συχνά");
            int generation=0;
            void Clear(string status)
            {
                foreach(ToolStripItem old in section.DropDownItems.Cast<ToolStripItem>().ToArray())old.Dispose();
                section.DropDownItems.Clear();
                section.DropDownItems.Add(new ToolStripMenuItem(status){Enabled=false});
            }
            Clear("Open to load / Άνοιγμα για ανάγνωση");
            section.DropDownOpening+=async (_,_)=>{
                int request=++generation;
                Clear("Reading Windows list / Ανάγνωση");
                if(!admitted()||!Permitted){Clear("Unavailable");return;}
                var result=await Read(target,appId,category);
                if(section.IsDisposed||request!=generation||!section.DropDown.Visible||!admitted()||!Permitted)return;
                Clear(result.Status);
                if(result.Items.Length==0)return;
                foreach(ToolStripItem old in section.DropDownItems.Cast<ToolStripItem>().ToArray())old.Dispose();
                section.DropDownItems.Clear();
                foreach(var entry in result.Items)
                {
                    var selected=entry;
                    var item=new ToolStripMenuItem(selected.Name.Replace("&","&&")){ToolTipText=selected.Path};
                    item.Click+=async (_,_)=>{
                        if(!admitted()||!Permitted||!PrivacyEnabled())return;
                        if(MessageBox.Show("Open with the Windows default handler?\n"+selected.Path,
                            "Open local item / Άνοιγμα τοπικού στοιχείου",MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                        bool valid=await RunSta(()=>Permitted&&PrivacyEnabled()&&IdentityCurrent(target,appId)&&ExistingLocal(selected.Path),false);
                        if(!valid||!admitted()||!Permitted||!PrivacyEnabled())return;
                        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(selected.Path){UseShellExecute=true});}
                        catch(System.ComponentModel.Win32Exception){MessageBox.Show("Windows could not open this item.","OPSIS");}
                        catch(InvalidOperationException){MessageBox.Show("Windows could not open this item.","OPSIS");}
                    };
                    section.DropDownItems.Add(item);
                }
            };
            section.DropDownClosed+=(_,_)=>{generation++;if(!section.IsDisposed)Clear("Open to load / Άνοιγμα για ανάγνωση");};
            destinations.DropDownItems.Add(section);
        }
        menu.Items.Add(new ToolStripSeparator());menu.Items.Add(destinations);
    }
    private static void Release(object? instance)
    {if(instance!=null&&Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);}
    [ComImport,Guid("3C594F9F-9F30-47A1-979A-C9E83D3D0A06"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationDocumentLists
    {
        [PreserveSig]int SetAppID([MarshalAs(UnmanagedType.LPWStr)]string appId);
        [PreserveSig]int GetList(Category category,uint count,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IObjectArray? array);
    }
    [ComImport,Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellItem? item);
    }
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig]int BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr result);
        [PreserveSig]int GetParent(out IntPtr parent);
        [PreserveSig]int GetDisplayName(uint kind,out IntPtr name);
    }
}
